using System.Globalization;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Synth.Engine;
using MusicSoftware.Synth.Input;

namespace MusicSoftware.Synth.ViewModels;

/// <summary>シンセの演奏・音をほかのモードへ送るための送り先（App の ModeContext から渡す）。</summary>
/// <param name="Tracks">シーケンサーへのトラックの追加</param>
/// <param name="Navigator">モードの切替</param>
/// <param name="AudioSend">音声ファイルの「送る ▾」</param>
/// <param name="RecordingFolder">WAV の保存先（ミュージック\MusicSoftwareP1\シンセ録音 など）</param>
public sealed record SynthSendTargets(ITrackImportSink Tracks, IModeNavigator Navigator, AudioSendService AudioSend, string RecordingFolder)
{
    /// <summary>送り先なし（テストなど）：シーケンサーなし・送り先なし・一時フォルダへ録る。</summary>
    public static SynthSendTargets None() => new(
        new TrackImportSinkProxy(), new NoNavigator(), new AudioSendService(), Path.Combine(Path.GetTempPath(), "MusicSoftwareP1", "シンセ録音"));

    /// <summary>何もしないモードの切替</summary>
    internal sealed class NoNavigator : IModeNavigator
    {
        /// <inheritdoc />
        public string CurrentModeId => ModeIds.Synth;

        /// <inheritdoc />
        public void SwitchTo(string modeId)
        {
        }
    }
}

/// <summary>演奏を送るときに今の音色について尋ねる先（<see cref="SynthViewModel"/> が実装する）。</summary>
internal interface ISynthSoundInfo
{
    /// <summary>今のプリセット名</summary>
    string PresetName { get; }

    /// <summary>プリセットから変えたまま保存していないか</summary>
    bool IsModified { get; }

    /// <summary>拍の計算に使うテンポ（BPM。アルペジエーターのテンポ欄）</summary>
    double Tempo { get; }

    /// <summary>VST3 楽器を使っているか</summary>
    bool IsUsingPlugin { get; }

    /// <summary>名前を聞いてプリセットとして保存する。保存できたら true。</summary>
    bool SaveAsPreset();
}

/// <summary>
/// 「いま弾いた演奏を残す」（直近のフレーズをシーケンサーの新しいトラックへ）と、
/// 音を WAV に録って「送る ▾」でほかのモードへ送る操作（Issue #187）。
/// </summary>
public sealed class SynthCaptureViewModel : ObservableObject, IDisposable
{
    /// <summary>送るときの元の名前（シーケンサーのメッセージに出る）</summary>
    public const string SourceName = "シンセの演奏";

    /// <summary>確認・エラーのタイトル</summary>
    public const string KeepTitle = "いま弾いた演奏を残す";

    private readonly SynthEngine _engine;
    private readonly SynthSendTargets _targets;
    private readonly IDialogService _dialogs;
    private readonly IStatusReporter _status;
    private readonly ISynthSoundInfo _sound;
    private readonly SynthAudioRecorder _recorder;
    private readonly Func<DateTime> _now;
    private string? _lastRecordingPath;

    /// <summary>作成する。</summary>
    internal SynthCaptureViewModel(
        SynthEngine engine,
        SynthSendTargets targets,
        IDialogService dialogs,
        IStatusReporter status,
        ISynthSoundInfo sound,
        SynthAudioRecorder? recorder = null,
        Func<DateTime>? now = null)
    {
        _engine = engine;
        _targets = targets;
        _dialogs = dialogs;
        _status = status;
        _sound = sound;
        _recorder = recorder ?? new SynthAudioRecorder();
        _now = now ?? (() => DateTime.Now);
        KeepPhraseCommand = new RelayCommand(KeepPhrase, () => CanKeepPhrase);
        RecordCommand = new RelayCommand(ToggleRecording);
    }

    /// <summary>直近に弾いたフレーズ</summary>
    public PhraseCapture Phrases { get; } = new();

    /// <summary>「いま弾いた演奏を残す」</summary>
    public RelayCommand KeepPhraseCommand { get; }

    /// <summary>録音の開始・停止</summary>
    public RelayCommand RecordCommand { get; }

    /// <summary>シーケンサーへ送れるか（シーケンサーがあるか）</summary>
    public bool CanKeepPhrase => _targets.Tracks.CanImport(TrackImportKind.Notes);

    /// <summary>録音中か</summary>
    public bool IsRecording => _recorder.IsRecording;

    /// <summary>録音ボタンの文字</summary>
    public string RecordButtonText => IsRecording ? "■ 録音を止める" : "⏺ 音を録る";

