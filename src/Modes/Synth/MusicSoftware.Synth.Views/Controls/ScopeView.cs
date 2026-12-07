using System.Windows;
using System.Windows.Media;

namespace MusicSoftware.Synth.Views.Controls;

/// <summary>オシロスコープ（出力の波形を線で描く）。</summary>
public sealed class ScopeView : FrameworkElement
{
    /// <summary>表示するサンプル（-1～1）</summary>
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(float[]), typeof(ScopeView),
        new FrameworkPropertyMetadata(Array.Empty<float>(), FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Background = new SolidColorBrush(Color.FromRgb(0x10, 0x18, 0x20));
    private static readonly Pen LinePen = new(new SolidColorBrush(Color.FromRgb(0x4C, 0xE0, 0x8A)), 1.2);
    private static readonly Pen CenterPen = new(new SolidColorBrush(Color.FromRgb(0x30, 0x40, 0x50)), 1);

    static ScopeView()
    {
        Background.Freeze();
        LinePen.Freeze();
        CenterPen.Freeze();
    }

    /// <summary>表示するサンプル</summary>
    public float[] Samples
    {
        get => (float[])GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
        dc.DrawLine(CenterPen, new Point(0, h / 2), new Point(w, h / 2));

        float[] samples = Samples ?? Array.Empty<float>();
        if (samples.Length < 2 || w <= 0 || h <= 0)
        {
            return;
        }

        // 波形が止まって見えるよう、前半で上向きにゼロをまたぐ位置から描く
        int start = 0;
        for (int i = 1; i < samples.Length / 2; i++)
        {
            if (samples[i - 1] < 0 && samples[i] >= 0)
            {
                start = i;
                break;
            }
        }

        int count = samples.Length / 2;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            for (int i = 0; i < count; i++)
            {
                double x = w * i / (count - 1);
                double y = h / 2 - Math.Clamp(samples[start + i], -1f, 1f) * (h / 2 - 2);
                if (i == 0)
                {
                    ctx.BeginFigure(new Point(x, y), false, false);
                }
                else
                {
                    ctx.LineTo(new Point(x, y), true, false);
                }
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, LinePen, geometry);
    }
}
