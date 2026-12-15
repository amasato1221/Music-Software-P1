using System.Collections.ObjectModel;
using MusicSoftware.Audio.Plugins;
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
/// 値の変更は元に戻せる（フェーダー・つまみは同じ値を続けて動かすと1つの操作にまとまる）。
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
        AddPluginInsertCommand = new RelayCommand(p => AddPluginInsert(p as Vst3PluginInfo), p => CanAddInsert && p is Vst3PluginInfo && _owner.IsVst3Available);
        RemoveBusCommand = new RelayCommand(RemoveBus, () => Kind == MixerStripKind.Bus);
    }

    /// <summary>種類</summary>
    public MixerStripKind Kind { get; }

    /// <summary>トラックまたはバスの番号（0から）</summary>
    public int Index { get; }

    /// <summary>名前の帯の色の番号（0 から）。トラックで色を選んでいればその色、ほかは番号の色（Issue #168）</summary>
    public int ColorIndex => _track?.Color ?? Index;

    /// <summary>
    /// 名前の帯の右クリックメニュー（トラックの帯だけ。トラック一覧と同じ並び）。バス・マスター、つながっていないときは空。
    /// </summary>
    public IReadOnlyList<PianoRollMenuItem> BuildTrackMenu() =>
        IsTrack && _owner.TrackMenuProvider is { } provider ? provider(Index) : Array.Empty<PianoRollMenuItem>();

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

            string before = bus.Name;
            bus.Name = name;
            _owner.RecordChange("バス名の変更", before, name, v => bus.Name = v);
            OnPropertyChanged(string.Empty);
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
                    // グループで一緒に動くトラックもまとめて1つの操作にする
                    var members = MixerGroups.Members(Tracks, Index).Select(i => Tracks[i]).ToArray();
                    TrackValue<float>[] before = Capture(members, t => t.Volume);
                    MixerGroups.SetVolume(Tracks, Index, v);
                    _owner.RecordChange("音量の変更", before, Capture(members, t => t.Volume), s => Restore(s, (t, x) => t.Volume = x), (_track, nameof(Volume)));
                    _owner.NotifyKnob(_track!, MixerParameterIds.TrackVolume, v);
                    break;
                case MixerStripKind.Bus:
                    MixerBus bus = _bus!;
                    float busBefore = bus.Volume;
                    bus.Volume = v;
                    _owner.RecordChange("バスの音量の変更", busBefore, v, x => bus.Volume = x, (bus, nameof(Volume)));
                    break;
                default:
                    MixerSettings mixer = _owner.Project.Mixer;
                    float masterBefore = mixer.MasterVolume;
                    mixer.MasterVolume = v;
                    _owner.RecordChange("マスター音量の変更", masterBefore, v, x => mixer.MasterVolume = x, (mixer, nameof(Volume)));
                    break;
            }

            OnPropertyChanged(string.Empty);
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
                // トラック一覧のパンと同じまとめ方（同じトラックのパンを続けて動かせば1つにまとまる）
                SequencerTrack track = _track!;
                float before = track.Pan;
                track.Pan = v;
                _owner.RecordChange("パンの変更", before, v, x => track.Pan = x, (track, nameof(Pan)));
                _owner.NotifyKnob(track, MixerParameterIds.TrackPan, v);
            }
            else
            {
                MixerBus bus = _bus!;
                float before = bus.Pan;
                bus.Pan = v;
                _owner.RecordChange("バスのパンの変更", before, v, x => bus.Pan = x, (bus, nameof(Pan)));
            }

            OnPropertyChanged(string.Empty);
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

            string name = value ? "ミュートをオン" : "ミュートをオフ";
            if (Kind == MixerStripKind.Track)
            {
                var members = MixerGroups.Members(Tracks, Index).Select(i => Tracks[i]).ToArray();
                TrackValue<bool>[] before = Capture(members, t => t.Mute);
                MixerGroups.SetMute(Tracks, Index, value);
                _owner.RecordChange(name, before, Capture(members, t => t.Mute), s => Restore(s, (t, x) => t.Mute = x));
            }
            else
            {
                MixerBus bus = _bus!;
                bus.Mute = value;
                _owner.RecordChange(name, !value, value, x => bus.Mute = x);
            }

            OnPropertyChanged(string.Empty);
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

            var members = MixerGroups.Members(Tracks, Index).Select(i => Tracks[i]).ToArray();
            TrackValue<bool>[] before = Capture(members, t => t.Solo);
            MixerGroups.SetSolo(Tracks, Index, value);
            _owner.RecordChange(value ? "ソロをオン" : "ソロをオフ", before, Capture(members, t => t.Solo), s => Restore(s, (t, x) => t.Solo = x));
            OnPropertyChanged(string.Empty);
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

            SequencerTrack track = _track!;
            int before = track.Group;
            track.Group = g;
            _owner.RecordChange("グループの変更", before, g, x => track.Group = x);
            OnPropertyChanged(string.Empty);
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

    /// <summary>VST3 エフェクトを追加する（引数は <see cref="Vst3PluginInfo"/>）</summary>
    public RelayCommand AddPluginInsertCommand { get; }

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
        AddPluginInsertCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>メーターに新しいピークを入れる。</summary>
    internal void SetMeter(float peak) => Meter = MixerViewModel.NextMeter(_meter, peak);

    /// <summary>
    /// インサートの並びの変更（追加・削除・並べ替え）を履歴に積む。
    /// 元に戻す・やり直しでは同じインサート（つまみの値を含む）を覚えた順に並べ直す。
    /// </summary>
    internal void RecordInserts(string name, InsertSlot[] before)
    {
        List<InsertSlot> list = InsertList!;
        _owner.RecordEdit(name, before, list.ToArray(), s =>
        {
            list.Clear();
            list.AddRange(s);
        });
    }

    private static TrackValue<T>[] Capture<T>(SequencerTrack[] tracks, Func<SequencerTrack, T> read) =>
        tracks.Select(t => new TrackValue<T>(t, read(t))).ToArray();

    private static void Restore<T>(TrackValue<T>[] values, Action<SequencerTrack, T> write)
    {
        foreach (TrackValue<T> value in values)
        {
            write(value.Track, value.Value);
        }
    }

    private void AddInsert(string? typeId)
    {
        // 追加できるかはコマンドの実行可否で確かめてある
        InsertSlot[] before = InsertList!.ToArray();
        if (MixerEditing.AddInsert(InsertList!, typeId ?? "") is { } slot)
        {
            RecordInserts("エフェクトの追加", before);
            _owner.SelectedInsert = Inserts.FirstOrDefault(i => i.Slot == slot);
        }
    }

    private void AddPluginInsert(Vst3PluginInfo? info)
    {
        // 追加できるか・VST3 を使えるかはコマンドの実行可否で確かめてある
        InsertSlot[] before = InsertList!.ToArray();
        InsertSlot slot = MixerEditing.AddInsert(InsertList!, Vst3Effect.Id)!;
        slot.Plugin = Vst3PluginReference.From(info!);
        RecordInserts($"エフェクトの追加（{info!.Name}）", before);
        _owner.SelectedInsert = Inserts.FirstOrDefault(i => i.Slot == slot);
    }

    private void RemoveBus()
    {
        MixerRouting before = MixerRouting.Capture(_owner.Project);
        if (MixerEditing.RemoveBus(_owner.Project, Buses.IndexOf(_bus!)))
        {
            _owner.RecordEdit("バスの削除", before, MixerRouting.Capture(_owner.Project), r => r.Restore());
        }
    }
}

/// <summary>トラック1本の値（グループで連動した値をまとめて元に戻す用）。</summary>
/// <param name="Track">トラック</param>
/// <param name="Value">値</param>
internal readonly record struct TrackValue<T>(SequencerTrack Track, T Value);
