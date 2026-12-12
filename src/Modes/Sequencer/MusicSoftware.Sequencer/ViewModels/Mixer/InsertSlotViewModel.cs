using MusicSoftware.Audio.Effects;
using MusicSoftware.Audio.Plugins;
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
        IsPlugin = slot.TypeId == Vst3Effect.Id;
        IEffect? effect = IsPlugin ? null : owner.CreateEffect(slot.TypeId);
        Parameters = effect is null
            ? Array.Empty<InsertParameterViewModel>()
            : effect.Parameters.Select(p => new InsertParameterViewModel(this, p.Key, p.Name, p.Min, p.Max, p.Default, p.Unit, p.Labels)).ToArray();

        // VST3 のつまみはプラグインの画面で動かす（ここには出さない）
        IsAvailable = IsPlugin ? slot.Plugin is { IsValid: true } && owner.IsVst3Available : effect is not null;
        OpenEditorCommand = new RelayCommand(OpenEditor, () => IsPlugin && IsAvailable);
        MoveUpCommand = new RelayCommand(() => Move(-1), () => Position > 0);
        MoveDownCommand = new RelayCommand(() => Move(1), () => Position >= 0 && Position < List.Count - 1);
        RemoveCommand = new RelayCommand(Remove);
        SelectCommand = new RelayCommand(() => _owner.SelectedInsert = this);
    }

    /// <summary>挿している帯</summary>
    public MixerStripViewModel Strip { get; }

    /// <summary>設定</summary>
    public InsertSlot Slot { get; }

    /// <summary>表示名（VST3 はプラグインの名前）</summary>
    public string Name => (IsPlugin, IsAvailable) switch
    {
        (true, true) => PluginName,
        (true, false) => $"{PluginName}（使えません）",
        (false, true) => _owner.EffectName(Slot.TypeId),
        _ => $"{Slot.TypeId}（使えません）",
    };

    /// <summary>VST3 エフェクトか</summary>
    public bool IsPlugin { get; }

    /// <summary>VST3 エフェクトの状態（読み込めない理由など。問題がない・VST3 でないなら空）</summary>
    public string PluginStatus => IsPlugin && _owner.Plugins is { } plugins ? plugins.StatusOf(Slot) : "";

    /// <summary>VST3 エフェクトの画面を開く</summary>
    public RelayCommand OpenEditorCommand { get; }

    private string PluginName => string.IsNullOrWhiteSpace(Slot.Plugin?.Name) ? "VST3" : Slot.Plugin!.Name;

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

    private void OpenEditor() => _owner.Plugins!.OpenEditor(Slot, Header);

    private void Remove()
    {
        // VST3 は外すと閉じるので、元に戻したときに同じ音になるよう設定を残しておく
        _owner.CapturePluginState(Slot);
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

    /// <summary>つまみで数値を入力できるか（選択肢のパラメーターは名前で表示するため入力しない）</summary>
    public bool AcceptsNumberInput => Labels is not { Count: > 0 };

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
