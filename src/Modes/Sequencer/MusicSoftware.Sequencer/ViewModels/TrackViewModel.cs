using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>トラック一覧の1行（名前・ミュート・ソロ・音量・パン）。ミュートなどの変更は元に戻せる。</summary>
public sealed class TrackViewModel : ObservableObject
{
    private readonly UndoHistory _history;
    private int _number;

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
        set => SetProperty(ref _number, value);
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
