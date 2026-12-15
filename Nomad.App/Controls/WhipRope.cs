using System.Numerics;

namespace Nomad.App.Controls;

/// <summary>
/// The whip's physics: a stiff handle held at its grip, and a thong of points on fixed-length segments (Verlet integration with
/// position constraints) that get lighter towards the tip. A flick of the handle sends a wave down the thong that speeds up as
/// the thong thins, as a real whip's does.
/// </summary>
internal sealed class WhipRope
{
    /// <summary>
    /// The thong's points, the first where it leaves the handle and the last its tip.
    /// </summary>
    public const int PointCount = 30;

    /// <summary>
    /// The distance between two neighbouring points of the thong, in pixels.
    /// </summary>
    public const float SegmentLength = 9f;

    /// <summary>
    /// The handle's length from the grip to where the thong leaves it, in pixels.
    /// </summary>
    public const float HandleLength = 26f;

    /// <summary>
    /// The simulation's fixed step: small, so a tip at full speed moves a segment or two per step and the constraints hold.
    /// </summary>
    public const float StepSeconds = 1f / 480;

    /// <summary>
    /// How many of the tip's last positions are kept, one per step (about 80 ms): the arc its swoosh is drawn along.
    /// </summary>
    public const int TipPathLength = 40;

    /// <summary>
    /// The longest time one call simulates: a frame that took longer (the window was dragged) does not fling the whip.
    /// </summary>
    private const float LongestAdvance = 1f / 20;

    /// <summary>
    /// How many times a step brings the segments back to their length: enough for the thong to stay nearly unstretched.
    /// </summary>
    private const int Iterations = 10;

    /// <summary>
    /// How fast the thong falls, in pixels per second squared.
    /// </summary>
    private const float Gravity = 4200f;

    /// <summary>
    /// The share of its speed the thong loses to the air each second.
    /// </summary>
    private const float Drag = 5f;

    /// <summary>
    /// How much lighter the tip is than the thong's first point: the taper that speeds the wave up.
    /// </summary>
    private const float TipLightness = 9f;

    /// <summary>
    /// The sideways grip speed, in pixels per second, at which the handle has leaned most of the way it can.
    /// </summary>
    private const float LeanSpeed = 900f;

    /// <summary>
    /// The furthest the handle leans from upright, in radians: it tips into a sideways movement as a wrist would, and never
    /// turns over or spins around the hand.
    /// </summary>
    private const float MaxLean = 1.1f;

    /// <summary>
    /// How fast the handle swings to where it leans, in radians per second.
    /// </summary>
    private const float WristFrequency = 30f;


    /// <summary>
    /// The angle of a handle that points straight up.
    /// </summary>
    private const float Upright = -MathF.PI / 2;

    /// <summary>
    /// How much of that swing is damped (1 would stop it dead on its target): a little springy, as a wrist is.
    /// </summary>
    private const float WristDamping = 0.85f;

    /// <summary>
    /// How long the grip's speed is averaged over, in seconds, so one jittery mouse sample does not turn the handle.
    /// </summary>
    private const float VelocitySmoothing = 0.035f;

    /// <summary>
    /// The radius of the coil's outer loop when the whip hangs on its hook.
    /// </summary>
    private const float CoilRadius = 11f;

    /// <summary>
    /// How much each segment of the coil winds inwards, so its loops lie inside one another.
    /// </summary>
    private const float CoilTightening = 0.15f;

    /// <summary>
    /// Where on the coil the thong leaves the handle, as an angle: its right side, so the handle hangs down from there.
    /// </summary>
    private const float CoilStart = 0.15f;

    /// <summary>
    /// The thong's points now.
    /// </summary>
    private readonly Vector2[] _points = new Vector2[PointCount];

    /// <summary>
    /// The points a step ago: what each has moved since is its speed.
    /// </summary>
    private readonly Vector2[] _previous = new Vector2[PointCount];

    /// <summary>
    /// How easily each point is moved: 0 for the first (the handle holds it), more the nearer the tip.
    /// </summary>
    private readonly float[] _inverseMass = new float[PointCount];

    /// <summary>
    /// The tip's last positions, as a ring.
    /// </summary>
    private readonly Vector2[] _tipPath = new Vector2[TipPathLength];

    /// <summary>
    /// Where in the ring the tip's next position goes: the oldest one's place.
    /// </summary>
    private int _tipPathNext;

    /// <summary>
    /// Where the handle is held.
    /// </summary>
    private Vector2 _grip;

    /// <summary>
    /// The grip's speed, averaged over a moment.
    /// </summary>
    private Vector2 _gripVelocity;

    /// <summary>
    /// The direction the handle points from the grip, as an angle; up at first.
    /// </summary>
    private float _angle = Upright;

    /// <summary>
    /// How fast the handle is turning.
    /// </summary>
    private float _angularVelocity;

    /// <summary>
    /// The time given to <see cref="Advance"/> that was too short for a step yet.
    /// </summary>
    private float _carry;

    public WhipRope()
    {
        for (var i = 1; i < PointCount; i++)
        {
            var along = i / (float)(PointCount - 1);
            _inverseMass[i] = 1 + ((TipLightness - 1) * along * along);
        }
    }

