using System.Collections.ObjectModel;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Controls;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Player.Chords;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Playlist;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player;

/// <summary>再生の状態</summary>
public enum PlaybackState
{
    /// <summary>停止</summary>
    Stopped,

    /// <summary>再生中</summary>
    Playing,

    /// <summary>一時停止</summary>
    Paused,
}

/// <summary>
/// プレイヤー画面の ViewModel。UI スレッドからだけ呼ぶこと（再生エンジンの通知は UI スレッドへ移してから処理する）。
/// </summary>
public sealed class PlayerViewModel : ObservableObject, IDisposable
{
    /// <summary>波形の区間の数</summary>
    public const int WaveformPoints = 800;

    /// <summary>スペクトラムの棒の本数</summary>
    public const int SpectrumBarCount = 32;

    /// <summary>「前へ」で曲の先頭に戻す境目</summary>
    public static readonly TimeSpan RestartThreshold = TimeSpan.FromSeconds(3);

    /// <summary>←→キーで移動する秒数</summary>
    public static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    /// <summary>速度の刻み</summary>
    public const double SpeedStep = 0.05;

    /// <summary>↑↓キーで変える音量</summary>
    public const double VolumeStep = 0.05;

    private const string SettingsSection = ModeIds.Player;

    /// <summary>曲ごとの記録を設定（settings.json）へ保存するときの区画</summary>
    private const string SongSettingsSection = ModeIds.Player + ".songs";

    private readonly ModeContext _context;
    private readonly PlayerDependencies _deps;
    private readonly IPlaybackEngine _engine;
    private readonly ABRepeat _abRepeat = new();
    private readonly SongMemory _songMemory;
    private readonly SleepTimer _sleepTimer;
    private readonly SpectrumAnalyzer _analyzer = new(PlaybackEngine.SpectrumBlockSize, SpectrumBarCount);
    private CancellationTokenSource? _waveformCancel;
    private float[]? _latestSamples;
    private PlaybackState _state;
    private double _volume;
    private bool _muted;
    private float _fade = 1f;
    private TimeSpan _position;
    private TimeSpan _duration;
    private Track? _selectedTrack;
    private IReadOnlyList<Track> _selectedTracks = Array.Empty<Track>();
    private readonly List<NamedPlaylist> _playlists = new();
    private string _currentPlaylist = string.Empty;
    private string _playlistNameEdit = string.Empty;
    private string _searchText = string.Empty;
    private float[] _spectrumBars = new float[SpectrumBarCount];
    private float[] _waveformPeaks = Array.Empty<float>();
    private TrackInfo? _nowPlaying;
    private string _equalizerPreset = EqualizerPresets.Flat;
    private bool _equalizerEnabled;
    private int _pitchSemitones;
    private CancellationTokenSource? _chordCancel;
    private string? _loadedPath;
    private ChordTimeline _chords = ChordTimeline.Empty;
    private bool _showChords = true;
    private string _chordStatus = string.Empty;
    private string _currentChord = string.Empty;
    private string _nextChord = string.Empty;
    private IReadOnlyList<ChordLaneItem> _chordLane = Array.Empty<ChordLaneItem>();
    private double _speed = 1.0;
    private bool _applyingPreset;
    private bool _rememberPitchSpeed;
    private bool _resumeLongTracks = true;
    private bool _speedRampEnabled;
    private int _speedRampStep = 5;
    private double _speedRampTarget = 1.0;
    private string _newSectionName = string.Empty;
    private SongSection? _selectedSection;
    private bool _disposed;

    /// <summary>作成する。前回の設定（音量・プレイリストなど）を読み込む。</summary>
    public PlayerViewModel(ModeContext context, PlayerDependencies deps)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _engine = deps.Engine;
        _sleepTimer = new SleepTimer(deps.Time);
        Playlist = new PlaylistManager(deps.Random);
        _songMemory = deps.SongStore is null
            ? new SongMemory(context.Settings, deps.Time, SongSettingsSection)
            : new SongMemory(deps.SongStore, deps.Time);

        EqualizerBands = new ObservableCollection<EqualizerBandViewModel>(
            Enumerable.Range(0, EqualizerSampleProvider.BandCount).Select(i => new EqualizerBandViewModel(i, OnBandChanged)));

