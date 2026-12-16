using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia.Controls;

/// <summary>
/// ルーラーにテンポ・拍子の変化の印（「♩=90」「3/4」）を描く（Issue #164。ピアノロール・音声トラック・アレンジ画面で共通。WPF 版と同じ）。
/// 小節番号の下（ルーラーの下半分）に、テンポは橙、拍子は水色で書く。同じ位置の印は横に並べる。
/// </summary>
internal static class TimeMarkPainter
{
    private static readonly IBrush TempoBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xF0, 0xB0, 0x50));
    private static readonly IBrush MeterBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x80, 0xC0, 0xF0));
    private static readonly IBrush MarkerBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE0, 0xB0, 0x40));

    /// <summary>印を描く。</summary>
    /// <param name="dc">描く先（ルーラーの左端が 0 になるよう移してあること）</param>
    /// <param name="project">曲</param>
    /// <param name="tickToX">ティック → X</param>
    /// <param name="fromTick">見えている範囲の始め</param>
    /// <param name="toTick">見えている範囲の終わり</param>
    /// <param name="rulerHeight">ルーラーの高さ</param>
    public static void Draw(DrawingContext dc, SequencerProject project, Func<double, double> tickToX, long fromTick, long toTick, double rulerHeight)
    {
        long lastTick = long.MinValue;
        double offset = 0;
        foreach (TimeMark mark in TimeChangesViewModel.MarksOf(project, fromTick, toTick))
        {
            offset = mark.Tick == lastTick ? offset : 0;
            lastTick = mark.Tick;
            var text = new FormattedText(mark.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, mark.IsTempo ? TempoBrush : MeterBrush);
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
    public static void DrawMarkers(DrawingContext dc, SequencerProject project, Func<double, double> tickToX, long fromTick, long toTick)
    {
        foreach (SongMarker marker in project.Markers)
        {
            if (marker.Tick > toTick || tickToX(marker.Tick) < tickToX(fromTick) - 300)
            {
                continue;
            }

            var text = new FormattedText("◆" + marker.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, 10, MarkerBrush);
            dc.DrawText(text, new Point(tickToX(marker.Tick) + 22, 1));
        }
    }
}
