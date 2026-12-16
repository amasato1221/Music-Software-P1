using System.Collections.ObjectModel;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Recording;
using NAudio.Wave;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>入力デバイスの選択肢（Id が null は既定のデバイス）。</summary>
/// <param name="Id">デバイスID</param>
/// <param name="Name">表示名</param>
public sealed record AudioInputChoice(string? Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// シーケンサーの音声トラックへの直接録音（Issue #115）。録音待ちのトラック・入力デバイス・遅れの補正・入力レベルを持ち、
/// 録音を始めると入力の音を <see cref="AudioTrackRecorder"/> へ渡し、止めると録った音をクリップとして置く（元に戻せる）。
/// 再生（カウントイン・ループ）は <see cref="SequencerViewModel"/> が受け持つ。
/// </summary>
public sealed class AudioRecordingViewModel : ObservableObject, IDisposable
{
    private readonly ModeContext _context;
    private readonly SequencerSettings _settings;
    private readonly SequencerDocument _document;
    private readonly TransportClock _clock;
    private readonly Func<long> _position;
    private readonly Func<AudioClipLibrary> _clips;
    private readonly Action _requestStop;
    private readonly AudioTrackRecorder _recorder;
    private readonly Func<DateTime> _now;
    private readonly string _defaultFolder;
    private AudioInputChoice? _selectedDevice;
    private SequencerTrack? _armedTrack;
    private SequencerTrack? _recordingTrack;
    private RecordingSpaceMonitor? _spaceMonitor;
    private IReadOnlyList<TrackViewModel> _rows = Array.Empty<TrackViewModel>();
    private bool _isRecording;
    private bool _startedInput;
    private double _inputLevel;

    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス（入力デバイス・ステータスバー・UI スレッド）</param>
    /// <param name="settings">設定（入力デバイス・ステレオ・遅れの補正を保存する）</param>
    /// <param name="document">編集中のデータ（録った音を置く・元に戻す）</param>
    /// <param name="clock">時刻の計算（テンポ）</param>
    /// <param name="position">今の再生位置（ティック、どのスレッドからでも読める）</param>
    /// <param name="clips">音声ファイルを読む部品（録った音の長さを調べる）</param>
    /// <param name="requestStop">終わりの位置まで録ったとき・入力が止まったときに、UI スレッドで呼ぶ停止の処理</param>
    /// <param name="recorder">録音の部品（null なら実際のファイルに書く）</param>
    /// <param name="now">今の日時（null なら DateTime.Now）</param>
    /// <param name="defaultFolder">曲が未保存のときの保存先（null ならミュージック\MusicSoftwareP1\録音\シーケンサー）</param>
    public AudioRecordingViewModel(
        ModeContext context,
        SequencerSettings settings,
        SequencerDocument document,
        TransportClock clock,
        Func<long> position,
        Func<AudioClipLibrary> clips,
        Action requestStop,
        AudioTrackRecorder? recorder = null,
        Func<DateTime>? now = null,
        string? defaultFolder = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _position = position ?? throw new ArgumentNullException(nameof(position));
        _clips = clips ?? throw new ArgumentNullException(nameof(clips));
        _requestStop = requestStop ?? throw new ArgumentNullException(nameof(requestStop));
        _recorder = recorder ?? new AudioTrackRecorder();
        _now = now ?? (() => DateTime.Now);
        _defaultFolder = defaultFolder ?? Path.Combine(AppPaths.Current.Music, "録音", "シーケンサー");
        _settings.AudioRecordLatencyMs = Math.Clamp(_settings.AudioRecordLatencyMs, 0, AudioTrackRecorder.MaxLatencyMs);
        _recorder.EndReached += (_, _) => _context.Dispatcher.Post(RequestStopIfRecording);
        Devices.Add(new AudioInputChoice(null, "既定のデバイス"));
        _selectedDevice = Devices[0];
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
    }

    /// <summary>入力デバイスの一覧（先頭は「既定のデバイス」）</summary>
    public ObservableCollection<AudioInputChoice> Devices { get; } = new();

    /// <summary>入力デバイスの一覧を取り直す</summary>
    public RelayCommand RefreshDevicesCommand { get; }

    /// <summary>選んでいる入力デバイス</summary>
    public AudioInputChoice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (value is not null && SetProperty(ref _selectedDevice, value))
            {
                _settings.AudioInputDeviceId = value.Id;
            }
        }
    }

    /// <summary>ステレオで録るか（false はモノラル）</summary>
    public bool Stereo
    {
        get => _settings.AudioRecordStereo;
        set
        {
            if (_settings.AudioRecordStereo != value)
            {
                _settings.AudioRecordStereo = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>遅れの補正（ミリ秒、0～500）。録った音をこの分だけ前へずらす</summary>
    public int LatencyMs
    {
        get => _settings.AudioRecordLatencyMs;
        set
        {
            int ms = Math.Clamp(value, 0, AudioTrackRecorder.MaxLatencyMs);
            if (_settings.AudioRecordLatencyMs != ms)
            {
                _settings.AudioRecordLatencyMs = ms;
            }

            // 範囲外を入れたときも、丸めた値を表示し直す
            OnPropertyChanged();
        }
    }

    /// <summary>入力の大きさ（0～1、録音中だけ動く）</summary>
    public double InputLevel
    {
        get => _inputLevel;
        private set => SetProperty(ref _inputLevel, value);
    }

    /// <summary>録音待ちの音声トラック（なければ null。録音で MIDI の代わりに入力の音を録る）</summary>
    public SequencerTrack? ArmedTrack => _armedTrack;

    /// <summary>入力の音を録音中か</summary>
    public bool IsRecording
    {
        get => _isRecording;
        private set => SetProperty(ref _isRecording, value);
    }

    /// <summary>入力デバイスの一覧を取り直す。保存してあったデバイスがなければ既定のデバイスを選ぶ。</summary>
    public void RefreshDevices()
    {
        IReadOnlyList<AudioDeviceInfo> devices;
        try
        {
            devices = _context.AudioInput.GetDevices();
        }
        catch (Exception ex)
        {
            _context.Logger.Warn("録音デバイスの一覧を取得できませんでした", ex);
            devices = Array.Empty<AudioDeviceInfo>();
        }

        Devices.Clear();
        Devices.Add(new AudioInputChoice(null, "既定のデバイス"));
        foreach (AudioDeviceInfo d in devices)
        {
            Devices.Add(new AudioInputChoice(d.Id, d.Name));
        }

        AudioInputChoice selected = Devices.FirstOrDefault(d => d.Id == _settings.AudioInputDeviceId) ?? Devices[0];
        _settings.AudioInputDeviceId = selected.Id;
        _selectedDevice = selected;
        OnPropertyChanged(nameof(SelectedDevice));
    }

    /// <summary>
    /// トラック一覧の行をつなぎ直す（一覧を作り直したときにシーケンサーが呼ぶ）。
    /// 録音待ちのトラックが曲からなくなっていれば録音待ちを外す。
    /// </summary>
    public void AttachRows(IReadOnlyList<TrackViewModel> rows)
    {
        _rows = rows ?? throw new ArgumentNullException(nameof(rows));
        if (_armedTrack is not null && !_document.Project.Tracks.Contains(_armedTrack))
        {
            _armedTrack = null;
            OnPropertyChanged(nameof(ArmedTrack));
        }

        foreach (TrackViewModel row in _rows)
        {
            row.ArmRequested = (r, armed) => SetArmed(r.Model, armed);
            row.SetArmed(ReferenceEquals(row.Model, _armedTrack));
        }
    }

    /// <summary>
    /// 録音待ちを切り替える。録音待ちにできるのは音声トラック1つだけ（別のトラックを録音待ちにすると前のものは外れる）。
    /// 録音中は変えられない。
    /// </summary>
    /// <returns>変えられたら true</returns>
    public bool SetArmed(SequencerTrack track, bool armed)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (IsRecording)
        {
            _context.Status.Report("録音中は録音待ちを切り替えられません。");
            return false;
        }

        if (armed && !track.IsAudio)
        {
            _context.Status.Report("録音待ちにできるのは音声トラックだけです。");
            return false;
        }

        SequencerTrack? next = armed ? track : (ReferenceEquals(_armedTrack, track) ? null : _armedTrack);
        if (ReferenceEquals(next, _armedTrack))
        {
            return false;
        }

        _armedTrack = next;
        foreach (TrackViewModel row in _rows)
        {
            row.SetArmed(ReferenceEquals(row.Model, _armedTrack));
        }

        OnPropertyChanged(nameof(ArmedTrack));
        return true;
    }

    /// <summary>
    /// 入力デバイスを開いて録音を始める（再生はシーケンサーが始める）。
    /// 録音待ちのトラックがない・デバイスを開けない・ファイルを作れないときは false（ステータスバーで知らせる）。
    /// </summary>
    /// <param name="startTick">録り始める位置（クリップを置く位置）</param>
    /// <param name="endTick">録り終える位置（ループ範囲の終わり。null なら止めるまで）</param>
    public bool Start(long startTick, long? endTick)
    {
        if (IsRecording)
        {
            return false;
        }

        if (_armedTrack is not { } track || !_document.Project.Tracks.Contains(track))
        {
            _context.Status.Report("録音待ちの音声トラックがありません。");
            return false;
        }

        int channels = Stereo ? 2 : 1;
        WaveFormat requested = WaveFormat.CreateIeeeFloatWaveFormat(_clock.SampleRate, channels);
        if (!OpenInput(requested))
        {
            return false;
        }

        WaveFormat actual = _context.AudioInput.CurrentFormat ?? requested;
        // テンポの変化点がある曲では、録り始める位置のテンポで数える
        double ticksPerFrame = _clock.TempoMap.TicksPerSecondAt(Math.Max(0, startTick)) / actual.SampleRate;
        string path = AudioRecordingPaths.Plan(_document.FilePath, _defaultFolder, _now(), File.Exists);

        // 録り終える位置があればその長さ、なければ 10 分ぶん（24bit）を目安に、足りないおそれがあれば尋ねる（Issue #183）
        long bytesPerSecond = (long)actual.SampleRate * actual.Channels * BytesPerSample;
        double seconds = endTick is long end
            ? (end - Math.Max(0, startTick)) / ticksPerFrame / actual.SampleRate
            : FreeSpaceCheck.UnknownLengthSeconds;
        string what = endTick is null ? "音声の録音（10 分）" : "音声の録音";
        if (!FreeSpaceCheck.ConfirmEnough(_context.FreeSpace, _context.Dialogs, "音声の録音", what, path,
                FreeSpaceCheck.PcmBytes(seconds, actual.SampleRate, actual.Channels, BytesPerSample)))
        {
            CloseInput();
            return false;
        }

        try
        {
            _recorder.Start(path, actual.SampleRate, actual.Channels, Math.Max(0, startTick), endTick, ticksPerFrame, LatencyMs, AudioClipLibrary.MaxSeconds);
            _spaceMonitor = new RecordingSpaceMonitor(_context.FreeSpace, path, bytesPerSecond);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _context.Logger.Warn("録音のファイルを作れませんでした", ex);
            _context.Status.ReportError(FailureExplainer.Short("録音のファイルを作れませんでした。", ex), FailureExplainer.TechnicalDetail(ex));
            CloseInput();
            return false;
        }

        _recordingTrack = track;
        _context.AudioInput.DataAvailable += OnInputData;
        _context.AudioInput.Stopped += OnInputStopped;
        IsRecording = true;
        return true;
    }

    /// <summary>
    /// 録音を止め、録った音を録り始めた位置にクリップとして置く（元に戻せる）。録音中でなければ何もしない。
    /// </summary>
    /// <param name="keep">false なら置かずに捨てる（曲を開き直したときなど。ファイルは残る）</param>
    /// <returns>置いたクリップ（置かなかったら null）</returns>
    public AudioClipRegion? Finish(bool keep = true)
    {
        if (!IsRecording)
        {
            return null;
        }

        _context.AudioInput.DataAvailable -= OnInputData;
        _context.AudioInput.Stopped -= OnInputStopped;
        RecordedAudioTake? take = _recorder.Stop();
        _spaceMonitor = null;
        CloseInput();
        IsRecording = false;
        InputLevel = 0;
        SequencerTrack track = _recordingTrack!;
        _recordingTrack = null;
        if (take is null)
        {
            if (_recorder.Failure is { } failure)
            {
                _context.Status.ReportError(FailureExplainer.Short("録音を保存できませんでした。", failure), FailureExplainer.TechnicalDetail(failure));
            }
            else
            {
                _context.Status.ReportWarning("録音した音がありません（開始位置まで再生する前に止めました）。");
            }

            return null;
        }

        if (!keep || !_document.Project.Tracks.Contains(track))
        {
            _context.Status.Report($"録音を {take.FilePath} に保存しました（トラックには置いていません）。");
            return null;
        }

        double duration = _clips().Get(take.FilePath)?.DurationSeconds ?? take.DurationSeconds;
        var clip = new AudioClipRegion(take.FilePath, take.StartTick, duration);
        _document.History.Execute(new AddClipCommand(track, clip, "音声の録音"));
        _context.Status.Report($"{duration:0.0} 秒を録音し、「{track.Name}」に置きました。");
        return clip;
    }

    /// <summary>入力レベルの表示を更新する（画面のタイマーから呼ぶ）。</summary>
    public void RefreshLevel()
    {
        if (IsRecording)
        {
            InputLevel = _recorder.TakePeak();
            CheckSpace();
        }
    }

    /// <summary>録音ファイルの 1 サンプルのバイト数（24bit）</summary>
    private const int BytesPerSample = 3;

    /// <summary>録音中の空き容量を確かめる。少なくなったら知らせ、ほとんど無くなったら止めて保存する。</summary>
    private void CheckSpace()
    {
        // 録音中は見張りがある（Start で作り、Finish で消す）
        RecordingSpaceMonitor monitor = _spaceMonitor!;
        switch (monitor.Check(TimeSpan.FromSeconds(_recorder.WrittenFrames / (double)_recorder.SampleRate)))
        {
            case RecordingSpaceSignal.Low:
                _context.Status.ReportWarning(monitor.LowMessage("音声の録音"));
                break;
            case RecordingSpaceSignal.Critical:
                _requestStop();
                _context.Dialogs.ShowError("音声の録音", RecordingSpaceMonitor.CriticalMessage("音声の録音"));
                break;
        }
    }

    /// <summary>録音中なら止める（クリップは置かない）。</summary>
    public void Dispose() => Finish(keep: false);

    private bool OpenInput(WaveFormat requested)
    {
        IAudioInput input = _context.AudioInput;
        try
        {
            if (input.IsRunning && input.CurrentFormat is { } current
                && current.SampleRate == requested.SampleRate && current.Channels == requested.Channels)
            {
                // ほかのモードが同じ形式で開いている入力はそのまま使い、録音の後も閉じない
                _startedInput = false;
                return true;
            }

            if (input.IsRunning)
            {
                input.Stop();
            }

            input.Start(_settings.AudioInputDeviceId, requested);
            _startedInput = true;
            return true;
        }
        catch (Exception ex)
        {
            _context.Logger.Warn("録音デバイスを開けませんでした", ex);
            _context.Status.ReportError("録音デバイスを開けませんでした。デバイスがつながっているか確認してください。");
            return false;
        }
    }

    private void CloseInput()
    {
        if (_startedInput && _context.AudioInput.IsRunning)
        {
            _context.AudioInput.Stop();
        }

        _startedInput = false;
    }

    private void OnInputData(object? sender, AudioInputEventArgs e) =>
        _recorder.Write(e.Samples.AsSpan(0, e.Count), _position());

    private void OnInputStopped(object? sender, Exception? error)
    {
        if (error is not null)
        {
            _context.Logger.Warn("録音中に入力が止まりました", error);
        }

        _context.Dispatcher.Post(RequestStopIfRecording);
    }

    private void RequestStopIfRecording()
    {
        if (IsRecording)
        {
            _requestStop();
        }
    }
}
