using System.Collections.ObjectModel;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels.Mixer;

/// <summary>帯の種類。</summary>
public enum MixerStripKind
{
    /// <summary>トラック</summary>
    Track,

    /// <summary>バス</summary>
    Bus,

    /// <summary>マスター</summary>
    Master,
}

/// <summary>
/// ミキサーの帯1本（トラック・バス・マスター共通）。種類にない項目（マスターのパンなど）は Has～ が false になり、画面に出さない。
/// </summary>
public sealed class MixerStripViewModel : ObservableObject
{
    private readonly MixerViewModel _owner;
    private readonly SequencerTrack? _track;
    private readonly MixerBus? _bus;
    private double _meter;

    /// <summary>作成する。</summary>
    /// <param name="owner">ミキサー</param>
    /// <param name="kind">種類</param>
    /// <param name="index">トラックまたはバスの番号（マスターは 0）</param>
    internal MixerStripViewModel(MixerViewModel owner, MixerStripKind kind, int index)
    {
        _owner = owner;
        Kind = kind;
        Index = index;
        _track = kind == MixerStripKind.Track ? owner.Project.Tracks[index] : null;
        _bus = kind == MixerStripKind.Bus ? owner.Project.Mixer.Buses[index] : null;
        AddInsertCommand = new RelayCommand(p => AddInsert(p as string), _ => CanAddInsert);
        RemoveBusCommand = new RelayCommand(RemoveBus, () => Kind == MixerStripKind.Bus);
    }

    /// <summary>種類</summary>
    public MixerStripKind Kind { get; }

    /// <summary>トラックまたはバスの番号（0から）</summary>
    public int Index { get; }

    /// <summary>トラック（トラックの帯でなければ null）</summary>
    public SequencerTrack? Track => _track;

    /// <summary>バス（バスの帯でなければ null）</summary>
    public MixerBus? Bus => _bus;

    /// <summary>トラックの帯か</summary>
    public bool IsTrack => Kind == MixerStripKind.Track;

    /// <summary>バスの帯か</summary>
    public bool IsBus => Kind == MixerStripKind.Bus;

    /// <summary>マスターの帯か</summary>
    public bool IsMaster => Kind == MixerStripKind.Master;

    /// <summary>パン・ミュート・インサートがあるか（マスター以外）</summary>
    public bool HasChannelControls => Kind != MixerStripKind.Master;

    /// <summary>見出し（「1 ピアノ」「バス 1」「マスター」）</summary>
    public string Title => Kind switch
    {
        MixerStripKind.Track => $"{Index + 1} {_track!.Name}",
        MixerStripKind.Bus => _bus!.Name,
        _ => "マスター",
    };

