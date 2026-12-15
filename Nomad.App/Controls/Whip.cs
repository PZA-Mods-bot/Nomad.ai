using System.Diagnostics;
using System.Numerics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Nomad.App.Infrastructure;

namespace Nomad.App.Controls;

/// <summary>
/// An easter egg: a whip that hangs coiled on a peg in the chat's left margin. Dragged off it, the whip follows the mouse as a
/// rope would (<see cref="WhipRope"/>). A swing of the hand starts its sound, a swish and then a crack, and when the sound
/// gets to its crack the whip cracks: a burst where its tip is, and <see cref="Cracked"/> is raised. So every swing cracks, and
/// always that long after its swish. Let go, the whip flies back and coils up again. It lies over the whole chat but takes the
/// mouse only where it hangs, and animates only while it is out or a burst is fading.
/// </summary>
public sealed class Whip : Control, ICustomHitTest
{
    /// <summary>
    /// The whip hangs here; when false it fades out and can't be taken.
    /// </summary>
    public static readonly StyledProperty<bool> IsShownProperty = AvaloniaProperty.Register<Whip, bool>(nameof(IsShown));

    /// <summary>
    /// The colour of the peg and of a crack's flash and rings (the text colour, so they show on either theme).
    /// </summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<Whip, IBrush?>(nameof(Foreground));

    /// <summary>
    /// How long the grip takes to reach the hand when the whip is taken.
    /// </summary>
    private const double TakeSeconds = 0.12;

    /// <summary>
    /// How long the whip takes to get back to its peg and coil up when let go.
    /// </summary>
    private const double ReturnSeconds = 0.3;

    /// <summary>
    /// The hand speed, in pixels per second, that makes a swing: a flick of the wrist, not carrying the whip somewhere.
    /// </summary>
    private const float SwingSpeed = 1600f;

    /// <summary>
    /// How long after a swing starts the whip cracks: where the crack is in the sound (0.24 s in), and a moment for the sound
    /// to start playing.
    /// </summary>
    private const double CrackAfter = 0.26;

    /// <summary>
    /// The shortest time between the starts of two swings: the next one's sound cuts this one's off, and by then its crack
    /// has been heard.
    /// </summary>
    private const double SwingPause = 0.45;

    /// <summary>
    /// How long after the whip is taken a swing can start: pulling it off its peg is not one.
    /// </summary>
    private const double TakeSettle = 0.25;

    /// <summary>
    /// How strongly the whip shows while it just hangs there, unnoticed until the mouse is over it.
    /// </summary>
    private const double HangingOpacity = 0.7;

    /// <summary>
    /// The middle of the coil the whip hangs in, from the chat's top left corner: inside the margin left of the transcript.
    /// </summary>
    private static readonly Vector2 Hook = new(24, 46);

    /// <summary>
    /// Where the peg is, from the middle of the coil: under the top of its loops, which hang over it.
    /// </summary>
    private static readonly Vector2 Peg = new(0, -4.5f);

    /// <summary>
    /// Where a press takes the hanging whip: its coil and handle, and a little around them.
    /// </summary>
    private static readonly Rect Holster = new(6, 28, 38, 54);

    /// <summary>
    /// The whip's physics while it is out of its coil.
    /// </summary>
    private readonly WhipRope _rope = new();

    /// <summary>
    /// The bursts of the cracks still fading.
    /// </summary>
    private readonly WhipCracks _cracks = new();

    /// <summary>
    /// The thong's points as it hangs coiled on the peg.
    /// </summary>
    private readonly Vector2[] _coil = new Vector2[WhipRope.PointCount];

    /// <summary>
    /// Where the handle's grip is as the whip hangs.
    /// </summary>
    private readonly Vector2 _coilGrip;

    /// <summary>
    /// The thong's points as drawn: the coil's, the rope's, or on the way back something between them.
    /// </summary>
    private readonly Vector2[] _shown = new Vector2[WhipRope.PointCount];

    /// <summary>
    /// The tip's last positions, read from the rope each frame for the swoosh.
    /// </summary>
    private readonly Vector2[] _tipPath = new Vector2[WhipRope.TipPathLength];

    /// <summary>
    /// The time every moment below is measured on, in seconds.
    /// </summary>
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>
    /// The render frames the whip moves on; they run only while it is out or a burst is fading.
    /// </summary>
    private readonly FrameLoop _frames;

    /// <summary>
    /// Hanging, held, or on its way back.
    /// </summary>
    private WhipState _state;

