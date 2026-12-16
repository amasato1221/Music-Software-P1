using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>レイアウトの条件。</summary>
/// <param name="Width">使える幅（ピクセル）</param>
/// <param name="View">表示のしかた</param>
/// <param name="StaffSpace">五線の線の間隔（ピクセル）</param>
/// <param name="Margin">左右と上の余白（ピクセル）</param>
public sealed record ScoreLayoutOptions(double Width, ScoreView View, double StaffSpace = 8, double Margin = 16);

/// <summary>押した場所の種類。</summary>
public enum ScoreHitArea
{
    /// <summary>五線</summary>
    Staff,

    /// <summary>TAB譜</summary>
    Tab,

    /// <summary>コードダイアグラムの欄</summary>
    Diagram,
}

/// <summary>押した場所の情報。</summary>
/// <param name="Area">種類</param>
/// <param name="MeasureIndex">小節の番号</param>
/// <param name="Tick">位置（ティック。グリッドには揃えていない）</param>
/// <param name="StaffIndex">五線の番号（五線のとき）</param>
/// <param name="Position">五線の位置（0＝第1線、半段ずつ。五線のとき）</param>
/// <param name="StringNumber">弦（1＝1弦。TABのとき）</param>
/// <param name="Note">押したノート（なければ null）</param>
/// <param name="Diagram">押したコードダイアグラム（なければ null）</param>
public sealed record ScoreHit(
    ScoreHitArea Area,
    int MeasureIndex,
    long Tick,
    int StaffIndex = -1,
    int Position = 0,
    int StringNumber = 0,
    NoteEvent? Note = null,
    ChordDiagramMark? Diagram = null);

/// <summary>1小節の横の配置。</summary>
public sealed class MeasureLayout
{
    /// <summary>作成する。</summary>
    /// <param name="measure">小節</param>
    /// <param name="x">左端</param>
    /// <param name="width">幅</param>
    /// <param name="columns">列の位置（ティックと X、昇順）</param>
    /// <param name="endX">小節の終わりのティックに当たる X</param>
    public MeasureLayout(ScoreMeasure measure, double x, double width, IReadOnlyList<(long Tick, double X)> columns, double endX)
    {
        Measure = measure;
        X = x;
        Width = width;
        Columns = columns;
        EndX = endX;
    }

    /// <summary>小節</summary>
    public ScoreMeasure Measure { get; }

    /// <summary>左端</summary>
    public double X { get; }

    /// <summary>幅</summary>
    public double Width { get; }

    /// <summary>列の位置</summary>
    public IReadOnlyList<(long Tick, double X)> Columns { get; }

    /// <summary>小節の終わりのティックに当たる X</summary>
    public double EndX { get; }

    /// <summary>ティックの X（列の間は比例で求める）。</summary>
    public double XOf(long tick)
    {
        var anchors = Anchors();
        if (tick <= anchors[0].Tick)
        {
            return anchors[0].X;
        }

        for (int i = 1; i < anchors.Count; i++)
        {
            if (tick <= anchors[i].Tick)
            {
                (long t0, double x0) = anchors[i - 1];
                (long t1, double x1) = anchors[i];
                return x0 + ((x1 - x0) * (tick - t0) / (t1 - t0));
            }
        }

        return anchors[^1].X;
    }

    /// <summary>X のティック（<see cref="XOf"/> の逆）。</summary>
    public long TickAt(double x)
    {
        var anchors = Anchors();
        if (x <= anchors[0].X)
        {
            return anchors[0].Tick;
        }

        for (int i = 1; i < anchors.Count; i++)
        {
            if (x <= anchors[i].X)
            {
                (long t0, double x0) = anchors[i - 1];
                (long t1, double x1) = anchors[i];
                // ここでは x0 < x ≦ x1 なので、x1 - x0 は 0 にならない
                return t0 + (long)Math.Round((t1 - t0) * (x - x0) / (x1 - x0));
            }
        }

        return Math.Max(anchors[^1].Tick - 1, Measure.StartTick);
    }

    private List<(long Tick, double X)> Anchors()
    {
        var anchors = Columns.ToList();
        anchors.Add((Measure.EndTick, EndX));
        return anchors;
    }
}

/// <summary>1段（システム）の配置。</summary>
public sealed class SystemLayout
{
    /// <summary>上端</summary>
    public double Top { get; init; }

