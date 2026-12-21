using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nomad.App.Controls;

/// <summary>
/// Single-line sidebar title. Skia uses grayscale antialiasing inside an opacity mask, so mask only the fading end.
/// </summary>
public sealed class SessionTitle : TextBlock
{
    /// <summary>
    /// Fade the same width as the project name below.
    /// </summary>
    private const double FadeWidth = 28;

    /// <summary>
    /// The mask is relative to the final strip, independent of the title width.
    /// </summary>
    private static readonly IBrush Fade = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1) },
    };

    /// <summary>
    /// Keep the sidebar's existing text styles.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>
    /// Draw the readable portion directly onto the row, leaving subpixel smoothing available.
    /// </summary>
    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        var width = Bounds.Width;
        if (width <= FadeWidth || TextLayout.WidthIncludingTrailingWhitespace <= width + 0.5)
        {
            base.RenderTextLayout(context, origin);
            return;
        }

        var start = width - FadeWidth;
        using (context.PushClip(new Rect(0, 0, start, Bounds.Height)))
            base.RenderTextLayout(context, origin);

        var tail = new Rect(start, 0, FadeWidth, Bounds.Height);
        using (context.PushClip(tail))
        using (context.PushOpacityMask(Fade, tail))
            base.RenderTextLayout(context, origin);
    }
}
