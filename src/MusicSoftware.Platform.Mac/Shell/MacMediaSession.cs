using System.Runtime.InteropServices;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Native;

namespace MusicSoftware.Platform.Mac.Shell;

/// <summary>
/// Mac のメディア操作（Issue #172）。MPRemoteCommandCenter でキーボードのメディアキー（再生／一時停止・次・前）と
/// コントロールセンターの「再生中」のボタンを受け取り、MPNowPlayingInfoCenter に曲名・アーティスト・アルバムと再生の状態を知らせる。
/// ジャケット画像は知らせない（MPMediaItemArtwork はブロックを使う作り方しかないため）。
/// OS の機能は Objective-C の実行時の関数で呼ぶ（ボタンを受け取る小さなクラスを起動時に1つ作る）。
/// </summary>
public sealed unsafe class MacMediaSession : IMediaSession
{
    /// <summary>MediaPlayer フレームワークの場所</summary>
    internal const string FrameworkPath = "/System/Library/Frameworks/MediaPlayer.framework/MediaPlayer";

    /// <summary>MPRemoteCommandCenter の命令（プロパティ名）・受け取るメソッド名・アプリの命令の対応</summary>
    internal static readonly IReadOnlyList<(string CommandProperty, string Handler, MediaCommand Command)> Commands =
    [
        ("togglePlayPauseCommand", "p1TogglePlayPause:", MediaCommand.PlayPause),
        ("playCommand", "p1Play:", MediaCommand.Play),
        ("pauseCommand", "p1Pause:", MediaCommand.Pause),
        ("nextTrackCommand", "p1NextTrack:", MediaCommand.Next),
        ("previousTrackCommand", "p1PreviousTrack:", MediaCommand.Previous),
        ("stopCommand", "p1Stop:", MediaCommand.Stop),
    ];

    private const string TargetClassName = "MusicSoftwareP1MediaTarget";

    private static MacMediaSession? s_current;

    private readonly IAppLogger _logger;
    private readonly IntPtr _keyTitle;
    private readonly IntPtr _keyArtist;
    private readonly IntPtr _keyAlbum;
    private readonly IntPtr _keyRate;

    private MacMediaSession(IAppLogger logger, IntPtr framework)
    {
        _logger = logger;
        _keyTitle = StringConstant(framework, "MPMediaItemPropertyTitle");
        _keyArtist = StringConstant(framework, "MPMediaItemPropertyArtist");
        _keyAlbum = StringConstant(framework, "MPMediaItemPropertyAlbumTitle");
        _keyRate = StringConstant(framework, "MPNowPlayingInfoPropertyPlaybackRate");

        IntPtr target = ObjectiveC.Send(ObjectiveC.Send(TargetClass(), ObjectiveC.Selector("alloc")), ObjectiveC.Selector("init"));
        IntPtr center = ObjectiveC.Send(ObjectiveC.GetClass("MPRemoteCommandCenter"), ObjectiveC.Selector("sharedCommandCenter"));
        foreach ((string property, string handler, _) in Commands)
        {
            IntPtr command = ObjectiveC.Send(center, ObjectiveC.Selector(property));
            ObjectiveC.Send(command, ObjectiveC.Selector("addTarget:action:"), target, ObjectiveC.Selector(handler));
            ObjectiveC.SendFlag(command, ObjectiveC.Selector("setEnabled:"), true);
        }
    }

    /// <inheritdoc />
    public event EventHandler<MediaCommand>? CommandReceived;