    /// <summary>
    /// Where the handle is held.
    /// </summary>
    public Vector2 Grip => _grip;

    /// <summary>
    /// How fast the hand moves the grip, averaged over a moment, in pixels per second.
    /// </summary>
    public float GripSpeed => _gripVelocity.Length();

    /// <summary>
    /// The thong's points, from where it leaves the handle to its tip.
    /// </summary>
    public ReadOnlySpan<Vector2> Points => _points;

    /// <summary>
    /// The whip as it hangs on its hook: the thong coiled around <paramref name="center"/> (anticlockwise, up from the right
    /// side and over the top, each loop a little tighter) and the handle hanging down from where it starts.
    /// </summary>
    /// <returns>Where the handle's grip is.</returns>
    public static Vector2 Coil(Vector2 center, Span<Vector2> points)
    {
        var angle = CoilStart;
        var radius = CoilRadius;
        for (var i = 0; i < PointCount; i++)
        {
            points[i] = center + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius);

            // The angle whose chord is one segment, so the coiled thong is neither stretched nor squeezed.
            angle -= 2 * MathF.Asin(SegmentLength / (2 * radius));
            radius -= CoilTightening;
        }

        var leaving = new Vector2(MathF.Sin(CoilStart), -MathF.Cos(CoilStart));
        return points[0] - (leaving * HandleLength);
    }

    /// <summary>
    /// The tip's last positions, oldest first, one per simulation step.
    /// </summary>
    public void CopyTipPath(Span<Vector2> path)
    {
        for (var i = 0; i < TipPathLength; i++)
        {
            path[i] = _tipPath[(_tipPathNext + i) % TipPathLength];
        }
    }

    /// <summary>
    /// Puts the whip in a pose, at rest.
    /// </summary>
    public void Reset(Vector2 grip, ReadOnlySpan<Vector2> points)
    {
        points.CopyTo(_points);
        points.CopyTo(_previous);
        _tipPath.AsSpan().Fill(points[^1]);

        var handle = points[0] - grip;
        _grip = grip;
        _gripVelocity = default;
        _angle = MathF.Atan2(handle.Y, handle.X);
        _angularVelocity = 0;
        _carry = 0;
    }

    /// <summary>
    /// Moves the grip to <paramref name="grip"/> over <paramref name="seconds"/> and lets the thong follow.
    /// </summary>
    public void Advance(Vector2 grip, float seconds)
    {
        _carry += Math.Min(seconds, LongestAdvance);
        var steps = (int)(_carry / StepSeconds);
        _carry -= steps * StepSeconds;

        // The grip moves evenly through the steps: jumping there at once would send one hard jolt down the thong each frame.
        var from = _grip;
        for (var step = 1; step <= steps; step++)
        {
            Step(Vector2.Lerp(from, grip, step / (float)steps));
        }
    }

    /// <summary>
    /// One fixed step of the simulation, with the grip at <paramref name="grip"/>.
    /// </summary>
    private void Step(Vector2 grip)
    {
        var velocity = (grip - _grip) / StepSeconds;
        _gripVelocity += (velocity - _gripVelocity) * (1 - MathF.Exp(-StepSeconds / VelocitySmoothing));
        _grip = grip;

        TurnHandle();
        Integrate();
        _points[0] = _grip + (new Vector2(MathF.Cos(_angle), MathF.Sin(_angle)) * HandleLength);
        for (var i = 0; i < Iterations; i++)
        {
            Constrain();
        }

        _tipPath[_tipPathNext] = _points[^1];
        _tipPathNext = (_tipPathNext + 1) % TipPathLength;
    }

    /// <summary>
    /// The handle points up when held still and leans sideways into the grip's movement, swung there by a damped spring.
    /// </summary>
    private void TurnHandle()
    {
        var target = Upright + (MaxLean * MathF.Tanh(_gripVelocity.X / LeanSpeed));
        var off = MathF.IEEERemainder(target - _angle, MathF.Tau);

        var pull = (WristFrequency * WristFrequency * off) - (2 * WristDamping * WristFrequency * _angularVelocity);
        _angularVelocity += pull * StepSeconds;
        _angle += _angularVelocity * StepSeconds;
    }

    /// <summary>
    /// Every point but the first carries on as it was moving, slowed a little by the air, and falls.
    /// </summary>
    private void Integrate()
    {
        var keep = 1 - (Drag * StepSeconds);
        var fall = new Vector2(0, Gravity * StepSeconds * StepSeconds);
        for (var i = 1; i < PointCount; i++)
        {
            var moved = (_points[i] - _previous[i]) * keep;
            _previous[i] = _points[i];
            _points[i] += moved + fall;
        }
    }

    /// <summary>
    /// Brings every segment back to its length, the lighter of its two points moving more.
    /// </summary>
    private void Constrain()
    {
        for (var i = 0; i < PointCount - 1; i++)
        {
            var between = _points[i + 1] - _points[i];
            var length = between.Length();
            if (length < 0.0001f) continue;

            var correction = between * ((length - SegmentLength) / length);
            var total = _inverseMass[i] + _inverseMass[i + 1];
            _points[i] += correction * (_inverseMass[i] / total);
            _points[i + 1] -= correction * (_inverseMass[i + 1] / total);
        }
    }
}