    /// <summary>バスの名前（バスだけ。空にはできない）</summary>
    public string BusName
    {
        get => _bus?.Name ?? "";
        set
        {
            string name = (value ?? "").Trim();
            if (_bus is not { } bus || name.Length == 0 || bus.Name == name)
            {
                return;
            }

            bus.Name = name;
            Changed();
        }
    }

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => Kind switch
        {
            MixerStripKind.Track => _track!.Volume,
            MixerStripKind.Bus => _bus!.Volume,
            _ => _owner.Project.Mixer.MasterVolume,
        };
        set
        {
            float v = (float)Math.Clamp(value, 0, 1);
            if (Math.Abs(Volume - v) <= 1e-6)
            {
                return;
            }

            switch (Kind)
            {
                case MixerStripKind.Track:
                    MixerGroups.SetVolume(Tracks, Index, v);
                    _owner.NotifyKnob(_track!, MixerParameterIds.TrackVolume, v);
                    break;
                case MixerStripKind.Bus:
                    _bus!.Volume = v;
                    break;
                default:
                    _owner.Project.Mixer.MasterVolume = v;
                    break;
            }

            Changed();
        }
    }

    /// <summary>フェーダーの位置（0～1、dB に比例）</summary>
    public double Fader
    {
        get => MixerMath.VolumeToFader(Volume);
        set => Volume = MixerMath.FaderToVolume(value);
    }

    /// <summary>音量の表示（「-6.0 dB」）</summary>
    public string VolumeText => MixerMath.FormatDb(Volume);

    /// <summary>パン（0～1、マスターは常に中央）</summary>
    public double Pan
    {
        get => Kind switch
        {
            MixerStripKind.Track => _track!.Pan,
            MixerStripKind.Bus => _bus!.Pan,
            _ => 0.5,
        };
        set
        {
            float v = (float)Math.Clamp(value, 0, 1);
            if (Kind == MixerStripKind.Master || Math.Abs(Pan - v) <= 1e-6)
            {
                return;
            }

            if (Kind == MixerStripKind.Track)
            {
                _track!.Pan = v;
                _owner.NotifyKnob(_track, MixerParameterIds.TrackPan, v);
            }
            else
            {
                _bus!.Pan = v;
            }

            Changed();
        }
    }

    /// <summary>パンの表示（「L30」「C」「R100」）</summary>
    public string PanText => MixerMath.FormatPan(Pan);

    /// <summary>ミュート（トラックはグループで連動する。マスターは常に false）</summary>
    public bool Mute
    {
        get => Kind switch
        {
            MixerStripKind.Track => _track!.Mute,
            MixerStripKind.Bus => _bus!.Mute,
            _ => false,
        };
        set
        {
            if (Kind == MixerStripKind.Master || Mute == value)
            {
                return;
            }

            if (Kind == MixerStripKind.Track)
            {
                MixerGroups.SetMute(Tracks, Index, value);
            }
            else
            {
                _bus!.Mute = value;
            }

            Changed();
        }
    }

    /// <summary>ソロ（トラックだけ。グループで連動する）</summary>
    public bool Solo
    {
        get => _track?.Solo ?? false;
        set
        {
            if (Kind != MixerStripKind.Track || Solo == value)
            {
                return;
            }

            MixerGroups.SetSolo(Tracks, Index, value);
            Changed();
        }
    }

    /// <summary>グループ番号（トラックだけ。0=なし）</summary>
    public int Group
    {
        get => _track?.Group ?? 0;
        set
        {
            int g = MixerGroups.ClampGroup(value);
            if (Kind != MixerStripKind.Track || Group == g)
            {
                return;
            }

            _track!.Group = g;
            Changed();
        }
    }

    /// <summary>メーター（0～1）</summary>
    public double Meter
    {
        get => _meter;
        private set => SetProperty(ref _meter, value);
    }

    /// <summary>インサート（上から順）</summary>
    public ObservableCollection<InsertSlotViewModel> Inserts { get; } = new();

    /// <summary>バスへの送り（トラックだけ。バスと同じ順）</summary>
    public ObservableCollection<SendViewModel> Sends { get; } = new();

    /// <summary>インサートを追加できるか（マスター以外で上限未満）</summary>
    public bool CanAddInsert => InsertList is { Count: < InsertSlot.MaxPerChannel };

    /// <summary>インサートを追加する（引数はエフェクトの種類のID）</summary>
    public RelayCommand AddInsertCommand { get; }

    /// <summary>バスを削除する（バスだけ）</summary>
    public RelayCommand RemoveBusCommand { get; }

    /// <summary>この帯のインサートの一覧（マスターは null）</summary>
    internal List<InsertSlot>? InsertList => Kind switch
    {
        MixerStripKind.Track => _track!.Inserts,
        MixerStripKind.Bus => _bus!.Inserts,
        _ => null,
    };

    private List<SequencerTrack> Tracks => _owner.Project.Tracks;


    private List<MixerBus> Buses => _owner.Project.Mixer.Buses;

    /// <summary>表示をデータに合わせる。</summary>
    public void Refresh()
    {
        List<InsertSlot> inserts = InsertList ?? new List<InsertSlot>();
        if (!Inserts.Select(i => i.Slot).SequenceEqual(inserts))
        {
            // 並べ替えでは同じ設定の表示を使い回す（調整欄に出しているものが入れ替わらないように）
            var old = Inserts.ToDictionary(i => i.Slot);
            Inserts.Clear();
            foreach (InsertSlot slot in inserts)
            {
                Inserts.Add(old.GetValueOrDefault(slot) ?? new InsertSlotViewModel(_owner, this, slot));
            }
        }

        foreach (InsertSlotViewModel insert in Inserts)
        {
            insert.Refresh();
        }

        int busCount = Kind == MixerStripKind.Track ? Buses.Count : 0;
        if (Sends.Count != busCount)
        {
            Sends.Clear();
            for (int b = 0; b < busCount; b++)
            {
                Sends.Add(new SendViewModel(_owner, this, b));
            }
        }

        foreach (SendViewModel send in Sends)
        {
            send.Refresh();
        }

        AddInsertCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>メーターに新しいピークを入れる。</summary>
    internal void SetMeter(float peak) => Meter = MixerViewModel.NextMeter(_meter, peak);

    /// <summary>値が変わったことを知らせる。</summary>
    internal void Changed() => _owner.NotifyChanged();

    private void AddInsert(string? typeId)
    {
        // 追加できるかはコマンドの実行可否で確かめてある
        if (MixerEditing.AddInsert(InsertList!, typeId ?? "") is { } slot)
        {
            Changed();
            _owner.SelectedInsert = Inserts.FirstOrDefault(i => i.Slot == slot);
        }
    }

    private void RemoveBus()
    {
        if (MixerEditing.RemoveBus(_owner.Project, Buses.IndexOf(_bus!)))
        {
            Changed();
        }
    }
}
