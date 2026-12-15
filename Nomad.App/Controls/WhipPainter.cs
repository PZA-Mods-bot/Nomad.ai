using System.Numerics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Nomad.App.Controls;

/// <summary>
/// Draws the whip: a leather thong that thins and pales towards its tip, a dark handle with brass at both ends, the peg it
/// hangs on, and the swoosh its tip leaves when it moves fast.
/// </summary>
internal static class WhipPainter
{
    /// <summary>
    /// The lines each segment of the thong is drawn as, along a curve through its points, so a sharp bend stays round.
    /// </summary>
    private const int Smoothing = 3;

    /// <summary>
    /// How thick the handle is drawn.
    /// </summary>
    private const double HandleWidth = 5.5;

    /// <summary>
    /// How thick the thong is where it leaves the handle.
    /// </summary>
    private const double ThongWidth = 3.4;

    /// <summary>
    /// How thick the thong is at its tip.
    /// </summary>
    private const double TipWidth = 1.1;

    /// <summary>
    /// The size of the peg the whip hangs on.
    /// </summary>
    private const double PegRadius = 2.4;

    /// <summary>
    /// The tip speed, in pixels per second, from which its path shows as a swoosh.
    /// </summary>
    private const float SwooshFrom = 3500f;

    /// <summary>
    /// The tip speed at which the swoosh shows at full strength: what a good flick gets the tip to.
    /// </summary>
    private const float SwooshFull = 7500f;

    /// <summary>
    /// How strongly the swoosh shows at its newest end at full speed.
    /// </summary>
    private const double SwooshOpacity = 0.6;

    /// <summary>
    /// The thong's colour where it leaves the handle.
    /// </summary>
    private static readonly Color Leather = Color.Parse("#9C6B3F");

    /// <summary>
    /// The thong's colour at its tip, and the swoosh's.
    /// </summary>
    private static readonly Color TipLeather = Color.Parse("#D2B185");

    /// <summary>
    /// The handle's colour.
    /// </summary>
    private static readonly Color HandleLeather = Color.Parse("#5F3D22");

    /// <summary>
    /// The colour of the handle's pommel and ferrule.
    /// </summary>
    private static readonly Color Brass = Color.Parse("#C9A467");

    /// <summary>
    /// One pen per segment of the thong, each thinner and paler than the one before.
    /// </summary>
    private static readonly IPen[] ThongPens = MakeThongPens();

    /// <summary>
    /// One pen per strength of the swoosh, from invisible to full, so drawing it makes no new brushes each frame.
    /// </summary>
    private static readonly IPen[] SwooshPens = MakeSwooshPens();

    /// <summary>
    /// The handle's pen.
    /// </summary>
    private static readonly IPen HandlePen = new ImmutablePen(new ImmutableSolidColorBrush(HandleLeather), HandleWidth, lineCap: PenLineCap.Round);

    /// <summary>
    /// The pen of the brass bands across the handle.
    /// </summary>
    private static readonly IPen BrassPen = new ImmutablePen(new ImmutableSolidColorBrush(Brass), HandleWidth);

    /// <summary>
    /// The whip itself: the thong through <paramref name="points"/>, and the handle from <paramref name="grip"/> to the first.
    /// </summary>
    public static void DrawWhip(DrawingContext context, Vector2 grip, ReadOnlySpan<Vector2> points)
    {
        DrawThong(context, points);
        DrawHandle(context, grip, points[0]);
    }

    /// <summary>
    /// The peg the coiled whip hangs on; it stays when the whip is taken.
    /// </summary>
    public static void DrawPeg(DrawingContext context, Vector2 at, Color color)
    {
        var brush = new ImmutableSolidColorBrush(color, 0.5);
        context.DrawEllipse(brush, null, ToPoint(at), PegRadius, PegRadius);
    }

