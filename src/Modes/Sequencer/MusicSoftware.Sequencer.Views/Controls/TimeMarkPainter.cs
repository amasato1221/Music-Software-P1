using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Views.Controls;

/// <summary>
/// ルーラーにテンポ・拍子の変化の印（「♩=90」「3/4」）を描く（Issue #164。ピアノロール・音声トラック・アレンジ画面で共通）。
/// 小節番号の下（ルーラーの下半分）に、テンポは橙、拍子は水色で書く。同じ位置の印は横に並べる。
/// </summary>
internal static class TimeMarkPainter
{
    private static readonly Brush TempoBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF0, 0xB0, 0x50)));
    private static readonly Brush MeterBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x80, 0xC0, 0xF0)));
    private static readonly Typeface Font = new("Yu Gothic UI");
    private static readonly Brush MarkerBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE0, 0xB0, 0x40)));

    /// <summary>印を描く。</summary>
    /// <param name="dc">描く先（ルーラーの左端が 0 になるよう移してあること）</param>
    /// <param name="project">曲</param>
    /// <param name="tickToX">ティック → X</param>
    /// <param name="fromTick">見えている範囲の始め</param>
    /// <param name="toTick">見えている範囲の終わり</param>
    /// <param name="rulerHeight">ルーラーの高さ</param>
    /// <param name="pixelsPerDip">文字の拡大率</param>
    public static void Draw(DrawingContext dc, SequencerProject project, Func<double, double> tickToX, long fromTick, long toTick, double rulerHeight, double pixelsPerDip)
    {
        long lastTick = long.MinValue;
        double offset = 0;
        foreach (TimeMark mark in TimeChangesViewModel.MarksOf(project, fromTick, toTick))
        {
            offset = mark.Tick == lastTick ? offset : 0;
            lastTick = mark.Tick;
            var text = new FormattedText(mark.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 10, mark.IsTempo ? TempoBrush : MeterBrush, pixelsPerDip);
            dc.DrawText(text, new Point(tickToX(mark.Tick) + 3 + offset, (rulerHeight / 2) - 1));
            offset += text.Width + 4;
        }
    }

    /// <summary>
    /// マーカーの名前を描く（Issue #163。ルーラーの上半分、小節番号の右に「◆名前」を書く）。見えている範囲の少し前から描く（名前の続きが見えるように）。
    /// </summary>
    /// <param name="dc">描く先（ルーラーの左端が 0 になるよう移してあること）</param>
    /// <param name="project">曲</param>
    /// <param name="tickToX">ティック → X</param>
    /// <param name="fromTick">見えている範囲の始め</param>
    /// <param name="toTick">見えている範囲の終わり</param>
    /// <param name="pixelsPerDip">文字の拡大率</param>
    public static void DrawMarkers(DrawingContext dc, SequencerProject project, Func<double, double> tickToX, long fromTick, long toTick, double pixelsPerDip)
    {
        foreach (SongMarker marker in project.Markers)
        {
            if (marker.Tick > toTick || tickToX(marker.Tick) < tickToX(fromTick) - 300)
            {
                continue;
            }

            var text = new FormattedText("◆" + marker.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 10, MarkerBrush, pixelsPerDip);
            dc.DrawText(text, new Point(tickToX(marker.Tick) + 22, 1));
        }
    }

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }
}
