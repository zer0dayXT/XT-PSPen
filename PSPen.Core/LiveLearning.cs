using System.Numerics;

namespace PSPen.Core;

// One model per installation. Only decayed error advantages and their
// evidence weights persist. No targets, frames, or system identity.
public sealed class LiveLearning
{
    const int Directions = 8, Cells = Directions * (1 + 3 * 4);
    readonly float[] evidence = new float[Cells];
    readonly float[] advantage = new float[Cells];
    public int Samples { get; private set; }

    public static int Context(Vector2 motion, float pitch, int estimatedZoom)
    {
        int angle = (int)MathF.Round(MathF.Atan2(motion.Y, motion.X) * (4 / MathF.PI)) & 7;
        int view = pitch < .46f ? 0 : pitch < .82f ? 1 : 2;
        int zoom = Math.Clamp(estimatedZoom - 1, 0, 99) / 25;
        return (1 + view * 4 + zoom) * Directions + angle;
    }

    // Share a weak directional prior between similar views. As the specific
    // cell fills it outranks the prior. Never give either estimator a veto.
    public float PlaneWeight(int cell)
    {
        int direction = cell % Directions;
        float prior = advantage[direction] / (6 + evidence[direction]);
        float preference = (advantage[cell] + 3 * prior) / (3 + evidence[cell]);
        return Math.Clamp(.5f + .5f * preference, .05f, .95f);
    }

    public void Observe(int cell, float oldError, float planeError, float separation)
    {
        // Tiny differences are subpixel noise. A bad match or a single long
        // miss must not be able to dominate future taps.
        if (!(oldError is >= 0 and <= 80 && planeError is >= 0 and <= 80 &&
              separation is >= .5f and <= 80)) return;
        float weight = Math.Min(1, separation / 3);
        float score = Math.Clamp((oldError - planeError) / separation, -1, 1);
        void Update(int index)
        {
            evidence[index] = .96f * evidence[index] + weight;
            advantage[index] = .96f * advantage[index] + weight * score;
        }
        Update(cell);
        Update(cell % Directions);
        if (Samples < int.MaxValue) Samples++;
    }

    public string Encode()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(1);
        writer.Write(Samples);
        for (int i = 0; i < Cells; i++)
        {
            writer.Write(evidence[i]);
            writer.Write(advantage[i]);
        }
        return Convert.ToBase64String(buffer.ToArray());
    }

    public static LiveLearning Decode(string? data)
    {
        if (data is not { Length: > 0 and < 2048 }) return new();
        byte[] bytes;
        try { bytes = Convert.FromBase64String(data); }
        catch (FormatException) { return new(); }
        if (bytes.Length != 8 + 8 * Cells) return new();
        using var reader = new BinaryReader(new MemoryStream(bytes));
        if (reader.ReadInt32() != 1) return new();
        var model = new LiveLearning { Samples = reader.ReadInt32() };
        if (model.Samples < 0) return new();
        for (int i = 0; i < Cells; i++)
        {
            float count = reader.ReadSingle(), delta = reader.ReadSingle();
            if (!(count is >= 0 and <= 26 && Math.Abs(delta) <= count)) return new();
            model.evidence[i] = count;
            model.advantage[i] = delta;
        }
        return model;
    }
}
