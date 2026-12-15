using System.Collections.ObjectModel;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Music;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.Input;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.Recording;
using NAudio.Wave;

namespace MusicSoftware.Sampler.ViewModels;

/// <summary>サンプラーの画面のロジック。</summary>
public sealed class SamplerViewModel : ObservableObject
{
    /// <summary>波形の区間の数</summary>
    public const int PeakCount = 800;

    /// <summary>ピッチベンドの幅（半音）</summary>
    public const float BendRange = 2f;

    private readonly SamplerEngine _engine;
    private readonly KitRepository _kits;
    private readonly ISampleFileDecoder _decoder;
    private readonly IDialogService _dialogs;
    private readonly IStatusReporter _status;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAudioInput _input;
    private readonly SamplerKeyMapper _mapper = new();
    private readonly SampleRecorder _recorder = new();
    private readonly KitPad[] _pads = Enumerable.Repeat(KitPad.Empty, SamplerEngine.PadCount).ToArray();
    private readonly HashSet<int> _pressed = new();
    private int _selectedPadIndex;
    private float[] _peaks = Array.Empty<float>();
    private string _kitName = string.Empty;
    private string? _currentKitName;
    private string? _selectedKitName;
    private bool _isDirty;
    private bool _isRecording;
    private string _recordingTime = string.Empty;
    private int _lastPostedTenths = -1;
    private IReadOnlyCollection<int> _pressedNotes = Array.Empty<int>();

    /// <summary>作成する。</summary>
    public SamplerViewModel(
        SamplerEngine engine,
        KitRepository kits,
        ISampleFileDecoder decoder,
        IDialogService dialogs,
        IStatusReporter status,
        IUiDispatcher dispatcher,
        IAudioInput input,
        SamplerSettings settings)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _kits = kits ?? throw new ArgumentNullException(nameof(kits));
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        settings ??= new SamplerSettings();

        Pads = Enumerable.Range(0, SamplerEngine.PadCount).Select(i => new PadViewModel(i)).ToArray();
        KitNames = new ObservableCollection<string>();

        LoadFileCommand = new RelayCommand(LoadFiles, () => !IsRecording);
        RecordCommand = new RelayCommand(ToggleRecording);
        ClearPadCommand = new RelayCommand(ClearPad, () => SelectedHasSample && !IsRecording);
        SelectPadCommand = new RelayCommand(p => SelectedPadIndex = Convert.ToInt32(p, System.Globalization.CultureInfo.InvariantCulture), _ => true);
        NewKitCommand = new RelayCommand(NewKit, () => !IsRecording);
        SaveKitCommand = new RelayCommand(() => SaveKit(), () => !IsRecording);
        LoadKitCommand = new RelayCommand(LoadSelectedKit, () => SelectedKitName is not null && !IsRecording);
        DeleteKitCommand = new RelayCommand(DeleteSelectedKit, () => SelectedKitName is not null && !IsRecording);
        OctaveUpCommand = new RelayCommand(() => ChangeOctave(1), () => Octave < SamplerKeyMapper.MaxOctave);
        OctaveDownCommand = new RelayCommand(() => ChangeOctave(-1), () => Octave > SamplerKeyMapper.MinOctave);
        ResetRegionCommand = new RelayCommand(ResetRegion, () => SelectedHasSample);

        _mapper.Octave = settings.Octave;
        RefreshKitNames();
        if (settings.LastKit is not null && _kits.Exists(settings.LastKit))
        {
            ApplyKit(settings.LastKit, _kits.Load(settings.LastKit));
        }
        else
        {
            ApplyStyleToEngine();
        }