    /// <summary>作る。Mac 以外・使えないときは失敗をログに残して null を返す。1つのアプリで1回だけ作る。</summary>
    public static MacMediaSession? TryCreate(IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            IntPtr framework = NativeLibrary.Load(FrameworkPath);
            s_current = new MacMediaSession(logger, framework);
            return s_current;
        }
        catch (Exception ex)
        {
            logger.Warn("Mac のメディア操作を使えません", ex);
            return null;
        }
    }

    /// <summary>「再生中」に知らせる再生の状態（MPNowPlayingPlaybackState：再生中 1、一時停止 2、停止 3）。</summary>
    internal static nint PlaybackState(NowPlayingInfo info) => !info.HasTrack ? 3 : info.IsPlaying ? 1 : 2;

    /// <summary>受け取ったメソッド名をアプリの命令にする（知らない名前は null）。</summary>
    internal static MediaCommand? CommandFor(string handler)
    {
        foreach ((_, string name, MediaCommand command) in Commands)
        {
            if (name == handler)
            {
                return command;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public void Update(NowPlayingInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        IntPtr pool = ObjectiveC.AutoreleasePoolPush();
        try
        {
            IntPtr center = ObjectiveC.Send(ObjectiveC.GetClass("MPNowPlayingInfoCenter"), ObjectiveC.Selector("defaultCenter"));
            IntPtr dictionary = IntPtr.Zero;
            if (info.HasTrack)
            {
                dictionary = ObjectiveC.Send(ObjectiveC.GetClass("NSMutableDictionary"), ObjectiveC.Selector("dictionary"));
                SetValue(dictionary, _keyTitle, ObjectiveC.NSString(info.Title));
                SetValue(dictionary, _keyArtist, ObjectiveC.NSString(info.Artist));
                SetValue(dictionary, _keyAlbum, ObjectiveC.NSString(info.Album));
                IntPtr rate = ObjectiveC.SendDouble(ObjectiveC.GetClass("NSNumber"), ObjectiveC.Selector("numberWithDouble:"), info.IsPlaying ? 1.0 : 0.0);
                SetValue(dictionary, _keyRate, rate);
            }

            ObjectiveC.Send(center, ObjectiveC.Selector("setNowPlayingInfo:"), dictionary);
            ObjectiveC.Send(center, ObjectiveC.Selector("setPlaybackState:"), PlaybackState(info));
        }
        finally
        {
            ObjectiveC.AutoreleasePoolPop(pool);
        }
    }

    private static void SetValue(IntPtr dictionary, IntPtr key, IntPtr value)
    {
        if (key != IntPtr.Zero && value != IntPtr.Zero)
        {
            ObjectiveC.Send(dictionary, ObjectiveC.Selector("setObject:forKey:"), value, key);
        }
    }

    private static IntPtr StringConstant(IntPtr framework, string name) =>
        NativeLibrary.TryGetExport(framework, name, out IntPtr address) ? Marshal.ReadIntPtr(address) : IntPtr.Zero;

    /// <summary>ボタンを受け取るクラス（なければ作って登録する）。</summary>
    private static IntPtr TargetClass()
    {
        IntPtr existing = ObjectiveC.GetClass(TargetClassName);
        if (existing != IntPtr.Zero)
        {
            return existing;
        }

        IntPtr cls = ObjectiveC.AllocateClassPair(ObjectiveC.GetClass("NSObject"), TargetClassName, 0);
        // 戻り値 NSInteger（q）、引数 self（@）・_cmd（:）・MPRemoteCommandEvent（@）
        var handler = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnCommand;
        foreach ((_, string name, _) in Commands)
        {
            ObjectiveC.AddMethod(cls, ObjectiveC.Selector(name), handler, "q@:@");
        }

        ObjectiveC.RegisterClassPair(cls);
        return cls;
    }

    /// <summary>OS からボタンが届いた（メインスレッド）。MPRemoteCommandHandlerStatusSuccess（0）を返す。</summary>
    [UnmanagedCallersOnly]
    private static nint OnCommand(IntPtr self, IntPtr selector, IntPtr commandEvent)
    {
        MacMediaSession? session = s_current;
        try
        {
            string? name = Marshal.PtrToStringUTF8(SelectorName(selector));
            if (session is not null && name is not null && CommandFor(name) is MediaCommand command)
            {
                session.CommandReceived?.Invoke(session, command);
            }
        }
        catch (Exception ex)
        {
            session?._logger.Warn("メディアキーの操作に失敗しました", ex);
        }

        return 0;
    }

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_getName")]
    private static extern IntPtr SelectorName(IntPtr selector);
}
