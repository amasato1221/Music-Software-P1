using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels.Mixer;

/// <summary>トラックからバス1本への送り。</summary>
public sealed class SendViewModel : ObservableObject
{
    private readonly MixerViewModel _owner;
    private readonly SequencerTrack _track;

    /// <summary>作成する（トラックの帯だけが持つ）。</summary>
    internal SendViewModel(MixerViewModel owner, MixerStripViewModel strip, int bus)
    {
        _owner = owner;
        _track = strip.Track!;
        BusIndex = bus;
    }

    /// <summary>送り先のバスの番号</summary>
    public int BusIndex { get; }

    /// <summary>送り先のバスの名前</summary>
    public string BusName => BusIndex < _owner.Project.Mixer.Buses.Count ? _owner.Project.Mixer.Buses[BusIndex].Name : "";

    /// <summary>送る量（0～1）</summary>
    public double Level
    {
        get => Send?.Level ?? 0;
        set
        {
            TrackSendsState before = TrackSendsState.Capture(_track);
            if (MixerEditing.SetSendLevel(_track, BusIndex, (float)value))
            {
                // 送りが新しく作られることもあるため、トラックの送り全体を覚えて書き戻す
                OnPropertyChanged();
                OnPropertyChanged(nameof(LevelText));
                _owner.RecordChange("送り量の変更", before, TrackSendsState.Capture(_track), s => s.Restore(), (_track, "Send", BusIndex));
                _owner.NotifyKnob(_track, MixerParameterIds.SendLevel(BusIndex), Level);
            }
        }
    }

    /// <summary>送る量の表示（dB）</summary>
    public string LevelText => MixerMath.FormatDb(Level);

    /// <summary>フェーダーの前から送るか</summary>
    public bool PreFader
    {
        get => Send?.PreFader ?? false;
        set
        {
            TrackSendsState before = TrackSendsState.Capture(_track);
            if (MixerEditing.SetSendPreFader(_track, BusIndex, value))
            {
                OnPropertyChanged();
                _owner.RecordChange(value ? "送りをプリフェーダーに" : "送りをポストフェーダーに", before, TrackSendsState.Capture(_track), s => s.Restore());
            }
        }
    }

    private TrackSend? Send => MixerEditing.FindSend(_track, BusIndex);

    /// <summary>表示を更新する。</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