    /// <summary>高さ</summary>
    public double Height { get; init; }

    /// <summary>左端（五線の始まり）</summary>
    public double Left { get; init; }

    /// <summary>右端（五線の終わり）</summary>
    public double Right { get; init; }

    /// <summary>拍子記号を書くか（最初の段だけ）</summary>
    public bool ShowTimeSignature { get; init; }

    /// <summary>五線ごとの第5線（いちばん上の線）の Y</summary>
    public IReadOnlyList<double> StaffTops { get; init; } = Array.Empty<double>();

    /// <summary>TAB譜の1弦の Y（TAB を出さないなら null）</summary>
    public double? TabTop { get; init; }

    /// <summary>コードダイアグラムの欄の上端（欄がなければ null）</summary>
    public double? DiagramTop { get; init; }

    /// <summary>小節</summary>
    public IReadOnlyList<MeasureLayout> Measures { get; init; } = Array.Empty<MeasureLayout>();
}

/// <summary>
/// 譜面の配置。横幅に入るだけ小節を並べ、入らなければ次の段へ折り返す（横スクロールはしない）。
/// 最後の段以外は、幅いっぱいに小節を広げる。
/// </summary>
public sealed class ScoreLayout
{
    private ScoreLayout(ScoreDocument document, ScoreLayoutOptions options, IReadOnlyList<SystemLayout> systems, double totalHeight)
    {
        Document = document;
        Options = options;
        Systems = systems;
        TotalHeight = totalHeight;
    }

    /// <summary>譜面</summary>
    public ScoreDocument Document { get; }

    /// <summary>条件</summary>
    public ScoreLayoutOptions Options { get; }

    /// <summary>段</summary>
    public IReadOnlyList<SystemLayout> Systems { get; }

    /// <summary>全体の高さ</summary>
    public double TotalHeight { get; }

    /// <summary>TAB の線の間隔</summary>
    public double TabSpacing => Options.StaffSpace * 1.5;

    /// <summary>五線を描くか</summary>
    public bool ShowStaves => Options.View != ScoreView.Tab;

    /// <summary>TAB を描くか</summary>
    public bool ShowTab => Options.View != ScoreView.Score;

    /// <summary>五線の位置の Y（position 0 ＝第1線）。</summary>
    public double HeadY(double staffTop, int position) => staffTop + (Options.StaffSpace * 4) - (position * Options.StaffSpace / 2);

    /// <summary>TAB の弦の Y。</summary>
    public double StringY(double tabTop, int stringNumber) => tabTop + ((stringNumber - 1) * TabSpacing);

    /// <summary>配置を計算する。</summary>
    public static ScoreLayout Compute(ScoreDocument document, ScoreLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        double sp = options.StaffSpace;
        double innerLeft = options.Margin;
        double innerRight = Math.Max(options.Margin + 1, options.Width - options.Margin);
        bool showStaves = options.View != ScoreView.Tab;
        bool showTab = options.View != ScoreView.Score;

        var natural = document.Measures.Select(m => (Measure: m, Widths: ColumnWidths(m, sp, showStaves, showTab))).ToList();
        var systems = new List<SystemLayout>();
        double y = options.Margin;
        int index = 0;
        while (index < natural.Count)
        {
            bool first = systems.Count == 0;
            double header = HeaderWidth(document, sp, first, showStaves);
            double available = Math.Max(1, innerRight - innerLeft - header);
            int count = 0;
            double sum = 0;
            while (index + count < natural.Count)
            {
                double w = MeasureWidth(natural[index + count].Measure, natural[index + count].Widths, sp, document.GridTicks);
                if (count > 0 && sum + w > available)
                {
                    break;
                }

                sum += w;
                count++;
            }

            bool last = index + count >= natural.Count;
            double scale = !last || sum > available ? available / sum : 1;

            // 縦の配置
            bool hasDiagrams = natural.Skip(index).Take(count).Any(m => m.Measure.Diagrams.Count > 0);
            double top = y;
            double? diagramTop = hasDiagrams ? y : null;
            y += hasDiagrams ? sp * 8 : 0;
            y += sp * 3;
            var staffTops = new List<double>();
            if (showStaves)
            {
                for (int s = 0; s < document.Staves.Count; s++)
                {
                    if (s > 0)
                    {
                        y += sp * 7;
                    }

                    staffTops.Add(y);
                    y += sp * 4;
                }
            }

            double? tabTop = null;
            if (showTab)
            {
                y += showStaves ? sp * 4 : 0;
                tabTop = y;
                y += Math.Max(0, document.Tuning.Count - 1) * sp * 1.5;
            }

            y += sp * 4;

            // 横の配置
            var measures = new List<MeasureLayout>();
            double x = innerLeft + header;
            for (int i = 0; i < count; i++)
            {
                (ScoreMeasure measure, double[] widths) = natural[index + i];
                double target = MeasureWidth(measure, widths, sp, document.GridTicks);
                double width = target * scale;

                // 小節の幅が列の合計より広いとき（音の少ない小節）は、列を広げて小節全体を使う
                // 拍子が変わる小節（Issue #164）は、頭に拍子記号の分だけ空ける
                double meter = MeterWidth(measure, sp);
                double columnScale = (target - (sp * 2.5) - meter) / widths.Sum();
                var columns = new List<(long, double)>();
                double cx = x + (((sp * 1.5) + meter) * scale);
                for (int c = 0; c < measure.Columns.Count; c++)
                {
                    columns.Add((measure.Columns[c], cx));
                    cx += widths[c] * columnScale * scale;
                }

                measures.Add(new MeasureLayout(measure, x, width, columns, cx));
                x += width;
            }

            systems.Add(new SystemLayout
            {
                Top = top,
                Height = y - top,
                Left = innerLeft,
                Right = x,
                ShowTimeSignature = first,
                StaffTops = staffTops,
                TabTop = tabTop,
                DiagramTop = diagramTop,
                Measures = measures,
            });
            index += count;
        }

        return new ScoreLayout(document, options, systems, y + options.Margin);
    }

