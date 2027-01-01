using System.Numerics;

namespace PSPen.Core;

// All points are in display dp. Android screen Y increases downwards.
public sealed class AssignmentGestures(Profile profile, Action<Signal> emit, Action? learned = null,
    Action<string>? trace = null, float circleDiameterDp = 15 * 160 / 25.4f) : IPenGestures
{
    const int HoverIdle = 160;
    int Slop => Math.Min(10, SwipeDistance);
    int TapGap => Math.Clamp(profile.TapGapMs, 100, 500);
    int SideGap => Math.Clamp(profile.ButtonGapMs, 150, 600);
    int FlickMs => Math.Clamp(profile.FlickMs, 150, 500);
    int SwipeDistance => Math.Clamp(profile.SwipeDp, 8, 60);
    int HoldMs => profile.ShortHold;
    readonly List<Vector2> path = [];
    bool down, side, consumed, moved, dragging, tapSide;
    long began, tapDeadline, hoverAfter;
    int taps;
    float length;
    Vector2 lastTap;
    Vector2? anchor;
    Vector2 hoverPoint;
    long hoverStart, hoverMoved;
    bool hovering, contactButtonHeld;
    Vector2? aim;
    bool aimPending;
    Vector2? snapTarget;
    long snapEnd;
    Vector2? parked;
    readonly SnapFeedback feedback = new();
    Vector2 snapOffset;
    int snapDuration;
    readonly TurnZoom turn = new(circleDiameterDp);
    long pressedAt;
    bool airButton;
    public Action<Vector2, Vector2, long>? MapTap { get; set; }
    public Action<Vector2, Vector2, long>? MapDoubleTap { get; set; }
    (Vector2 Point, Vector2 Size, long At, bool Cross)? mapDestination;
    public bool KeepTapFrame(Vector2 point, long now) => mapDestination != null &&
        now < tapDeadline && Vector2.Distance(lastTap, point) <= Math.Min(32, profile.SelectRadiusDp);
    // Keep the original down point and time while the first tap waits for
    // a possible Circle. Never infer a destination from the later hover.
    public Action<Vector2, Vector2, long>? FleetTap { get; set; }
    (Vector2 Point, Vector2 Size, long At)? destination;
    public Func<bool>? AllowMapHover { get; set; }
    public bool Fleet { get; private set; }
    public void SetFleet(bool enabled)
    {
        if (Fleet == enabled) return;
        Cancel();
        Fleet = enabled;
    }
    Vector2 tapSize;
    bool beganOnMap;
    bool cameraCandidate, crossOnTap, timeFired;
    bool TripleEnabled => profile.Bindings[Gesture.TripleTap] != Control.Off;
    long selectUntil;
    bool CameraEnabled => profile.HoldToTurn && Calibration.IsStick(profile.Bindings[Gesture.SideDrag]);
    int CameraThreshold => Math.Clamp(profile.CameraDeadDp, 2, 20);

    public bool NeedsTimer => turn.Running || (!down && taps > 0) || aimPending || (hovering && aim == null && !WaitingForStick) ||
        (down && !turn.Locked && !consumed && !dragging && (side ? moved && !profile.HoldToTurn : !moved));

    void Rotate(Vector2 p, long now)
    {
        if (!profile.Dial.Enabled) return;
        int delta = turn.Add(p, now);
        if (delta == 0) return;
        feedback.Clear("zoom");
        emit(new(Gesture.ZoomTurn, delta > 0 ? Control.R2 : Control.L2, ZoomDelta: delta));
    }

    void EndTurn()
    {
        if (turn.Stop()) emit(new(Gesture.ZoomTurn, Control.Off, End: true));
    }

    // The tablet runs the pulse on its input worker. The preview, which has
    // no output device, uses the local deadline instead.
    public bool WaitingForStick => snapEnd == long.MaxValue;
    public void Measured() => feedback.Clear("screen measurement");
    public void WaitForStick()
    {
        if (snapEnd != 0) snapEnd = long.MaxValue;
    }

    public void StickReleased(long now, int? sentMs = null)
    {
        if (!WaitingForStick) return;
        if (!profile.UsingMap) feedback.Completed(snapOffset, sentMs ?? snapDuration, now);
        StopSnap(now);
    }

    void Fire(Gesture g, long now)
    {
        var key = Fleet ? g switch
        {
            Gesture.Tap => Control.Cross,
            Gesture.DoubleTap => Control.Circle,
            Gesture.Hold => Control.Square,
            _ => profile.Bindings[g]
        } : profile.Bindings[g];
        if (key == Control.Off) return;
        hoverAfter = Math.Max(hoverAfter, now + (key == Control.HoldTriangle ? profile.TriangleHoldMs + 100 : 240));
        emit(new(g, key));
    }

    void Flush(long now, bool expired = false)
    {
        if (taps == 0) return;
        var g = tapSide ? (taps == 1 ? Gesture.SideTap : Gesture.SideDoubleTap) :
            taps switch { 1 => Gesture.Tap, 2 => Gesture.DoubleTap, _ => Gesture.TripleTap };
        taps = 0;
        var target = destination;
        destination = null;
        var map = mapDestination;
        mapDestination = null;
        if (map is { } m && g is Gesture.Tap or Gesture.DoubleTap)
        {
            if (!expired || Fleet || MapTap == null) return;
            if (m.Cross) emit(new(Gesture.Tap, Control.Cross));
            else if (g == Gesture.DoubleTap && MapDoubleTap != null &&
                began - m.At <= profile.SelectWindowMs) MapDoubleTap(m.Point, m.Size, m.At);
            else MapTap(m.Point, m.Size, m.At);
            return;
        }
        if (g == Gesture.Tap && target is { } t)
        {
            // Only the timer can start travel. An interrupting stroke,
            // hold or new destination discards an unissued order.
            if (expired && Fleet) FleetTap?.Invoke(t.Point, t.Size, t.At);
            return;
        }
        Fire(g, now);
    }

    public void Begin(Vector2 p, long now, bool button, Vector2 size)
    {
        feedback.Clear("pen touched down");
        if (down) Cancel();
        ArmSelection(now);
        crossOnTap = !button && selectUntil > 0 && now <= selectUntil;
        selectUntil = 0;
        cameraCandidate = !button && CameraEnabled;
        Leave();
        // A Samsung BUTTON_PRESS can follow DOWN. Resolve the modifier at
        // tip-up instead of firing L3 early when the second DOWN lacks it.
        if (now >= tapDeadline) Flush(now, expired: true);
        else if (mapDestination != null ? !KeepTapFrame(p, now) :
            Vector2.Distance(lastTap, p) > (tapSide ? 48 : 32)) Flush(now);
        down = true;
        beganOnMap = MapTap != null && !Fleet;
        tapSize = size;
        began = now;
        side = button;
        timeFired = consumed = moved = dragging = false;
        length = 0;
        path.Clear();
        path.Add(p);
        if (button == profile.ButtonZoom) Rotate(p, now);
    }

    void Sample(Vector2 p, long now, bool button)
    {
        side |= button;
        float step = Vector2.Distance(path[^1], p);
        if (step < 2 && (step == 0 || Vector2.Distance(path[0], p) < SwipeDistance ||
            Vector2.Distance(path[0], path[^1]) >= SwipeDistance)) return;
        length += step;
        path.Add(p);
        if (!moved && Vector2.Distance(path[0], p) >= Slop)
        {
            moved = true;
            Flush(now);
        }
    }

    public void Move(Vector2 p, long now, bool button)
    {
        if (!down || consumed) return;
        if (dragging) { Stick(Gesture.SideDrag, p - path[0]); return; }
        if (button) cameraCandidate = false;
        if (cameraCandidate && Vector2.Distance(path[0], p) > CameraThreshold)
        {
            // A stroke that starts moving immediately belongs to swipes and
            // circles. A stationary prefix gives the whole stroke to the camera.
            cameraCandidate = false;
            if (now - began >= Math.Clamp(profile.CameraHoldMs, 80, 600))
            {
                taps = 0;
                destination = null;
                mapDestination = null;
                dragging = true;
                trace?.Invoke($"Camera drag after {now - began} ms");
                Stick(Gesture.SideDrag, p - path[0]);
                return;
            }
        }
        side |= button;
        if (turn.Locked && button != profile.ButtonZoom)
        {
            EndTurn();
            consumed = true;
            return;
        }
        if (side == profile.ButtonZoom && button == profile.ButtonZoom) Rotate(p, now);
        if (turn.Locked)
        {
            Flush(now);
            return;
        }
        Sample(p, now, button);
        if (profile.PlainZoom && side && moved) CheckTimeCircle(path, now, false);
        Advance(now);
    }

    public void Advance(long now)
    {
        if (turn.Running && now - turn.LastMotion >= ZoomHold.IdleMs) EndTurn();
        if (turn.Locked) return;
        if (snapEnd != 0)
        {
            if (now >= snapEnd) StopSnap(now);
            return;
        }
        if (!down)
        {
            if (now >= tapDeadline) Flush(now, expired: true);
            if (aimPending) UpdateAim(now);
            else if (aim == null) ReleaseIdleHover(now);
            return;
        }
        if (consumed || dragging) return;
        // A shorter hold cannot be decided until lift. A sustained press
        // consumes the contact once, even if the nib moves after the click.
        if (!side && !moved && now - began >= profile.LongHold)
        {
            DiscardTaps();
            consumed = true;
            Fire(Gesture.LongHold, now);
        }
        // Reserve quick strokes for shoulder buttons. Curved strokes need to
        // close before they can be classified, so don't start a stick on arcs.
        if (!profile.HoldToTurn && side && moved && !timeFired && !turn.Curving && now - began >= SwipeWindow() && Straight(.98f))
        {
            if (Calibration.IsStick(profile.Bindings[Gesture.SideDrag]))
            {
                dragging = true;
                trace?.Invoke($"Button drag after {now - began} ms");
                Stick(Gesture.SideDrag, path[^1] - path[0]);
            }
            else
            {
                consumed = true;
                Fire(Gesture.SideDrag, now);
            }
        }
    }

    int SwipeWindow()
    {
        var delta = path[^1] - path[0];
        return Math.Abs(delta.Y) >= 1.4f * Math.Abs(delta.X) ? FlickMs + 220 : FlickMs;
    }

    void DiscardTaps()
    {
        taps = 0;
        destination = null;
        mapDestination = null;
    }

    bool Straight(float ratio) => Vector2.Distance(path[0], path[^1]) >= length * ratio;
    void Stick(Gesture g, Vector2 delta)
    {
        if (g == Gesture.Hover) feedback.ObservePan(delta);
        else feedback.Clear("other stick");
        emit(new(g, profile.Bindings[g], g == Gesture.SideDrag && profile.HoldToTurn ?
            profile.CameraAxis(delta) : profile.Analog(delta, constantSpeed: g == Gesture.Hover,
            mapHover: g == Gesture.Hover && (MapTap != null || Fleet))));
    }

    public void Finish(Vector2 p, long now, bool button)
    {
        if (!down) return;
        contactButtonHeld = button;
        if (turn.Locked)
        {
            if (!consumed) Rotate(p, now);
            EndTurn();
            turn.Reset();
            down = false;
            hoverAfter = now + TapGap;
            return;
        }
        turn.Reset();
        if (!consumed && !dragging) Sample(p, now, button);
        down = false;
        hoverAfter = Math.Max(hoverAfter, now + TapGap);
        if (consumed) return;
        if (dragging)
        {
            dragging = false;
            emit(new(Gesture.SideDrag, profile.Bindings[Gesture.SideDrag], End: true));
            return;
        }
        if (!moved)
        {
            if (now - began >= HoldMs)
            {
                DiscardTaps();
                if (!side) Fire(now - began >= profile.LongHold ? Gesture.LongHold : Gesture.Hold, now);
                return;
            }
            if (length >= 2 * Slop) return;
            if (!side && beganOnMap && !TripleEnabled)
            {
                if (crossOnTap) emit(new(Gesture.Tap, Control.Cross));
                else MapTap?.Invoke(path[0], tapSize, now);
                return;
            }
            if (side != tapSide) Flush(now);
            tapSide = side;
            if (!side && beganOnMap && taps == 0)
                mapDestination = (path[0], tapSize, began, crossOnTap);
            if (!crossOnTap && Fleet && !side && FleetTap != null && taps == 0)
                destination = (path[0], tapSize, began);
            lastTap = p;
            tapDeadline = now + (side ? SideGap : TapGap);
            if (++taps == (side || !TripleEnabled ? 2 : 3)) Flush(now);
            return;
        }
        if (profile.PlainZoom && side)
        {
            CheckTimeCircle(path, now, true);
            if (timeFired) return;
        }
        if (!profile.PlainZoom && Circle(path) is bool clockwise)
        {
            if (!side || (clockwise && !profile.Dial.Enabled))
                Fire(side ? Gesture.SideClockwise : clockwise ? Gesture.Clockwise : Gesture.Counterclockwise, now);
            return;
        }
        var delta = path[^1] - path[0];
        if (!Straight(.87f) || (side && now - began >= SwipeWindow()))
        {
            if (side) trace?.Invoke($"Skipped curved or slow button stroke ({now - began} ms)");
            return;
        }
        var x = Math.Abs(delta.X);
        var y = Math.Abs(delta.Y);
        if (Math.Max(x, y) < SwipeDistance || Math.Max(x, y) < 1.4f * Math.Min(x, y)) return;
        if (side && profile.Dial.Enabled && y > x &&
            profile.Bindings[delta.Y < 0 ? Gesture.SideSwipeUp : Gesture.SideSwipeDown] is Control.L2 or Control.R2)
            return;
        if (x > y)
            Fire(delta.X < 0 ? (side ? Gesture.SideSwipeLeft : Gesture.SwipeLeft)
                             : (side ? Gesture.SideSwipeRight : Gesture.SwipeRight), now);
        else
            Fire(delta.Y < 0 ? (side ? Gesture.SideSwipeUp : Gesture.SwipeUp)
                             : (side ? Gesture.SideSwipeDown : Gesture.SwipeDown), now);
    }

    // Finish a turn once. Start the next winding at this same point so
    // overdraw cannot repeat the press and a second full turn can.
    void CheckTimeCircle(List<Vector2> points, long now, bool finishing)
    {
        if (points.Count < 6) return;
        // Check every return near the start, even in a sparsely sampled loop.
        // Skipping samples loses part of the next revolution on fast turns.
        if (!finishing && Vector2.Distance(points[0], points[^1]) > Math.Max(32, circleDiameterDp)) return;
        if (Circle(points, finishing ? .90f : .985f) is not { } clockwise) return;
        timeFired = true;
        Fire(clockwise ? Gesture.Clockwise : Gesture.Counterclockwise, now);
        var last = points[^1];
        points.Clear();
        points.Add(last);
    }

    bool? Circle(List<Vector2> path, float turns = 0)
    {
        if (path.Count < 6) return null;
        var min = path[0];
        var max = min;
        foreach (var p in path) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        var size = max - min;
        var diameter = Math.Max(size.X, size.Y);
        if (diameter + .001f < Math.Max(16, circleDiameterDp) || Math.Min(size.X, size.Y) < diameter * .35f) return null;

        // Measure signed progress around an ellipse. A pen can lift short of
        // the start or run past it. Neither requires an exact endpoint match.
        var center = (min + max) / 2;
        var radii = size / 2;
        float turn = 0, total = 0;
        var a = (path[0] - center) / radii;
        int interior = 0;
        for (int i = 1; i < path.Count; i++)
        {
            var b = (path[i] - center) / radii;
            if (b.LengthSquared() < .16f) interior++;
            float angle = MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b));
            // A straight cut through the center can manufacture a half turn.
            if (Math.Abs(angle) > 2.1f) return null;
            turn += angle;
            total += Math.Abs(angle);
            a = b;
        }
        if (interior * 5 > path.Count || Math.Abs(turn) < Math.Max(4.75f, turns * MathF.Tau) || Math.Abs(turn) < .68f * total)
            return null;
        return turn > 0;
    }

    public void Hover(Vector2 p, long now, bool button, Vector2 size = default)
    {
        if (down)
        {
            if (button && !dragging) { side = true; cameraCandidate = false; }
            if (turn.Locked && button != profile.ButtonZoom) { EndTurn(); consumed = true; }
            return;
        }
        if (!profile.Dial.Enabled && !Calibration.IsStick(profile.Bindings[Gesture.Hover]))
        { Leave(); return; }
        // A button still held when the tip lifts belongs to the glass gesture.
        if (contactButtonHeld && button) return;
        contactButtonHeld = false;
        if (button)
        {
            selectUntil = 0;
            // Wait for release in the air. Touching down instead cancels the
            // pending click and belongs to the existing side-button gestures.
            if (!airButton)
            {
                Leave();
                airButton = true;
                pressedAt = now;
                if (!Fleet && MapTap == null && profile.SnapMs > 0 && Calibration.IsStick(profile.Bindings[Gesture.Hover]) && size.X > 0 && size.Y > 0)
                    snapTarget = p - size / 2;
            }
            if (profile.PlainZoom)
            {
                if (airPath.Count == 0 || Vector2.DistanceSquared(airPath[^1], p) >= 4) airPath.Add(p);
                if (airPath.Count > 512) airPath.RemoveRange(0, 256);
                CheckTimeCircle(airPath, now, false);
            }
            else Rotate(p, now);
            return;
        }
        if (airButton)
        {
            airButton = false;
            if (profile.PlainZoom) CheckTimeCircle(airPath, now, true);
            if (timeFired || airPath.Count > 6 || turn.Locked || turn.TracedArc || now - pressedAt > HoldMs)
            {
                hoverPoint = p;
                StopSnap(now);
                return;
            }
            turn.Reset();
        }
        if (!Calibration.IsStick(profile.Bindings[Gesture.Hover])) return;
        if ((MapTap != null || Fleet) && (AllowMapHover?.Invoke() != true || profile.MapHoverSpeed <= 0))
        {
            Leave();
            return;
        }
        if (snapTarget is { } target)
        {
            snapTarget = null;
            if (taps > 0 || now < hoverAfter || target.Length() <= Math.Max(8, profile.DeadZone))
            {
                hoverPoint = p;
                StopSnap(now);
                return;
            }
            snapOffset = target / (size.X / 2);
            if (!profile.UsingMap && feedback.Correct(profile, snapOffset, now)) learned?.Invoke();
            trace?.Invoke($"Snap source {(profile.UsingMap ? profile.Rate.Source.ToString() : feedback.Status)}, target distance {snapOffset.Length():P2} of half width");
            var adjusted = target;
            float distance = snapOffset.Length();
            if (profile.CurrentRates.AimFor(profile) is { Aim: { } correction } source)
            {
                var command = correction.Correct(snapOffset);
                distance = command.Length();
                // Preserve original magnitude for the pen dead zone. Only
                // direction and duration change, never the slider strength.
                adjusted = Vector2.Normalize(command) * target.Length();
                trace?.Invoke($"Aim from zoom {source.Zoom}% speed {source.Speed}% · target {snapOffset.X:F4},{snapOffset.Y:F4} · command {command.X:F4},{command.Y:F4}");
            }
            else if (!profile.UsingMap && profile.CurrentZoom.Enabled && profile.TravelFit is { } fit)
                adjusted = fit.Aim.Apply(target);
            int duration = snapDuration = profile.SnapDuration(distance);
            snapEnd = now + duration;
            hoverPoint = p;
            hovering = true;
            emit(new(Gesture.Hover, profile.Bindings[Gesture.Hover], profile.Analog(adjusted, true), SnapMs: duration));
            return;
        }
        if (snapEnd != 0)
        {
            hoverPoint = p;
            if (now >= snapEnd) StopSnap(now);
            return;
        }
        bool point = profile.PointToPan && size.X > 0 && size.Y > 0;
        bool continuous = point && !profile.PanOnlyWhileMoving;
        if (parked is { } resting)
        {
            // While the stick is neutral the user can move to the crosshairs
            // to select. Don't let that travel or pen jitter queue another pan.
            if (now - hoverStart < profile.HoverDelayMs) { parked = p; return; }
            if (Vector2.Distance(resting, p) < Math.Max(12, profile.DeadZone)) return;
            parked = null;
            if (continuous) aim = p - size / 2;
            else anchor = hoverPoint = resting;
        }
        if (continuous)
        {
            if (aim == null) hoverStart = now;
            aim = p - size / 2;
            UpdateAim(now);
            return;
        }
        ReleaseIdleHover(now);
        if (anchor == null) hoverStart = now;
        // A stationary pen can stay in range without delivering any MOVE events.
        // Follow the tip during the delay so that earlier travel cannot cause a jump.
        if (anchor == null || now - hoverStart < profile.HoverDelayMs || taps > 0 || now < hoverAfter)
        {
            anchor = hoverPoint = p;
            return;
        }
        if (Vector2.Distance(hoverPoint, p) < (point ? 4 : 2)) return;
        hoverPoint = p;
        hoverMoved = now;
        var delta = p - anchor.Value;
        // Movement enables the stick. Its direction still comes from the
        // crosshairs in point-to-pan mode, even when moving back toward them.
        if (!hovering && delta.Length() <= (point ? Math.Max(8, profile.DeadZone) : profile.DeadZone)) return;
        if (point)
        {
            delta = p - size / 2;
            if (delta.Length() <= Math.Max(8, profile.DeadZone))
            {
                if (hovering) emit(new(Gesture.Hover, profile.Bindings[Gesture.Hover], End: true));
                hovering = false;
                anchor = p;
                return;
            }
        }
        hovering = true;
        Stick(Gesture.Hover, delta);
    }

    void StopSnap(long now)
    {
        snapEnd = 0;
        Leave();
        hoverStart = now;
        parked = hoverPoint;
    }

    // The pen's offset from the game center controls direction. A stationary
    // pen needs only one stick command, even when the delay expires mid-hover.
    void UpdateAim(long now)
    {
        aimPending = now - hoverStart < profile.HoverDelayMs || taps > 0 || now < hoverAfter;
        if (aimPending || aim is not { } delta) return;
        if (delta.Length() <= Math.Max(8, profile.DeadZone))
        {
            if (hovering) emit(new(Gesture.Hover, profile.Bindings[Gesture.Hover], End: true));
            hovering = false;
            return;
        }
        if (hovering && Vector2.Distance(delta, hoverPoint) < 2) return;
        hoverPoint = delta;
        hovering = true;
        Stick(Gesture.Hover, delta);
    }

    void ReleaseIdleHover(long now)
    {
        if (!hovering || now - hoverMoved < HoverIdle) return;
        // Neutralize the stick but keep the delay satisfied until the pen leaves.
        hovering = false;
        anchor = hoverPoint;
        emit(new(Gesture.Hover, profile.Bindings[Gesture.Hover], End: true));
    }

    // A confirmed snap runs to completion if the tip leaves hover range.
    // Touch, toolbar entry, another click and session cancellation still stop it.
    public void ProximityChanged()
    {
        if (snapEnd == 0) Leave();
    }

    void ArmSelection(long now)
    {
        if (!hovering || snapEnd != 0 || profile.HoverCrossMs <= 0 ||
            (MapTap == null && !Fleet)) return;
        selectUntil = now + Math.Clamp(profile.HoverCrossMs, 0, 5000);
    }

    public void HoverExit(long now)
    {
        ArmSelection(now);
        // Re-entering proximity on the way to X must not restart the stick.
        hoverAfter = Math.Max(hoverAfter, selectUntil);
        ProximityChanged();
    }

    readonly List<Vector2> airPath = [];
    public void Leave() => Leave(false);
    void Leave(bool cancel)
    {
        EndTurn();
        turn.Reset();
        airButton = false;
        airPath.Clear();
        timeFired = false;
        if (snapEnd != 0) feedback.Clear("snap canceled");
        if (hovering) emit(new(Gesture.Hover, profile.Bindings[Gesture.Hover], End: true, Cancel: cancel));
        anchor = null;
        parked = null;
        aim = null;
        snapTarget = null;
        snapEnd = 0;
        aimPending = false;
        hovering = false;
    }

    public void Cancel()
    {
        feedback.Clear();
        Leave(true);
        if (dragging) emit(new(Gesture.SideDrag, profile.Bindings[Gesture.SideDrag], End: true, Cancel: true));
        down = dragging = contactButtonHeld = false;
        selectUntil = 0;
        crossOnTap = cameraCandidate = false;
        destination = null;
        mapDestination = null;
        taps = 0;
    }
}