    /// <summary>最後に録った WAV（なければ null）</summary>
    public string? LastRecordingPath
    {
        get => _lastRecordingPath;
        private set
        {
            if (SetProperty(ref _lastRecordingPath, value))
            {
                OnPropertyChanged(nameof(HasRecording));
            }
        }
    }

    /// <summary>送れる録音があるか</summary>
    public bool HasRecording => _lastRecordingPath is not null;

    /// <summary>「送る ▾」メニューの項目（開くたびに作る）。録音中なら止めてから送る。</summary>
    public IReadOnlyList<AudioSendMenuItem> CreateSendMenu() =>
        _targets.AudioSend.CreateMenu(ModeIds.Synth, () => LastRecordingPath, StopRecording);

    /// <summary>
    /// 直近のフレーズを、同じ音色の新しいトラックとしてシーケンサーへ送る。
    /// 編集中の音色なら、保存してから送るか・保存済みの音で送るか・やめるかを確認する。送れたらシーケンサーへ切り替える。
    /// </summary>
    public void KeepPhrase()
    {
        if (!Phrases.HasPhrase)
        {
            _status.Report("まだ演奏がありません。鍵盤を弾いてから押してください");
            return;
        }

        if (_sound.IsModified)
        {
            string current = _sound.PresetName;
            SaveChoice choice = _dialogs.AskSave(
                KeepTitle,
                $"音色「{current}」は編集中です。シーケンサーで同じ音にするには、プリセットとして保存してから送ります。保存しますか？\n「保存しない」を選ぶと、保存済みの「{current}」の音で送ります。");
            if (choice == SaveChoice.Cancel || (choice == SaveChoice.Save && !_sound.SaveAsPreset()))
            {
                return;
            }
        }

        string preset = _sound.PresetName;
        double tempo = _sound.Tempo;
        var track = new NoteTrackImport($"シンセ：{preset}", preset, false, Phrases.ToNotes(tempo));
        TrackImportResult result = _targets.Tracks.Import(new TrackImportRequest(SourceName, tempo, new[] { track }));
        if (!result.Succeeded)
        {
            _status.Report(result.Message);
            return;
        }

        _targets.Navigator.SwitchTo(ModeIds.Sequencer);
        if (_sound.IsUsingPlugin)
        {
            _status.Report($"VST3 楽器の音色は送れないため、内蔵シンセの「{preset}」でトラックを作りました");
        }
    }

    /// <summary>録音を始める。VST3 楽器を使っているとき・保存先を作れないときは始めない。</summary>
    public void StartRecording()
    {
        if (IsRecording)
        {
            return;
        }

        if (_sound.IsUsingPlugin)
        {
            _status.Report("VST3 楽器の音は録れません。内蔵シンセに戻してから録ってください");
            return;
        }

        string path = Path.Combine(
            _targets.RecordingFolder,
            "シンセ_" + _now().ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".wav");
        try
        {
            Directory.CreateDirectory(_targets.RecordingFolder);
            _recorder.Start(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError("録音", $"録音を始められませんでした。\n{ex.Message}");
            return;
        }

        _engine.Tap = _recorder;
        OnRecordingChanged();
        _status.Report("録音しています。弾き始めたところから録ります");
    }

    /// <summary>録音を止めて保存する。録音中でなければ何もしない。</summary>
    public void StopRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        _engine.Tap = null;
        SynthRecording recording;
        try
        {
            // 録音中なので結果は必ずある
            recording = _recorder.Stop()!;
        }
        catch (IOException ex)
        {
            OnRecordingChanged();
            _dialogs.ShowError("録音", $"録音を保存できませんでした。\n{ex.InnerException!.Message}");
            return;
        }

        OnRecordingChanged();
        if (recording.FilePath is not string path)
        {
            _status.Report("音が入っていなかったので保存しませんでした");
            return;
        }

        LastRecordingPath = path;
        string dropped = _recorder.DroppedSamples ? "（処理が追いつかず一部の音が抜けています）" : string.Empty;
        _status.Report($"録音を保存しました：{Path.GetFileName(path)}（{recording.Seconds:0.0} 秒）{dropped}。「送る ▾」でサンプラーなどへ送れます");
    }

    /// <summary>録音中なら止めて保存する。</summary>
    public void Dispose() => StopRecording();

    private void ToggleRecording()
    {
        if (IsRecording)
        {
            StopRecording();
        }
        else
        {
            StartRecording();
        }
    }

    private void OnRecordingChanged()
    {
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(RecordButtonText));
    }
}
