using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Nomad.App.Controls;

/// <summary>
/// The bursts where the whip cracked: a flash, two shock rings that spread and thin, and sparks thrown outwards, all gone in
/// under half a second.
/// </summary>
internal sealed class WhipCracks
{
    /// <summary>
    /// How long a burst lasts.
    /// </summary>
    private const double Seconds = 0.45;

    /// <summary>
    /// How many sparks a burst throws.
    /// </summary>
    private const int SparkCount = 10;

    /// <summary>
    /// The share of a burst's life its flash lasts.
    /// </summary>
    private const double FlashShare = 0.22;

    /// <summary>
    /// The share of a burst's life after which its second ring starts.
    /// </summary>
    private const double SecondRingDelay = 0.15;

    /// <summary>
    /// The sparks' colour: hot, on either theme.
    /// </summary>
    private static readonly Color SparkColor = Color.Parse("#F2B65A");

    /// <summary>
    /// The bursts still fading, oldest first.
    /// </summary>
    private readonly List<Crack> _cracks = [];

    /// <summary>
    /// A burst is still fading.
    /// </summary>
    public bool Any => _cracks.Count > 0;

    /// <summary>
    /// A crack at <paramref name="at"/>, at the time <paramref name="now"/> (seconds, on the caller's clock).
    /// </summary>
    public void Add(Point at, double now)
    {
        var angles = new double[SparkCount];
        var reaches = new double[SparkCount];
        for (var i = 0; i < SparkCount; i++)
        {
            // Spread around the circle, each a little off its place and thrown a different distance.
            angles[i] = (i + Random.Shared.NextDouble()) * Math.Tau / SparkCount;
            reaches[i] = 26 + (Random.Shared.NextDouble() * 34);
        }

        _cracks.Add(new Crack(at, now, angles, reaches));
    }

    /// <summary>
    /// Drops the bursts that have faded out.
    /// </summary>
    public void Forget(double now) => _cracks.RemoveAll(crack => now - crack.Since >= Seconds);

    /// <summary>
    /// Every burst as it looks at <paramref name="now"/>, its flash and rings in <paramref name="color"/>.
    /// </summary>
    public void Draw(DrawingContext context, Color color, double now)
    {
        foreach (var crack in _cracks)
        {
            var age = (now - crack.Since) / Seconds;
            if (age is < 0 or >= 1) continue;

            DrawFlash(context, crack.At, color, age);
            DrawRing(context, crack.At, color, age, radius: 6, spread: 46, opacity: 0.75);
            DrawRing(context, crack.At, color, (age - SecondRingDelay) / (1 - SecondRingDelay), radius: 4, spread: 26, opacity: 0.4);
            DrawSparks(context, crack, age);
        }
    }

    /// <summary>
    /// A bright disc that swells and is gone in the first fifth of the burst.
    /// </summary>
    private static void DrawFlash(DrawingContext context, Point at, Color color, double age)
    {
        if (age >= FlashShare) return;

        var done = age / FlashShare;
        var radius = 4 + (16 * done);
        context.DrawEllipse(new ImmutableSolidColorBrush(color, 0.85 * (1 - done)), null, at, radius, radius);
    }

    /// <summary>
    /// A ring that spreads fast and slows (cubic ease out), thinning and fading as it goes.
    /// </summary>
    private static void DrawRing(DrawingContext context, Point at, Color color, double age, double radius, double spread, double opacity)
    {
        if (age <= 0) return;

        var left = 1 - age;
        var size = radius + (spread * (1 - (left * left * left)));
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(color, opacity * Math.Pow(left, 1.5)), 0.5 + (2 * left));
        context.DrawEllipse(null, pen, at, size, size);
    }

    /// <summary>
    /// Short streaks thrown outwards, each its own way and distance, shortening and fading as they go.
    /// </summary>
    private static void DrawSparks(DrawingContext context, Crack crack, double age)
    {
        var left = 1 - age;
        var thrown = 1 - (left * left * left);
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(SparkColor, left), 1.5, lineCap: PenLineCap.Round);
        for (var i = 0; i < SparkCount; i++)
        {
            var direction = new Vector(Math.Cos(crack.Angles[i]), Math.Sin(crack.Angles[i]));
            var from = 10 + (crack.Reaches[i] * thrown);
            var length = 3 + (12 * left);
            context.DrawLine(pen, crack.At + (direction * from), crack.At + (direction * (from + length)));
        }
    }

    /// <summary>
    /// One burst: where and when, and each spark's direction and how far it is thrown.
    /// </summary>
    private sealed record Crack(Point At, double Since, double[] Angles, double[] Reaches);
}