    /// <summary>
    /// When the whip was taken or let go.
    /// </summary>
    private double _since;

    /// <summary>
    /// When the last frame ran: the rope moves by the time since.
    /// </summary>
    private double _lastFrame;

    /// <summary>
    /// When the last swing started.
    /// </summary>
    private double _lastSwing = double.MinValue;

    /// <summary>
    /// When the swing started whose crack is still to come; null when none is.
    /// </summary>
    private double? _swingSince;

    /// <summary>
    /// The hand was swinging in the last frame: a swing starts when the hand gets fast, not all the while it is.
    /// </summary>
    private bool _swinging;

    /// <summary>
    /// Where the mouse (or the scripted hand) holds the whip.
    /// </summary>
    private Vector2 _hand;

    /// <summary>
    /// How far from the hand the grip was when the whip was taken; the grip eases that distance in.
    /// </summary>
    private Vector2 _slack;

    /// <summary>
    /// Where the grip was let go.
    /// </summary>
    private Vector2 _letGoAt;

    /// <summary>
    /// Where the grip is drawn.
    /// </summary>
    private Vector2 _shownGrip;

    /// <summary>
    /// When <see cref="PlayDemo"/> took the whip; null while the user holds it or nobody does.
    /// </summary>
    private double? _demoSince;

    static Whip()
    {
        AffectsRender<Whip>(ForegroundProperty);
    }

