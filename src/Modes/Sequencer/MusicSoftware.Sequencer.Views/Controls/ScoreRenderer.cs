using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// 譜面（五線譜・TAB譜・コードダイアグラム）を描く。画面と印刷で共通に使う。
/// 記号は SMuFL 形式の Bravura フォント（SIL OFL 1.1）の文字で描く。1em ＝ 五線の4間。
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

    private static readonly Brush Ink = Frozen(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)));
    private static readonly Brush SelectedInk = Frozen(new SolidColorBrush(Color.FromRgb(0x1E, 0x6F, 0xE0)));
    private static readonly Brush WarnInk = Frozen(new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)));
    private static readonly Brush Paper = Brushes.White;
    private static readonly Brush SubInk = Frozen(new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x70)));
    private static readonly Typeface TextFace = new(new FontFamily("Yu Gothic UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface BoldFace = new(new FontFamily("Yu Gothic UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface TabFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static Typeface? _musicFace;

    /// <summary>楽譜記号のフォント（Bravura）</summary>
    public static Typeface MusicFace => _musicFace ??= new Typeface(
        new FontFamily(new Uri("pack://application:,,,/MusicSoftware.Sequencer.Views;component/"), "./Fonts/#Bravura"),
        FontStyles.Normal,
        FontWeights.Normal,
        FontStretches.Normal);

    /// <summary>譜面を描く。</summary>
    /// <param name="dc">描画先</param>
    /// <param name="layout">配置</param>
    /// <param name="firstSystem">描く最初の段</param>
    /// <param name="systemCount">描く段の数</param>
    /// <param name="offsetY">Y をずらす量（印刷でページの上に寄せるため）</param>
    /// <param name="selection">選択中のノート（色を変える）</param>
    /// <param name="playheadTick">再生位置（描かないなら null）</param>
    /// <param name="pixelsPerDip">DPI の倍率</param>
    public static void Draw(
        DrawingContext dc,
        ScoreLayout layout,
        int firstSystem,
        int systemCount,
        double offsetY,
        IReadOnlyCollection<NoteEvent> selection,
        long? playheadTick,
        double pixelsPerDip)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(layout);
        var ctx = new Context(dc, layout, selection, pixelsPerDip);
        dc.PushTransform(new TranslateTransform(0, -offsetY));
        int end = Math.Min(layout.Systems.Count, firstSystem + systemCount);
        for (int i = Math.Max(0, firstSystem); i < end; i++)
        {
            DrawSystem(ctx, layout.Systems[i], i == 0);
            if (playheadTick is long tick)
            {
                DrawPlayhead(ctx, layout.Systems[i], tick);
            }
        }

        dc.Pop();
    }

    private static void DrawSystem(Context c, SystemLayout system, bool first)
    {
        double sp = c.Sp;
        ScoreDocument doc = c.Layout.Document;
        var linePen = c.Pen(Ink, Math.Max(0.8, sp * 0.12));
        var barPen = c.Pen(Ink, Math.Max(1, sp * 0.16));

        // 小節番号（段の最初の小節）
        if (system.Measures.Count > 0)
        {
            double numberY = system.StaffTops.Count > 0 ? system.StaffTops[0] : system.TabTop ?? system.Top;
            c.Text((system.Measures[0].Measure.Index + 1).ToString(CultureInfo.InvariantCulture), system.Left, numberY - (sp * 2.6), sp * 1.2, SubInk, TextFace);
        }

        // 五線
        for (int s = 0; s < system.StaffTops.Count; s++)
        {
            double top = system.StaffTops[s];
            for (int line = 0; line < 5; line++)
            {
                c.Dc.DrawLine(linePen, new Point(system.Left, top + (line * sp)), new Point(system.Right, top + (line * sp)));
            }

            StaffKind kind = doc.Staves[s];
            double x = system.Left + (sp * 0.6);
            switch (kind)
            {
                case StaffKind.Bass:
                    c.Glyph(FClef, x, c.Layout.HeadY(top, 6), Ink);
                    break;
                case StaffKind.Treble8vb:
                    c.Glyph(GClef8vb, x, c.Layout.HeadY(top, 2), Ink);
                    break;
                default:
                    c.Glyph(GClef, x, c.Layout.HeadY(top, 2), Ink);
                    break;
            }

            x = system.Left + (sp * 4);
            int[] positions = KeyPositions(doc.Fifths, kind);
            string sign = doc.Fifths >= 0 ? Sharp : Flat;
            foreach (int pos in positions)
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
        double sysTop = system.StaffTops.Count > 0 ? system.StaffTops[0] : system.TabTop ?? system.Top;
        double sysBottom = system.TabTop is double tb ? c.Layout.StringY(tb, doc.Tuning.Count) : system.StaffTops[^1] + (sp * 4);
        c.Dc.DrawLine(barPen, new Point(system.Left, sysTop), new Point(system.Left, sysBottom));

        foreach (MeasureLayout m in system.Measures)
        {
            DrawMeasure(c, system, m);
        }
    }

    private static void DrawMeasure(Context c, SystemLayout system, MeasureLayout m)
    {
        double sp = c.Sp;
        var barPen = c.Pen(Ink, Math.Max(1, sp * 0.16));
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
        bool lastMeasure = m.Measure.Index == c.Layout.Document.Measures.Count - 1;

        for (int s = 0; s < system.StaffTops.Count; s++)
        {
            double top = system.StaffTops[s];
            c.Dc.DrawLine(barPen, new Point(right, top), new Point(right, top + (sp * 4)));
            IReadOnlyList<ScoreElement> elements = m.Measure.Staves[s];
            for (int e = 0; e < elements.Count; e++)
            {
                ScoreElement element = elements[e];
                double nextX = e + 1 < elements.Count ? m.XOf(elements[e + 1].StartTick) : right + (sp * 1.5);
                DrawElement(c, m, top, element, nextX);
            }
        }

        if (system.TabTop is double tabTop)
        {
            c.Dc.DrawLine(barPen, new Point(right, tabTop), new Point(right, c.Layout.StringY(tabTop, c.Layout.Document.Tuning.Count)));
            foreach (TabNote tab in m.Measure.TabNotes)
            {
                double x = m.XOf(tab.StartTick) + (sp * 0.6);
                if (tab.Position is FretPosition p)
                {
                    double y = c.Layout.StringY(tabTop, p.StringNumber);
                    string text = p.Fret.ToString(CultureInfo.InvariantCulture);
                    double size = c.Layout.TabSpacing * 1.05;
                    double w = size * 0.62 * text.Length;
                    c.Dc.DrawRectangle(Paper, null, new Rect(x - (w / 2) - 1, y - (size * 0.5), w + 2, size));
                    c.CenteredText(text, x, y, size, c.Selected(tab.Source) ? SelectedInk : Ink, TabFace);
                }
                else
                {
                    c.CenteredText("?", x, tabTop - (c.Layout.TabSpacing * 0.8), c.Layout.TabSpacing, WarnInk, BoldFace);
                }
            }
        }

        if (lastMeasure)
        {
            // 終止線
            double bottom = system.TabTop is double tb ? c.Layout.StringY(tb, c.Layout.Document.Tuning.Count) : system.StaffTops[^1] + (sp * 4);
            double top = system.StaffTops.Count > 0 ? system.StaffTops[0] : system.TabTop ?? system.Top;
            c.Dc.DrawRectangle(Ink, null, new Rect(right - (sp * 0.5), top, sp * 0.5, bottom - top));
        }

        if (system.DiagramTop is double diagramTop)
        {
            foreach (ChordDiagramMark mark in m.Measure.Diagrams)
            {
                DrawDiagram(c, mark, m.XOf(mark.Tick) + (sp * 0.6), diagramTop);
            }
        }
    }

    private static void DrawElement(Context c, MeasureLayout m, double top, ScoreElement element, double nextX)
    {
        double sp = c.Sp;
        if (element.IsMeasureRest)
        {
            double cx = m.X + (m.Width / 2) - (sp * 0.6);
            c.Glyph(RestGlyph(NoteValue.Whole), cx, c.Layout.HeadY(top, 6), Ink);
            return;
        }

        double x = m.XOf(element.StartTick);
        if (element.IsRest)
        {
            double restY = element.Duration.Value == NoteValue.Whole ? c.Layout.HeadY(top, 6) : c.Layout.HeadY(top, 4);
            c.Glyph(RestGlyph(element.Duration.Value), x, restY, Ink);
            if (element.Duration.Dotted)
            {
                c.Glyph(Dot, x + (sp * 1.6), c.Layout.HeadY(top, 5), Ink);
            }

            return;
        }

        string head = element.Duration.Value switch
        {
            NoteValue.Whole => HeadWhole,
            NoteValue.Half => HeadHalf,
            _ => HeadBlack,
        };
        double headWidth = element.Duration.Value == NoteValue.Whole ? sp * 1.7 : sp * 1.18;
        var ledgerPen = c.Pen(Ink, Math.Max(0.8, sp * 0.16));
        int previousPos = int.MinValue;
        bool shifted = false;
        foreach (ScoreHead h in element.Heads)
        {
            // 2度でぶつかる音は右にずらす
            shifted = !shifted && h.Position - previousPos == 1;
            previousPos = h.Position;
            double hx = shifted ? x + headWidth : x;
            double y = c.Layout.HeadY(top, h.Position);
            Brush ink = c.Selected(h.Source) ? SelectedInk : Ink;
            foreach (int p in LedgerPositions(h.Position))
            {
                double ly = c.Layout.HeadY(top, p);
                c.Dc.DrawLine(ledgerPen, new Point(hx - (sp * 0.4), ly), new Point(hx + headWidth + (sp * 0.4), ly));
            }

            c.Glyph(head, hx, y, ink);
            if (h.Accidental != Accidental.None)
            {
                string acc = h.Accidental switch
                {
                    Accidental.Sharp => Sharp,
                    Accidental.Flat => Flat,
                    _ => NaturalSign,
                };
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

        if (element.Duration.Value != NoteValue.Whole)
        {
            DrawStem(c, element, x, top, headWidth);
        }
    }

    private static void DrawStem(Context c, ScoreElement element, double x, double top, double headWidth)
    {
        double sp = c.Sp;
        double low = c.Layout.HeadY(top, element.Heads[0].Position);
        double high = c.Layout.HeadY(top, element.Heads[^1].Position);
        var stemPen = c.Pen(Ink, Math.Max(0.8, sp * 0.12));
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

        string? flag = (element.Duration.Value, element.StemUp) switch
        {
            (NoteValue.Eighth, true) => "",
            (NoteValue.Eighth, false) => "",
            (NoteValue.Sixteenth, true) => "",
            (NoteValue.Sixteenth, false) => "",
            (NoteValue.ThirtySecond, true) => "",
            (NoteValue.ThirtySecond, false) => "",
            _ => null,
        };
        if (flag is not null)
        {
            c.Glyph(flag, stemX - (sp * 0.06), tipY, Ink);
        }
    }

    private static void DrawTie(Context c, double x1, double x2, double y, bool stemUp, Brush ink)
    {
        double sp = c.Sp;
        double dir = stemUp ? 1 : -1;
        double startY = y + (dir * sp * 0.6);
        double endX = Math.Max(x1 + sp, x2 - (sp * 0.2));
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(new Point(x1, startY), true, true);
            g.BezierTo(new Point(x1 + ((endX - x1) * 0.3), startY + (dir * sp * 0.9)), new Point(endX - ((endX - x1) * 0.3), startY + (dir * sp * 0.9)), new Point(endX, startY), true, false);
            g.BezierTo(new Point(endX - ((endX - x1) * 0.3), startY + (dir * sp * 0.65)), new Point(x1 + ((endX - x1) * 0.3), startY + (dir * sp * 0.65)), new Point(x1, startY), true, false);
        }

        geometry.Freeze();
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
        var pen = c.Pen(Ink, Math.Max(0.6, sp * 0.1));
        var shape = new ChordShape(mark.Frets);
        int baseFret = shape.BaseFret;

        c.CenteredText(mark.ChordName, centerX, top + (sp * 0.8), sp * 1.5, Ink, BoldFace);
        for (int f = 0; f <= 4; f++)
        {
            double y = gridTop + (f * fretGap);
            var p = f == 0 && baseFret == 1 ? c.Pen(Ink, sp * 0.35) : pen;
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
            else
            {
                double row = fret - baseFret + 0.5;
                if (row is > 0 and < 5)
                {
                    c.Dc.DrawEllipse(Ink, null, new Point(x, gridTop + (row * fretGap)), sp * 0.35, sp * 0.35);
                }
            }
        }
    }

    private static void DrawPlayhead(Context c, SystemLayout system, long tick)
    {
        MeasureLayout? m = system.Measures.FirstOrDefault(ml => tick >= ml.Measure.StartTick && tick < ml.Measure.EndTick);
        if (m is null)
        {
            return;
        }

        double x = m.XOf(tick);
        c.Dc.DrawLine(c.Pen(Brushes.OrangeRed, 1.5), new Point(x, system.Top), new Point(x, system.Top + system.Height));
    }

    /// <summary>調号の各記号の五線上の位置（ト音記号の位置。ヘ音記号は2段下）。</summary>
    internal static int[] KeyPositions(int fifths, StaffKind kind)
    {
        int[] sharps = { 8, 5, 9, 6, 3, 7, 4 };
        int[] flats = { 4, 7, 3, 6, 2, 5, 1 };
        int shift = kind == StaffKind.Bass ? -2 : 0;
        return (fifths >= 0 ? sharps.Take(fifths) : flats.Take(-fifths)).Select(p => p + shift).ToArray();
    }

    /// <summary>加線を引く位置（五線の下は -2, -4…、上は 10, 12…）。</summary>
    internal static IEnumerable<int> LedgerPositions(int position)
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

    private static string TimeDigits(int value) =>
        string.Concat(value.ToString(CultureInfo.InvariantCulture).Select(ch => (char)(0xE080 + (ch - '0'))));

    private static string RestGlyph(NoteValue value) => value switch
    {
        NoteValue.Whole => "",
        NoteValue.Half => "",
        NoteValue.Quarter => "",
        NoteValue.Eighth => "",
        NoteValue.Sixteenth => "",
        _ => "",
    };

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>描画中の共通の値。</summary>
    private sealed class Context(DrawingContext dc, ScoreLayout layout, IReadOnlyCollection<NoteEvent> selection, double pixelsPerDip)
    {
        private readonly Dictionary<(Brush, double), Pen> _pens = new();

        public DrawingContext Dc => dc;

        public ScoreLayout Layout => layout;

        public double Sp => layout.Options.StaffSpace;

        public bool Selected(NoteEvent note) => selection.Contains(note);

        public Pen Pen(Brush brush, double thickness)
        {
            if (!_pens.TryGetValue((brush, thickness), out Pen? pen))
            {
                pen = new Pen(brush, thickness);
                pen.Freeze();
                _pens[(brush, thickness)] = pen;
            }

            return pen;
        }

        /// <summary>記号を描く（y は文字の基準線）。</summary>
        public void Glyph(string text, double x, double baselineY, Brush brush)
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MusicFace, Sp * 4, brush, pixelsPerDip);
            dc.DrawText(ft, new Point(x, baselineY - ft.Baseline));
        }

        /// <summary>文字を描く（x, y は左上）。</summary>
        public void Text(string text, double x, double y, double size, Brush brush, Typeface face)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, pixelsPerDip);
            dc.DrawText(ft, new Point(x, y));
        }

        /// <summary>文字を中央に描く（x, y は中心）。</summary>
        public void CenteredText(string text, double x, double y, double size, Brush brush, Typeface face)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, pixelsPerDip);
            dc.DrawText(ft, new Point(x - (ft.Width / 2), y - (ft.Height / 2)));
        }
    }
}