        PlayPauseCommand = new RelayCommand(PlayPause);
        StopCommand = new RelayCommand(Stop);
        NextCommand = new RelayCommand(() => Next(true));
        PreviousCommand = new RelayCommand(Previous);
        SeekCommand = new RelayCommand(p => SeekToRatio(Convert.ToDouble(p, System.Globalization.CultureInfo.InvariantCulture)), _ => _engine.IsLoaded);
        PlayTrackCommand = new RelayCommand(p => PlayTrack(p as Track), null);
        AddFilesCommand = new RelayCommand(AddFilesFromDialog);
        AddFolderCommand = new RelayCommand(AddFolderFromDialog);
        RemoveSelectedCommand = new RelayCommand(RemoveSelected);
        ClearCommand = new RelayCommand(ClearPlaylist);
        MoveUpCommand = new RelayCommand(() => MoveSelected(-1));
        MoveDownCommand = new RelayCommand(() => MoveSelected(1));
        SortCommand = new RelayCommand(p => Sort(Enum.Parse<TrackSortKey>(Convert.ToString(p, System.Globalization.CultureInfo.InvariantCulture)!)), null);
        OpenPlaylistCommand = new RelayCommand(OpenPlaylistFromDialog);
        LocateMissingCommand = new RelayCommand(p => LocateMissing(p as Track ?? SelectedOrFocused().FirstOrDefault(t => t.IsMissing)), null);
        RemoveMissingCommand = new RelayCommand(RemoveMissing);
        NewPlaylistCommand = new RelayCommand(NewPlaylist);
        RenamePlaylistCommand = new RelayCommand(RenamePlaylist);
        DeletePlaylistCommand = new RelayCommand(DeletePlaylist, () => _playlists.Count > 1);
        SavePlaylistCommand = new RelayCommand(SavePlaylistFromDialog);
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted);
        CycleRepeatCommand = new RelayCommand(CycleRepeat);
        ABRepeatCommand = new RelayCommand(PressABRepeat);
        StartSleepTimerCommand = new RelayCommand(p => StartSleepTimer(Convert.ToInt32(p, System.Globalization.CultureInfo.InvariantCulture)), null);
        CancelSleepTimerCommand = new RelayCommand(CancelSleepTimer);
        ResetPitchCommand = new RelayCommand(() => PitchSemitones = 0);
        ResetSpeedCommand = new RelayCommand(() => Speed = 1.0);
        SetLoopRangeCommand = new RelayCommand(p => SetLoopRange(p is LoopRange r ? r : default), _ => _engine.IsLoaded);
        SaveSectionCommand = new RelayCommand(SaveSection, () => _loadedPath is not null && _abRepeat.State == ABRepeatState.Active);
        DeleteSectionCommand = new RelayCommand(DeleteSection, () => _selectedSection is not null);

        _engine.PlaybackEnded += OnEngineEnded;
        _engine.SpectrumSamples += OnEngineSamples;
        _context.MediaSession.CommandReceived += OnMediaCommand;
        Playlist.CurrentChanged += (_, _) => OnPropertyChanged(nameof(CurrentTrack));

        if (deps.YouTube is not null)
        {
            YouTubeImport = new YouTubeImportViewModel(context, deps.YouTube, paths => AddFiles(paths, playNow: false));
        }

        if (deps.StemSeparation is not null)
        {
            StemSeparation = new StemSeparationViewModel(
                context,
                deps.StemSeparation,
                paths => AddFiles(paths, playNow: false),
                PauseIfPlaying,
                deps.StemTrackConversion);

            // プレイリストの曲に「分離済み」の印を付ける（分離済みの一覧が変わったとき・曲を足したとき）
            StemSeparation.ResultsChanged += (_, _) => MarkSeparated(Tracks);
            Tracks.CollectionChanged += OnTracksChangedForStems;
        }

        RestoreSettings();
        MarkSeparated(Tracks);
    }

    /// <summary>曲を足したら「分離済み」の印を付ける（パート分離を使えるときだけ呼ばれる）。</summary>
    private void OnTracksChangedForStems(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            MarkSeparated(e.NewItems.Cast<Track>());
        }
    }

    /// <summary>曲に「分離済み」の印を付け直す（パート分離を使えないときは何もしない）。</summary>
    private void MarkSeparated(IEnumerable<Track> tracks)
    {
        if (StemSeparation is null)
        {
            return;
        }

        foreach (Track track in tracks)
        {
            track.IsSeparated = StemSeparation.IsSeparated(track.Path);
        }
    }

    // ───────────── 表示する値 ─────────────

    /// <summary>プレイリスト</summary>
    public PlaylistManager Playlist { get; }

    /// <summary>YouTube からの取り込み（使えないときは null）</summary>
    public YouTubeImportViewModel? YouTubeImport { get; }

    /// <summary>パート分離（使えないときは null）</summary>
    public StemSeparationViewModel? StemSeparation { get; }

    /// <summary>曲の一覧</summary>
    public ObservableCollection<Track> Tracks => Playlist.Tracks;

    /// <summary>
    /// プレイリストの元に戻す・やり直しの履歴（Issue #171）。曲の追加・削除・並べ替え・全削除・プレイリストを開くを積む。
    /// 戻すのは曲の並びだけで、再生している曲がなくなったときは止める（戻しても再生は再開しない）。
    /// </summary>
    public UndoHistory History { get; } = new();

    /// <summary>再生中（または最後に再生した）曲</summary>
    public Track? CurrentTrack => Playlist.Current;

    /// <summary>
    /// プレイリストの「送る ▾」メニューの項目（開くたびに作る）。選択中の曲をほかのモード（シーケンサー・サンプラー・オーディオ編集）へ送る。
    /// </summary>
    public IReadOnlyList<AudioSendMenuItem> CreateSendMenu()
    {
        IReadOnlyList<Track> selected = SelectedOrFocused().Where(t => !t.IsMissing).ToList();
        if (selected.Count <= 1)
        {
            return _context.AudioSend.CreateMenu(ModeIds.Player, () => selected.Count == 1 ? selected[0].Path : null);
        }

        // 何曲も選んでいるときは、選んだ順（一覧の順）にまとめて送る
        IReadOnlyList<AssetLoadAction> actions = _context.AudioSend.GetActions(ModeIds.Player);
        return actions.Count == 0
            ? _context.AudioSend.CreateMenu(ModeIds.Player, () => null)
            : actions.Select(action => new AudioSendMenuItem(action.Label, new RelayCommand(() => SendMany(action, selected)))).ToArray();
    }

    /// <summary>一覧で選択中の曲（何曲も選んでいるときは最後に触れた曲）</summary>
    public Track? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            if (SetProperty(ref _selectedTrack, value) && (value is null || !_selectedTracks.Contains(value)))
            {
                _selectedTracks = value is null ? Array.Empty<Track>() : new[] { value };
                OnPropertyChanged(nameof(SelectedTracks));
            }
        }
    }

    /// <summary>一覧で選んでいる曲すべて（Shift・Ctrl で何曲も選べる）。一覧の順。</summary>
    public IReadOnlyList<Track> SelectedTracks => _selectedTracks;

    /// <summary>一覧で選んでいる曲を画面から受け取る（何曲も選べる一覧の選択が変わったとき）。</summary>
    public void SetSelectedTracks(IEnumerable<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        _selectedTracks = tracks.Distinct().Where(Tracks.Contains).OrderBy(Tracks.IndexOf).ToList();
        OnPropertyChanged(nameof(SelectedTracks));
        if (_selectedTrack is null || !_selectedTracks.Contains(_selectedTrack))
        {
            SelectedTrack = _selectedTracks.Count > 0 ? _selectedTracks[^1] : null;
        }
    }

    /// <summary>右クリックの「送る」を使えるか（選んだ曲に見つかる曲がある）</summary>
    public bool CanSendSelected => SelectedOrFocused().Any(t => !t.IsMissing);

    /// <summary>右クリックの「場所を探す…」を使えるか（選んだ曲に見つからない曲がある）</summary>
    public bool CanLocateSelected => SelectedOrFocused().Any(t => t.IsMissing);

    /// <summary>右クリックの「一覧から外す」を使えるか（曲を選んでいる）</summary>
    public bool CanRemoveSelected => SelectedOrFocused().Count > 0;

    /// <summary>見つからない曲があるか（「見つからない曲を外す」を出す）</summary>
    public bool HasMissingTracks => Tracks.Any(t => t.IsMissing);

    /// <summary>プレイリストの名前（切り替えの一覧）</summary>
    public ObservableCollection<string> PlaylistNames { get; } = new();

    /// <summary>今のプレイリストの名前。ほかの名前にすると、そのプレイリストに切り替える（再生中の曲は止めない）。</summary>
    public string CurrentPlaylistName
    {
        get => _currentPlaylist;
        set
        {
            if (value is not null && value != _currentPlaylist && FindPlaylist(value) is NamedPlaylist target)
            {
                SwitchPlaylist(target);
            }
        }
    }

    /// <summary>名前を変えるときの入力欄（今のプレイリストの名前から始める）</summary>
    public string PlaylistNameEdit
    {
        get => _playlistNameEdit;
        set => SetProperty(ref _playlistNameEdit, value ?? string.Empty);
    }

    /// <summary>再生の状態</summary>
    public PlaybackState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsPlaying));
                PublishNowPlaying();
            }
        }
    }

    /// <summary>再生中か（再生／一時停止ボタンの表示切替用）</summary>
    public bool IsPlaying => _state == PlaybackState.Playing;

    /// <summary>再生中の曲の情報（なければ null）</summary>
    public TrackInfo? NowPlaying
    {
        get => _nowPlaying;
        private set
        {
            if (SetProperty(ref _nowPlaying, value))
            {
                OnPropertyChanged(nameof(NowPlayingTitle));
                OnPropertyChanged(nameof(NowPlayingSubtitle));
                OnPropertyChanged(nameof(CoverImage));
                PublishNowPlaying();
            }
        }
    }

    /// <summary>曲名の表示</summary>
    public string NowPlayingTitle => _nowPlaying?.Title ?? "曲が選ばれていません";

    /// <summary>アーティストとアルバムの表示</summary>
    public string NowPlayingSubtitle => _nowPlaying is null
        ? string.Empty
        : string.Join(" ／ ", new[] { _nowPlaying.Artist, _nowPlaying.Album }.Where(s => s.Length > 0));

    /// <summary>ジャケット画像（なければ null）</summary>
    public byte[]? CoverImage => _nowPlaying?.CoverImage;

    /// <summary>再生位置（秒）。設定するとシークする（スライダー用）。</summary>
    public double PositionSeconds
    {
        get => _position.TotalSeconds;
        set => Seek(TimeSpan.FromSeconds(value));
    }

    /// <summary>曲の長さ（秒）</summary>
    public double DurationSeconds => _duration.TotalSeconds;

    /// <summary>再生位置の表示</summary>
    public string PositionText => TimeFormat.Format(_position);

    /// <summary>曲の長さの表示</summary>
    public string DurationText => TimeFormat.Format(_duration);

    /// <summary>再生位置の割合（0～1、波形表示用）</summary>
    public double Progress => _duration > TimeSpan.Zero ? Math.Clamp(_position / _duration, 0, 1) : 0;

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, Math.Clamp(value, 0, 1)))
            {
                OnPropertyChanged(nameof(VolumePercent));
                ApplyVolume();
            }
        }
    }

    /// <summary>音量（%）の表示</summary>
    public int VolumePercent => (int)Math.Round(_volume * 100);

    /// <summary>ミュート</summary>
    public bool IsMuted
    {
        get => _muted;
        set
        {
            if (SetProperty(ref _muted, value))
            {
                ApplyVolume();
            }
        }
    }

    /// <summary>シャッフル</summary>
    public bool Shuffle
    {
        get => Playlist.Shuffle;
        set
        {
            if (Playlist.Shuffle != value)
            {
                Playlist.Shuffle = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>リピートの種類</summary>
    public RepeatMode Repeat
    {
        get => Playlist.Repeat;
        set
        {
            if (Playlist.Repeat != value)
            {
                Playlist.Repeat = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(RepeatText));
            }
        }
    }

    /// <summary>リピートの表示</summary>
    public string RepeatText => Playlist.Repeat switch
    {
        RepeatMode.All => "全曲リピート",
        RepeatMode.One => "1曲リピート",
        _ => "リピートなし",
    };

    /// <summary>キー（半音、-12～+12）。テンポは変わらない。</summary>
    public int PitchSemitones
    {
        get => _pitchSemitones;
        set
        {
            int clamped = Math.Clamp(value, Playback.SpeedPitchSampleProvider.MinSemitones, Playback.SpeedPitchSampleProvider.MaxSemitones);
            if (SetProperty(ref _pitchSemitones, clamped))
            {
                _engine.PitchSemitones = clamped;
                OnPropertyChanged(nameof(PitchText));
                RefreshChordNames();
            }
        }
    }

    /// <summary>キーの表示（"+3"、"0"、"-2" など）</summary>
    public string PitchText => _pitchSemitones > 0 ? $"+{_pitchSemitones}" : $"{_pitchSemitones}";

    /// <summary>再生速度（0.50～2.00倍、0.05刻みに丸める）。キーは変わらない。</summary>
    public double Speed
    {
        get => _speed;
        set
        {
            double rounded = Math.Round(Math.Clamp(value, Playback.SpeedPitchSampleProvider.MinSpeed, Playback.SpeedPitchSampleProvider.MaxSpeed) / SpeedStep) * SpeedStep;
            rounded = Math.Round(rounded, 2);
            if (SetProperty(ref _speed, rounded))
            {
                _engine.Speed = rounded;
                OnPropertyChanged(nameof(SpeedText));
            }
        }
    }

    /// <summary>速度の表示（"1.25倍" など）</summary>
    public string SpeedText => $"{_speed:0.00}倍";

    /// <summary>コードを表示するか。オンにしたとき曲を読み込んでいれば解析を始める。</summary>
    public bool ShowChords
    {
        get => _showChords;
        set
        {
            if (!SetProperty(ref _showChords, value))
            {
                return;
            }

            if (value && _loadedPath is not null)
            {
                LoadChordsInBackground(_loadedPath);
            }
            else if (!value)
            {
                ClearChords();
            }
        }
    }

    /// <summary>今のコード（キーに合わせて移調済み。解析前・範囲外は空）</summary>
    public string CurrentChordText
    {
        get => _currentChord;
        private set => SetProperty(ref _currentChord, value);
    }

    /// <summary>次のコード（なければ空）</summary>
    public string NextChordText
    {
        get => _nextChord;
        private set => SetProperty(ref _nextChord, value);
    }

    /// <summary>コード解析の状態（"コードを解析しています…" など。終わったら空）</summary>
    public string ChordStatusText
    {
        get => _chordStatus;
        private set => SetProperty(ref _chordStatus, value);
    }

    /// <summary>コードの帯（画面の描画用）</summary>
    public IReadOnlyList<ChordLaneItem> ChordLane
    {
        get => _chordLane;
        private set => SetProperty(ref _chordLane, value);
    }

    /// <summary>解析したコードの並び</summary>
    public ChordTimeline Chords => _chords;

    /// <summary>イコライザーの各バンド</summary>
    public ObservableCollection<EqualizerBandViewModel> EqualizerBands { get; }

    /// <summary>プリセット名の一覧</summary>
    public IReadOnlyList<string> EqualizerPresetNames => EqualizerPresets.Names;

    /// <summary>選択中のプリセット名（手動で変えると「カスタム」）。設定するとプリセットを当てる。</summary>
    public string EqualizerPreset
    {
        get => _equalizerPreset;
        set => ApplyPreset(value);
    }

    /// <summary>イコライザーを使うか</summary>
    public bool EqualizerEnabled
    {
        get => _equalizerEnabled;
        set
        {
            if (SetProperty(ref _equalizerEnabled, value))
            {
                _engine.EqualizerEnabled = value;
            }
        }
    }

    /// <summary>スペクトラムの棒（0～1）</summary>
    public float[] SpectrumBars
    {
        get => _spectrumBars;
        private set => SetProperty(ref _spectrumBars, value);
    }

    /// <summary>波形（0～1、曲を読み込むと裏で作る）</summary>
    public float[] WaveformPeaks
    {
        get => _waveformPeaks;
        private set => SetProperty(ref _waveformPeaks, value);
    }

    /// <summary>プレイリストの検索文字（タイトル・アーティスト・アルバム・ファイル名）</summary>
    public string SearchText
    {
        get => _searchText;
        set => SetProperty(ref _searchText, value ?? string.Empty);
    }

    /// <summary>A-B リピートの状態</summary>
    public ABRepeatState ABRepeatState => _abRepeat.State;

    /// <summary>A-B リピートの表示</summary>
    public string ABRepeatText => _abRepeat.State switch
    {
        ABRepeatState.PointASet => $"A={TimeFormat.Format(_abRepeat.PointA)}（B を待っています）",
        ABRepeatState.Active => $"A={TimeFormat.Format(_abRepeat.PointA)} ～ B={TimeFormat.Format(_abRepeat.PointB)}",
        _ => "A-B リピート：なし",
    };

    /// <summary>波形に描く A 地点（曲の割合 0～1、決めていなければ NaN）</summary>
    public double LoopStartRatio => _abRepeat.State != ABRepeatState.Off ? ToRatio(_abRepeat.PointA) : double.NaN;

    /// <summary>波形に描く B 地点（曲の割合 0～1、決めていなければ NaN）</summary>
    public double LoopEndRatio => _abRepeat.State == ABRepeatState.Active ? ToRatio(_abRepeat.PointB) : double.NaN;

    /// <summary>今の曲に保存した区間</summary>
    public ObservableCollection<SongSection> Sections { get; } = new();

    /// <summary>一覧で選んだ区間。選ぶとその区間をくり返し、A 地点へ移動する。</summary>
    public SongSection? SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (SetProperty(ref _selectedSection, value))
            {
                DeleteSectionCommand.RaiseCanExecuteChanged();
                if (value is not null && _engine.IsLoaded)
                {
                    ApplySection(value);
                }
            }
        }
    }

    /// <summary>保存する区間の名前（空なら「区間 1」などにする）</summary>
    public string NewSectionName
    {
        get => _newSectionName;
        set => SetProperty(ref _newSectionName, value ?? string.Empty);
    }

    /// <summary>キーと速度を曲ごとに覚えるか（オフならアプリ全体で1つ）</summary>
    public bool RememberPitchSpeedPerSong
    {
        get => _rememberPitchSpeed;
        set
        {
            if (SetProperty(ref _rememberPitchSpeed, value) && value)
            {
                // オンにしたときは、今の曲の今のキーと速度を覚える
                RememberCurrentSong();
            }
        }
    }

    /// <summary>長い曲（10分以上）は前回の続きから再生するか</summary>
    public bool ResumeLongTracks
    {
        get => _resumeLongTracks;
        set => SetProperty(ref _resumeLongTracks, value);
    }

    /// <summary>A-B をくり返すたびに少しずつ速くするか</summary>
    public bool SpeedRampEnabled
    {
        get => _speedRampEnabled;
        set => SetProperty(ref _speedRampEnabled, value);
    }

    /// <summary>くり返すたびに上げる割合（%）</summary>
    public int SpeedRampStepPercent
    {
        get => _speedRampStep;
        set => SetProperty(ref _speedRampStep, PracticeRules.RampStepChoices.Contains(value) ? value : PracticeRules.RampStepChoices[0]);
    }

    /// <summary>速くするときの上限（倍）</summary>
    public double SpeedRampTarget
    {
        get => _speedRampTarget;
        set => SetProperty(ref _speedRampTarget, Math.Clamp(value, Playback.SpeedPitchSampleProvider.MinSpeed, Playback.SpeedPitchSampleProvider.MaxSpeed));
    }

    /// <summary>くり返すたびに上げる割合の選択肢（%）</summary>
    public IReadOnlyList<int> SpeedRampStepChoices => PracticeRules.RampStepChoices;

    /// <summary>速くするときの上限の選択肢（倍）</summary>
    public IReadOnlyList<double> SpeedRampTargetChoices => PracticeRules.RampTargetChoices;

    /// <summary>スリープタイマーの選択肢（分）</summary>
    public IReadOnlyList<int> SleepTimerChoices => SleepTimer.Choices;

    /// <summary>スリープタイマーの表示</summary>
    public string SleepTimerText => _sleepTimer.IsRunning
        ? $"スリープ：残り {TimeFormat.Format(_sleepTimer.Remaining)}"
        : "スリープ：なし";

    /// <summary>最後に始めたタグ読み込みの処理（テスト用）</summary>
    internal Task LastTagLoad { get; private set; } = Task.CompletedTask;

    /// <summary>最後に始めたコード解析の処理（テスト用）</summary>
    internal Task LastChordLoad { get; private set; } = Task.CompletedTask;

    /// <summary>最後に始めた波形作成の処理（テスト用）</summary>
    internal Task LastWaveformLoad { get; private set; } = Task.CompletedTask;

    // ───────────── コマンド ─────────────

    /// <summary>再生／一時停止</summary>
    public RelayCommand PlayPauseCommand { get; }

    /// <summary>停止</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>次の曲</summary>
    public RelayCommand NextCommand { get; }

    /// <summary>前の曲</summary>
    public RelayCommand PreviousCommand { get; }

    /// <summary>シーク（引数は 0～1）</summary>
    public RelayCommand SeekCommand { get; }

    /// <summary>指定した曲を再生（引数は Track）</summary>
    public RelayCommand PlayTrackCommand { get; }

    /// <summary>ファイルを追加</summary>
    public RelayCommand AddFilesCommand { get; }

    /// <summary>フォルダを追加</summary>
    public RelayCommand AddFolderCommand { get; }

    /// <summary>選択中の曲を削除</summary>
    public RelayCommand RemoveSelectedCommand { get; }

    /// <summary>全て削除</summary>
    public RelayCommand ClearCommand { get; }

    /// <summary>選択中の曲を上へ</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>選択中の曲を下へ</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>並べ替え（引数は "Title"／"Artist"／"Duration"）</summary>
    public RelayCommand SortCommand { get; }

    /// <summary>プレイリストを開く</summary>
    public RelayCommand OpenPlaylistCommand { get; }

    /// <summary>見つからない曲の場所を選び直す（引数は曲。なければ選んでいる曲の中の見つからない曲）</summary>
    public RelayCommand LocateMissingCommand { get; }

    /// <summary>見つからない曲をすべて一覧から外す</summary>
    public RelayCommand RemoveMissingCommand { get; }

    /// <summary>新しいプレイリストを作って切り替える</summary>
    public RelayCommand NewPlaylistCommand { get; }

    /// <summary>今のプレイリストの名前を入力欄の名前に変える</summary>
    public RelayCommand RenamePlaylistCommand { get; }

    /// <summary>今のプレイリストを消す（最後の1つは消せない）</summary>
    public RelayCommand DeletePlaylistCommand { get; }

    /// <summary>プレイリストを保存</summary>
    public RelayCommand SavePlaylistCommand { get; }

    /// <summary>ミュート切替</summary>
    public RelayCommand ToggleMuteCommand { get; }

    /// <summary>リピート切替（なし → 全曲 → 1曲）</summary>
    public RelayCommand CycleRepeatCommand { get; }

    /// <summary>A-B リピート</summary>
    public RelayCommand ABRepeatCommand { get; }

    /// <summary>波形のドラッグで区間を決める（引数は LoopRange）</summary>
    public RelayCommand SetLoopRangeCommand { get; }

    /// <summary>今の A-B を名前を付けて曲ごとに保存する</summary>
    public RelayCommand SaveSectionCommand { get; }

    /// <summary>選んだ区間を消す</summary>
    public RelayCommand DeleteSectionCommand { get; }

    /// <summary>スリープタイマー開始（引数は分）</summary>
    public RelayCommand StartSleepTimerCommand { get; }

    /// <summary>スリープタイマー取り消し</summary>
    public RelayCommand CancelSleepTimerCommand { get; }

    /// <summary>キーを元に戻す</summary>
    public RelayCommand ResetPitchCommand { get; }

    /// <summary>速度を元に戻す</summary>
    public RelayCommand ResetSpeedCommand { get; }

    // ───────────── 曲の追加・削除 ─────────────

    /// <summary>
    /// 曲を追加する。M3U/M3U8 は中の曲を追加する。対応していない形式は読み飛ばしてステータスに件数を出す。
    /// </summary>
    /// <returns>追加した曲の数</returns>
    public int AddFiles(IEnumerable<string> paths, bool playNow)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var tracks = new List<Track>();
        var skipped = new List<string>();
        foreach (string path in paths)
        {
            if (SupportedFormats.IsPlaylist(path))
            {
                tracks.AddRange(ReadPlaylistFile(path));
            }
            else if (SupportedFormats.IsAudio(path))
            {
                tracks.Add(CreateTrack(path));
            }
            else
            {
                skipped.Add(path);
            }
        }

        if (skipped.Count > 0)
        {
            // 件数だけでなく、どのファイルかを履歴の詳しい内容で読めるようにする
            _context.Status.ReportWarning(
                $"対応していない形式のファイルを {skipped.Count} 件読み飛ばしました",
                StatusNotice.ListDetail(skipped.Select(Path.GetFileName).OfType<string>()));
        }

        Track[] before = Tracks.ToArray();
        int first = Playlist.Add(tracks);
        RecordPlaylist("曲の追加", before);
        LoadTagsInBackground(tracks);
        OnPropertyChanged(nameof(HasMissingTracks));
        if (playNow && first >= 0 && OutputDeviceCheck.EnsureReady(_context))
        {
            PlayIndex(first);
        }

        return tracks.Count;
    }

    /// <summary>ほかのモードから曲を受け取る（IPlaylistSink）。UI スレッド以外から呼ばれた場合は UI スレッドへ移す。</summary>
    public void Enqueue(IEnumerable<string> filePaths, bool playNow)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        string[] copy = filePaths.ToArray();
        if (_context.Dispatcher.CheckAccess())
        {
            AddFiles(copy, playNow);
        }
        else
        {
            _context.Dispatcher.Post(() => AddFiles(copy, playNow));
        }
    }

    /// <summary>曲を削除する。再生中の曲なら停止して「曲なし」にする。</summary>
    public void RemoveAt(int index)
    {
        bool wasCurrent = index == Playlist.CurrentIndex;
        Track[] before = Tracks.ToArray();
        if (Playlist.RemoveAt(index))
        {
            RecordPlaylist("曲の削除", before);
            if (wasCurrent)
            {
                CloseCurrent();
            }
        }
    }

    /// <summary>曲を移動する（ドラッグ＆ドロップ用）。</summary>
    public bool MoveTrack(int from, int to)
    {
        Track[] before = Tracks.ToArray();
        bool moved = Playlist.Move(from, to);
        RecordPlaylist("曲の移動", before);
        return moved;
    }

    /// <summary>検索文字に合う曲か（画面の絞り込み用）。</summary>
    public bool Matches(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (_searchText.Length == 0)
        {
            return true;
        }

        return Contains(track.Title) || Contains(track.Artist) || Contains(track.Info.Album) || Contains(Path.GetFileName(track.Path));
    }

    // ───────────── 再生操作 ─────────────

    /// <summary>
    /// 再生／一時停止。停止中は、選択中の曲が現在の曲と違えばその曲、現在の曲があればその曲、なければ再生順の先頭を再生する。
    /// </summary>
    public void PlayPause()
    {
        switch (_state)
        {
            case PlaybackState.Playing:
                _engine.Pause();
                State = PlaybackState.Paused;
                return;
            case PlaybackState.Paused:
                if (!OutputDeviceCheck.EnsureReady(_context))
                {
                    return;
                }

                _engine.Play();
                State = PlaybackState.Playing;
                return;
        }

        int selected = _selectedTrack is null ? -1 : Tracks.IndexOf(_selectedTrack);
        if (Tracks.Count > 0 && !OutputDeviceCheck.EnsureReady(_context))
        {
            // 出力先のスピーカーを開いていなければ、メッセージを出して再生しない
            return;
        }

        if (selected >= 0 && selected != Playlist.CurrentIndex)
        {
            PlayIndex(selected);
        }
        else if (Playlist.CurrentIndex >= 0)
        {
            PlayIndex(Playlist.CurrentIndex);
        }
        else if (Tracks.Count > 0)
        {
            PlayIndex(Playlist.FirstIndex());
        }
        else
        {
            _context.Status.Report("再生する曲がありません");
        }
    }

    /// <summary>指定した曲を再生する（一覧のダブルクリック）。</summary>
    public void PlayTrack(Track? track)
    {
        int index = track is null ? -1 : Tracks.IndexOf(track);
        if (index >= 0 && OutputDeviceCheck.EnsureReady(_context))
        {
            PlayIndex(index);
        }
    }

    /// <summary>停止して先頭へ戻す。</summary>
    public void Stop()
    {
        _engine.Stop();
        State = PlaybackState.Stopped;
        UpdatePosition();
    }

    /// <summary>次の曲へ。次がなければ停止する。</summary>
    /// <param name="userRequested">ボタン・キー操作なら true、曲の終わりなら false</param>
    public void Next(bool userRequested)
    {
        if (Playlist.MoveNext(userRequested))
        {
            LoadAndPlay(Playlist.Current!);
        }
        else
        {
            Stop();
        }
    }

    /// <summary>
    /// 前の曲へ。再生中または一時停止中で3秒を超えていれば曲の先頭へ戻す。前の曲がなければ曲の先頭へ戻す。
    /// </summary>
    public void Previous()
    {
        bool active = _state == PlaybackState.Playing || _state == PlaybackState.Paused;
        if (active && _engine.Position > RestartThreshold)
        {
            Seek(TimeSpan.Zero);
        }
        else if (Playlist.MovePrevious())
        {
            LoadAndPlay(Playlist.Current!);
        }
        else
        {
            Seek(TimeSpan.Zero);
        }
    }

    /// <summary>指定位置へ移動する（曲の範囲に丸める）。</summary>
    public void Seek(TimeSpan position)
    {
        if (!_engine.IsLoaded)
        {
            return;
        }

        _engine.Position = position;
        UpdatePosition();
    }

    /// <summary>曲の割合（0～1）の位置へ移動する（波形のクリック）。</summary>
    public void SeekToRatio(double ratio) => Seek(_engine.Duration * Math.Clamp(ratio, 0, 1));

    /// <summary>
    /// 定期処理（画面のタイマーから約30回／秒）。再生位置・スペクトラム・A-B リピート・スリープタイマーを更新する。
    /// </summary>
    public void Tick()
    {
        if (_engine.IsLoaded)
        {
            TimeSpan? jump = _abRepeat.CheckJump(_engine.Position);
            if (jump is TimeSpan pointA)
            {
                _engine.Position = pointA;
                RampSpeedAfterLoop();
            }

            UpdatePosition();
            UpdateChordDisplay();
        }

        float[]? samples = Interlocked.Exchange(ref _latestSamples, null);
        if (samples is not null)
        {
            SpectrumBars = _analyzer.ComputeBars(samples, _engine.SampleRate);
        }
        else if (_state != PlaybackState.Playing && _spectrumBars.Any(v => v > 0.001f))
        {
            // 止まっているときは棒をゆっくり下げる
            SpectrumBars = _spectrumBars.Select(v => v * 0.8f).ToArray();
        }

        UpdateSleepTimer();
        StemSeparation?.Tick();
    }

    /// <summary>再生中なら一時停止する（パート分離の再生を始めるとき）。</summary>
    internal void PauseIfPlaying()
    {
        if (_state == PlaybackState.Playing)
        {
            PlayPause();
        }
    }

    // ───────────── 音量・リピート・A-B・スリープ ─────────────

    /// <summary>音量を増減する。</summary>
    public void ChangeVolume(double delta) => Volume = _volume + delta;

    /// <summary>リピートを「なし → 全曲 → 1曲 → なし」と切り替える。</summary>
    public void CycleRepeat() => Repeat = Playlist.Repeat switch
    {
        RepeatMode.None => RepeatMode.All,
        RepeatMode.All => RepeatMode.One,
        _ => RepeatMode.None,
    };

    /// <summary>A-B リピートのボタン。</summary>
    public void PressABRepeat()
    {
        if (!_engine.IsLoaded)
        {
            _context.Status.Report("曲を再生してから A-B リピートを設定してください");
            return;
        }

        if (!_abRepeat.Press(_engine.Position))
        {
            _context.Status.Report("B は A より後ろの位置で設定してください");
        }

        NotifyABRepeat();
    }

    /// <summary>波形のドラッグで区間（曲の割合）を決める。短すぎる区間は受け付けない（今の区間のまま）。</summary>
    public void SetLoopRange(LoopRange range)
    {
        if (!_engine.IsLoaded)
        {
            return;
        }

        if (_abRepeat.Set(_engine.Duration * Math.Clamp(range.Start, 0, 1), _engine.Duration * Math.Clamp(range.End, 0, 1)))
        {
            NotifyABRepeat();
        }
    }

    /// <summary>今の A-B を名前を付けて今の曲に保存する。同じ名前があれば置き換える。</summary>
    public void SaveSection()
    {
        if (_loadedPath is null || _abRepeat.State != ABRepeatState.Active)
        {
            _context.Status.Report("A-B の区間を決めてから保存してください");
            return;
        }

        SongRecord record = _songMemory.Touch(_loadedPath);
        string name = _newSectionName.Trim();
        if (name.Length == 0)
        {
            name = NextSectionName(record);
        }

        record.Sections.RemoveAll(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
        var section = new SongSection
        {
            Name = name,
            StartSeconds = _abRepeat.PointA.TotalSeconds,
            EndSeconds = _abRepeat.PointB.TotalSeconds,
        };
        record.Sections.Add(section);
        record.Sections.Sort((x, y) => x.StartSeconds.CompareTo(y.StartSeconds));
        _songMemory.Save();
        ShowSections(record);
        _selectedSection = section;
        OnPropertyChanged(nameof(SelectedSection));
        DeleteSectionCommand.RaiseCanExecuteChanged();
        NewSectionName = string.Empty;
        _context.Status.Report($"区間「{name}」を保存しました");
    }

    /// <summary>選んだ区間を今の曲から消す（今の A-B はそのまま）。</summary>
    public void DeleteSection()
    {
        SongSection? section = _selectedSection;
        if (section is null || _loadedPath is null)
        {
            return;
        }

        SongRecord record = _songMemory.Touch(_loadedPath);
        record.Sections.Remove(section);
        _songMemory.Save();
        ShowSections(record);
        _context.Status.Report($"区間「{section.Name}」を消しました");
    }

    /// <summary>スリープタイマーを開始する。</summary>
    public void StartSleepTimer(int minutes)
    {
        _sleepTimer.Start(minutes);
        SetFade(1f);
        _context.Status.Report($"{minutes} 分後に停止します");
        OnPropertyChanged(nameof(SleepTimerText));
    }

    /// <summary>スリープタイマーを取り消す。</summary>
    public void CancelSleepTimer()
    {
        _sleepTimer.Cancel();
        SetFade(1f);
        OnPropertyChanged(nameof(SleepTimerText));
    }

    // ───────────── キー操作 ─────────────

    /// <summary>キー操作（詳細設計書 4.4）。処理したら true。</summary>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!key.IsDown || key.Alt)
        {
            return false;
        }

        switch (key.Key)
        {
            // キー・速度（Issue #185）。Shift だけを押しているとき
            case "Up" when key.Shift && !key.Ctrl:
                PitchSemitones++;
                return true;
            case "Down" when key.Shift && !key.Ctrl:
                PitchSemitones--;
                return true;
            case "Home" when key.Shift && !key.Ctrl:
                PitchSemitones = 0;
                return true;
            case "Right" when key.Shift && !key.Ctrl:
                Speed += SpeedStep;
                return true;
            case "Left" when key.Shift && !key.Ctrl:
                Speed -= SpeedStep;
                return true;
            case "End" when key.Shift && !key.Ctrl:
                Speed = 1.0;
                return true;
            case "Space" when !key.Ctrl:
                if (!key.IsRepeat)
                {
                    PlayPause();
                }

                return true;
            case "Left":
                if (key.Ctrl)
                {
                    Previous();
                }
                else
                {
                    Seek(_engine.Position - SeekStep);
                }

                return true;
            case "Right":
                if (key.Ctrl)
                {
                    Next(true);
                }
                else
                {
                    Seek(_engine.Position + SeekStep);
                }

                return true;
            case "Up":
                ChangeVolume(VolumeStep);
                return true;
            case "Down":
                ChangeVolume(-VolumeStep);
                return true;
            case "M" when !key.Ctrl:
                IsMuted = !IsMuted;
                return true;
            case "Delete":
                RemoveSelected();
                return true;
            default:
                return false;
        }
    }

    // ───────────── 設定 ─────────────

    /// <summary>設定を保存する。</summary>
    public void SaveState()
    {
        var settings = new PlayerSettings
        {
            Volume = _volume,
            Muted = _muted,
            Shuffle = Playlist.Shuffle,
            Repeat = Playlist.Repeat,
            EqualizerEnabled = _equalizerEnabled,
            EqualizerPreset = _equalizerPreset,
            EqualizerGains = EqualizerBands.Select(b => b.Gain).ToArray(),
            PitchSemitones = _pitchSemitones,
            ShowChords = _showChords,
            Speed = _speed,
            RememberPitchSpeedPerSong = _rememberPitchSpeed,
            ResumeLongTracks = _resumeLongTracks,
            SpeedRampEnabled = _speedRampEnabled,
            SpeedRampStepPercent = _speedRampStep,
            SpeedRampTarget = _speedRampTarget,
            Playlist = Tracks.Select(t => t.Path).ToList(),
            Playlists = SnapshotPlaylists(),
            CurrentPlaylist = _currentPlaylist,
        };
        _context.Settings.Save(SettingsSection, settings);
        RememberCurrentSong();
        YouTubeImport?.SaveState();
        StemSeparation?.SaveState();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        YouTubeImport?.Dispose();
        StemSeparation?.Dispose();
        _waveformCancel?.Cancel();
        _waveformCancel?.Dispose();
        _waveformCancel = null;
        _chordCancel?.Cancel();
        _chordCancel?.Dispose();
        _chordCancel = null;
        _engine.PlaybackEnded -= OnEngineEnded;
        _engine.SpectrumSamples -= OnEngineSamples;
        _context.MediaSession.CommandReceived -= OnMediaCommand;
        _context.MediaSession.Update(NowPlayingInfo.Empty);
        _engine.Dispose();
    }

    // ───────────── 内部処理 ─────────────

    private void PlayIndex(int index)
    {
        Playlist.Select(index);
        LoadAndPlay(Playlist.Current!);
    }

    /// <summary>曲を読み込んで再生する。読み込めなければ停止し、自動で次へは進まない。</summary>
    private void LoadAndPlay(Track track)
    {
        RememberCurrentSong();
        _abRepeat.Clear();
        NotifyABRepeat();
        track.IsMissing = !_deps.FileExists(track.Path);
        OnPropertyChanged(nameof(HasMissingTracks));
        if (track.IsMissing)
        {
            // 外付けドライブを外したなど。再生できない曲と同じく、自動で次へは進まない
            _context.Status.Report($"曲が見つかりません（{track.Title}）。右クリックの「場所を探す…」で選び直せます");
            CloseCurrent();
            return;
        }

        try
        {
            _engine.Load(track.Path);
        }
        catch (Exception ex)
        {
            _context.Logger.Warn($"再生できませんでした: {track.Path}", ex);
            _context.Status.ReportError(FailureExplainer.Short($"再生できませんでした（{track.Title}）", ex), FailureExplainer.TechnicalDetail(ex));
            CloseCurrent();
            return;
        }

        _loadedPath = track.Path;
        ApplySongMemory(track.Path);
        _engine.Play();
        State = PlaybackState.Playing;
        NowPlaying = track.Info;
        UpdatePosition();
        LoadWaveformInBackground(track.Path);
        if (_showChords)
        {
            LoadChordsInBackground(track.Path);
        }
    }

    /// <summary>曲を閉じて「曲なし」の表示にする。</summary>
    private void CloseCurrent()
    {
        _waveformCancel?.Cancel();
        _engine.Unload();
        _loadedPath = null;
        _abRepeat.Clear();
        NotifyABRepeat();
        ShowSections(null);
        State = PlaybackState.Stopped;
        NowPlaying = null;
        WaveformPeaks = Array.Empty<float>();
        ClearChords();
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        TimeSpan position = _engine.Position;
        TimeSpan duration = _engine.Duration;
        bool durationChanged = duration != _duration;
        _duration = duration;
        if (position != _position || durationChanged)
        {
            _position = position;
            OnPropertyChanged(nameof(PositionSeconds));
            OnPropertyChanged(nameof(PositionText));
            OnPropertyChanged(nameof(Progress));
        }

        if (durationChanged)
        {
            OnPropertyChanged(nameof(DurationSeconds));
            OnPropertyChanged(nameof(DurationText));
            SeekCommand.RaiseCanExecuteChanged();
        }
    }

    private void UpdateSleepTimer()
    {
        bool wasRunning = _sleepTimer.IsRunning;
        SleepTimerTick tick = _sleepTimer.Update();
        if (tick.Expired)
        {
            Stop();
            SetFade(1f);
            _context.Status.Report("スリープタイマーで停止しました");
        }
        else
        {
            SetFade(tick.VolumeFactor);
        }

        if (wasRunning)
        {
            OnPropertyChanged(nameof(SleepTimerText));
        }
    }

    private void SetFade(float fade)
    {
        _fade = fade;
        ApplyVolume();
    }

    private void ApplyVolume() => _engine.Volume = _muted ? 0f : (float)(_volume * _fade);

    /// <summary>選んでいる曲（何曲でも）を一覧から外し、外した位置の次の曲を選ぶ。</summary>
    private void RemoveSelected()
    {
        List<int> indexes = SelectedOrFocused().Select(t => Tracks.IndexOf(t)).Where(i => i >= 0).OrderDescending().ToList();
        if (indexes.Count == 0)
        {
            return;
        }

        // 何曲消しても「元に戻す」1回で戻るようにまとめる
        using (History.BeginGroup("曲の削除"))
        {
            foreach (int index in indexes)
            {
                RemoveAt(index);
            }
        }

        int first = indexes[^1];
        SelectedTrack = Tracks.Count == 0 ? null : Tracks[Math.Min(first, Tracks.Count - 1)];
        OnPropertyChanged(nameof(HasMissingTracks));
    }

    /// <summary>選んでいる曲（何曲も選べる一覧の選択、なければ選択中の1曲）。一覧にある曲だけを一覧の順で。</summary>
    private IReadOnlyList<Track> SelectedOrFocused()
    {
        IEnumerable<Track> source = _selectedTracks.Count > 0
            ? _selectedTracks
            : _selectedTrack is null ? Array.Empty<Track>() : new[] { _selectedTrack };
        return source.Where(Tracks.Contains).OrderBy(Tracks.IndexOf).ToList();
    }

    private void ClearPlaylist()
    {
        if (Tracks.Count == 0 || !_context.Dialogs.Confirm("プレイリスト", "プレイリストの曲を全て削除しますか？"))
        {
            return;
        }

        Track[] before = Tracks.ToArray();
        Playlist.Clear();
        RecordPlaylist("プレイリストを空にする", before);
        SelectedTrack = null;
        CloseCurrent();
    }

    /// <summary>選んでいる曲（何曲でも）を並びを保ったまま1つ上・下へ動かす。端の曲が含まれていれば動かさない。</summary>
    private void MoveSelected(int offset)
    {
        List<int> indexes = SelectedOrFocused().Select(t => Tracks.IndexOf(t)).ToList();
        if (indexes.Count == 0 || indexes[0] + offset < 0 || indexes[^1] + offset >= Tracks.Count)
        {
            return;
        }

        // 上へは上の曲から、下へは下の曲から動かすと、選んだ曲同士が入れ替わらない。「元に戻す」1回で戻る
        Track[] before = Tracks.ToArray();
        foreach (int index in offset < 0 ? indexes : Enumerable.Reverse(indexes))
        {
            Playlist.Move(index, index + offset);
        }

        RecordPlaylist("曲の移動", before);
    }

    private void SendMany(AssetLoadAction action, IReadOnlyList<Track> tracks)
    {
        int sent = tracks.Count(t => _context.AudioSend.Send(action, t.Path));
        _context.Status.Report($"{sent} 曲を「{action.Label}」へ送りました");
    }

    // ───────────── 見つからない曲 ─────────────

    /// <summary>
    /// 見つからない曲の場所を選び直す。同じフォルダにあった、ほかの見つからない曲も、選んだフォルダに同じ名前のファイルがあれば一緒に直す。
    /// </summary>
    public void LocateMissing(Track? track)
    {
        int index = track is null ? -1 : Tracks.IndexOf(track);
        if (index < 0 || !track!.IsMissing)
        {
            return;
        }

        IReadOnlyList<string> files = _context.Dialogs.OpenFiles($"場所を探す（{Path.GetFileName(track.Path)}）", SupportedFormats.AudioFilter, multiselect: false);
        if (files.Count == 0)
        {
            return;
        }

        Track[] before = Tracks.ToArray();
        string oldFolder = Path.GetDirectoryName(track.Path) ?? string.Empty;
        string newFolder = Path.GetDirectoryName(files[0]) ?? string.Empty;
        var fixedTracks = new List<Track> { ReplaceTrack(index, files[0]) };
        for (int i = 0; i < Tracks.Count; i++)
        {
            Track other = Tracks[i];
            if (!other.IsMissing || !string.Equals(Path.GetDirectoryName(other.Path), oldFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string candidate = Path.Combine(newFolder, Path.GetFileName(other.Path));
            if (_deps.FileExists(candidate))
            {
                fixedTracks.Add(ReplaceTrack(i, candidate));
            }
        }

        RecordPlaylist("場所を探す", before);
        LoadTagsInBackground(fixedTracks);
        OnPropertyChanged(nameof(HasMissingTracks));
        _context.Status.Report(fixedTracks.Count == 1
            ? $"場所を直しました（{fixedTracks[0].Title}）"
            : $"場所を直しました（同じフォルダの曲も合わせて {fixedTracks.Count} 曲）");
    }

    /// <summary>見つからない曲をすべて一覧から外す。</summary>
    public void RemoveMissing()
    {
        int removed = 0;
        using (History.BeginGroup("見つからない曲を外す"))
        {
            for (int i = Tracks.Count - 1; i >= 0; i--)
            {
                if (Tracks[i].IsMissing)
                {
                    RemoveAt(i);
                    removed++;
                }
            }
        }

        if (removed > 0)
        {
            _context.Status.Report($"見つからない曲を {removed} 件外しました");
        }

        OnPropertyChanged(nameof(HasMissingTracks));
    }

    private Track ReplaceTrack(int index, string path)
    {
        Track old = Tracks[index];
        var track = new Track(path);
        Playlist.Replace(index, track);
        if (ReferenceEquals(_selectedTrack, old))
        {
            SelectedTrack = track;
        }

        return track;
    }

    /// <summary>曲を作る。ファイルがなければ「見つからない曲」にする。</summary>
    private Track CreateTrack(string path) => new(path) { IsMissing = !_deps.FileExists(path) };

    // ───────────── 複数のプレイリスト ─────────────

    private NamedPlaylist? FindPlaylist(string name) =>
        _playlists.Find(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

    private NamedPlaylist CurrentEntry() => FindPlaylist(_currentPlaylist)!;

    /// <summary>今の一覧の曲を、今のプレイリストに書き戻す。</summary>
    private void StoreCurrentPlaylist() => CurrentEntry().Paths = Tracks.Select(t => t.Path).ToList();

    private void SwitchPlaylist(NamedPlaylist target)
    {
        StoreCurrentPlaylist();
        Playlist.Clear();
        SelectedTrack = null;
        ShowPlaylist(target);
        _context.Status.Report($"プレイリスト「{target.Name}」に切り替えました（{Tracks.Count} 曲）");
    }

    /// <summary>プレイリストの曲を一覧に出す（今の一覧は空にしてから呼ぶ）。</summary>
    private void ShowPlaylist(NamedPlaylist playlist)
    {
        // 元に戻す履歴は表示中のプレイリストのもの。切り替えたら前のプレイリストの操作は戻さない
        History.Clear();
        _currentPlaylist = playlist.Name;
        OnPropertyChanged(nameof(CurrentPlaylistName));
        PlaylistNameEdit = playlist.Name;
        List<Track> tracks = (playlist.Paths ?? new List<string>()).Where(SupportedFormats.IsAudio).Select(CreateTrack).ToList();
        Playlist.Add(tracks);
        LoadTagsInBackground(tracks);
        OnPropertyChanged(nameof(HasMissingTracks));
    }

    private void NewPlaylist()
    {
        string name = Enumerable.Range(_playlists.Count + 1, int.MaxValue - _playlists.Count - 1)
            .Select(i => $"プレイリスト {i}")
            .First(n => FindPlaylist(n) is null);
        var playlist = new NamedPlaylist { Name = name };
        _playlists.Add(playlist);
        PlaylistNames.Add(name);
        DeletePlaylistCommand.RaiseCanExecuteChanged();
        SwitchPlaylist(playlist);
    }

    private void RenamePlaylist()
    {
        string name = _playlistNameEdit.Trim();
        if (name.Length == 0)
        {
            _context.Status.Report("プレイリストの名前を入れてください");
            return;
        }

        if (FindPlaylist(name) is NamedPlaylist same && !ReferenceEquals(same, CurrentEntry()))
        {
            _context.Status.Report($"「{name}」という名前のプレイリストがすでにあります");
            return;
        }

        int index = _playlists.IndexOf(CurrentEntry());
        _playlists[index].Name = name;
        _currentPlaylist = name;
        PlaylistNames[index] = name;
        OnPropertyChanged(nameof(CurrentPlaylistName));
        PlaylistNameEdit = name;
    }

    private void DeletePlaylist()
    {
        if (_playlists.Count <= 1
            || !_context.Dialogs.Confirm("プレイリスト", $"プレイリスト「{_currentPlaylist}」を消しますか？（曲のファイルは消えません）"))
        {
            return;
        }

        int index = _playlists.IndexOf(CurrentEntry());
        string removed = _currentPlaylist;
        _playlists.RemoveAt(index);
        PlaylistNames.RemoveAt(index);
        DeletePlaylistCommand.RaiseCanExecuteChanged();
        Playlist.Clear();
        SelectedTrack = null;
        ShowPlaylist(_playlists[Math.Min(index, _playlists.Count - 1)]);
        _context.Status.Report($"プレイリスト「{removed}」を消しました");
    }


    private void Sort(TrackSortKey key)
    {
        Track[] before = Tracks.ToArray();
        Playlist.Sort(TrackComparers.For(key), descending: false);
        RecordPlaylist("並べ替え", before);
    }

    /// <summary>曲の並びが変わっていれば、前の並びに戻す操作として履歴に積む。</summary>
    private void RecordPlaylist(string name, Track[] before)
    {
        Track[] after = Tracks.ToArray();
        if (!before.SequenceEqual(after))
        {
            History.Record(new DelegateEditCommand(name, () => RestorePlaylist(after), () => RestorePlaylist(before)));
        }
    }

    /// <summary>曲の並びを戻す。再生している曲が並びからなくなったら止める。</summary>
    private void RestorePlaylist(Track[] tracks)
    {
        if (!Playlist.RestoreOrder(tracks))
        {
            CloseCurrent();
        }

        if (_selectedTrack is not null && !Tracks.Contains(_selectedTrack))
        {
            SelectedTrack = null;
        }
    }

    /// <summary>開いたり保存したりした曲・プレイリスト（「最近使ったファイル」に記録する）</summary>
    public event EventHandler<string>? FileUsed;

    /// <summary>曲を選ぶ画面を出して追加する（「曲を追加」ボタン・ファイルメニューの「開く」）。</summary>
    public void AddFilesFromDialog()
    {
        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("曲を追加", SupportedFormats.AudioFilter, multiselect: true);
        if (files.Count > 0 && AddFiles(files, playNow: false) > 0 && files.Count == 1)
        {
            // 何曲もまとめて選んだときは「最近使ったファイル」が埋まらないよう記録しない
            FileUsed?.Invoke(this, files[0]);
        }
    }

    /// <summary>
    /// 「最近使ったファイル」から開く。プレイリストなら今の一覧と置き換え、曲なら一覧に足してすぐ再生する。
    /// </summary>
    /// <returns>開けたら true</returns>
    public bool OpenRecentFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        bool opened = SupportedFormats.IsPlaylist(path) ? OpenPlaylistFile(path) : AddFiles(new[] { path }, playNow: true) > 0;
        if (opened)
        {
            FileUsed?.Invoke(this, path);
        }

        return opened;
    }

    private void AddFolderFromDialog()
    {
        string? folder = _context.Dialogs.PickFolder("フォルダの曲を追加");
        if (folder is null)
        {
            return;
        }

        try
        {
            AddFiles(_deps.EnumerateFolder(folder).Where(SupportedFormats.IsAudio).Order(StringComparer.OrdinalIgnoreCase).ToList(), playNow: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("フォルダを読み込めませんでした", ex);
            _context.Dialogs.ShowError("フォルダの曲を追加", "フォルダを読み込めませんでした。", ex);
        }
    }

    private void OpenPlaylistFromDialog()
    {
        IReadOnlyList<string> files = _context.Dialogs.OpenFiles("プレイリストを開く", SupportedFormats.PlaylistFilter, multiselect: false);
        if (files.Count > 0 && OpenPlaylistFile(files[0]))
        {
            FileUsed?.Invoke(this, files[0]);
        }
    }

    /// <summary>プレイリストファイルを読み、今の一覧と置き換える。読めなければ知らせて false。</summary>
    private bool OpenPlaylistFile(string path)
    {
        List<Track> tracks;
        try
        {
            tracks = ReadPlaylistFileOrThrow(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("プレイリストを読み込めませんでした", ex);
            _context.Dialogs.ShowError("プレイリストを開く", "プレイリストを読み込めませんでした。", ex);
            return false;
        }

        // 開いたプレイリストで置き換える
        Track[] before = Tracks.ToArray();
        Playlist.Clear();
        SelectedTrack = null;
        CloseCurrent();
        Playlist.Add(tracks);
        RecordPlaylist("プレイリストを開く", before);
        LoadTagsInBackground(tracks);
        OnPropertyChanged(nameof(HasMissingTracks));
        _context.Status.Report($"プレイリストを開きました（{tracks.Count} 曲）");
        return true;
    }

    /// <summary>保存先を選んでプレイリストを保存する（「保存」ボタン・ファイルメニューの「保存」）。</summary>
    public void SavePlaylistFromDialog()
    {
        if (Tracks.Count == 0)
        {
            _context.Status.Report("保存する曲がありません");
            return;
        }

        string? path = _context.Dialogs.SaveFile("プレイリストを保存", SupportedFormats.PlaylistFilter, "プレイリスト.m3u8");
        if (path is null)
        {
            return;
        }

        try
        {
            _deps.FileStore.WriteAllText(path, M3uPlaylist.Serialize(Tracks, path));
            _context.Status.Report($"プレイリストを保存しました：{Path.GetFileName(path)}");
            FileUsed?.Invoke(this, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Logger.Warn("プレイリストを保存できませんでした", ex);
            _context.Dialogs.ShowError("プレイリストを保存", "保存できませんでした。", ex);
        }
    }

    /// <summary>プレイリストファイル（ドロップ・追加されたもの）を読む。読めなければステータスに出して空を返す。</summary>
    private List<Track> ReadPlaylistFile(string path)
    {
        try
        {
            return ReadPlaylistFileOrThrow(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Status.ReportError($"プレイリストを読み込めませんでした：{Path.GetFileName(path)}");
            return new List<Track>();
        }
    }

    /// <summary>プレイリストファイルを読む。見つからない曲も「見つからない曲」として残す（保存し直しても元の曲の情報を失わない）。</summary>
    private List<Track> ReadPlaylistFileOrThrow(string path)
    {
        string text = _deps.FileStore.ReadAllText(path);
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;   // ファイルの絶対パスなので必ずフォルダがある
        var tracks = new List<Track>();
        var missing = new List<string>();
        foreach (M3uEntry entry in M3uPlaylist.Parse(text, directory))
        {
            Track track = CreateTrack(entry.Path);
            if (track.IsMissing)
            {
                missing.Add(entry.Path);
            }

            if (entry.Title is not null)
            {
                track.Info = track.Info with { Title = entry.Title };
            }

            tracks.Add(track);
        }

        if (missing.Count > 0)
        {
            // 見つからない曲は灰色で残し、場所（フルパス）を履歴の詳しい内容で読めるようにする
            _context.Status.ReportWarning($"見つからない曲が {missing.Count} 件あります（灰色で残しています。右クリックの「場所を探す…」で選び直せます）", StatusNotice.ListDetail(missing));
        }

        return tracks;
    }

    private void LoadTagsInBackground(IReadOnlyList<Track> tracks)
    {
        if (tracks.Count == 0)
        {
            return;
        }

        LastTagLoad = _deps.RunInBackground(() =>
        {
            foreach (Track track in tracks.Where(t => !t.IsMissing))
            {
                TrackInfo info;
                try
                {
                    info = _deps.TagReader.Read(track.Path);
                }
                catch (Exception ex)
                {
                    // タグが読めなくてもファイル名のまま再生はできる
                    _context.Logger.Warn($"タグを読めませんでした: {track.Path}", ex);
                    continue;
                }

                _context.Dispatcher.Post(() => ApplyTrackInfo(track, info));
            }
        });
    }

    private void ApplyTrackInfo(Track track, TrackInfo info)
    {
        track.Info = info;
        if (ReferenceEquals(track, Playlist.Current) && _engine.IsLoaded)
        {
            NowPlaying = info;
        }
    }

    private void LoadWaveformInBackground(string path)
    {
        _waveformCancel?.Cancel();
        _waveformCancel?.Dispose();
        var cancel = new CancellationTokenSource();
        _waveformCancel = cancel;
        WaveformPeaks = Array.Empty<float>();
        CancellationToken token = cancel.Token;

        LastWaveformLoad = _deps.RunInBackground(() =>
        {
            float[] peaks;
            try
            {
                peaks = _deps.WaveformLoader.Load(path, WaveformPoints, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _context.Logger.Warn($"波形を作れませんでした: {path}", ex);
                return;
            }

            _context.Dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    WaveformPeaks = peaks;
                }
            });
        });
    }

    /// <summary>曲全体のコードを裏で解析する。前の解析は中断する。</summary>
    private void LoadChordsInBackground(string path)
    {
        ClearChords();
        var cancel = new CancellationTokenSource();
        _chordCancel = cancel;
        CancellationToken token = cancel.Token;
        ChordStatusText = "コードを解析しています…";

        LastChordLoad = _deps.RunInBackground(() =>
        {
            ChordTimeline timeline;
            try
            {
                timeline = _deps.ChordAnalyzer.Analyze(path, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _context.Logger.Warn($"コードを解析できませんでした: {path}", ex);
                _context.Dispatcher.Post(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        ChordStatusText = "コードを解析できませんでした";
                    }
                });
                return;
            }

            _context.Dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    _chords = timeline;
                    ChordStatusText = string.Empty;
                    OnPropertyChanged(nameof(Chords));
                    RefreshChordNames();
                }
            });
        });
    }

    /// <summary>解析を中断し、表示を消す。</summary>
    private void ClearChords()
    {
        _chordCancel?.Cancel();
        _chordCancel?.Dispose();
        _chordCancel = null;
        _chords = ChordTimeline.Empty;
        ChordStatusText = string.Empty;
        OnPropertyChanged(nameof(Chords));
        RefreshChordNames();
    }

    /// <summary>コードの帯と今・次のコードの表示を作り直す（解析の完了・キーの変更）。</summary>
    private void RefreshChordNames()
    {
        double total = _engine.Duration.TotalSeconds;
        ChordLane = total > 0
            ? _chords.Segments
                .Where(seg => seg.Chord is not null)
                .Select(seg => new ChordLaneItem(
                    Math.Clamp(seg.Start.TotalSeconds / total, 0, 1),
                    Math.Clamp(seg.End.TotalSeconds / total, 0, 1),
                    ChordVocabulary.DisplayName(seg.Chord, _pitchSemitones)))
                .ToList()
            : Array.Empty<ChordLaneItem>();
        UpdateChordDisplay();
    }

    /// <summary>今の再生位置のコードと次のコードを表示する。</summary>
    private void UpdateChordDisplay()
    {
        TimeSpan position = _engine.Position;
        ChordSegment? current = _chords.At(position);
        ChordSegment? next = _chords.NextChord(position);
        CurrentChordText = current is null ? string.Empty : ChordVocabulary.DisplayName(current.Chord, _pitchSemitones);
        NextChordText = next is null ? string.Empty : ChordVocabulary.DisplayName(next.Chord, _pitchSemitones);
    }

    private void OnEngineEnded(object? sender, EventArgs e) => _context.Dispatcher.Post(OnPlaybackEnded);

    /// <summary>曲の終わり（UI スレッド）。通知が届くまでに別の曲を読み込んだ場合は何もしない。</summary>
    private void OnPlaybackEnded()
    {
        if (_disposed || !_engine.HasEnded)
        {
            return;
        }

        Next(userRequested: false);
    }

    /// <summary>OS のメディア操作（裏のスレッドから届くことがあるので UI スレッドへ移す）。</summary>
    private void OnMediaCommand(object? sender, MediaCommand command) => _context.Dispatcher.Post(() => HandleMediaCommand(command));

    /// <summary>
    /// OS のメディア操作（キーボードのメディアキー・音量の表示・タスクバーのボタン・Mac の「再生中」）を行う（UI スレッド）。
    /// 再生・一時停止は今の状態と違うときだけ切り替える。
    /// </summary>
    internal void HandleMediaCommand(MediaCommand command)
    {
        if (_disposed)
        {
            return;
        }

        switch (command)
        {
            case MediaCommand.PlayPause:
                PlayPause();
                break;
            case MediaCommand.Play when _state != PlaybackState.Playing:
                PlayPause();
                break;
            case MediaCommand.Pause when _state == PlaybackState.Playing:
                PlayPause();
                break;
            case MediaCommand.Next:
                Next(true);
                break;
            case MediaCommand.Previous:
                Previous();
                break;
            case MediaCommand.Stop:
                Stop();
                break;
        }
    }

    /// <summary>再生中の曲と状態を OS のメディア操作に知らせる。</summary>
    private void PublishNowPlaying()
    {
        TrackInfo? info = _nowPlaying;
        _context.MediaSession.Update(info is null
            ? NowPlayingInfo.Empty
            : new NowPlayingInfo(info.Title, info.Artist, info.Album, info.CoverImage, _state == PlaybackState.Playing, true));
    }

    private void OnEngineSamples(object? sender, float[] samples) => Volatile.Write(ref _latestSamples, samples);

    private void OnBandChanged(int band, float gain)
    {
        _engine.SetEqualizerGain(band, gain);
        if (!_applyingPreset)
        {
            SetEqualizerPresetName(EqualizerPresets.Custom);
        }
    }

    private void ApplyPreset(string? name)
    {
        if (!EqualizerPresets.TryGet(name, out float[] gains))
        {
            // 「カスタム」や不明な名前は、今のゲインのまま表示名だけ変える
            SetEqualizerPresetName(EqualizerPresets.Custom);
            return;
        }

        _applyingPreset = true;
        try
        {
            for (int i = 0; i < gains.Length; i++)
            {
                EqualizerBands[i].Gain = gains[i];
            }
        }
        finally
        {
            _applyingPreset = false;
        }

        SetEqualizerPresetName(name!);
    }

    private void SetEqualizerPresetName(string name)
    {
        _equalizerPreset = name;
        OnPropertyChanged(nameof(EqualizerPreset));
    }

    private List<NamedPlaylist> SnapshotPlaylists()
    {
        StoreCurrentPlaylist();
        return _playlists.Select(p => new NamedPlaylist { Name = p.Name, Paths = p.Paths.ToList() }).ToList();
    }

    private void NotifyABRepeat()
    {
        OnPropertyChanged(nameof(ABRepeatState));
        OnPropertyChanged(nameof(ABRepeatText));
        OnPropertyChanged(nameof(LoopStartRatio));
        OnPropertyChanged(nameof(LoopEndRatio));
        SaveSectionCommand.RaiseCanExecuteChanged();
    }

    private double ToRatio(TimeSpan time) =>
        _engine.Duration > TimeSpan.Zero ? Math.Clamp(time / _engine.Duration, 0, 1) : 0;

    /// <summary>
    /// 今の曲の再生位置（と、曲ごとに覚える設定ならキー・速度）を記録して保存する。曲を読み込んでいなければ何もしない。
    /// 最後まで再生した曲は、次は最初から再生するよう位置を 0 にする。
    /// </summary>
    private void RememberCurrentSong()
    {
        if (_loadedPath is null || !_engine.IsLoaded)
        {
            return;
        }

        SongRecord record = _songMemory.Touch(_loadedPath);
        record.PositionSeconds = _engine.HasEnded ? 0 : _engine.Position.TotalSeconds;
        if (_rememberPitchSpeed)
        {
            record.PitchSemitones = _pitchSemitones;
            record.Speed = _speed;
        }

        _songMemory.Save();
    }

    /// <summary>読み込んだ曲の記録を反映する（区間の一覧・キーと速度・続きから再生）。</summary>
    private void ApplySongMemory(string path)
    {
        SongRecord? record = _songMemory.Find(path);
        ShowSections(record);
        if (_rememberPitchSpeed)
        {
            // 覚えていない曲は元のキー・等速から
            PitchSemitones = record?.PitchSemitones ?? 0;
            Speed = record?.Speed ?? 1.0;
        }

        TimeSpan saved = TimeSpan.FromSeconds(record?.PositionSeconds ?? 0);
        if (PracticeRules.ShouldResume(_resumeLongTracks, saved, _engine.Duration))
        {
            _engine.Position = saved;
            _context.Status.Report($"前回の続き（{TimeFormat.Format(saved)}）から再生します");
        }
    }

    private void ShowSections(SongRecord? record)
    {
        Sections.Clear();
        foreach (SongSection section in record?.Sections ?? Enumerable.Empty<SongSection>())
        {
            Sections.Add(section);
        }

        _selectedSection = null;
        OnPropertyChanged(nameof(SelectedSection));
        DeleteSectionCommand.RaiseCanExecuteChanged();
    }

    private void ApplySection(SongSection section)
    {
        if (_abRepeat.Set(TimeSpan.FromSeconds(section.StartSeconds), TimeSpan.FromSeconds(section.EndSeconds)))
        {
            Seek(_abRepeat.PointA);
            NotifyABRepeat();
        }
    }

    private static string NextSectionName(SongRecord record)
    {
        for (int i = record.Sections.Count + 1; ; i++)
        {
            string name = $"区間 {i}";
            if (!record.Sections.Exists(x => x.Name == name))
            {
                return name;
            }
        }
    }

    /// <summary>A-B で戻ったとき、「くり返すたびに速くする」がオンなら速度を上げる。</summary>
    private void RampSpeedAfterLoop()
    {
        if (!_speedRampEnabled)
        {
            return;
        }

        double next = PracticeRules.NextRampSpeed(_speed, _speedRampStep, _speedRampTarget);
        if (next != _speed)
        {
            Speed = next;
            _context.Status.Report($"速度を {SpeedText} にしました");
        }
    }

    private bool Contains(string text) => text.Contains(_searchText, StringComparison.CurrentCultureIgnoreCase);

    private void RestoreSettings()
    {
        PlayerSettings settings = _context.Settings.Load<PlayerSettings>(SettingsSection);
        Volume = settings.Volume;
        IsMuted = settings.Muted;
        Repeat = settings.Repeat;
        _equalizerEnabled = settings.EqualizerEnabled;
        _engine.EqualizerEnabled = settings.EqualizerEnabled;

        _showChords = settings.ShowChords;
        PitchSemitones = settings.PitchSemitones;
        Speed = settings.Speed;
        _engine.PitchSemitones = _pitchSemitones;
        _engine.Speed = _speed;
        _rememberPitchSpeed = settings.RememberPitchSpeedPerSong;
        _resumeLongTracks = settings.ResumeLongTracks;
        _speedRampEnabled = settings.SpeedRampEnabled;
        SpeedRampStepPercent = settings.SpeedRampStepPercent;
        SpeedRampTarget = settings.SpeedRampTarget;

        float[] gains = settings.EqualizerGains ?? Array.Empty<float>();
        _applyingPreset = true;
        for (int i = 0; i < EqualizerBands.Count; i++)
        {
            EqualizerBands[i].Gain = i < gains.Length ? gains[i] : 0f;
        }

        _applyingPreset = false;
        SetEqualizerPresetName(settings.EqualizerPreset ?? EqualizerPresets.Custom);

        // 名前を付けたプレイリスト。前の版の設定（1つだけ）は「プレイリスト 1」として読む。名前が空・重なるものは捨てる
        foreach (NamedPlaylist saved in settings.Playlists ?? new List<NamedPlaylist>())
        {
            if (!string.IsNullOrWhiteSpace(saved.Name) && FindPlaylist(saved.Name) is null)
            {
                _playlists.Add(new NamedPlaylist { Name = saved.Name.Trim(), Paths = saved.Paths ?? new List<string>() });
            }
        }

        if (_playlists.Count == 0)
        {
            _playlists.Add(new NamedPlaylist { Name = "プレイリスト 1", Paths = settings.Playlist ?? new List<string>() });
        }

        foreach (NamedPlaylist playlist in _playlists)
        {
            PlaylistNames.Add(playlist.Name);
        }

        ShowPlaylist((settings.CurrentPlaylist is null ? null : FindPlaylist(settings.CurrentPlaylist)) ?? _playlists[0]);
        DeletePlaylistCommand.RaiseCanExecuteChanged();
        Shuffle = settings.Shuffle;
        ApplyVolume();
    }
}
