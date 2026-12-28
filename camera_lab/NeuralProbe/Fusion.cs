using PSPen.Core;
using System.Numerics;

namespace NeuralProbe;

internal static class Fusion
{
    // All observations must describe the same original coordinate at the
    // same frame time. They share the video source and have correlated errors.
    internal static SpatialSample Combine(SpatialSample raw, SpatialSample? neural,
        SpatialSample? arc, int ageMs)
    {
        if (!raw.Reliable || raw.Features.Length < 7 || raw.Orbit ||
            ageMs is < 0 or > 100 || neural is not { Reliable: true, Confidence: >= .7f } ||
            neural.Features.Length < 14 || neural.Orbit || !float.IsFinite(neural.Scatter) ||
            !float.IsFinite(neural.Scale + raw.Scale) || raw.Scatter < 0 || neural.Scatter < 0)
            return raw;
        float limit = Math.Clamp(2 + raw.Scatter + neural.Scatter, 3, 8);
        if (!float.IsFinite(limit) || Vector2.Distance(raw.Target, neural.Target) > limit ||
            Math.Abs(neural.Scale - raw.Scale) > .01f) return raw;
        float quality = neural.Confidence / (1 + neural.Scatter);
        float weight = Math.Min(.33f, quality / (quality + raw.Confidence / (1 + raw.Scatter)));
        // A single line does not constrain lateral error. Use independent
        // arc support only as a veto, never as an object to lock onto.
        if (arc is { Reliable: true, Confidence: >= .65f } &&
            Vector2.Distance(arc.Target, neural.Target) > limit * 2) return raw;
        return raw with { Target = Vector2.Lerp(raw.Target, neural.Target, weight) };
    }
}
