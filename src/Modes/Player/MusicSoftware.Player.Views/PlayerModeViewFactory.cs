using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;
using MusicSoftware.Player.Views.Devices;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Player.Views;

/// <summary>
/// プレイヤーモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// 再生位置・スペクトラム・A-B リピート・スリープタイマーの定期処理は、別のタブを表示中も続けるためここで動かす。
/// </summary>
public sealed class PlayerModeViewFactory : IModeViewFactory
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成する（UI スレッドで呼ぶ）。</summary>
    public PlayerModeViewFactory(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var decoders = new PlatformAudioDecoders(context.AudioFiles);
        var deps = new PlayerDependencies
        {
            Engine = new PlaybackEngine(context.AudioOutput, decoders.Open),
            TagReader = new TagLibTagReader(),
            WaveformLoader = new DecoderWaveformLoader(decoders.Open),
            ChordAnalyzer = new DecoderChordAnalyzer(decoders.Open),
            YouTube = CreateYouTubeDependencies(context),
            StemSeparation = CreateStemSeparationDependencies(context, decoders),
            StemTrackConversion = CreateTrackConversion(context),
            SongStore = Features.SongMemory.OpenFileStore(AppPaths.Current.RoamingData, context.Logger),
        };
        Module = PlayerMode.Create(context, deps);
        _viewModel = (PlayerViewModel)Module.ViewModel;

        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => _viewModel.Tick();
        timer.Start();
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => new PlayerView(_viewModel);

    /// <summary>YouTube 取り込みの部品。ツールはアプリのフォルダ\tools に同梱（リリース時に入れる）。</summary>
    private static YouTubeImportDependencies CreateYouTubeDependencies(ModeContext context) => new()
    {
        Runner = new ProcessRunner(),
        Tools = YouTubeToolPaths.FromFolders(
            AppContext.BaseDirectory,
            AppPaths.Current.LocalData),
        DefaultSaveFolder = Path.Combine(AppPaths.Current.Music, "ダウンロード"),
        OpenInExplorer = context.DesktopShell.Reveal,
    };

    /// <summary>パート分離の部品。AI モデルは初回に %LOCALAPPDATA%\MusicSoftwareP1\models へ取得する（同梱しない）。</summary>
    private static StemSeparationDependencies CreateStemSeparationDependencies(ModeContext context, PlatformAudioDecoders decoders) => new()
    {
        OpenDecoder = decoders.OpenForSeparation,
        ModelFolder = Path.Combine(AppPaths.Current.LocalData, "models"),
        DefaultSaveFolder = Path.Combine(AppPaths.Current.Music, "パート分離"),
        OpenInExplorer = context.DesktopShell.Reveal,
        CheckRuntime = () => VcRuntimeCheck.FindProblem(
            NativeFileVersion,
            AppContext.BaseDirectory,
            Environment.SystemDirectory,
            VcRuntimeLoader.LoadedPath(VcRuntimeCheck.DllName)),
    };

    /// <summary>
    /// パートをトラックに変える部品。採譜の AI モデル（Basic Pitch）はアプリのフォルダの Models\BasicPitch に同梱。
    /// 変える方法を増やすときは、ここで登録する（IStemTrackConverter を実装して Register）。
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
    private static Version? NativeFileVersion(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }
}
