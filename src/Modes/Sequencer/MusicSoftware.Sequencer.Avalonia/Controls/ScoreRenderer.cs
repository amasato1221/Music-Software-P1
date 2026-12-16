using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// 譜面（五線譜・TAB譜・コードダイアグラム）を描く（WPF 版と同じ描き方）。画面と PDF の書き出しで共通に使う。
/// 記号は SMuFL 形式の Bravura フォント（SIL OFL 1.1）の文字で描く。1em ＝ 五線の4間。
/// 文字は Windows 専用のフォントを使わず、OS の標準のフォントで描く（Mac でも日本語が出る）。
/// </summary>
public static class ScoreRenderer
{
    // SMuFL の文字コード
    private const string GClef = "";
    private const string GClef8vb = "";
    private const string FClef = "";
    private const string HeadWhole = "";
    private const string HeadHalf = "";
    private const string HeadBlack = "";
    private const string Sharp = "";
    private const string Flat = "";
    private const string NaturalSign = "";
    private const string Dot = "";

    private static readonly IBrush Ink = new ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10));
    private static readonly IBrush SelectedInk = new ImmutableSolidColorBrush(Color.FromRgb(0x1E, 0x6F, 0xE0));
    private static readonly IBrush WarnInk = new ImmutableSolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
    private static readonly IBrush Paper = Brushes.White;
    private static readonly IBrush SubInk = new ImmutableSolidColorBrush(Color.FromRgb(0x70, 0x70, 0x70));
    private static readonly IBrush PlayheadInk = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x00));
    private static readonly Typeface TextFace = new(FontFamily.Default);
    private static readonly Typeface BoldFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface TabFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    /// <summary>楽譜記号のフォント（Bravura。WPF 版と同じファイルをリソースに入れている）</summary>
    public static Typeface MusicFace { get; } = new(new FontFamily("avares://MusicSoftware.Sequencer.Avalonia/Fonts#Bravura"));

    /// <summary>譜面を描く。</summary>
    /// <param name="dc">描画先</param>
    /// <param name="layout">配置</param>
    /// <param name="firstSystem">描く最初の段</param>
    /// <param name="systemCount">描く段の数</param>
    /// <param name="offsetY">Y をずらす量（PDF でページの上に寄せるため）</param>
    /// <param name="selection">選択中のノート（色を変える）</param>
    /// <param name="playheadTick">再生位置（描かないなら null）</param>
    public static void Draw(
        DrawingContext dc,
        ScoreLayout layout,
        int firstSystem,
        int systemCount,
        double offsetY,
        IReadOnlyCollection<NoteEvent> selection,
        long? playheadTick)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(selection);
        var ctx = new Context(dc, layout, selection);
        using (dc.PushTransform(Matrix.CreateTranslation(0, -offsetY)))
        {
            int end = Math.Min(layout.Systems.Count, firstSystem + systemCount);
            for (int i = Math.Max(0, firstSystem); i < end; i++)
            {
                DrawSystem(ctx, layout.Systems[i]);
                if (playheadTick is long tick)
                {
                    DrawPlayhead(ctx, layout.Systems[i], tick);
                }
            }
        }
    }

    /// <summary>段のいちばん上の線の Y（五線があれば第5線、なければ TAB の1弦）。</summary>
    public static double TopLineY(SystemLayout system)
    {
        ArgumentNullException.ThrowIfNull(system);
        return system.StaffTops.Count > 0 ? system.StaffTops[0] : system.TabTop.GetValueOrDefault(system.Top);
    }

    /// <summary>段のいちばん下の線の Y（TAB があれば最後の弦、なければ最後の五線の第1線）。</summary>
    public static double BottomLineY(ScoreLayout layout, SystemLayout system)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(system);
        return system.TabTop is double tabTop
            ? layout.StringY(tabTop, layout.Document.Tuning.Count)
            : system.StaffTops[^1] + (layout.Options.StaffSpace * 4);
    }

    /// <summary>音部記号の文字と、置く五線の位置。</summary>
    public static (string Glyph, int Position) ClefOf(StaffKind kind) => kind switch
    {
        StaffKind.Bass => (FClef, 6),
        StaffKind.Treble8vb => (GClef8vb, 2),
        _ => (GClef, 2),
    };

    /// <summary>符頭の文字。</summary>
    public static string HeadOf(NoteValue value) => value switch
    {
        NoteValue.Whole => HeadWhole,
        NoteValue.Half => HeadHalf,
        _ => HeadBlack,
    };

    /// <summary>臨時記号の文字（なしは null）。</summary>
    public static string? AccidentalOf(Accidental accidental) => accidental switch
    {
        Accidental.None => null,
        Accidental.Sharp => Sharp,
        Accidental.Flat => Flat,
        _ => NaturalSign,
    };

    /// <summary>旗の文字（旗がない長さは null）。</summary>
    public static string? FlagOf(NoteValue value, bool stemUp) => (value, stemUp) switch
    {
        (NoteValue.Eighth, true) => "",
        (NoteValue.Eighth, false) => "",
        (NoteValue.Sixteenth, true) => "",
        (NoteValue.Sixteenth, false) => "",
        (NoteValue.ThirtySecond, true) => "",
        (NoteValue.ThirtySecond, false) => "",
        _ => null,
    };

    /// <summary>休符の文字。</summary>
    public static string RestOf(NoteValue value) => value switch
    {
        NoteValue.Whole => "",
        NoteValue.Half => "",
        NoteValue.Quarter => "",
        NoteValue.Eighth => "",
        NoteValue.Sixteenth => "",
        _ => "",
    };

    /// <summary>拍子の数字の文字（SMuFL の拍子記号の数字）。</summary>
    public static string TimeDigits(int value) =>
        string.Concat(value.ToString(CultureInfo.InvariantCulture).Select(ch => (char)(0xE080 + (ch - '0'))));

    /// <summary>調号の各記号の五線上の位置（ト音記号の位置。ヘ音記号は2段下）。</summary>
    public static int[] KeyPositions(int fifths, StaffKind kind)
    {
        int[] sharps = { 8, 5, 9, 6, 3, 7, 4 };
        int[] flats = { 4, 7, 3, 6, 2, 5, 1 };
        int shift = kind == StaffKind.Bass ? -2 : 0;
        return (fifths >= 0 ? sharps.Take(fifths) : flats.Take(-fifths)).Select(p => p + shift).ToArray();
    }

    /// <summary>加線を引く位置（五線の下は -2, -4…、上は 10, 12…）。</summary>
    public static IEnumerable<int> LedgerPositions(int position)
    {
        for (int p = -2; p >= position; p -= 2)
        {
            yield return p;
        }

        for (int p = 10; p <= position; p += 2)
        {
            yield return p;
        }
    }

    /// <summary>
    /// 2度でぶつかる音を右にずらすか（下から順に見て、前の音とのすき間が 1 で、前の音をずらしていなければずらす）。
    /// </summary>
    public static bool ShiftsHead(bool previousShifted, int previousPosition, int position) =>
        !previousShifted && position - previousPosition == 1;

    /// <summary>ダイアグラムの押さえる点の行（0～5 の外なら描かない）。</summary>
    public static bool IsDotInGrid(double row) => row is > 0 and < 5;

    private static void DrawSystem(Context c, SystemLayout system)
    {
        double sp = c.Sp;
        ScoreDocument doc = c.Layout.Document;
        IPen linePen = c.Pen(Ink, Math.Max(0.8, sp * 0.12));
        IPen barPen = c.Pen(Ink, Math.Max(1, sp * 0.16));
        double topLine = TopLineY(system);

        // 小節番号（段の最初の小節）
        c.Text((system.Measures[0].Measure.Index + 1).ToString(CultureInfo.InvariantCulture), system.Left, topLine - (sp * 2.6), sp * 1.2, SubInk, TextFace);

        // 五線
        for (int s = 0; s < system.StaffTops.Count; s++)
        {
            double top = system.StaffTops[s];
            for (int line = 0; line < 5; line++)
            {
                c.Dc.DrawLine(linePen, new Point(system.Left, top + (line * sp)), new Point(system.Right, top + (line * sp)));
            }

            StaffKind kind = doc.Staves[s];
            (string clef, int clefPosition) = ClefOf(kind);
            c.Glyph(clef, system.Left + (sp * 0.6), c.Layout.HeadY(top, clefPosition), Ink);

            double x = system.Left + (sp * 4);
            string sign = doc.Fifths >= 0 ? Sharp : Flat;
            foreach (int pos in KeyPositions(doc.Fifths, kind))
            {
                c.Glyph(sign, x, c.Layout.HeadY(top, pos), Ink);
                x += sp;
            }

            if (system.ShowTimeSignature)
            {
                c.Glyph(TimeDigits(doc.Numerator), x + (sp * 0.3), top + sp, Ink);
                c.Glyph(TimeDigits(doc.Denominator), x + (sp * 0.3), top + (sp * 3), Ink);
            }
        }

        // TAB
        if (system.TabTop is double tabTop)
        {
            int strings = doc.Tuning.Count;
            for (int s = 1; s <= strings; s++)
            {
                double y = c.Layout.StringY(tabTop, s);
                c.Dc.DrawLine(linePen, new Point(system.Left, y), new Point(system.Right, y));
            }

            double mid = (tabTop + c.Layout.StringY(tabTop, strings)) / 2;
            double letter = c.Layout.TabSpacing * 1.1;
            c.CenteredText("T", system.Left + (sp * 1.6), mid - (letter * 1.05), letter, Ink, BoldFace);
            c.CenteredText("A", system.Left + (sp * 1.6), mid, letter, Ink, BoldFace);
            c.CenteredText("B", system.Left + (sp * 1.6), mid + (letter * 1.05), letter, Ink, BoldFace);
        }

        // 段の左端の縦線（五線・TAB をつなぐ）
        c.Dc.DrawLine(barPen, new Point(system.Left, topLine), new Point(system.Left, BottomLineY(c.Layout, system)));

        foreach (MeasureLayout m in system.Measures)
        {
            DrawMeasure(c, system, m);
        }
    }

    private static void DrawMeasure(Context c, SystemLayout system, MeasureLayout m)
    {
        double sp = c.Sp;
        IPen barPen = c.Pen(Ink, Math.Max(1, sp * 0.16));
        double right = m.X + m.Width;

        // 途中で拍子が変わる小節（Issue #164）は、小節の頭に拍子記号を書く
        if (m.Measure.ShowsTimeSignature)
        {
            foreach (double top in system.StaffTops)
            {
                c.Glyph(TimeDigits(m.Measure.Numerator), m.X + (sp * 0.5), top + sp, Ink);
                c.Glyph(TimeDigits(m.Measure.Denominator), m.X + (sp * 0.5), top + (sp * 3), Ink);
            }
        }

        for (int s = 0; s < system.StaffTops.Count; s++)
        {
            double top = system.StaffTops[s];
            c.Dc.DrawLine(barPen, new Point(right, top), new Point(right, top + (sp * 4)));
            IReadOnlyList<ScoreElement> elements = m.Measure.Staves[s];
            for (int e = 0; e < elements.Count; e++)
            {
                double nextX = e + 1 < elements.Count ? m.XOf(elements[e + 1].StartTick) : right + (sp * 1.5);
                DrawElement(c, m, top, elements[e], nextX);
            }
        }

        if (system.TabTop is double tabTop)
        {
            c.Dc.DrawLine(barPen, new Point(right, tabTop), new Point(right, c.Layout.StringY(tabTop, c.Layout.Document.Tuning.Count)));
            foreach (TabNote tab in m.Measure.TabNotes)
            {
                DrawTabNote(c, m, tabTop, tab);
            }
        }

        if (m.Measure.Index == c.Layout.Document.Measures.Count - 1)
        {
            // 終止線
            double top = TopLineY(system);
            c.Dc.DrawRectangle(Ink, null, new Rect(right - (sp * 0.5), top, sp * 0.5, BottomLineY(c.Layout, system) - top));
        }

        if (system.DiagramTop is double diagramTop)
        {
            foreach (ChordDiagramMark mark in m.Measure.Diagrams)
            {
                DrawDiagram(c, mark, m.XOf(mark.Tick) + (sp * 0.6), diagramTop);
            }
        }
    }

    private static void DrawTabNote(Context c, MeasureLayout m, double tabTop, TabNote tab)
    {
        double x = m.XOf(tab.StartTick) + (c.Sp * 0.6);
        if (tab.Position is not FretPosition p)
        {
            // 弦に割り当てられない音
            c.CenteredText("?", x, tabTop - (c.Layout.TabSpacing * 0.8), c.Layout.TabSpacing, WarnInk, BoldFace);
            return;
        }

        double y = c.Layout.StringY(tabTop, p.StringNumber);
        string text = p.Fret.ToString(CultureInfo.InvariantCulture);
        double size = c.Layout.TabSpacing * 1.05;
        double w = size * 0.62 * text.Length;
        c.Dc.DrawRectangle(Paper, null, new Rect(x - (w / 2) - 1, y - (size * 0.5), w + 2, size));
        c.CenteredText(text, x, y, size, c.Selected(tab.Source) ? SelectedInk : Ink, TabFace);
    }

    private static void DrawElement(Context c, MeasureLayout m, double top, ScoreElement element, double nextX)
    {
        double sp = c.Sp;
        if (element.IsMeasureRest)
        {
            c.Glyph(RestOf(NoteValue.Whole), m.X + (m.Width / 2) - (sp * 0.6), c.Layout.HeadY(top, 6), Ink);
            return;
        }

        double x = m.XOf(element.StartTick);
        if (element.IsRest)
        {
            double restY = c.Layout.HeadY(top, element.Duration.Value == NoteValue.Whole ? 6 : 4);
            c.Glyph(RestOf(element.Duration.Value), x, restY, Ink);
            if (element.Duration.Dotted)
            {
                c.Glyph(Dot, x + (sp * 1.6), c.Layout.HeadY(top, 5), Ink);
            }

            return;
        }

        string head = HeadOf(element.Duration.Value);
        bool whole = element.Duration.Value == NoteValue.Whole;
        double headWidth = whole ? sp * 1.7 : sp * 1.18;
        IPen ledgerPen = c.Pen(Ink, Math.Max(0.8, sp * 0.16));
        int previousPos = int.MinValue;
        bool shifted = false;
        foreach (ScoreHead h in element.Heads)
        {
            shifted = ShiftsHead(shifted, previousPos, h.Position);
            previousPos = h.Position;
            double hx = shifted ? x + headWidth : x;
            double y = c.Layout.HeadY(top, h.Position);
            IBrush ink = c.Selected(h.Source) ? SelectedInk : Ink;
            foreach (int p in LedgerPositions(h.Position))
            {
                double ly = c.Layout.HeadY(top, p);
                c.Dc.DrawLine(ledgerPen, new Point(hx - (sp * 0.4), ly), new Point(hx + headWidth + (sp * 0.4), ly));
            }

            c.Glyph(head, hx, y, ink);
            if (AccidentalOf(h.Accidental) is { } acc)
            {
                c.Glyph(acc, x - (sp * 1.2), y, ink);
            }

            if (element.Duration.Dotted)
            {
                double dotY = h.Position % 2 == 0 ? y - (sp / 2) : y;
                c.Glyph(Dot, hx + headWidth + (sp * 0.35), dotY, ink);
            }

            if (element.TieToNext)
            {
                DrawTie(c, hx + headWidth, nextX, y, element.StemUp, ink);
            }
        }

        if (!whole)
        {
            DrawStem(c, element, x, top, headWidth);
        }
    }

    private static void DrawStem(Context c, ScoreElement element, double x, double top, double headWidth)
    {
        double sp = c.Sp;
        double low = c.Layout.HeadY(top, element.Heads[0].Position);
        double high = c.Layout.HeadY(top, element.Heads[^1].Position);
        IPen stemPen = c.Pen(Ink, Math.Max(0.8, sp * 0.12));
        double stemX;
        double tipY;
        if (element.StemUp)
        {
            stemX = x + headWidth - (sp * 0.06);
            tipY = Math.Min(high - (sp * 3.5), c.Layout.HeadY(top, 4));
            c.Dc.DrawLine(stemPen, new Point(stemX, low - (sp * 0.15)), new Point(stemX, tipY));
        }
        else
        {
            stemX = x + (sp * 0.06);
            tipY = Math.Max(low + (sp * 3.5), c.Layout.HeadY(top, 4));
            c.Dc.DrawLine(stemPen, new Point(stemX, high + (sp * 0.15)), new Point(stemX, tipY));
        }

        if (FlagOf(element.Duration.Value, element.StemUp) is { } flag)
        {
            c.Glyph(flag, stemX - (sp * 0.06), tipY, Ink);
        }
    }

    private static void DrawTie(Context c, double x1, double x2, double y, bool stemUp, IBrush ink)
    {
        double sp = c.Sp;
        double dir = stemUp ? 1 : -1;
        double startY = y + (dir * sp * 0.6);
        double endX = Math.Max(x1 + sp, x2 - (sp * 0.2));
        double inner = (endX - x1) * 0.3;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(x1, startY), true);
            g.CubicBezierTo(new Point(x1 + inner, startY + (dir * sp * 0.9)), new Point(endX - inner, startY + (dir * sp * 0.9)), new Point(endX, startY));
            g.CubicBezierTo(new Point(endX - inner, startY + (dir * sp * 0.65)), new Point(x1 + inner, startY + (dir * sp * 0.65)), new Point(x1, startY));
            g.EndFigure(true);
        }

        c.Dc.DrawGeometry(ink, null, geometry);
    }

    private static void DrawDiagram(Context c, ChordDiagramMark mark, double centerX, double top)
    {
        double sp = c.Sp;
        int strings = mark.Frets.Count;
        double stringGap = sp * 0.85;
        double fretGap = sp * 1.0;
        double gridWidth = stringGap * Math.Max(1, strings - 1);
        double left = centerX - (gridWidth / 2);
        double gridTop = top + (sp * 2.6);
        IPen pen = c.Pen(Ink, Math.Max(0.6, sp * 0.1));
        int baseFret = new ChordShape(mark.Frets).BaseFret;

        c.CenteredText(mark.ChordName, centerX, top + (sp * 0.8), sp * 1.5, Ink, BoldFace);
        for (int f = 0; f <= 4; f++)
        {
            // 開放弦から始まる形は、いちばん上（ナット）を太くする
            IPen p = f == 0 && baseFret == 1 ? c.Pen(Ink, sp * 0.35) : pen;
            double y = gridTop + (f * fretGap);
            c.Dc.DrawLine(p, new Point(left, y), new Point(left + gridWidth, y));
        }

        if (baseFret > 1)
        {
            c.Text(baseFret.ToString(CultureInfo.InvariantCulture) + "fr", left + gridWidth + (sp * 0.3), gridTop - (sp * 0.2), sp * 0.9, Ink, TextFace);
        }

        // 左が低い弦（Frets の最後）、右が1弦
        for (int i = 0; i < strings; i++)
        {
            double x = left + ((strings - 1 - i) * stringGap);
            c.Dc.DrawLine(pen, new Point(x, gridTop), new Point(x, gridTop + (fretGap * 4)));
            int fret = mark.Frets[i];
            if (fret < 0)
            {
                c.CenteredText("×", x, gridTop - (sp * 0.6), sp * 0.9, Ink, TextFace);
            }
            else if (fret == 0)
            {
                c.Dc.DrawEllipse(null, pen, new Point(x, gridTop - (sp * 0.6)), sp * 0.3, sp * 0.3);
            }
            else if (IsDotInGrid(fret - baseFret + 0.5))
            {
                c.Dc.DrawEllipse(Ink, null, new Point(x, gridTop + ((fret - baseFret + 0.5) * fretGap)), sp * 0.35, sp * 0.35);
            }
        }
    }

    private static void DrawPlayhead(Context c, SystemLayout system, long tick)
    {
        if (system.Measures.FirstOrDefault(ml => tick >= ml.Measure.StartTick && tick < ml.Measure.EndTick) is not { } m)
        {
            return;
        }

        double x = m.XOf(tick);
        c.Dc.DrawLine(c.Pen(PlayheadInk, 1.5), new Point(x, system.Top), new Point(x, system.Top + system.Height));
    }

    /// <summary>描画中の共通の値。</summary>
    private sealed class Context(DrawingContext dc, ScoreLayout layout, IReadOnlyCollection<NoteEvent> selection)
    {
        private readonly Dictionary<(IBrush, double), IPen> _pens = new();

        public DrawingContext Dc => dc;

        public ScoreLayout Layout => layout;

        public double Sp => layout.Options.StaffSpace;

        public bool Selected(NoteEvent note) => selection.Contains(note);

        public IPen Pen(IBrush brush, double thickness)
        {
            if (!_pens.TryGetValue((brush, thickness), out IPen? pen))
            {
                pen = new ImmutablePen((IImmutableBrush)brush, thickness);
                _pens[(brush, thickness)] = pen;
            }

            return pen;
        }

        /// <summary>記号を描く（y は文字の基準線）。</summary>
        public void Glyph(string text, double x, double baselineY, IBrush brush)
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicFace, Sp * 4, brush);
            dc.DrawText(ft, new Point(x, baselineY - ft.Baseline));
        }

        /// <summary>文字を描く（x, y は左上）。</summary>
        public void Text(string text, double x, double y, double size, IBrush brush, Typeface face)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush);
            dc.DrawText(ft, new Point(x, y));
        }

        /// <summary>文字を中央に描く（x, y は中心）。</summary>
        public void CenteredText(string text, double x, double y, double size, IBrush brush, Typeface face)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush);
            dc.DrawText(ft, new Point(x - (ft.Width / 2), y - (ft.Height / 2)));
        }
    }
}
