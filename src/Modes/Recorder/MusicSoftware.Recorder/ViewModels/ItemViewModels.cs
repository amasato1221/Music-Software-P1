using System.Collections.ObjectModel;
using System.Globalization;
using MusicSoftware.Audio.Effects.Guitar;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Recorder.Library;

namespace MusicSoftware.Recorder.ViewModels;

/// <summary>入力デバイスの選択肢（Id が null は既定のデバイス）。</summary>
/// <param name="Id">デバイスID</param>
/// <param name="Name">表示名</param>
public sealed record InputDeviceOption(string? Id, string Name);

/// <summary>チャンネル数の選択肢。</summary>
/// <param name="Channels">チャンネル数</param>
/// <param name="Name">表示名</param>
public sealed record ChannelOption(int Channels, string Name);

/// <summary>エフェクトのパラメーター1つ分の表示。</summary>
public sealed class EffectParameterViewModel : ObservableObject
{
    private readonly UndoHistory? _history;
    private readonly string _effectName;

    /// <summary>作成する。</summary>
    /// <param name="parameter">パラメーター</param>
    /// <param name="history">値の変更を積む履歴（null なら積まない）</param>
    /// <param name="effectName">履歴に出すエフェクト名</param>
    public EffectParameterViewModel(EffectParameter parameter, UndoHistory? history = null, string effectName = "")
    {
        Parameter = parameter ?? throw new ArgumentNullException(nameof(parameter));
        _history = history;
        _effectName = effectName ?? string.Empty;
    }

    /// <summary>元のパラメーター</summary>
    public EffectParameter Parameter { get; }

    /// <summary>表示名</summary>
    public string Name => Parameter.Name;

    /// <summary>最小値</summary>
    public double Min => Parameter.Min;

    /// <summary>最大値</summary>
    public double Max => Parameter.Max;

    /// <summary>初期値</summary>
    public double Default => Parameter.Default;

    /// <summary>値（つまみと双方向に結びつける）</summary>
    public double Value
    {
        get => Parameter.Value;
        set
        {
            float old = Parameter.Value;
            Parameter.Value = (float)value;
            if (old != Parameter.Value)
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(ValueText));

                // つまみのドラッグで続けて変えた値は1つの操作にまとめる（元に戻すときはパラメーターへ直接書き戻す）
                EffectParameter parameter = Parameter;
                _history?.RecordChange($"{_effectName} {Name}の変更".TrimStart(), old, Parameter.Value, v => parameter.Value = v, parameter);
            }
        }
    }

    /// <summary>値の表示を更新する（元に戻したときなど）。</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(ValueText));
    }

    /// <summary>つまみで数値を入力できるか（選択肢のパラメーターは名前で表示するため入力しない）</summary>
    public bool AcceptsNumberInput => Parameter.Labels is not { Count: > 0 };

    /// <summary>ホイール1回で動く量（範囲に対する割合）。選択肢があるときは1つ分、ないときは 10%。</summary>
    public double SmallChange => Parameter.Labels is { Count: > 1 } labels ? 1.0 / (labels.Count - 1) : 0.1;

    /// <summary>値の表示（例「350 ms」「1.5 秒」。選択肢があるときはその名前）</summary>
    public string ValueText
    {
        get
        {
            if (Parameter.Label is { } label)
            {
                return label;
            }

            float v = Parameter.Value;
            string number = Math.Abs(v) >= 10 || v == MathF.Round(v)
                ? v.ToString("0", CultureInfo.InvariantCulture)
                : v.ToString("0.0", CultureInfo.InvariantCulture);
            return Parameter.Unit.Length == 0 ? number : $"{number} {Parameter.Unit}";
        }
    }
}

/// <summary>エフェクト1つ分の表示。</summary>
public sealed class EffectViewModel : ObservableObject
{
    private readonly UndoHistory? _history;

