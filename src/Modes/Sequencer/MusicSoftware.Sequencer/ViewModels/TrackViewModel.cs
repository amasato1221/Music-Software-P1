using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>トラック一覧の1行（名前・ミュート・ソロ・音量・パン）。ミュートなどの変更は元に戻せる。</summary>
public sealed class TrackViewModel : ObservableObject
{
    private readonly UndoHistory _history;
    private int _number;
    private bool _isArmed;
    private bool _isRenaming;
    private string _editName = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="model">トラック</param>
    /// <param name="number">表示する番号（1から）</param>
    /// <param name="history">ミュートなどの変更を積む履歴</param>
    public TrackViewModel(SequencerTrack model, int number, UndoHistory history)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _number = number;
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    /// <summary>トラック</summary>
    public SequencerTrack Model { get; }

    /// <summary>番号（1から）</summary>
    public int Number
    {
        get => _number;
        set
        {
            if (SetProperty(ref _number, value))
            {
                OnPropertyChanged(nameof(ColorIndex));
                OnPropertyChanged(nameof(ColorNumber));
            }
        }
    }

    /// <summary>色の番号（0 から）。色を選んでいなければ並び順の色（Issue #168）</summary>
    public int ColorIndex => Model.Color ?? (_number - 1);

    /// <summary>色の番号（1 から。番号の帯の色の変換に渡す）</summary>
    public int ColorNumber => ColorIndex + 1;

    /// <summary>その場で名前を変えている途中か（一覧の名前を入力欄にする）</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        private set => SetProperty(ref _isRenaming, value);
    }

    /// <summary>その場の名前の変更で入力中の文字</summary>
    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value ?? string.Empty);
    }

    /// <summary>名前</summary>
    public string Name => Model.Name;

    /// <summary>音色</summary>
    public string InstrumentPreset => Model.IsAudio ? AudioTracks.SilentSynthesizer.Label : Model.InstrumentPreset ?? "（既定）";

    /// <summary>音声トラックか（トラック一覧に印を出す）</summary>
    public bool IsAudio => Model.IsAudio;

    /// <summary>VST3 の楽器で鳴らすか（トラック一覧に「楽器の画面」ボタンを出す）</summary>
    public bool UsesVst3 => Model.InstrumentPlugin is { IsValid: true };

    /// <summary>ドラムトラックか</summary>
    public bool IsDrum => Model.IsDrum;

    /// <summary>ミュート</summary>
    public bool Mute
    {
        get => Model.Mute;
        set => Update(value ? "ミュートをオン" : "ミュートをオフ", Model.Mute, value, v => Model.Mute = v, merge: false);
    }

    /// <summary>ソロ</summary>
    public bool Solo
    {
        get => Model.Solo;
        set => Update(value ? "ソロをオン" : "ソロをオフ", Model.Solo, value, v => Model.Solo = v, merge: false);
    }

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => Model.Volume;
        set => Update("音量の変更", Model.Volume, (float)Math.Clamp(value, 0, 1), v => Model.Volume = v);
    }

    /// <summary>パン（0～1）</summary>
    public double Pan
    {
        get => Model.Pan;
        set => Update("パンの変更", Model.Pan, (float)Math.Clamp(value, 0, 1), v => Model.Pan = v);
    }

    /// <summary>
    /// 「録音待ち」の切り替えを頼まれたときに呼ぶ処理（シーケンサーがつなぐ）。
    /// 実際の状態は呼ばれた側が <see cref="SetArmed"/> で決める（音声トラック以外・録音中は変わらない）。
    /// </summary>
    public Action<TrackViewModel, bool>? ArmRequested { get; set; }

    /// <summary>録音待ちか（⏺ 録音でこの音声トラックへ入力の音を録る）。元に戻すの対象にはしない</summary>
    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (value != _isArmed)
            {
                ArmRequested?.Invoke(this, value);
            }

            // 頼んだとおりにならなかったときも、ボタンの表示を今の状態に戻す
            OnPropertyChanged();
        }
    }

    /// <summary>録音待ちの状態を決める（シーケンサーから呼ぶ）。</summary>
    public void SetArmed(bool armed) => SetProperty(ref _isArmed, armed, nameof(IsArmed));

    /// <summary>その場の名前の変更を始める（入力欄に今の名前を入れる）。決めるのはシーケンサーの <c>CommitRenameTrack</c>。</summary>
    public void BeginRename()
    {
        EditName = Model.Name;
        IsRenaming = true;
    }

    /// <summary>その場の名前の変更をやめる（名前は変えない）。</summary>
    public void CancelRename() => IsRenaming = false;

    /// <summary>すべての表示を更新する。</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    /// <summary>
    /// 値を反映して履歴に積む。<paramref name="merge"/> が true なら、同じトラックの同じ値を続けて変えた場合（フェーダーのドラッグ）は1つの操作にまとめる。
    /// 元に戻すときはトラック（Model）へ直接書き戻す（行の表示はシーケンサーが作り直す）。
    /// </summary>
    private void Update<T>(string operation, T before, T after, Action<T> apply, bool merge = true, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(before, after))
        {
            return;
        }

        apply(after);
        OnPropertyChanged(name);
        _history.RecordChange(operation, before, after, apply, merge ? (Model, name) : null);
    }
}
