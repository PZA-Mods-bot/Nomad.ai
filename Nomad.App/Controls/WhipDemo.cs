using System.Numerics;
using Avalonia;

namespace Nomad.App.Controls;

/// <summary>
/// <c>--dev-whip</c>: the path a hand takes to crack the whip once, for screenshots: off the hook and out over the chat at a
/// carrying pace, a wind-up back and up, a fast strike across (the swing that cracks), and a snap back.
/// </summary>
internal static class WhipDemo
{
    /// <summary>
    /// How fast the hand carries the whip to the middle of the view, on average, in pixels per second: slow enough not to be
    /// a swing, however large the view.
    /// </summary>
    private const float CarrySpeed = 800f;

    /// <summary>
    /// The shortest the carry takes, in a small view.
    /// </summary>
    private const double ShortestCarry = 0.5;

    /// <summary>
    /// How long the hand holds the whip after its flick, before letting it go back to its hook.
    /// </summary>
    private const double Hold = 1.4;

    /// <summary>
    /// The flick: how long each move takes and where it ends, in pixels from the middle of the view (the same flick whatever
    /// the view's size). The wind-up, the strike, the snap back.
    /// </summary>
    private static readonly (double Seconds, float X, float Y)[] Flick =
    [
        (0.35, -170, -90),
        (0.09, 190, 0),
        (0.06, 20, -35),
    ];

    /// <summary>
    /// How long the hand holds the whip, from taking it at <paramref name="hook"/> to letting it go, in a chat this large.
    /// </summary>
    public static double Seconds(Size view, Vector2 hook) => Carry(view, hook) + Flick.Sum(move => move.Seconds) + Hold;

    /// <summary>
    /// Where the hand is <paramref name="seconds"/> after it took the whip at <paramref name="hook"/>, in a chat this large.
    /// </summary>
    public static Vector2 Hand(double seconds, Size view, Vector2 hook)
    {
        var middle = Middle(view);
        var carry = Carry(view, hook);
        if (seconds < carry) return Vector2.Lerp(hook, middle, Smooth(seconds / carry));

        var from = middle;
        var since = carry;
        foreach (var (lasts, x, y) in Flick)
        {
            var to = middle + new Vector2(x, y);
            if (seconds < since + lasts) return Vector2.Lerp(from, to, Smooth((seconds - since) / lasts));

            from = to;
            since += lasts;
        }

        return from;
    }

    /// <summary>
    /// How long the carry from the hook to the middle of the view takes.
    /// </summary>
    private static double Carry(Size view, Vector2 hook) => Math.Max(ShortestCarry, (Middle(view) - hook).Length() / CarrySpeed);

    private static Vector2 Middle(Size view) => new((float)view.Width / 2, (float)view.Height / 2);

    /// <summary>
    /// Eases in and out, as a hand starts and stops.
    /// </summary>
    private static float Smooth(double amount) => (float)(amount * amount * (3 - (2 * amount)));
}