    /// <summary>作成する。</summary>
    /// <param name="effect">エフェクト</param>
    /// <param name="history">ON/OFF・つまみの変更を積む履歴（null なら積まない）</param>
    public EffectViewModel(IEffect effect, UndoHistory? history = null)
    {
        Effect = effect ?? throw new ArgumentNullException(nameof(effect));
        _history = history;
        Parameters = effect.Parameters.Select(p => new EffectParameterViewModel(p, history, effect.Name)).ToList();
        Branches = effect is PedalboardEffect board
            ? board.Branches.Select(b => new PedalBranchViewModel(b)).ToList()
            : Array.Empty<PedalBranchViewModel>();
    }

    /// <summary>元のエフェクト</summary>
    public IEffect Effect { get; }

    /// <summary>表示名</summary>
    public string Name => Effect.Name;

    /// <summary>ON/OFF</summary>
    public bool Enabled
    {
        get => Effect.Enabled;
        set
        {
            if (Effect.Enabled != value)
            {
                Effect.Enabled = value;
                OnPropertyChanged();
                IEffect effect = Effect;
                _history?.RecordChange($"{Name}を{(value ? "オン" : "オフ")}", !value, value, v => effect.Enabled = v);
            }
        }
    }

    /// <summary>パラメーター</summary>
    public IReadOnlyList<EffectParameterViewModel> Parameters { get; }

    /// <summary>ON/OFF とつまみの表示を更新する（元に戻したときなど）。</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Enabled));
        foreach (EffectParameterViewModel parameter in Parameters)
        {
            parameter.Refresh();
        }
    }

    /// <summary>ペダルボードの系統（A, B）。ペダルボード以外は空。</summary>
    public IReadOnlyList<PedalBranchViewModel> Branches { get; }

    /// <summary>ペダルボードかどうか（系統の編集欄を出す）</summary>
    public bool IsPedalboard => Branches.Count > 0;

    /// <summary>表示を作り直すときに呼ぶ。系統の変更通知の受け取りをやめる。</summary>
    public void Detach()
    {
        foreach (PedalBranchViewModel branch in Branches)
        {
            branch.Detach();
        }
    }

    /// <summary>VST3 プラグインか（「プラグイン画面」ボタンを出す）</summary>
    public bool IsPlugin => Effect is Vst3Effect;

    /// <summary>プラグインの問題の表示（問題がなければ空）</summary>
    public string StatusText => (Effect as Vst3Effect)?.LastError ?? "";

    /// <summary>問題の表示があるか</summary>
    public bool HasStatus => StatusText.Length > 0;

    /// <summary>プラグインの問題の表示を更新する（読み込んだあとに呼ぶ）。</summary>
    public void RefreshStatus()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasStatus));
    }
}

/// <summary>ペダルボードの系統1つ分の表示（ペダルの追加・並べ替え・削除）。</summary>
public sealed class PedalBranchViewModel : ObservableObject
{
    private EffectTypeInfo? _selectedPedalType;

    /// <summary>作成する。</summary>
    public PedalBranchViewModel(PedalBranch branch)
    {
        Branch = branch ?? throw new ArgumentNullException(nameof(branch));
        AddPedalCommand = new RelayCommand(AddPedal, () => _selectedPedalType is not null);
        Branch.Changed += OnBranchChanged;
        Rebuild();
    }

    /// <summary>元の系統</summary>
    public PedalBranch Branch { get; }

    /// <summary>見出し（例「系統 A」）</summary>
    public string Title => "系統 " + Branch.Name;

    /// <summary>並び順のペダル</summary>
    public ObservableCollection<PedalViewModel> Pedals { get; } = new();

    /// <summary>追加できるペダルの種類</summary>
    public IReadOnlyList<EffectTypeInfo> PedalTypes => PedalboardEffect.PedalTypes;

