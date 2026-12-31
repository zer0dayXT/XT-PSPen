using System.Numerics;

namespace PSPen.Core;

// Learn a ratio to the Sol speed surface. Interpolate nearby zoom samples,
// with weaker transfer between directions. Never transfer across tilt bands.
public sealed class TravelMemory
{
    const int Bins = 11, Cells = 3 * 8 * Bins;
    readonly float[] gain = new float[Cells];
    readonly byte[] count = new byte[Cells];
    public int Samples { get; private set; }

    static int Index(Vector2 target, float pitch, int zoom)
    {
        int direction = (int)MathF.Round(MathF.Atan2(target.Y, target.X) * (4 / MathF.PI)) & 7;
        int view = pitch < .46f ? 0 : pitch < .82f ? 1 : 2;
        return (view * 8 + direction) * Bins + (Math.Clamp(zoom, 1, 100) + 5) / 10;
    }

    public float Estimate(Vector2 target, float pitch, int zoom)
    {
        int cell = Index(target, pitch, zoom);
        int start = cell / (8 * Bins) * 8 * Bins;
        float sum = 1, weight = 1;
        for (int i = start; i < start + 8 * Bins; i++)
        {
            if (count[i] == 0) continue;
            float dz = i % Bins - Math.Clamp(zoom, 1, 100) * .1f;
            float w = Math.Min(6, (int)count[i]) / (1 + dz * dz);
            if (i / Bins != cell / Bins) w *= .12f;
            sum += gain[i] * w;
            weight += w;
        }
        return sum / weight;
    }

    public void Observe(Vector2 target, float pitch, int zoom, float ratio)
    {
        if (ratio is not (>= .4f and <= 2.2f) || !float.IsFinite(target.LengthSquared())) return;
        int cell = Index(target, pitch, zoom);
        count[cell] = (byte)Math.Min(12, count[cell] + 1);
        gain[cell] += (ratio - gain[cell]) / Math.Min(5, (int)count[cell]);
        if (Samples < int.MaxValue) Samples++;
    }

    public string Encode()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(1);
        writer.Write(Samples);
        for (int i = 0; i < Cells; i++) { writer.Write(gain[i]); writer.Write(count[i]); }
        return Convert.ToBase64String(buffer.ToArray());
    }

    public static TravelMemory Decode(string? data)
    {
        if (data is not { Length: > 0 and < 2048 }) return new();
        byte[] bytes;
        try { bytes = Convert.FromBase64String(data); }
        catch (FormatException) { return new(); }
        if (bytes.Length != 8 + Cells * 5) return new();
        using var reader = new BinaryReader(new MemoryStream(bytes));
        if (reader.ReadInt32() != 1) return new();
        var result = new TravelMemory { Samples = reader.ReadInt32() };
        if (result.Samples < 0) return new();
        for (int i = 0; i < Cells; i++)
        {
            float value = reader.ReadSingle();
            byte n = reader.ReadByte();
            if (n > 12 || (n == 0 ? value != 0 : value is not (>= .4f and <= 2.2f))) return new();
            result.count[i] = n;
            result.gain[i] = value;
        }
        return result;
    }
}
