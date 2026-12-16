using System.Globalization;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>ルーラーに出すテンポ・拍子の変化の印（Issue #164）。</summary>
/// <param name="Tick">位置（ティック）</param>
/// <param name="Label">表示する文字（テンポは「♩=90」、拍子は「3/4」）</param>
/// <param name="IsTempo">テンポの印か（false なら拍子の印）</param>
public sealed record TimeMark(long Tick, string Label, bool IsTempo);

/// <summary>
/// 「テンポ・拍子の変化」ダイアログ（D-13）の内容。小節 1 つについて、テンポを変えるか・拍子を変えるかとその値を持つ。
/// 1 小節目は曲の最初のテンポ・拍子なので、変える・変えないは選べない（常に値を持つ）。
/// </summary>
public sealed class TimeChangeDialogViewModel
{
    /// <summary>選べる分母</summary>
    public static readonly IReadOnlyList<int> Denominators = new[] { 2, 4, 8, 16 };

    /// <summary>小節の番号（0 始まり）</summary>
    public long BarIndex { get; init; }

    /// <summary>1 小節目か（曲の最初のテンポ・拍子を直す）</summary>
    public bool IsFirstBar => BarIndex == 0;

    /// <summary>画面の見出し</summary>
    public string Title => IsFirstBar
        ? "1 小節目（曲の最初）のテンポ・拍子"
        : $"{BarIndex + 1} 小節目からのテンポ・拍子";

    /// <summary>この小節でテンポを変えるか（1 小節目は常に true）</summary>
    public bool ChangeTempo { get; set; }

    /// <summary>テンポ（BPM）</summary>
    public double Bpm { get; set; } = 120;

    /// <summary>この小節で拍子を変えるか（1 小節目は常に true）</summary>
    public bool ChangeMeter { get; set; }

    /// <summary>拍子の分子（1～32）</summary>
    public int Numerator { get; set; } = 4;

    /// <summary>拍子の分母（2,4,8,16）</summary>
    public int Denominator { get; set; } = 4;

    /// <summary>入力が正しくないときの説明（正しければ null）。</summary>
    public string? Error
    {
        get
        {
            if ((ChangeTempo || IsFirstBar) && (!double.IsFinite(Bpm) || Bpm < SequencerProject.MinTempo || Bpm > SequencerProject.MaxTempo))
            {
                return $"テンポは {SequencerProject.MinTempo:0}～{SequencerProject.MaxTempo:0} で入れてください。";
            }

            if ((ChangeMeter || IsFirstBar) && (Numerator < 1 || Numerator > 32 || !SequencerProject.IsValidDenominator(Denominator)))
            {
                return "拍子の分子は 1～32、分母は 2・4・8・16 から選んでください。";
            }

            return null;
        }
    }
}

/// <summary>
/// テンポ・拍子の変化点の編集（Issue #164）。ルーラーの印を作り、ダイアログの内容を曲へ反映して履歴に積む（元に戻せる）。
/// 変化点は小節の頭に置く。テンポの変化点はティックで持つので、あとから拍子を変えても位置（ティック）は動かない。
/// </summary>
public sealed class TimeChangesViewModel
{
    private readonly SequencerDocument _doc;

