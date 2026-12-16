using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Recorder.Comping;
using MusicSoftware.Recorder.Recording;
using NAudio.Wave;

namespace MusicSoftware.Recorder.ViewModels;

/// <summary>
/// 通常録音のメトロノーム・カウントイン・テンポ・拍子（Issue #178）。設定の表示と保存、メトロノームの音の出し入れを受け持つ。
/// 録音の流れ（頭を捨てる・カウントインの表示）は <see cref="RecorderViewModel"/> が行う。
/// メトロノームの音はスピーカーにだけ出し、録音ファイルには入れない。
/// </summary>
public sealed class RecordingClickViewModel : ObservableObject, IDisposable
{
    /// <summary>設定の保存先（録音モードの設定とは別の区画）</summary>
    public const string SettingsSection = ModeIds.Recorder + ".click";

    private readonly ModeContext _context;
    private readonly RecordingClickSettings _settings;
    private IDisposable? _soundHandle;
    private bool _isBusy;

    /// <summary>作成する。保存してあった設定を読む（範囲外の値は範囲内に収める）。</summary>
    public RecordingClickViewModel(ModeContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _settings = context.Settings.Load<RecordingClickSettings>(SettingsSection).Normalized();
        MatchSongTempoCommand = new RelayCommand(MatchSongTempo, () => !_isBusy && _context.SongTempo.IsConnected);
    }

    /// <summary>録音中もメトロノームを鳴らすか</summary>
    public bool MetronomeEnabled
    {
        get => _settings.MetronomeEnabled;
        set
        {
            if (_settings.MetronomeEnabled != value)
            {
                _settings.MetronomeEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SummaryText));
            }
        }
    }

    /// <summary>カウントイン（小節、0 でなし）</summary>
    public int CountInBars
    {
        get => _settings.CountInBars;
        set => SetSetting(Math.Clamp(value, 0, RecordingClickSettings.MaxCountInBars), _settings.CountInBars, v => _settings.CountInBars = v);
    }

    /// <summary>テンポ（BPM）</summary>
    public int Bpm
    {
        get => _settings.Bpm;
        set => SetSetting(Math.Clamp(value, RecordingClickSettings.MinBpm, RecordingClickSettings.MaxBpm), _settings.Bpm, v => _settings.Bpm = v);
    }

    /// <summary>1小節の拍数</summary>
    public int BeatsPerBar
    {
        get => _settings.BeatsPerBar;
        set => SetSetting(Math.Clamp(value, RecordingClickSettings.MinBeatsPerBar, RecordingClickSettings.MaxBeatsPerBar), _settings.BeatsPerBar, v => _settings.BeatsPerBar = v);
    }

    /// <summary>選べるカウントイン（0＝なし、1、2 小節）</summary>
    public IReadOnlyList<int> CountInOptions { get; } = Enumerable.Range(0, RecordingClickSettings.MaxCountInBars + 1).ToList();

    /// <summary>選べる拍数</summary>
    public IReadOnlyList<int> BeatsPerBarOptions { get; } =
        Enumerable.Range(RecordingClickSettings.MinBeatsPerBar, RecordingClickSettings.MaxBeatsPerBar - RecordingClickSettings.MinBeatsPerBar + 1).ToList();

    /// <summary>設定を変えられるか（録音中・一時停止中は変えられない）</summary>
    public bool CanEdit => !_isBusy;

    /// <summary>今の設定の短い説明（ツールチップ・読み上げ用）</summary>
    public string SummaryText =>
        $"テンポ {Bpm}・{BeatsPerBar}拍子・カウントイン {(CountInBars == 0 ? "なし" : CountInBars + "小節")}・メトロノーム {(MetronomeEnabled ? "オン" : "オフ")}";

    /// <summary>シーケンサーの曲のテンポと拍子に合わせる</summary>
    public RelayCommand MatchSongTempoCommand { get; }

    /// <summary>メトロノームの音を鳴らしているか</summary>
    public bool IsSounding => _soundHandle is not null;

    /// <summary>録音に使う設定の写し</summary>
    public RecordingClickSettings Snapshot() => _settings.Normalized();

    /// <summary>録音中かどうかを知らせる（設定の変更・曲のテンポ合わせの可否が変わる）。</summary>
    public void SetBusy(bool busy)
    {
        if (_isBusy == busy)
        {
            return;
        }

        _isBusy = busy;
        OnPropertyChanged(nameof(CanEdit));
        MatchSongTempoCommand.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// 録音の開始に合わせてメトロノームを鳴らし始める。メトロノームがオフでカウントインがあるときはカウントインの間だけ鳴らす。
    /// どちらもなければ鳴らさない。
    /// </summary>
    /// <param name="settings">録音に使う設定</param>
    /// <param name="sampleRate">サンプリング周波数（入力と同じにする）</param>
    public void StartSound(RecordingClickSettings settings, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(settings);
        StopSound();
        if (!settings.UsesClick)
        {
            return;
        }

        long? limit = settings.MetronomeEnabled ? null : settings.CountInFrames(sampleRate);
        AddSound(new ClickSampleProvider(sampleRate, settings.BeatFrames(sampleRate), settings.BeatsPerBar, limit));
    }

    /// <summary>
    /// 一時停止からの再開に合わせて鳴らし直す（カウントインはしない）。メトロノームがオフなら鳴らさない。
    /// </summary>
    public void ResumeSound(RecordingClickSettings settings, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(settings);
        StopSound();
        if (settings.MetronomeEnabled)
        {
            AddSound(new ClickSampleProvider(sampleRate, settings.BeatFrames(sampleRate), settings.BeatsPerBar));
        }
    }

    /// <summary>メトロノームの音を止める（鳴っていなければ何もしない）。</summary>
    public void StopSound()
    {
        _soundHandle?.Dispose();
        _soundHandle = null;
    }

    /// <summary>設定を保存する。</summary>
    public void SaveState() => _context.Settings.Save(SettingsSection, _settings);

    /// <inheritdoc />
    public void Dispose() => StopSound();

    private void AddSound(ISampleProvider source)
    {
        try
        {
            _soundHandle = _context.AudioOutput.AddSource(source, "録音のメトロノーム");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // 鳴らせなくても録音は続ける（音が出ないことだけ知らせる）
            _context.Logger.Warn("録音のメトロノームを鳴らせませんでした", ex);
            _context.Status.Report("メトロノームを鳴らせませんでした（録音は続けます）。");
        }
    }

    private void MatchSongTempo()
    {
        SongTempoMatchResult result = SongTempoMatcher.Match(_context.SongTempo.CurrentTempo, Bpm, BeatsPerBar);
        if (result.Applied)
        {
            Bpm = result.Bpm;
            BeatsPerBar = result.BeatsPerBar;
        }

        _context.Status.Report(result.Message);
    }

    private void SetSetting(int value, int current, Action<int> set, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (value == current)
        {
            return;
        }

        set(value);
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(SummaryText));
    }
}