    public Whip()
    {
        _coilGrip = WhipRope.Coil(Hook, _coil);
        _frames = new FrameLoop(this, OnFrame);
        Cursor = new Cursor(StandardCursorType.Hand);
        Opacity = 0;
        Transitions = new Transitions
        {
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() },
        };
        Hang();
    }

    /// <summary>
    /// The whip cracked. The argument is true for a scripted crack (<see cref="PlayDemo"/>), false for the user's.
    /// </summary>
    public event Action<bool>? Cracked;

    public bool IsShown
    {
        get => GetValue(IsShownProperty);
        set => SetValue(IsShownProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>
    /// The time on <see cref="_clock"/>, in seconds.
    /// </summary>
    private double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>
    /// The mouse reaches the whip only where it hangs; everywhere else the chat under it gets the mouse.
    /// </summary>
    public bool HitTest(Point point) => IsShown && Holster.Contains(point);

    /// <summary>
    /// <c>--dev-whip</c>: takes the whip off its peg and cracks it once, as a hand would (<see cref="WhipDemo"/>).
    /// </summary>
    public void PlayDemo()
    {
        if (!IsShown || _state == WhipState.Held) return;

        Take(_coilGrip);
        _demoSince = Now;
    }

    public override void Render(DrawingContext context)
    {
        var color = (Foreground as ISolidColorBrush)?.Color ?? Colors.White;
        WhipPainter.DrawPeg(context, Hook + Peg, color);

        if (_state == WhipState.Held)
        {
            _rope.CopyTipPath(_tipPath);
            WhipPainter.DrawSwoosh(context, _tipPath);
        }

        WhipPainter.DrawWhip(context, _shownGrip, _shown);
        _cracks.Draw(context, color, Now);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsShownProperty && !IsShown && _state != WhipState.Hanging) Hang();
        if (change.Property == IsShownProperty || change.Property == IsPointerOverProperty) UpdateOpacity();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Hang();
        _frames.Stop();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        var mine = _state == WhipState.Held && _demoSince is null;
        if (!IsShown || mine || !point.Properties.IsLeftButtonPressed) return;

        e.Pointer.Capture(this);
        e.Handled = true;
        _demoSince = null;
        Take(ToVector(point.Position));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_state == WhipState.Held && _demoSince is null) _hand = ToVector(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_state != WhipState.Held || _demoSince is not null) return;

        LetGo();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_state == WhipState.Held && _demoSince is null) LetGo();
    }

    /// <summary>
    /// The whip is in the hand, from wherever it was: hanging, or on its way back (then it carries on from there).
    /// </summary>
    private void Take(Vector2 hand)
    {
        _rope.Reset(_shownGrip, _shown);
        _hand = hand;
        _slack = _shownGrip - hand;
        _swinging = false;
        Begin(WhipState.Held);
    }

    private void LetGo()
    {
        _letGoAt = _rope.Grip;
        _demoSince = null;
        CancelSwing();
        Begin(WhipState.Returning);
    }

    private void Begin(WhipState state)
    {
        // The frames may have been idle: the first one then starts from now, not from when they last ran.
        if (_state == WhipState.Hanging) _lastFrame = Now;

        _state = state;
        _since = Now;
        _frames.Update(true);
        UpdateOpacity();
    }

    /// <summary>
    /// The whip is coiled on its peg, at rest.
    /// </summary>
    private void Hang()
    {
        _state = WhipState.Hanging;
        _demoSince = null;
        CancelSwing();
        _rope.Reset(_coilGrip, _coil);
        _coil.CopyTo(_shown, 0);
        _shownGrip = _coilGrip;
        UpdateOpacity();
        InvalidateVisual();
    }

    private void UpdateOpacity()
    {
        var noticed = _state != WhipState.Hanging || IsPointerOver;
        Opacity = !IsShown ? 0 : noticed ? 1 : HangingOpacity;
    }

    private void OnFrame(TimeSpan time)
    {
        var now = Now;
        var seconds = (float)(now - _lastFrame);
        _lastFrame = now;

        if (_demoSince is { } demo) FollowDemo(now - demo);
        if (_state == WhipState.Held) Swing(now, seconds);
        else if (_state == WhipState.Returning) Return(now, seconds);

        _cracks.Forget(now);
        _frames.Update(_state != WhipState.Hanging || _cracks.Any);
        InvalidateVisual();
    }

    private void FollowDemo(double seconds)
    {
        if (seconds < WhipDemo.Seconds(Bounds.Size, _coilGrip)) _hand = WhipDemo.Hand(seconds, Bounds.Size, _coilGrip);
        else LetGo();
    }

    private void Swing(double now, float seconds)
    {
        // The grip eases from where it was to the hand, rather than jumping there.
        var taken = Ease(Math.Min(1, (now - _since) / TakeSeconds));
        _rope.Advance(_hand + (_slack * (1 - taken)), seconds);
        _rope.Points.CopyTo(_shown);
        _shownGrip = _rope.Grip;

        ListenForSwing(now);
        if (_swingSince is { } swing && now - swing >= CrackAfter) Crack(now);
    }

    /// <summary>
    /// A swing starts when the hand gets fast: its sound starts with it, the swish first, and its crack is to come.
    /// </summary>
    private void ListenForSwing(double now)
    {
        var swinging = _rope.GripSpeed > SwingSpeed;
        var ready = now - _since > TakeSettle && now - _lastSwing > SwingPause;
        if (swinging && !_swinging && ready)
        {
            _lastSwing = now;
            _swingSince = now;
            WhipSound.Play();
        }

        _swinging = swinging;
    }

    /// <summary>
    /// The sound has got to its crack: the burst shows where the tip is now.
    /// </summary>
    private void Crack(double now)
    {
        _swingSince = null;
        var tip = _rope.Points[^1];
        _cracks.Add(new Point(tip.X, tip.Y), now);
        if (_demoSince is { } demo) Console.Error.WriteLine($"--dev-whip: crack at {tip}, {now - demo:0.00} s in");

        Cracked?.Invoke(_demoSince is not null);
    }

    /// <summary>
    /// The whip left the hand before its swing cracked: the sound stops short of its crack.
    /// </summary>
    private void CancelSwing()
    {
        if (_swingSince is null) return;

        _swingSince = null;
        WhipSound.Stop();
    }

    /// <summary>
    /// On its way back the thong keeps swinging behind the grip, and is wound into its coil as it arrives.
    /// </summary>
    private void Return(double now, float seconds)
    {
        var done = Math.Min(1, (now - _since) / ReturnSeconds);
        var eased = Ease(done);
        _rope.Advance(Vector2.Lerp(_letGoAt, _coilGrip, eased), seconds);

        var points = _rope.Points;
        for (var i = 0; i < points.Length; i++)
        {
            _shown[i] = Vector2.Lerp(points[i], _coil[i], eased);
        }

        _shownGrip = _rope.Grip;
        if (done >= 1) Hang();
    }

    /// <summary>
    /// Cubic ease out.
    /// </summary>
    private static float Ease(double amount)
    {
        var left = 1 - amount;
        return (float)(1 - (left * left * left));
    }

    private static Vector2 ToVector(Point point) => new((float)point.X, (float)point.Y);

    private enum WhipState
    {
        /// <summary>
        /// Coiled on its peg.
        /// </summary>
        Hanging,

        /// <summary>
        /// In the hand, following the mouse.
        /// </summary>
        Held,

        /// <summary>
        /// Let go, flying back to its peg.
        /// </summary>
        Returning,
    }
}