    /// <summary>追加するペダルの種類</summary>
    public EffectTypeInfo? SelectedPedalType
    {
        get => _selectedPedalType;
        set
        {
            if (SetProperty(ref _selectedPedalType, value))
            {
                AddPedalCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>選んだ種類のペダルを末尾に追加</summary>
    public RelayCommand AddPedalCommand { get; }

    /// <summary>系統の変更通知の受け取りをやめる（中のペダルの表示も）。</summary>
    public void Detach()
    {
        Branch.Changed -= OnBranchChanged;
    }

    private void OnBranchChanged(object? sender, EventArgs e) => Rebuild();

    private void AddPedal() => Branch.Add(EffectFactory.Create(_selectedPedalType!.TypeId));

    private void Rebuild()
    {
        Pedals.Clear();
        IReadOnlyList<IEffect> pedals = Branch.Pedals;
        for (int i = 0; i < pedals.Count; i++)
        {
            Pedals.Add(new PedalViewModel(Branch, pedals[i], i, pedals.Count));
        }
    }
}

/// <summary>ペダル1つ分の表示（つまみは EffectViewModel、並べ替え・削除はこちら）。</summary>
public sealed class PedalViewModel
{
    /// <summary>作成する。</summary>
    /// <param name="branch">入っている系統</param>
    /// <param name="pedal">ペダル</param>
    /// <param name="index">並びの位置</param>
    /// <param name="count">系統のペダルの数</param>
    public PedalViewModel(PedalBranch branch, IEffect pedal, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(branch);
        Effect = new EffectViewModel(pedal);
        MoveUpCommand = new RelayCommand(() => branch.Move(index, index - 1), () => index > 0);
        MoveDownCommand = new RelayCommand(() => branch.Move(index, index + 1), () => index < count - 1);
        RemoveCommand = new RelayCommand(() => branch.Remove(pedal));
    }

    /// <summary>ペダルの表示（名前・ON/OFF・つまみ）</summary>
    public EffectViewModel Effect { get; }

    /// <summary>前（入力側）へ</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>後ろ（出力側）へ</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>取り外す</summary>
    public RelayCommand RemoveCommand { get; }
}

/// <summary>録音一覧の1行の表示。</summary>
public sealed class RecordingItemViewModel
{
    /// <summary>作成する。</summary>
    /// <param name="info">録音の情報</param>
    /// <param name="hasClip">録音中に音が割れたか</param>
    public RecordingItemViewModel(RecordingInfo info, bool hasClip = false)
    {
        Info = info ?? throw new ArgumentNullException(nameof(info));
        HasClip = hasClip;
    }

    /// <summary>録音中に音が割れたか</summary>
    public bool HasClip { get; }

    /// <summary>「割れ」の列の表示（割れたときだけ「割れあり」）</summary>
    public string ClipText => HasClip ? "割れあり" : "";

    /// <summary>元の情報</summary>
    public RecordingInfo Info { get; }

    /// <summary>パス</summary>
    public string FilePath => Info.FilePath;

    /// <summary>ファイル名</summary>
    public string FileName => Info.FileName;

    /// <summary>WAV かどうか（MP3 変換の対象）</summary>
    public bool IsWav => string.Equals(Path.GetExtension(Info.FilePath), ".wav", StringComparison.OrdinalIgnoreCase);

    /// <summary>長さの表示（例「1:23」、1時間以上は「1:02:03」、不明は「--:--」）</summary>
    public string DurationText => Info.Duration is TimeSpan d ? FormatDuration(d) : "--:--";

    /// <summary>大きさの表示（KB / MB）</summary>
    public string SizeText => Info.SizeBytes >= 1024 * 1024
        ? (Info.SizeBytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
        : (Info.SizeBytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";

    /// <summary>更新日時の表示</summary>
    public string ModifiedText => Info.Modified.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>長さを「分:秒」（1時間以上は「時:分:秒」）にする。</summary>
    public static string FormatDuration(TimeSpan d) => d.TotalHours >= 1
        ? $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}"
        : $"{d.Minutes}:{d.Seconds:00}";
}