    /// <summary>
    /// The tip's last positions (one per simulation step, oldest first) as a line that fades towards its older end and shows
    /// only where the tip was fast.
    /// </summary>
    public static void DrawSwoosh(DrawingContext context, ReadOnlySpan<Vector2> path)
    {
        for (var i = 1; i < path.Length; i++)
        {
            var speed = (path[i] - path[i - 1]).Length() / WhipRope.StepSeconds;
            var fast = Math.Clamp((speed - SwooshFrom) / (SwooshFull - SwooshFrom), 0, 1);
            var fresh = i / (float)path.Length;
            var strength = (int)(fast * fresh * (SwooshPens.Length - 1));
            if (strength > 0) context.DrawLine(SwooshPens[strength], ToPoint(path[i - 1]), ToPoint(path[i]));
        }
    }

    /// <summary>
    /// The thong, each segment in its own pen along a curve through the points.
    /// </summary>
    private static void DrawThong(DrawingContext context, ReadOnlySpan<Vector2> points)
    {
        for (var i = 0; i < points.Length - 1; i++)
        {
            var before = points[Math.Max(i - 1, 0)];
            var after = points[Math.Min(i + 2, points.Length - 1)];
            var from = points[i];
            for (var part = 1; part <= Smoothing; part++)
            {
                var to = Curve(before, points[i], points[i + 1], after, part / (float)Smoothing);
                context.DrawLine(ThongPens[i], ToPoint(from), ToPoint(to));
                from = to;
            }
        }
    }

    /// <summary>
    /// The handle, with brass at both ends.
    /// </summary>
    private static void DrawHandle(DrawingContext context, Vector2 grip, Vector2 end)
    {
        context.DrawLine(HandlePen, ToPoint(grip), ToPoint(end));

        // Brass: the pommel at the grip, and the ferrule where the thong leaves.
        context.DrawLine(BrassPen, ToPoint(Vector2.Lerp(grip, end, 0.04f)), ToPoint(Vector2.Lerp(grip, end, 0.15f)));
        context.DrawLine(BrassPen, ToPoint(Vector2.Lerp(grip, end, 0.86f)), ToPoint(Vector2.Lerp(grip, end, 0.96f)));
    }

    /// <summary>
    /// The point <paramref name="along"/> (0–1) the way from <paramref name="b"/> to <paramref name="c"/> on the Catmull-Rom
    /// curve through the four points.
    /// </summary>
    private static Vector2 Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float along)
    {
        var squared = along * along;
        var cubed = squared * along;
        return 0.5f * ((2 * b)
            + ((c - a) * along)
            + (((2 * a) - (5 * b) + (4 * c) - d) * squared)
            + (((3 * b) - a - (3 * c) + d) * cubed));
    }

    /// <summary>
    /// The thong's pens, from thick dark leather at the handle to a thin pale tip.
    /// </summary>
    private static IPen[] MakeThongPens()
    {
        var pens = new IPen[WhipRope.PointCount - 1];
        for (var i = 0; i < pens.Length; i++)
        {
            var along = i / (double)(pens.Length - 1);
            var width = ThongWidth + ((TipWidth - ThongWidth) * along);
            pens[i] = new ImmutablePen(new ImmutableSolidColorBrush(Mix(Leather, TipLeather, along)), width, lineCap: PenLineCap.Round);
        }

        return pens;
    }

    /// <summary>
    /// The swoosh's pens, evenly from invisible to <see cref="SwooshOpacity"/>.
    /// </summary>
    private static IPen[] MakeSwooshPens()
    {
        var pens = new IPen[16];
        for (var i = 0; i < pens.Length; i++)
        {
            var opacity = SwooshOpacity * i / (pens.Length - 1);
            pens[i] = new ImmutablePen(new ImmutableSolidColorBrush(TipLeather, opacity), 1.6, lineCap: PenLineCap.Round);
        }

        return pens;
    }

    /// <summary>
    /// The colour <paramref name="amount"/> (0–1) of the way from one to the other.
    /// </summary>
    private static Color Mix(Color from, Color to, double amount) =>
        Color.FromRgb(
            (byte)(from.R + ((to.R - from.R) * amount)),
            (byte)(from.G + ((to.G - from.G) * amount)),
            (byte)(from.B + ((to.B - from.B) * amount)));

    /// <summary>
    /// The rope's coordinates as Avalonia's.
    /// </summary>
    private static Point ToPoint(Vector2 vector) => new(vector.X, vector.Y);
}