    /// <summary>作成する。</summary>
    public TimeChangesViewModel(SequencerDocument document)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
    }

    /// <summary>変化点が変わった（画面を描き直す）。</summary>
    public event EventHandler? Changed;

    private SequencerProject Project => _doc.Project;

    /// <summary>範囲にある変化の印（位置の順。同じ位置ではテンポが先）。曲の頭の値は出さない。</summary>
    public IReadOnlyList<TimeMark> Marks(long fromTick, long toTick) => MarksOf(Project, fromTick, toTick);

    /// <summary>曲の範囲にある変化の印（ルーラーを描くときに使う）。</summary>
    public static IReadOnlyList<TimeMark> MarksOf(SequencerProject project, long fromTick, long toTick)
    {
        ArgumentNullException.ThrowIfNull(project);
        var marks = project.TempoChanges
            .Where(t => t.Tick >= fromTick && t.Tick <= toTick)
            .Select(t => new TimeMark(t.Tick, TempoLabel(t.Bpm), true))
            .ToList();
        BarTimeline timeline = project.BuildTimeline();
        marks.AddRange(timeline.Meters
            .Where(m => m.BarIndex > 0 && m.Tick >= fromTick && m.Tick <= toTick)
            .Select(m => new TimeMark(m.Tick, $"{m.Numerator}/{m.Denominator}", false)));
        return marks.OrderBy(m => m.Tick).ThenBy(m => m.IsTempo ? 0 : 1).ToList();
    }

    /// <summary>テンポの印の文字。</summary>
    public static string TempoLabel(double bpm) => "♩=" + bpm.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>位置を含む小節に変化点があるか（右クリックの「消す」を出すか）。</summary>
    public bool HasChangeAt(long tick)
    {
        BarTimeline timeline = Project.BuildTimeline();
        long bar = timeline.BarIndexAt(Math.Max(0, tick));
        long start = timeline.BarStart(bar);
        return bar > 0 && (FindTempo(start) is not null || Project.MeterChanges.Any(m => m.BarIndex == bar));
    }

    /// <summary>位置を含む小節のダイアログの内容を作る（今の値を入れておく）。</summary>
    public TimeChangeDialogViewModel CreateDialog(long tick)
    {
        BarTimeline timeline = Project.BuildTimeline();
        long bar = timeline.BarIndexAt(Math.Max(0, tick));
        long start = timeline.BarStart(bar);
        (int num, int den) = timeline.MeterOfBar(bar);
        return new TimeChangeDialogViewModel
        {
            BarIndex = bar,
            ChangeTempo = bar == 0 || FindTempo(start) is not null,
            Bpm = Project.BuildTempoMap().TempoAt(start),
            ChangeMeter = bar == 0 || Project.MeterChanges.Any(m => m.BarIndex == bar),
            Numerator = num,
            Denominator = den,
        };
    }

    /// <summary>
    /// ダイアログの内容を反映する（入力が正しくなければ何もしない）。変える印を外した項目は、その小節の変化点を消す。
    /// 前の値と同じになった変化点は消す（<see cref="ProjectSerializer.NormalizeTimeChanges"/>）。
    /// </summary>
    /// <returns>曲が変わったら true</returns>
    public bool Apply(TimeChangeDialogViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        if (dialog.Error is not null)
        {
            return false;
        }

        TimeState before = TimeState.Of(Project);
        long start = Project.BuildTimeline().BarStart(dialog.BarIndex);
        if (dialog.IsFirstBar)
        {
            Project.Tempo = SequencerProject.ClampTempo(Math.Round(dialog.Bpm, 2));
            Project.Numerator = dialog.Numerator;
            Project.Denominator = dialog.Denominator;
        }
        else
        {
            Project.TempoChanges.RemoveAll(t => t.Tick == start);
            if (dialog.ChangeTempo)
            {
                Project.TempoChanges.Add(new TempoChange(start, dialog.Bpm));
            }

            Project.MeterChanges.RemoveAll(m => m.BarIndex == dialog.BarIndex);
            if (dialog.ChangeMeter)
            {
                Project.MeterChanges.Add(new MeterChange((int)dialog.BarIndex, dialog.Numerator, dialog.Denominator));
            }
        }

        return Record(before, dialog.IsFirstBar ? "テンポ・拍子の変更" : "テンポ・拍子の変化点の変更");
    }

    /// <summary>位置を含む小節の変化点（テンポ・拍子とも）を消す。1 小節目は消せない。</summary>
    /// <returns>消したら true</returns>
    public bool RemoveAt(long tick)
    {
        BarTimeline timeline = Project.BuildTimeline();
        long bar = timeline.BarIndexAt(Math.Max(0, tick));
        if (bar == 0)
        {
            return false;
        }

        TimeState before = TimeState.Of(Project);
        long start = timeline.BarStart(bar);
        Project.TempoChanges.RemoveAll(t => t.Tick == start);
        Project.MeterChanges.RemoveAll(m => m.BarIndex == bar);
        return Record(before, "テンポ・拍子の変化点の削除");
    }

    /// <summary>変化点を直して、変わっていれば履歴に積む（変わっていなければ元のまま）。</summary>
    private bool Record(TimeState before, string name)
    {
        ProjectSerializer.NormalizeTimeChanges(Project);
        TimeState after = TimeState.Of(Project);
        if (after.Key == before.Key)
        {
            return false;
        }

        _doc.History.RecordChange(name, before, after, Restore);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Restore(TimeState state)
    {
        state.ApplyTo(Project);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private TempoChange? FindTempo(long tick) => Project.TempoChanges.Find(t => t.Tick == tick);

    /// <summary>テンポ・拍子の設定一式（元に戻すときに使う。Key は比べるための文字）。</summary>
    internal sealed record TimeState(double Tempo, int Numerator, int Denominator, TempoChange[] Tempos, MeterChange[] Meters)
    {
        public string Key => string.Join(
            ";",
            new[] { $"{Tempo}|{Numerator}/{Denominator}" }
                .Concat(Tempos.Select(t => $"T{t.Tick}={t.Bpm}"))
                .Concat(Meters.Select(m => $"M{m.BarIndex}={m.Numerator}/{m.Denominator}")));

        public static TimeState Of(SequencerProject p) => new(
            p.Tempo,
            p.Numerator,
            p.Denominator,
            p.TempoChanges.Select(t => t.Clone()).ToArray(),
            p.MeterChanges.Select(m => m.Clone()).ToArray());

        public void ApplyTo(SequencerProject p)
        {
            p.Tempo = Tempo;
            p.Numerator = Numerator;
            p.Denominator = Denominator;
            p.TempoChanges = Tempos.Select(t => t.Clone()).ToList();
            p.MeterChanges = Meters.Select(m => m.Clone()).ToList();
        }
    }
}
