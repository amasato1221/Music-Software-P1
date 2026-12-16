using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Player.Avalonia.Devices;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Player.Avalonia;

/// <summary>
/// プレイヤーモードのロジックと画面を作る（Avalonia 版。WPF 版の PlayerModeViewFactory と同じ役割）。
/// 再生位置・スペクトラム・A-B リピート・スリープタイマーの定期処理は、別のタブを表示中も続けるためここで動かす。
/// Mac 版の違い：同梱ツールの名前は OS に合わせる（Mac は拡張子なし）。VC++ ランタイムの確認は Windows だけ行う。
/// </summary>
public sealed class PlayerModeViewFactory : IModeViewFactory, IDisposable
{
    /// <summary>定期処理の間隔（WPF 版と同じ 33 ミリ秒）</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(33);

    private readonly PlayerViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    /// <summary>作成する（画面のスレッドで呼ぶ）。</summary>
    public PlayerModeViewFactory(ModeContext context)
        : this(context, CreateDependencies(context, OsInfo.Current))
    {
    }

    /// <summary>部品を指定して作成する（テスト用）。</summary>
    internal PlayerModeViewFactory(ModeContext context, PlayerDependencies deps)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(deps);
        Module = PlayerMode.Create(context, deps);
        _viewModel = (PlayerViewModel)Module.ViewModel;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TickInterval };
        _timer.Tick += (_, _) => _viewModel.Tick();
        _timer.Start();
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <summary>定期処理が動いているか（テスト用）</summary>
    internal bool IsTicking => _timer.IsEnabled;

    /// <inheritdoc />
    public Control CreateView() => new PlayerView(_viewModel);

    /// <summary>定期処理を止める。</summary>
    public void Dispose() => _timer.Stop();

    /// <summary>
    /// OS に合わせた部品をそろえる。
    /// </summary>
    /// <param name="context">共通サービス</param>
    /// <param name="os">動いている OS（同梱ツールの名前と、VC++ ランタイムの確認を入れるかを決める）</param>
    internal static PlayerDependencies CreateDependencies(ModeContext context, OsKind os)
    {
        ArgumentNullException.ThrowIfNull(context);
        var decoders = new PlatformAudioDecoders(context.AudioFiles);
        return new PlayerDependencies
        {
            Engine = new PlaybackEngine(context.AudioOutput, decoders.Open),
            TagReader = new TagLibTagReader(),
            WaveformLoader = new DecoderWaveformLoader(decoders.Open),
            ChordAnalyzer = new DecoderChordAnalyzer(decoders.Open),
            YouTube = CreateYouTubeDependencies(context, os),
            StemSeparation = CreateStemSeparationDependencies(context, decoders, os == OsKind.Windows),
            StemTrackConversion = CreateTrackConversion(context),
            SongStore = Features.SongMemory.OpenFileStore(AppPaths.Current.RoamingData, context.Logger),
        };
    }

    /// <summary>YouTube 取り込みの部品。ツールはアプリのフォルダの tools に同梱（リリース時に入れる。Mac は拡張子なし）。</summary>
    private static YouTubeImportDependencies CreateYouTubeDependencies(ModeContext context, OsKind os) => new()
    {
        Runner = new ProcessRunner(),
        Tools = YouTubeToolPaths.FromFolders(
            AppContext.BaseDirectory,
            AppPaths.Current.LocalData,
            os),
        DefaultSaveFolder = Path.Combine(AppPaths.Current.Music, "ダウンロード"),
        OpenInExplorer = context.DesktopShell.Reveal,
    };

    /// <summary>パート分離の部品。AI モデルは初回にアプリのデータの models へ取得する（同梱しない）。</summary>
    private static StemSeparationDependencies CreateStemSeparationDependencies(ModeContext context, PlatformAudioDecoders decoders, bool isWindows) => new()
    {
        OpenDecoder = decoders.OpenForSeparation,
        ModelFolder = Path.Combine(AppPaths.Current.LocalData, "models"),
        DefaultSaveFolder = Path.Combine(AppPaths.Current.Music, "パート分離"),
        OpenInExplorer = context.DesktopShell.Reveal,
        CheckRuntime = isWindows
            ? () => VcRuntimeCheck.FindProblem(
                NativeFileVersion,
                AppContext.BaseDirectory,
                Environment.SystemDirectory,
                VcRuntimeLoader.LoadedPath(VcRuntimeCheck.DllName))
            : () => null,
    };

    /// <summary>
    /// パートをトラックに変える部品。採譜の AI モデル（Basic Pitch）はアプリのフォルダの Models/BasicPitch に同梱。
    /// </summary>
    private static (StemTrackConverterRegistry, TranscriptionServices) CreateTrackConversion(ModeContext context)
    {
        string modelPath = Path.Combine(AppContext.BaseDirectory, "Models", "BasicPitch", BasicPitch.ModelFileName);
        // 生楽器の音源（App が楽器の作成元につなぐものと同じファイル）。見出しだけを読むので軽い。読めなければ内蔵の音色にする
        var soundFont = new MusicSoftware.Audio.SoundFonts.SoundFontBank(
            Path.Combine(AppContext.BaseDirectory, "SoundFonts", "GeneralUser-GS.sf2"));
        var services = new TranscriptionServices
        {
            OpenNoteModel = () => OnnxBasicPitchModel.Open(modelPath, StemSeparationViewModel.LoadComputeOptions(context)),
            IsPresetAvailable = soundFont.Contains,
        };
        return (StemTrackConverterRegistry.CreateDefault(services), services);
    }

    /// <summary>DLL などのファイルの版（無ければ null）</summary>
    internal static Version? NativeFileVersion(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }
}
