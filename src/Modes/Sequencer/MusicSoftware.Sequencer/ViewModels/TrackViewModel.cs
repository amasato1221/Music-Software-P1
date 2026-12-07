using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>トラック一覧の1行（名前・ミュート・ソロ・音量・パン）。</summary>
public sealed class TrackViewModel : ObservableObject
{
    private readonly Action<TrackViewModel> _changed;
    private int _number;

    /// <summary>作成する。</summary>
    /// <param name="model">トラック</param>
    /// <param name="number">表示する番号（1から）</param>
    /// <param name="changed">ミュートなどが変わったときに呼ぶ</param>
    public TrackViewModel(SequencerTrack model, int number, Action<TrackViewModel> changed)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _number = number;
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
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
    public string InstrumentPreset => Model.InstrumentPreset ?? "（既定）";

    /// <summary>ドラムトラックか</summary>
    public bool IsDrum => Model.IsDrum;

    /// <summary>ミュート</summary>
    public bool Mute
    {
        get => Model.Mute;
        set => Update(Model.Mute != value, () => Model.Mute = value);
    }

    /// <summary>ソロ</summary>
    public bool Solo
    {
        get => Model.Solo;
        set => Update(Model.Solo != value, () => Model.Solo = value);
    }

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => Model.Volume;
        set => Update(Math.Abs(Model.Volume - value) > 1e-6, () => Model.Volume = (float)Math.Clamp(value, 0, 1));
    }

    /// <summary>パン（0～1）</summary>
    public double Pan
    {
        get => Model.Pan;
        set => Update(Math.Abs(Model.Pan - value) > 1e-6, () => Model.Pan = (float)Math.Clamp(value, 0, 1));
    }

    /// <summary>すべての表示を更新する。</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    private void Update(bool differs, Action apply, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!differs)
        {
            return;
        }

        apply();
        OnPropertyChanged(name);
        _changed(this);
    }
}