        SelectedPadIndex = settings.SelectedPad;
        UpdatePadSelection();
        RefreshSelected();
    }

    /// <summary>パッド16個</summary>
    public IReadOnlyList<PadViewModel> Pads { get; }

    /// <summary>保存したキットの名前</summary>
    public ObservableCollection<string> KitNames { get; }

    /// <summary>ファイルを読み込む</summary>
    public RelayCommand LoadFileCommand { get; }

    /// <summary>録音の開始・停止</summary>
    public RelayCommand RecordCommand { get; }

    /// <summary>選択中のパッドを空にする</summary>
    public RelayCommand ClearPadCommand { get; }

    /// <summary>パッドを選ぶ（引数は番号 0～15）</summary>
    public RelayCommand SelectPadCommand { get; }

    /// <summary>新しいキット</summary>
    public RelayCommand NewKitCommand { get; }

    /// <summary>キットを保存</summary>
    public RelayCommand SaveKitCommand { get; }

    /// <summary>一覧で選んだキットを開く</summary>
    public RelayCommand LoadKitCommand { get; }

    /// <summary>一覧で選んだキットを削除</summary>
    public RelayCommand DeleteKitCommand { get; }

    /// <summary>オクターブを上げる</summary>
    public RelayCommand OctaveUpCommand { get; }

    /// <summary>オクターブを下げる</summary>
    public RelayCommand OctaveDownCommand { get; }

    /// <summary>切り出し範囲を全体に戻す</summary>
    public RelayCommand ResetRegionCommand { get; }

    /// <summary>
    /// パッドの変更履歴（音の読み込み・録音・クリア・切り出し範囲・ループ・音の高さ・音量・ゲート・立ち上がり・余韻）。
    /// キットを開く・新しいキットにすると消える。キットのファイル保存・削除、演奏方法・オクターブは積まない。
    /// </summary>
    public UndoHistory History { get; } = new();

    /// <summary>選択中のパッド（0～15。範囲外は丸める）</summary>
    public int SelectedPadIndex
    {
        get => _selectedPadIndex;
        set
        {
            if (SetProperty(ref _selectedPadIndex, Math.Clamp(value, 0, SamplerEngine.PadCount - 1)))
            {
                _engine.KeyboardPad = _selectedPadIndex;
                UpdatePadSelection();
                RefreshSelected();
            }
        }
    }

    /// <summary>選択中のパッドに音があるか</summary>
    public bool SelectedHasSample => _pads[_selectedPadIndex].Buffer is not null;

    /// <summary>選択中のパッドの説明</summary>
    public string SelectedDescription
    {
        get
        {
            KitPad pad = _pads[_selectedPadIndex];
            return pad.Buffer is null
                ? $"パッド {_selectedPadIndex + 1}：空（ファイルを読み込むか録音してください）"
                : $"パッド {_selectedPadIndex + 1}：{pad.Settings.Name}（{pad.Buffer.Duration.TotalSeconds:0.00} 秒）";
        }
    }

    /// <summary>選択中のパッドの波形</summary>
    public float[] Peaks
    {
        get => _peaks;
        private set => SetProperty(ref _peaks, value);
    }

    /// <summary>鳴らし始める位置（0～1）</summary>
    public double RegionStart
    {
        get => Selected.Region.Start;
        set => UpdateRegion(Selected.Region with { Start = value }, "鳴らし始める位置の変更");
    }

    /// <summary>鳴らし終わる位置（0～1）</summary>
    public double RegionEnd
    {
        get => Selected.Region.End;
        set => UpdateRegion(Selected.Region with { End = value }, "鳴らし終わる位置の変更");
    }

    /// <summary>ループの始まり（0～1）</summary>
    public double LoopStart
    {
        get => Selected.Region.LoopStart;
        set => UpdateRegion(Selected.Region with { LoopStart = value }, "ループ開始位置の変更");
    }

    /// <summary>ループの終わり（0～1）</summary>
    public double LoopEnd
    {
        get => Selected.Region.LoopEnd;
        set => UpdateRegion(Selected.Region with { LoopEnd = value }, "ループ終了位置の変更");
    }

    /// <summary>ループするか</summary>
    public bool LoopEnabled
    {
        get => Selected.Region.LoopEnabled;
        set => UpdateRegion(Selected.Region with { LoopEnabled = value }, value ? "ループをオン" : "ループをオフ", merge: false);
    }

    /// <summary>元の音の高さ（0～127）</summary>
    public int RootNote
    {
        get => Selected.RootNote;
        set => UpdateSettings(Selected with { RootNote = value }, "元の音の高さの変更");
    }

    /// <summary>元の音の高さの名前（C4 など）</summary>
    public string RootNoteName => NoteUtil.ToName(RootNote);

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => Selected.Volume;
        set => UpdateSettings(Selected with { Volume = (float)value }, "音量の変更");
    }

    /// <summary>離したら止めるか（false なら最後まで鳴らす）</summary>
    public bool IsGate
    {
        get => Selected.Gate;
        set => UpdateSettings(Selected with { Gate = value }, "鳴らし方の変更", merge: false);
    }

    /// <summary>立ち上がり（ミリ秒）</summary>
    public double AttackMs
    {
        get => Selected.AttackMs;
        set => UpdateSettings(Selected with { AttackMs = value }, "立ち上がりの変更");
    }

    /// <summary>余韻（ミリ秒）</summary>
    public double ReleaseMs
    {
        get => Selected.ReleaseMs;
        set => UpdateSettings(Selected with { ReleaseMs = value }, "余韻の変更");
    }

    /// <summary>鍵盤で弾く（false ならパッドで鳴らす）</summary>
    public bool IsKeyboardStyle
    {
        get => _engine.Style == SamplerPlayStyle.Keyboard;
        set
        {
            if (value == IsKeyboardStyle)
            {
                return;
            }

            ReleaseAll();
            _engine.Style = value ? SamplerPlayStyle.Keyboard : SamplerPlayStyle.Pads;
            ApplyStyleToEngine();
            MarkDirty();
            OnPropertyChanged();
        }
    }

    /// <summary>PC キーボードのオクターブ</summary>
    public int Octave => _mapper.Octave;

    /// <summary>画面の鍵盤の左端（PC キーボードのオクターブの1つ下の C）</summary>
    public int KeyboardLowestNote => Math.Clamp((_mapper.Octave) * 12, 0, 96);

    /// <summary>押されているノート（鍵盤の表示用）</summary>
    public IReadOnlyCollection<int> PressedNotes
    {
        get => _pressedNotes;
        private set => SetProperty(ref _pressedNotes, value);
    }

    /// <summary>キット名の入力欄</summary>
    public string KitName
    {
        get => _kitName;
        set => SetProperty(ref _kitName, value ?? string.Empty);
    }

    /// <summary>開いているキットの名前（未保存なら null）</summary>
    public string? CurrentKitName
    {
        get => _currentKitName;
        private set => SetProperty(ref _currentKitName, value);
    }

    /// <summary>一覧で選んだキット</summary>
    public string? SelectedKitName
    {
        get => _selectedKitName;
        set
        {
            if (SetProperty(ref _selectedKitName, value))
            {
                LoadKitCommand.RaiseCanExecuteChanged();
                DeleteKitCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>保存していない変更があるか</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set => SetProperty(ref _isDirty, value);
    }

    /// <summary>録音中か</summary>
    public bool IsRecording
    {
        get => _isRecording;
        private set
        {
            // 録音の開始・停止のときだけ変わる（同じ値が入ることはない）
            _isRecording = value;
            OnPropertyChanged();
            RaiseCommandStates();
        }
    }

    /// <summary>録音した長さ（表示用）</summary>
    public string RecordingTime
    {
        get => _recordingTime;
        private set => SetProperty(ref _recordingTime, value);
    }

    /// <summary>今のキット（保存・シーケンサー用）</summary>
    public SamplerKit CurrentKit => new(_pads.ToArray(), _engine.Style, _selectedPadIndex);

    private PadSettings Selected => _pads[_selectedPadIndex].Settings;

    /// <summary>パッドを押した（画面のマウス操作）。そのパッドを選び、元の高さで鳴らす。</summary>
    public void PressPad(int pad)
    {
        SelectedPadIndex = pad;
        PressNote(NoteForPad(pad), 1f);
    }

    /// <summary>パッドを離した（画面のマウス操作）。</summary>
    public void ReleasePad(int pad) => ReleaseNote(NoteForPad(pad));

    /// <summary>ノートを鳴らす（画面の鍵盤・PC キーボード）。</summary>
    public void PressNote(int note, float velocity)
    {
        _engine.NoteOn(note, velocity);
        SetPressed(note, true);
    }

    /// <summary>ノートを止める。</summary>
    public void ReleaseNote(int note)
    {
        _engine.NoteOff(note);
        SetPressed(note, false);
    }

    /// <summary>
    /// PC キーボードの入力を処理する。サンプラーで使ったキーなら true。
    /// パッド・鍵盤のほか、PageUp（Prior）／PageDown（Next）で前／次のキットを開く（Issue #122）。
    /// </summary>
    public bool HandleKey(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!key.Ctrl && !key.Alt && !key.Shift && key.Key is "Prior" or "Next")
        {
            if (key.IsDown && !key.IsRepeat)
            {
                StepKit(key.Key == "Next" ? +1 : -1);
            }

            return true;
        }

        SamplerKeyAction action = _mapper.Handle(key);
        switch (action.Type)
        {
            case SamplerKeyActionType.NoteOn:
                PressNote(action.Note, 0.9f);
                return true;
            case SamplerKeyActionType.NoteOff:
                ReleaseNote(action.Note);
                return true;
            case SamplerKeyActionType.OctaveChanged:
                OnOctaveChanged();
                return true;
            case SamplerKeyActionType.Consumed:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// MIDI キーボードからのメッセージを処理する（MIDI スレッドから呼ばれる）。
    /// 音源へはそのまま渡し、画面の更新は UI スレッドへ回す。チャンネルは問わない。
    /// </summary>
    public void HandleMidi(MidiMessage message)
    {
        switch (message.Type)
        {
            case MidiMessageType.NoteOn:
                _engine.NoteOn(message.Data1, message.Data2 / 127f);
                _dispatcher.Post(() => SetPressed(message.Data1, true));
                break;
            case MidiMessageType.NoteOff:
                _engine.NoteOff(message.Data1);
                _dispatcher.Post(() => SetPressed(message.Data1, false));
                break;
            case MidiMessageType.ControlChange:
                _engine.SetControl(message.Data1, message.Data2 / 127f);
                break;
            case MidiMessageType.PitchBend:
                _engine.SetPitchBend(message.Value14 / 8192f * BendRange);
                break;
            default:
                // プログラムチェンジは使わない
                break;
        }
    }

    /// <summary>押しているキーと鳴っている音をすべて止める（タブ切替時など）。</summary>
    public void ReleaseAll()
    {
        foreach (int note in _mapper.ReleaseAll())
        {
            ReleaseNote(note);
        }

        _engine.AllNotesOff();
        _pressed.Clear();
        PressedNotes = Array.Empty<int>();
        foreach (PadViewModel pad in Pads)
        {
            pad.IsActive = false;
        }
    }

    /// <summary>録音中なら止める（タブ切替時・終了時）。</summary>
    public void StopRecordingIfNeeded()
    {
        if (IsRecording)
        {
            StopRecording(null);
        }
    }

    /// <summary>設定を作る（終了時に保存する）。</summary>
    public SamplerSettings CreateSettings() => new()
    {
        LastKit = CurrentKitName,
        SelectedPad = _selectedPadIndex,
        Octave = _mapper.Octave,
    };

    /// <summary>
    /// 保存していないキットの名前（保存するときの名前＝入力中の名前、空なら開いているキットの名前、それもなければ「無題のキット」）。
    /// 保存していない変更がない・音が1つもないときは null（終了時のまとめての確認に使う）。
    /// </summary>
    public string? UnsavedName
    {
        get
        {
            if (!IsDirty || !_pads.Any(p => p.Buffer is not null))
            {
                return null;
            }

            string typed = KitName.Trim();
            return typed.Length > 0 ? typed : CurrentKitName ?? "無題のキット";
        }
    }

    /// <summary>
    /// 続けてよいか（終了・新規・開くの前）。保存していない音があれば「保存する／保存しない／キャンセル」を聞く。
    /// 「保存する」で保存できた、または「保存しない」なら true。キャンセル・保存できなかった（名前がないなど）ら false。
    /// </summary>
    public bool ConfirmSaveChanges()
    {
        if (UnsavedName is not { } name)
        {
            return true;
        }

        return _dialogs.AskSave("サンプラー", UnsavedChangesPrompt.SingleMessage(name)) switch
        {
            SaveChoice.Save => SaveKit(),
            SaveChoice.DontSave => true,
            _ => false,
        };
    }

    /// <summary>今のキットを、入力中の名前で保存する（終了時のまとめての確認から）。保存できたら true。</summary>
    public bool SaveCurrentKit() => SaveKit();

    /// <summary>録音の入力を受け取る（音声スレッド）。</summary>
    internal void OnInputData(object? sender, AudioInputEventArgs e)
    {
        bool full = _recorder.Append(e.Samples.AsSpan(0, e.Count));
        int tenths = (int)(_recorder.Elapsed.TotalSeconds * 10);
        if (tenths != _lastPostedTenths)
        {
            _lastPostedTenths = tenths;
            _dispatcher.Post(() => RecordingTime = FormatTime(tenths));
        }

        if (full)
        {
            _dispatcher.Post(() => StopRecording($"{SampleBuffer.MaxSeconds} 秒に達したので録音を止めました"));
        }
    }

    /// <summary>入力が止まった（音声スレッド）。</summary>
    internal void OnInputStopped(object? sender, Exception? error)
    {
        if (error is not null)
        {
            _dispatcher.Post(() => StopRecording("録音デバイスが止まりました：" + error.Message));
        }
    }

    private static string FormatTime(int tenths) => $"{tenths / 10}.{tenths % 10} 秒";

    private int NoteForPad(int pad)
    {
        if (_engine.Style == SamplerPlayStyle.Pads)
        {
            return SamplerEngine.NoteOfPad(pad);
        }

        return _pads[pad].Settings.RootNote;
    }

    private void SetPressed(int note, bool pressed)
    {
        bool changed = pressed ? _pressed.Add(note) : _pressed.Remove(note);
        if (!changed)
        {
            return;
        }

        PressedNotes = _pressed.ToArray();
        int pad = _engine.Style == SamplerPlayStyle.Pads ? SamplerEngine.PadOfNote(note) : _selectedPadIndex;
        if (pad >= 0)
        {
            Pads[pad].IsActive = _engine.Style == SamplerPlayStyle.Pads ? pressed : _pressed.Count > 0;
        }
    }

    private void ChangeOctave(int delta)
    {
        _mapper.Octave += delta;
        OnOctaveChanged();
    }

    private void OnOctaveChanged()
    {
        OnPropertyChanged(nameof(Octave));
        OnPropertyChanged(nameof(KeyboardLowestNote));
        OctaveUpCommand.RaiseCanExecuteChanged();
        OctaveDownCommand.RaiseCanExecuteChanged();
    }

    private void ApplyStyleToEngine()
    {
        _mapper.Style = _engine.Style;
        _engine.KeyboardPad = _selectedPadIndex;
    }

    private void UpdateRegion(SampleRegion region, string operation, bool merge = true, [System.Runtime.CompilerServices.CallerMemberName] string? property = null) =>
        UpdateSettings(Selected with { Region = region }, operation, merge, property);

    private void UpdateSettings(PadSettings settings, string operation, bool merge = true, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        PadSettings normalized = settings.Normalize();
        if (normalized == Selected)
        {
            RaiseSettingProperties();
            return;
        }

        // スライダーのドラッグで続けて変えた同じ値は1つの操作にまとめる
        int index = _selectedPadIndex;
        ChangePad(operation, index, _pads[index] with { Settings = normalized }, refreshWaveform: false, merge ? (this, index, property) : null);
        RaiseSettingProperties();
    }

    private void ResetRegion() => UpdateRegion(SampleRegion.Full with { LoopEnabled = Selected.Region.LoopEnabled }, "切り出し範囲を全体に戻す", merge: false);

    /// <summary>
    /// パッドの中身を変えて履歴に積む。呼び出し側で「変わる」ことを確かめてから呼ぶ
    /// （設定は同じ値なら UpdateSettings で止め、クリアは音のあるパッドでだけ実行でき、読み込み・録音は必ず新しい音になる）。
    /// </summary>
    private void ChangePad(string operation, int index, KitPad after, bool refreshWaveform, object? mergeKey = null)
    {
        KitPad before = _pads[index];
        SetPadContent(index, after, refreshWaveform);
        MarkDirty();
        History.Record(new ValueChangeCommand<KitPad>($"パッド {index + 1}：{operation}", p => ApplyPad(index, p), before, after, mergeKey));
    }

    /// <summary>元に戻す・やり直しでパッドの中身を戻す。変わったパッドを選んで見えるようにする。</summary>
    private void ApplyPad(int index, KitPad pad)
    {
        SetPadContent(index, pad, refreshWaveform: false);
        MarkDirty();
        if (index == _selectedPadIndex)
        {
            RefreshSelected();
        }
        else
        {
            SelectedPadIndex = index;
        }
    }

    private void SetPadContent(int index, KitPad pad, bool refreshWaveform)
    {
        _pads[index] = pad;
        _engine.SetPad(index, pad.ToSound());
        Pads[index].Update(pad.Settings.Name, pad.Buffer?.Duration);
        if (index == _selectedPadIndex && refreshWaveform)
        {
            RefreshSelected();
        }
    }

    private void RefreshSelected()
    {
        Peaks = _pads[_selectedPadIndex].Buffer?.BuildPeaks(PeakCount) ?? Array.Empty<float>();
        OnPropertyChanged(nameof(SelectedHasSample));
        OnPropertyChanged(nameof(SelectedDescription));
        RaiseSettingProperties();
        ClearPadCommand.RaiseCanExecuteChanged();
        ResetRegionCommand.RaiseCanExecuteChanged();
    }

    private void RaiseSettingProperties()
    {
        OnPropertyChanged(nameof(RegionStart));
        OnPropertyChanged(nameof(RegionEnd));
        OnPropertyChanged(nameof(LoopStart));
        OnPropertyChanged(nameof(LoopEnd));
        OnPropertyChanged(nameof(LoopEnabled));
        OnPropertyChanged(nameof(RootNote));
        OnPropertyChanged(nameof(RootNoteName));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(IsGate));
        OnPropertyChanged(nameof(AttackMs));
        OnPropertyChanged(nameof(ReleaseMs));
    }

    private void UpdatePadSelection()
    {
        foreach (PadViewModel pad in Pads)
        {
            pad.IsSelected = pad.Index == _selectedPadIndex;
        }
    }

    private void MarkDirty() => IsDirty = true;

    private void LoadFiles() =>
        LoadFilesIntoPads(_dialogs.OpenFiles("サンプラーに読み込む音声ファイル（複数選ぶと次のパッドへ順に入ります）", _decoder.DialogFilter, true));

    /// <summary>
    /// ドロップされたファイルを受け取る。音声ファイル（フォルダは中の音声ファイル）を選択中のパッドから順に読み込む。
    /// 音声ファイルがなければステータスバーで知らせる。
    /// </summary>
    /// <returns>読み込む音声ファイルがあったら true</returns>
    public bool DropFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Core.FileOpen.DroppedFileSet set = Core.FileOpen.DroppedFiles.Split(paths);
        if (set.Audio.Count == 0)
        {
            _status.Report(Core.FileOpen.DroppedFileSet.UnsupportedMessage(set));
            return false;
        }

        LoadFilesIntoPads(set.Audio);
        return true;
    }

    /// <summary>
    /// 音声ファイルを選択中のパッドから順に読み込む（ファイル選択・スマホからの取り込みで使う）。
    /// 録音中は読み込まない。
    /// </summary>
    /// <param name="files">読み込むファイル</param>
    public void LoadFilesIntoPads(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (IsRecording)
        {
            _status.ReportWarning("録音中のため、サンプラーに読み込めませんでした");
            return;
        }

        int index = _selectedPadIndex;
        int loaded = 0;

        // 複数のファイルを一度に読み込んだ場合も、1回の「元に戻す」でまとめて戻す
        using IDisposable group = History.BeginGroup("音の読み込み");
        foreach (string path in files)
        {
            if (index >= SamplerEngine.PadCount)
            {
                _status.ReportWarning("パッドが足りないため、残りのファイルは読み込みませんでした");
                break;
            }

            try
            {
                SampleBuffer buffer = _decoder.Decode(path);
                AssignBuffer(index, buffer, Path.GetFileNameWithoutExtension(path));
                index++;
                loaded++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                _dialogs.ShowError("読み込みエラー", $"「{Path.GetFileName(path)}」を読み込めませんでした。\n{ex.Message}");
            }
        }

        if (loaded > 0)
        {
            _status.Report($"{loaded} 個の音を読み込みました");
        }
    }

    private void AssignBuffer(int index, SampleBuffer buffer, string name)
    {
        // 元の設定（音の高さ・音量など）は残し、切り出し範囲だけ全体に戻す
        PadSettings settings = _pads[index].Settings with { Name = name, Region = SampleRegion.Full };
        ChangePad($"「{name}」を入れる", index, new KitPad(buffer, settings), refreshWaveform: true);
        if (buffer.IsTruncated)
        {
            _status.Report($"「{name}」は {SampleBuffer.MaxSeconds} 秒を超えた部分を切りました");
        }
    }

    private void ClearPad() => ChangePad("クリア", _selectedPadIndex, KitPad.Empty, refreshWaveform: true);

    private void ToggleRecording()
    {
        if (IsRecording)
        {
            StopRecording(null);
            return;
        }

        if (_input.IsRunning)
        {
            _status.Report("録音デバイスはほかのモード（録音・エフェクト）で使用中です。止めてから録音してください");
            return;
        }

        _input.DataAvailable += OnInputData;
        _input.Stopped += OnInputStopped;
        try
        {
            _input.Start(null, WaveFormat.CreateIeeeFloatWaveFormat(SampleBuffer.SampleRate, SampleBuffer.Channels));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            Unsubscribe();
            _dialogs.ShowError("録音エラー", "録音を始められませんでした。\n" + ex.Message);
            return;
        }

        WaveFormat format = _input.CurrentFormat ?? WaveFormat.CreateIeeeFloatWaveFormat(SampleBuffer.SampleRate, SampleBuffer.Channels);
        _lastPostedTenths = -1;
        _recorder.Start(format.Channels, format.SampleRate);
        RecordingTime = FormatTime(0);
        IsRecording = true;
        _status.Report($"パッド {_selectedPadIndex + 1} に録音しています（もう一度押すと止まります。最大 {SampleBuffer.MaxSeconds} 秒）");
    }

    private void StopRecording(string? message)
    {
        if (!IsRecording)
        {
            return;
        }

        Unsubscribe();
        try
        {
            _input.Stop();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // 止めるときの失敗は録れた音に影響しないので、表示だけにする
            _status.ReportError("録音デバイスを止めるときにエラーが起きました：" + ex.Message);
        }

        IsRecording = false;
        SampleBuffer? buffer = _recorder.Stop();
        if (buffer is null)
        {
            _status.Report(message ?? "音が録れていませんでした");
            return;
        }

        AssignBuffer(_selectedPadIndex, buffer, "録音");
        _status.Report(message ?? $"パッド {_selectedPadIndex + 1} に録音しました（{buffer.Duration.TotalSeconds:0.0} 秒）");
    }

    private void Unsubscribe()
    {
        _input.DataAvailable -= OnInputData;
        _input.Stopped -= OnInputStopped;
    }

    private void NewKit()
    {
        if (!ConfirmSaveChanges())
        {
            return;
        }

        ApplyKit(null, SamplerKit.Empty);
        KitName = string.Empty;
        _status.Report("新しいキットにしました");
    }

    private bool SaveKit()
    {
        string name = KitName.Trim();
        if (!KitRepository.IsValidName(name))
        {
            _dialogs.ShowError("キットの保存", $"キットの名前を入力してください（{KitRepository.MaxNameLength} 文字まで。\\ / : * ? \" < > | は使えません）。");
            return false;
        }

        bool overwrite = _kits.Exists(name) && !string.Equals(name, CurrentKitName, StringComparison.OrdinalIgnoreCase);
        if (overwrite && !_dialogs.Confirm("キットの保存", $"「{name}」はすでにあります。上書きしますか？"))
        {
            return false;
        }

        if (_kits.Save(name, CurrentKit) != KitSaveResult.Saved)
        {
            _dialogs.ShowError("キットの保存", $"「{name}」を保存できませんでした。ログを確認してください。");
            return false;
        }

        CurrentKitName = name;
        IsDirty = false;
        RefreshKitNames();
        SelectedKitName = name;
        _status.Report($"キット「{name}」を保存しました（シーケンサーの音色にも出ます）");
        return true;
    }

    /// <summary>
    /// 保存したキットの一覧の並びで、前（step=-1）・次（step=+1）のキットを開く。端では反対の端へ回る。
    /// 今開いているキットが一覧にないとき（新しいキットなど）は先頭から数える。
    /// 保存していない変更があれば、開く前に破棄してよいか確認する（<see cref="OpenKit"/>）。
    /// </summary>
    /// <returns>開いた場合 true</returns>
    public bool StepKit(int step)
    {
        int count = KitNames.Count;
        if (count == 0)
        {
            _status.Report("保存したキットがありません");
            return false;
        }

        int current = IndexOfKit(CurrentKitName);   // ないとき（新しいキットで null も）は -1
        int from = current < 0 ? (step > 0 ? -1 : 0) : current;
        string name = KitNames[(((from + step) % count) + count) % count];
        if (!OpenKit(name))
        {
            return false;
        }

        SelectedKitName = name;
        return true;
    }

    // キット名は大文字小文字を区別しない（ファイル名のため）
    private int IndexOfKit(string? name)
    {
        for (int i = 0; i < KitNames.Count; i++)
        {
            if (string.Equals(KitNames[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void LoadSelectedKit()
    {
        // コマンドは一覧で選んでいるときだけ実行できる
        OpenKit(SelectedKitName!);
    }

    /// <summary>
    /// 名前を指定してキットを開く（素材ブラウザからも使う）。録音中・変更を破棄しないとき・読めないときは false。
    /// </summary>
    public bool OpenKit(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (IsRecording)
        {
            _status.Report("録音中はキットを開けません");
            return false;
        }

        if (!ConfirmSaveChanges())
        {
            return false;
        }

        SamplerKit? kit = _kits.Load(name);
        if (kit is null)
        {
            _dialogs.ShowError("キットを開く", $"「{name}」を読み込めませんでした。");
            RefreshKitNames();
            return false;
        }

        ApplyKit(name, kit);
        _status.Report($"キット「{name}」を開きました");
        return true;
    }

    /// <summary>
    /// 音声ファイルを選んでいるパッドへ読み込む（素材ブラウザから使う）。
    /// 録音中・上書きを取りやめたとき・読めないときは false。
    /// </summary>
    public bool LoadFileToSelectedPad(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (IsRecording)
        {
            _status.Report("録音中はパッドへ読み込めません");
            return false;
        }

        int index = _selectedPadIndex;
        if (_pads[index].Buffer is not null
            && !_dialogs.Confirm("サンプラー", $"パッド {index + 1} の音を「{Path.GetFileName(path)}」に置き換えますか？"))
        {
            return false;
        }

        try
        {
            SampleBuffer buffer = _decoder.Decode(path);
            AssignBuffer(index, buffer, Path.GetFileNameWithoutExtension(path));
            _status.Report($"パッド {index + 1} に「{Path.GetFileName(path)}」を読み込みました");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _dialogs.ShowError("読み込みエラー", $"「{Path.GetFileName(path)}」を読み込めませんでした。\n{ex.Message}");
            return false;
        }
    }

    private void DeleteSelectedKit()
    {
        // コマンドは一覧で選んでいるときだけ実行できる
        string name = SelectedKitName!;
        if (!_dialogs.Confirm("キットの削除", $"キット「{name}」を削除しますか？（録音した音も消えます）"))
        {
            return;
        }

        if (!_kits.Delete(name))
        {
            _dialogs.ShowError("キットの削除", $"「{name}」を削除できませんでした。");
            return;
        }

        if (string.Equals(name, CurrentKitName, StringComparison.OrdinalIgnoreCase))
        {
            // 開いているキットを消した場合、音は残して未保存の状態にする
            CurrentKitName = null;
            IsDirty = true;
        }

        RefreshKitNames();
        _status.Report($"キット「{name}」を削除しました");
    }

    private void ApplyKit(string? name, SamplerKit? kit)
    {
        kit ??= SamplerKit.Empty;
        ReleaseAll();
        for (int i = 0; i < SamplerEngine.PadCount; i++)
        {
            // キットは KitRepository.Load か SamplerKit.Empty なので、必ず16個ある
            SetPadContent(i, kit.Pads[i], refreshWaveform: false);
        }

        _engine.Style = kit.Style;
        CurrentKitName = name;
        if (name is not null)
        {
            KitName = name;
        }

        IsDirty = false;

        // 別のキットに入れ替えたので、前のキットの操作は戻せないようにする
        History.Clear();
        _selectedPadIndex = -1;
        SelectedPadIndex = kit.KeyboardPad;
        ApplyStyleToEngine();
        OnPropertyChanged(nameof(IsKeyboardStyle));
    }

    private void RefreshKitNames()
    {
        string? selected = SelectedKitName;
        KitNames.Clear();
        foreach (string name in _kits.ListKits())
        {
            KitNames.Add(name);
        }

        SelectedKitName = selected is not null && KitNames.Contains(selected) ? selected : null;
    }

    private void RaiseCommandStates()
    {
        LoadFileCommand.RaiseCanExecuteChanged();
        ClearPadCommand.RaiseCanExecuteChanged();
        NewKitCommand.RaiseCanExecuteChanged();
        SaveKitCommand.RaiseCanExecuteChanged();
        LoadKitCommand.RaiseCanExecuteChanged();
        DeleteKitCommand.RaiseCanExecuteChanged();
    }
}
