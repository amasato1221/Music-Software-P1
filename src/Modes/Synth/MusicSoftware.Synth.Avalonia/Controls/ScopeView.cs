using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace MusicSoftware.Synth.Avalonia.Controls;

/// <summary>オシロスコープ（出力の波形を線で描く。WPF 版の ScopeView と同じ）。</summary>
public sealed class ScopeView : Control
{
    /// <summary>表示するサンプル（-1～1）</summary>
    public static readonly StyledProperty<float[]?> SamplesProperty =
        AvaloniaProperty.Register<ScopeView, float[]?>(nameof(Samples), Array.Empty<float>());

    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x10, 0x18, 0x20));
    private static readonly IPen LinePen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x4C, 0xE0, 0x8A)), 1.2);
    private static readonly IPen CenterPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0x40, 0x50)), 1);

    static ScopeView()
    {
        AffectsRender<ScopeView>(SamplesProperty);
    }

    /// <summary>表示するサンプル</summary>
    public float[]? Samples
    {
        get => GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    /// <summary>
    /// 波形が止まって見えるよう、前半で上向きにゼロをまたぐ位置を返す（見つからなければ 0）。
    /// </summary>
    public static int FindTriggerIndex(IReadOnlyList<float> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        for (int i = 1; i < samples.Count / 2; i++)
        {
            if (samples[i - 1] < 0 && samples[i] >= 0)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>サンプルの値を縦の位置に直す（上が +1、範囲外は端に寄せる）。</summary>
    public static double ToY(float sample, double height) =>
        height / 2 - Math.Clamp(sample, -1f, 1f) * (height / 2 - 2);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width;
        double h = Bounds.Height;
        context.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));
        context.DrawLine(CenterPen, new Point(0, h / 2), new Point(w, h / 2));

        float[] samples = Samples ?? Array.Empty<float>();
        if (samples.Length < 2 || w <= 0 || h <= 0)
        {
            return;
        }

        int start = FindTriggerIndex(samples);
        int count = samples.Length / 2;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(0, ToY(samples[start], h)), false);
            for (int i = 1; i < count; i++)
            {
                ctx.LineTo(new Point(w * i / (count - 1), ToY(samples[start + i], h)));
            }

            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, LinePen, geometry);
    }
}