    /// <summary>段の先頭（音部記号・調号・拍子記号）の幅。</summary>
    internal static double HeaderWidth(ScoreDocument document, double sp, bool first, bool showStaves)
    {
        double width = sp * 4.5;
        if (showStaves)
        {
            width += Math.Abs(document.Fifths) * sp;
        }

        if (first)
        {
            width += sp * 2.5;
        }

        return width;
    }

    /// <summary>列ごとの幅（自然な幅）。</summary>
    internal static double[] ColumnWidths(ScoreMeasure measure, double sp, bool showStaves, bool showTab)
    {
        var widths = new double[measure.Columns.Count];
        for (int c = 0; c < measure.Columns.Count; c++)
        {
            long tick = measure.Columns[c];
            double w = sp * 2.4;
            if (showStaves)
            {
                foreach (IReadOnlyList<ScoreElement> staff in measure.Staves)
                {
                    foreach (ScoreElement e in staff)
                    {
                        if (!e.IsMeasureRest && e.StartTick == tick)
                        {
                            w = Math.Max(w, ElementWidth(e, sp));
                        }
                    }
                }
            }

            if (measure.Diagrams.Any(d => d.Tick == tick))
            {
                w = Math.Max(w, sp * 6);
            }

            if (showTab && measure.TabNotes.Any(t => t.StartTick == tick && t.Position is { Fret: >= 10 }))
            {
                w = Math.Max(w, sp * 3);
            }

            widths[c] = w;
        }

        return widths;
    }

    /// <summary>音符・休符の自然な幅。</summary>
    internal static double ElementWidth(ScoreElement e, double sp)
    {
        double w = e.Duration.Value switch
        {
            NoteValue.Whole => 4.2,
            NoteValue.Half => 3.4,
            NoteValue.Quarter => 3.0,
            NoteValue.Eighth => 2.8,
            NoteValue.Sixteenth => 2.6,
            _ => 2.4,
        };
        if (e.Heads.Any(h => h.Accidental != Accidental.None))
        {
            w += 1.2;
        }

        if (e.Duration.Dotted)
        {
            w += 0.8;
        }

        return w * sp;
    }

    /// <summary>
    /// 段の高さから、ページごとの段の範囲を決める（1ページに少なくとも1段）。
    /// </summary>
    /// <param name="heights">段の高さ</param>
    /// <param name="firstPage">1ページ目で使える高さ</param>
    /// <param name="otherPages">2ページ目以降で使える高さ</param>
    public static IReadOnlyList<(int First, int Count)> Paginate(IReadOnlyList<double> heights, double firstPage, double otherPages)
    {
        ArgumentNullException.ThrowIfNull(heights);
        var pages = new List<(int, int)>();
        int index = 0;
        while (index < heights.Count)
        {
            double available = pages.Count == 0 ? firstPage : otherPages;
            int count = 0;
            double used = 0;
            while (index + count < heights.Count && (count == 0 || used + heights[index + count] <= available))
            {
                used += heights[index + count];
                count++;
            }

            pages.Add((index, count));
            index += count;
        }

        return pages;
    }

