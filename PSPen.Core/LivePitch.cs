namespace PSPen.Core;

// One per Live sharing session. All updates run on the image reader thread.
// Pitch is the minor/major axis ratio, not the user-facing zoom estimate.
public sealed class LivePitch
{
    const int LifetimeMs = 30_000;
    long nextProbe, candidateAt, lastConfirmed = -1;
    float candidate, confirmed;

    public float? Recent(long at) =>
        lastConfirmed >= 0 && at - lastConfirmed is >= 0 and <= LifetimeMs ? confirmed : null;

    public void ObserveIdle(byte[] image, long at)
    {
        if (at < nextProbe) return;
        nextProbe = at + 240;
        if ((LiveGeometry.OrbitPitch(image) ?? OrbitPerspective.Estimate(image)) is { } p)
            Observe(p, at);
    }

    public void ObserveMotion(SpatialSample sample, long at)
    {
        // Never feed the seed back as a new measurement. Short or static
        // tracks, ambiguous sky and a single arc cannot establish tilt.
        if (sample is { Parallax: true, Orbit: false, BackgroundOnly: false,
            Confidence: >= .78f, PlaneTravel: >= 28, Features.Length: >= 16 } &&
            sample.Reliable) Observe(sample.MeasuredPitch, at);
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
        if (at - candidateAt < 50) return;
        // Two independent frames can establish a new pose. Smooth only if
        // the confirmed measurement is already in the same range.
        float pair = (candidate + pitch) / 2;
        confirmed = Recent(at) is { } old && Math.Abs(old - pair) < .055f
            ? old * .6f + pair * .4f : pair;
        lastConfirmed = candidateAt = at;
        candidate = pitch;
    }
}
