using PSPen.Core;

namespace NeuralProbe;

// Process a full 8x8 neighborhood for each 4x4 output block. Two response
// maps represent repeatable detail and line support. Never unmask the UI.
internal sealed class PatchNet : IDisposable
{
    const int W = SpatialTracker.Width;
    readonly int batch;
    readonly float[] input, output;
    readonly int[] positions;
    readonly bool sparse;
    readonly Accelerator accelerator;
    internal double HardwareMs { get; private set; }
    internal int Calls { get; private set; }

    internal PatchNet(Accelerator.Device device, BinaryReader reader, bool sparse)
    {
        this.sparse = sparse;
        batch = sparse ? 1024 : 2048;
        input = new float[batch * 64];
        output = new float[batch * 32];
        positions = new int[batch];
        float[] Read(int n)
        {
            var a = new float[n];
            reader.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()));
            if (a.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid weights");
            return a;
        }
        accelerator = new(device, batch, 64, (Read(64*64),Read(64)), (Read(64*48),Read(48)), (Read(48*32),Read(32)));
    }

    internal void Predict(byte[] gray, byte[] detail, byte[] orbits)
    {
        Calls = 0;
        HardwareMs = 0;
        int n = 0;
        Array.Clear(detail);
        Array.Copy(gray, orbits, gray.Length);
        if (sparse)
        {
            Array.Copy(gray,detail,gray.Length);
            Sparse(gray,detail,orbits);
            return;
        }
        for (int y = 80; y < 492; y += 4)
            for (int x = 72; x < 752; x += 4)
            {
                if (!SpatialTracker.Field(x+2, y+2)) continue;
                int z = y * W + x;
                int min = 255, max = 0, sum = 0;
                for (int j = -2; j < 6; j++)
                    for (int i = -2; i < 6; i++)
                    {
                        int v = gray[z+j*W+i];
                        min = Math.Min(min, v);
                        max = Math.Max(max, v);
                        sum += v;
                    }
                if (min == 0) continue;
                if (max - min < 4)
                {
                    for (int j = 0; j < 4; j++) Array.Fill(detail, (byte)1, z+j*W, 4);
                    continue;
                }
                positions[n] = z;
                int k = n * 64;
                for (int j = -2; j < 6; j++)
                    for (int i = -2; i < 6; i++)
                        input[k++] = Math.Clamp((gray[z+j*W+i]-sum/64f)/24, -2, 3);
                if (++n == batch) { Process(n, gray, detail, orbits); n = 0; }
            }
        if (n > 0) Process(n, gray, detail, orbits);
    }

    // At most one patch per tile, selected by local ridge contrast.
    // Keep high-contrast landmarks intact. One bounded NNAPI call.
    void Sparse(byte[] gray, byte[] detail, byte[] orbits)
    {
        int n = 0;
        for (int row = 0; row < 32; row++)
            for (int col = 0; col < 32; col++)
            {
                int best = 0, contrast = 3;
                int y0 = 84 + 12*row, x0 = 80 + 20*col;
                if (!SpatialTracker.Field(x0+10,y0+6)) continue;
                for (int y = y0; y < y0+12; y+=2)
                    for (int x = x0; x < x0+20; x+=2)
                    {
                        int z = y*W+x, c = gray[z];
                        if (c is < 5 or > 90) continue;
                        int v = c - Math.Min(Math.Max(gray[z-3],gray[z+3]), Math.Max(gray[z-3*W],gray[z+3*W]));
                        if (v > contrast && v < 28) { contrast = v; best = z; }
                    }
                if (best == 0) continue;
                int start = best-3*W-3;
                int sum = 0, min = 255;
                for (int j = 0; j < 8; j++)
                    for (int i = 0; i < 8; i++)
                    {
                        int v = gray[start+j*W+i];
                        sum += v;
                        min = Math.Min(min,v);
                    }
                if (min == 0) continue;
                int k = n*64;
                for (int j = 0; j < 8; j++)
                    for (int i = 0; i < 8; i++)
                        input[k++] = Math.Clamp((gray[start+j*W+i]-sum/64f)/24, -2, 3);
                positions[n++] = best-W-1;
            }
        if (n != 0) Process(n,gray,detail,orbits);
    }

    void Process(int n, byte[] gray, byte[] detail, byte[] orbits)
    {
        HardwareMs += accelerator.Run(input, output);
        Calls++;
        for (int ix = 0; ix < n; ix++)
            for (int k = 0; k < 16; k++)
            {
                int z = positions[ix] + (k/4)*W + k%4;
                float line = Math.Clamp(output[ix*32+16+k]*2, 0, 1);
                float point = Math.Clamp(output[ix*32+k], 0, 1);
                if (!float.IsFinite(point + line)) throw new InvalidDataException("Invalid response");
                detail[z] = sparse
                    ? (byte)Math.Min(255, gray[z] + MathF.Round(8*line + 3*point))
                    : (byte)(1 + MathF.Round(56*point + 10*line));
                if (gray[z] < 95) orbits[z] = (byte)(gray[z] + MathF.Round(7*line));
            }
    }
    public void Dispose() => accelerator.Dispose();
}