    /// <summary>押した場所を調べる。譜面の外なら null。</summary>
    public ScoreHit? HitTest(double x, double y)
    {
        double sp = Options.StaffSpace;
        SystemLayout? system = Systems.FirstOrDefault(s => y >= s.Top && y < s.Top + s.Height);
        MeasureLayout? m = system?.Measures.FirstOrDefault(ml => x >= ml.X && x < ml.X + ml.Width);
        if (system is null || m is null)
        {
            return null;
        }

        long tick = m.TickAt(x);
        for (int s = 0; s < system.StaffTops.Count; s++)
        {
            double staffTop = system.StaffTops[s];
            if (y >= staffTop - (sp * 3) && y <= staffTop + (sp * 7))
            {
                int position = (int)Math.Round((staffTop + (sp * 4) - y) / (sp / 2));
                // 横が近い音符の中で、縦がいちばん近い符頭（縦は 0.6 間以内）
                NoteEvent? note = null;
                double best = (sp * 0.6) + 1e-9;
                foreach (ScoreElement e in m.Measure.Staves[s])
                {
                    if (Math.Abs(m.XOf(e.StartTick) - x) > sp * 0.9)
                    {
                        continue;
                    }

                    foreach (ScoreHead h in e.Heads)
                    {
                        double distance = Math.Abs(HeadY(staffTop, h.Position) - y);
                        if (distance < best)
                        {
                            best = distance;
                            note = h.Source;
                        }
                    }
                }

                return new ScoreHit(ScoreHitArea.Staff, m.Measure.Index, tick, s, position, Note: note);
            }
        }

        if (system.TabTop is double tabTop)
        {
            double bottom = StringY(tabTop, Document.Tuning.Count);
            if (y >= tabTop - (TabSpacing * 0.75) && y <= bottom + (TabSpacing * 0.75))
            {
                int stringNumber = Math.Clamp((int)Math.Round((y - tabTop) / TabSpacing) + 1, 1, Document.Tuning.Count);
                TabNote? tab = m.Measure.TabNotes
                    .Where(t => t.Position?.StringNumber == stringNumber && Math.Abs(m.XOf(t.StartTick) - x) <= sp * 1.2)
                    .OrderBy(t => Math.Abs(m.XOf(t.StartTick) - x))
                    .FirstOrDefault();
                return new ScoreHit(ScoreHitArea.Tab, m.Measure.Index, tick, StringNumber: stringNumber, Note: tab?.Source);
            }
        }

        if (system.DiagramTop is double diagramTop && y >= diagramTop && y < diagramTop + (sp * 8))
        {
            ChordDiagramMark? diagram = m.Measure.Diagrams
                .Where(d => Math.Abs(m.XOf(d.Tick) - x) <= sp * 3)
                .OrderBy(d => Math.Abs(m.XOf(d.Tick) - x))
                .FirstOrDefault();
            return new ScoreHit(ScoreHitArea.Diagram, m.Measure.Index, tick, Diagram: diagram);
        }

        return null;
    }

    /// <summary>
    /// 小節の幅。列の合計と、グリッドのマス数（最大32）× 線の間隔の大きいほう
    /// （音の少ない小節でも、押して音符を置けるだけの幅を取る）。
    /// </summary>
    internal static double MeasureWidth(ScoreMeasure measure, double[] widths, double sp, int gridTicks)
    {
        long slots = gridTicks > 0 ? Math.Min(32, (measure.EndTick - measure.StartTick) / gridTicks) : 0;
        return Math.Max(Math.Max(sp * 6, slots * sp), (sp * 2.5) + widths.Sum()) + MeterWidth(measure, sp);
    }

    /// <summary>小節の頭に書く拍子記号の幅（書かない小節は 0）。</summary>
    internal static double MeterWidth(ScoreMeasure measure, double sp) => measure.ShowsTimeSignature ? sp * 2 : 0;
}
