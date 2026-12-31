namespace PSPen.Core;

// One per Live sharing session. All updates run on the image reader thread.
// Pitch is the minor/major axis ratio, not the user-facing zoom estimate.
public sealed class LivePitch(OrbitLibrary? library = null)
{
    const int LifetimeMs = 30_000;
    long nextProbe, candidateAt, lastConfirmed = -1;
    long lastZoom = -1;
    float candidate, confirmed;
    public OrbitScale Scale { get; } = new(library);
    public bool Uncertain(long at) => Recent(at) is not { } old ||
        at - candidateAt < 700 && Math.Abs(old - candidate) > .14f;

    public void ZoomDelivered(long at, float points, float calibratedSlope)
    {
        if (points == 0) return;
        lastZoom = at;
        if (Recent(at) is { } tilt) Scale.AdvanceZoom(at, points, tilt, calibratedSlope);
        else Scale.InvalidateView();
    }

    // At close zoom a recent tilt and the measured response of this pan
    // can still support a brief continuation without inventing a ring scale.
    public bool CarryZoom(long at) => lastZoom >= 0 && at - lastZoom is >= 300 and <= LifetimeMs &&
        !Uncertain(at) && (Scale.Projected || Scale.Recent(at) == 0);

    public void TiltChanged()
    {
        candidate = 0;
        nextProbe = 0;
        lastConfirmed = -1;
        lastZoom = -1;
        Scale.InvalidateView();
    }

    public float? Recent(long at) =>
        lastConfirmed >= 0 && at - lastConfirmed is >= 0 and <= LifetimeMs ? confirmed : null;

    public void ObserveIdle(byte[] image, long at, LivePitch? shadow = null)
    {
        if (at < nextProbe) return;
        nextProbe = at + 240;
        float? core = LiveGeometry.OrbitPitch(image);
        float? arcs = OrbitPerspective.Estimate(image, out var radii);
        if (core is float c && arcs is float a && Math.Abs(c - a) > .14f) return;
        if ((core ?? arcs) is { } p)
        {
            Observe(p, at);
            shadow?.Observe(p, at);
        }
        if (arcs.HasValue && radii.Length >= 3)
        {
            Scale.Observe(radii, at);
            shadow?.Scale.Observe(radii, at);
        }
    }

    public void ObserveMotion(SpatialSample sample, long at)
    {
        // Never feed the seed back as a new measurement. Short or static
        // tracks, ambiguous sky and a single arc cannot establish tilt.
        if (sample is { Parallax: true, Orbit: false, BackgroundOnly: false, Reacquired: false, PoseUncertain: false,
            Confidence: >= .78f, PlaneTravel: >= 28, Features.Length: >= 16 } &&
            sample.Reliable && (Recent(at) is not { } old || Math.Abs(old - sample.MeasuredPitch) < .16f))
            Observe(sample.MeasuredPitch, at);
    }

    public void Observe(float pitch, long at)
    {
        if (!(pitch is >= .32f and <= 1f)) return;
        if (candidate == 0 || at - candidateAt > 900 || Math.Abs(pitch - candidate) > .055f)
        {
            candidate = pitch;
            candidateAt = at;
            return;
        }
        // A major change needs sustained evidence. A real S Pen tilt
        // explicitly resets the prior, so it can acquire the new view quickly.
        bool jump = Recent(at) is { } current && Math.Abs(pitch - current) > .14f;
        if (at - candidateAt < (jump ? 280 : 50)) return;
        // Two independent frames can establish a new pose. Smooth only if
        // the confirmed measurement is already in the same range.
        float pair = (candidate + pitch) / 2;
        confirmed = Recent(at) is { } old && Math.Abs(old - pair) < .055f
            ? old * .6f + pair * .4f : pair;
        lastConfirmed = candidateAt = at;
        candidate = pitch;
    }
}
