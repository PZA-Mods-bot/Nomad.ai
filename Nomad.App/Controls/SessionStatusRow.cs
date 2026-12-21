using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nomad.App.Controls;

/// <summary>
/// Keep the project and model controls on one line and let a vertical wheel scroll the overflow horizontally.
/// </summary>
public sealed class SessionStatusRow : ScrollViewer
{
    /// <summary>
    /// Runs only while a wheel movement is settling.
    /// </summary>
    private readonly FrameLoop _frames;

    /// <summary>
    /// First frame of the current wheel movement.
    /// </summary>
    private TimeSpan? _start;

    /// <summary>
    /// Offset when the last wheel event arrived.
    /// </summary>
    private double _from;

    /// <summary>
    /// Pending horizontal destination, including consecutive wheel notches.
    /// </summary>
    private double? _target;

    /// <summary>
    /// Use the standard scroll viewer template and scrollbar styles.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <summary>
    /// Prepare a frame callback for wheel scrolling.
    /// </summary>
    public SessionStatusRow()
    {
        _frames = new FrameLoop(this, ScrollFrame);
    }

    /// <summary>
    /// Compact the controls based on the viewport, before measuring their full width.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Content is Grid row) row.Classes.Set("tiny", availableSize.Width < 490);

        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// Let horizontal gestures and the scrollbar take over immediately.
    /// </summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var limit = Extent.Width - Viewport.Width;
        if (limit <= 0 || e.KeyModifiers != KeyModifiers.None || e.Delta.X != 0 || e.Delta.Y == 0)
        {
            StopGlide();
            base.OnPointerWheelChanged(e);
            return;
        }

        _from = Offset.X;
        _target = Math.Clamp((_target ?? _from) - e.Delta.Y * 96, 0, limit);
        _start = null;
        _frames.Update(true);
        e.Handled = true;
    }

    /// <summary>
    /// A scrollbar drag interrupts the wheel animation.
    /// </summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        StopGlide();
        base.OnPointerPressed(e);
    }

    /// <summary>
    /// Ease to the latest destination over 160 milliseconds.
    /// </summary>
    private void ScrollFrame(TimeSpan time)
    {
        if (_target is not { } target) return;

        _start ??= time;
        var remaining = Math.Max(0, 1 - (time - _start.Value).TotalMilliseconds / 160);
        Offset = Offset.WithX(target + (_from - target) * remaining * remaining * remaining);

        if (remaining == 0) StopGlide();
    }

    /// <summary>
    /// Start the next scroll from the actual viewport position.
    /// </summary>
    private void StopGlide()
    {
        _frames.Stop();
        _target = null;
    }
}
