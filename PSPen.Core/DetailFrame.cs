using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;

namespace PSPen.Core;

// Two scales from one RGBA projection. The full resolution green plane
// retains sharp luminance detail. The 2x2 mean preserves dim orbit ridges
// and is masked with the same RGB rules as SpatialTracker.Gray.
public sealed class DetailFrame
{
    public const int Width = 1920, Height = 1200;
    public readonly byte[] Fine = new byte[Width * Height];
    public readonly byte[] Gray = new byte[SpatialTracker.Width * SpatialTracker.Height];

    public void CopyTo(DetailFrame other)
    {
        Fine.CopyTo(other.Fine, 0);
        Gray.CopyTo(other.Gray, 0);
    }

    public void Clear() { Array.Clear(Fine); Array.Clear(Gray); }

    static Vector128<ushort> Mean(Vector128<byte> a, Vector128<byte> b) =>
        (AdvSimd.AddPairwiseWidening(a) + AdvSimd.AddPairwiseWidening(b) + Vector128.Create((ushort)2)) >> 2;

    public unsafe void Read(ReadOnlySpan<byte> rgba, int stride)
    {
        if (stride < Width * 4 || rgba.Length < (long)stride * (Height - 1) + Width * 4)
            throw new ArgumentException("Expected 1920 × 1200 RGBA");
        fixed (byte* src = rgba, fine = Fine, gray = Gray)
        {
            for (int y = 0; y < Height; y += 2)
            {
                byte* a = src + y * stride, b = a + stride, hi = fine + y * Width, lo = gray + y / 2 * SpatialTracker.Width;
                if (AdvSimd.Arm64.IsSupported)
                {
                    for (int x = 0; x < Width; x += 16)
                    {
                        var u = AdvSimd.Arm64.Load4xVector128AndUnzip(a + 4*x);
                        var v = AdvSimd.Arm64.Load4xVector128AndUnzip(b + 4*x);
                        AdvSimd.Store(hi + x, u.Item2);
                        AdvSimd.Store(hi + Width + x, v.Item2);
                        var r = Mean(u.Item1, v.Item1);
                        var g = Mean(u.Item2, v.Item2);
                        var blue = Mean(u.Item3, v.Item3);
                        static Vector128<ushort> C(ushort n) => Vector128.Create(n);
                        var mask = (AdvSimd.CompareGreaterThan(g, r+C(19)) & AdvSimd.CompareGreaterThan(g, C(38)) & AdvSimd.CompareGreaterThan(blue, r+C(9))) |
                            (AdvSimd.CompareGreaterThan(g, C(104)) & AdvSimd.CompareGreaterThan(g, r+C(32))) |
                            (AdvSimd.CompareGreaterThan(blue, r+C(45)) & AdvSimd.CompareGreaterThan(blue, g+C(24)) & AdvSimd.CompareGreaterThan(C(119), blue));
                        var lum = AdvSimd.Max(C(1), (r*C(77) + g*C(150) + blue*C(29)) >> 8);
                        AdvSimd.Store(lo + x/2, AdvSimd.ExtractNarrowingLower(lum & ~mask));
                    }
                }
                else
                {
                    for (int x = 0; x < Width; x += 2, a += 8, b += 8)
                    {
                        hi[x] = a[1]; hi[x+1] = a[5]; hi[Width+x] = b[1]; hi[Width+x+1] = b[5];
                        int r = (a[0]+a[4]+b[0]+b[4]+2)>>2, g = (a[1]+a[5]+b[1]+b[5]+2)>>2,
                            blue = (a[2]+a[6]+b[2]+b[6]+2)>>2;
                        bool ui = (g>r+19 && g>38 && blue>r+9) || (g>104 && g>r+32) ||
                            (blue>r+45 && blue>g+24 && blue<119);
                        lo[x/2] = ui ? (byte)0 : (byte)Math.Max(1, (77*r+150*g+29*blue)>>8);
                    }
                }
            }
        }
    }
}
