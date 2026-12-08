using MusicSoftware.Audio.Effects;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels.Mixer;

/// <summary>インサート1つ（名前、オン/オフ、並べ替え、削除、つまみ）。</summary>
public sealed class InsertSlotViewModel : ObservableObject
{
    private readonly MixerViewModel _owner;

    /// <summary>作成する。</summary>
    internal InsertSlotViewModel(MixerViewModel owner, MixerStripViewModel strip, InsertSlot slot)
    {
        _owner = owner;
        Strip = strip;
        Slot = slot;
        IEffect? effect = owner.CreateEffect(slot.TypeId);
        Parameters = effect is null
            ? Array.Empty<InsertParameterViewModel>()
            : effect.Parameters.Select(p => new InsertParameterViewModel(this, p.Key, p.Name, p.Min, p.Max, p.Default, p.Unit, p.Labels)).ToArray();
        IsAvailable = effect is not null;
        MoveUpCommand = new RelayCommand(() => Move(-1), () => Position > 0);
        MoveDownCommand = new RelayCommand(() => Move(1), () => Position >= 0 && Position < List.Count - 1);
        RemoveCommand = new RelayCommand(Remove);
        SelectCommand = new RelayCommand(() => _owner.SelectedInsert = this);
    }

    /// <summary>挿している帯</summary>
    public MixerStripViewModel Strip { get; }

    /// <summary>設定</summary>
    public InsertSlot Slot { get; }

    /// <summary>表示名</summary>
    public string Name => IsAvailable ? _owner.EffectName(Slot.TypeId) : $"{Slot.TypeId}（使えません）";

    /// <summary>このソフトで使える種類か（新しい版で作った曲などで知らない種類なら false。音は素通し）</summary>
    public bool IsAvailable { get; }

    /// <summary>調整欄の見出し（「1 ピアノ ／ 2. リバーブ」）</summary>
    public string Header => $"{Strip.Title} ／ {Position + 1}. {Name}";

    /// <summary>有効か</summary>
    public bool Enabled
    {
        get => Slot.Enabled;
        set
        {
            if (Slot.Enabled != value)
            {
                InsertSlot slot = Slot;
                slot.Enabled = value;
                OnPropertyChanged();
                _owner.RecordChange(value ? "エフェクトをオン" : "エフェクトをオフ", !value, value, x => slot.Enabled = x);
            }
        }
    }

    /// <summary>つまみ</summary>
    public IReadOnlyList<InsertParameterViewModel> Parameters { get; }

    /// <summary>上へ（先にかける）</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>下へ（後にかける）</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>外す</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>調整欄に出す</summary>
    public RelayCommand SelectCommand { get; }

    /// <summary>並びの中の位置（0から。外れていれば -1）</summary>
    public int Position => List.IndexOf(Slot);

    private List<InsertSlot> List => Strip.InsertList!;

    /// <summary>表示を更新する。</summary>
    public void Refresh()
    {
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
        foreach (InsertParameterViewModel p in Parameters)
        {
            p.Refresh();
        }

        OnPropertyChanged(string.Empty);
    }

    /// <summary>
    /// つまみの値が変わった。履歴に積み（同じつまみを続けて動かせば1つにまとまる）、
    /// トラックのインサートならオートメーションの記録にも知らせる。
    /// </summary>
    internal void ParameterChanged(InsertParameterViewModel parameter, float before)
    {
        InsertSlot slot = Slot;
        string key = parameter.Key;
        _owner.RecordChange($"{Name}：{parameter.Name}の変更", before, (float)parameter.Value, x => slot.Parameters[key] = x, (slot, key));
        if (Strip.Track is { } track)
        {
            double normalized = parameter.Max > parameter.Min ? (parameter.Value - parameter.Min) / (parameter.Max - parameter.Min) : 0;
            _owner.NotifyKnob(track, MixerParameterIds.Insert(Position, parameter.Key), normalized);
        }
    }

    private void Move(int delta)
    {
        // 動かせるかはコマンドの実行可否で確かめてある
        int from = Position;
        InsertSlot[] before = List.ToArray();
        MixerEditing.MoveInsert(List, from, from + delta);
        Strip.RecordInserts("エフェクトの並べ替え", before);
    }

    private void Remove()
    {
        InsertSlot[] before = List.ToArray();
        if (List.Remove(Slot))
        {
            Strip.RecordInserts("エフェクトの削除", before);
        }
    }
}

/// <summary>インサートのつまみ1つ。</summary>
public sealed class InsertParameterViewModel : ObservableObject
{
    private readonly InsertSlotViewModel _insert;

    /// <summary>作成する。</summary>
    internal InsertParameterViewModel(InsertSlotViewModel insert, string key, string name, float min, float max, float defaultValue, string unit, IReadOnlyList<string>? labels)
    {
        Labels = labels;
        _insert = insert;
        Key = key;
        Name = name;
        Min = min;
        Max = max;
        Default = defaultValue;
        Unit = unit;
    }

    /// <summary>保存用のキー</summary>
    public string Key { get; }

    /// <summary>表示名</summary>
    public string Name { get; }

    /// <summary>最小値</summary>
    public float Min { get; }

    /// <summary>最大値</summary>
    public float Max { get; }

    /// <summary>初期値</summary>
    public float Default { get; }

    /// <summary>単位</summary>
    public string Unit { get; }

    /// <summary>選択肢の名前（null なら連続値。選択肢があるときの値は添字）</summary>
    public IReadOnlyList<string>? Labels { get; }

    /// <summary>値（保存されていなければ初期値）</summary>
    public double Value
    {
        get => _insert.Slot.Parameters.TryGetValue(Key, out float v) ? v : Default;
        set
        {
            float v = float.IsNaN((float)value) ? Default : Math.Clamp((float)value, Min, Max);
            if (Labels is not null)
            {
                v = MathF.Round(v, MidpointRounding.AwayFromZero);
            }

            if (Math.Abs(Value - v) <= 1e-6)
            {
                return;
            }

            float before = (float)Value;
            _insert.Slot.Parameters[Key] = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ValueText));
            _insert.ParameterChanged(this, before);
        }
    }

    /// <summary>値の表示（「0.50 ms」など。選択肢があるときはその名前）</summary>
    public string ValueText
    {
        get
        {
            if (Labels is { Count: > 0 } labels)
            {
                return labels[Math.Clamp((int)Math.Round(Value, MidpointRounding.AwayFromZero), 0, labels.Count - 1)];
            }

            return string.IsNullOrEmpty(Unit) ? $"{Value:0.##}" : $"{Value:0.##} {Unit}";
        }
    }

    /// <summary>表示を更新する。</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
