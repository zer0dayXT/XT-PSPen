using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class DetailFrameTests
{
    [Fact]
    public void DetailKeepsBothAxesAndRespectsRowPaddingAndMask()
    {
        const int stride = DetailFrame.Width * 4 + 128;
        var source = new byte[stride * (DetailFrame.Height - 1) + DetailFrame.Width * 4];
        for (int i = 0; i < 4; i++)
        {
            var start = (i / 2) * stride + i % 2 * 4;
            int value = 40 * i;
            Array.Fill(source, (byte)value, start, 3);
            source[start + 8 + 1] = 155;
        }
        source[^3] = 213;
        var detail = new DetailFrame();
        detail.Read(source, stride);
        Assert.Equal(60, detail.Gray[0]);
        Assert.Equal(0, detail.Gray[1]);
        Assert.Equal(40, detail.Fine[1]);
        Assert.Equal(80, detail.Fine[1920]);
        Assert.Equal(213, detail.Fine[^1]);
        Assert.Throws<ArgumentException>(() => detail.Read(source, stride + 1));
        var copy = new DetailFrame();
        detail.CopyTo(copy);
        detail.Clear();
        Assert.Equal(213, copy.Fine[^1]);
        Assert.Equal(0, detail.Fine[^1]);
    }

    [Fact]
    public void HighResolutionRefinementDoesNotMoveTheCoarseSearchToAnotherFeature()
    {
        var random = new Random(3589);
        var frame = new DetailFrame();
        for (int i = 0; i < frame.Gray.Length; i++)
            frame.Gray[i] = (byte)random.Next(10, 110);
        for (int y = 0; y < 1200; y++)
            for (int x = 0; x < 1920; x++)
                frame.Fine[y * 1920 + x] = frame.Gray[y / 2 * 960 + x / 2];
        Vector2 tap = new(-340, 70);
        var coarse = new SpatialTracker(frame.Gray, tap, .99f);
        var both = new SpatialTracker(frame.Gray, tap, .99f, fine: frame.Fine);
        var next = new DetailFrame();
        Array.Copy(frame.Gray, 0, next.Gray, 3, frame.Gray.Length - 3);
        Array.Copy(frame.Fine, 0, next.Fine, 6, frame.Fine.Length - 6);
        for (int i = 0; i < 4; i++)
        {
            var a = coarse.Observe(next.Gray);
            var b = both.Observe(next.Gray, next.Fine);
            Assert.True(b.Reliable && b.FineMatches >= 5, b.ToString());
            Assert.Equal(a.Confidence, b.Confidence);
            Assert.InRange(Vector2.Distance(a.Target, b.Target), 0, 1);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void FleetNeedsThePanelAndCommandPrompts(int step, bool rgba)
    {
        int stride = 960 * step + 24;
        var pixels = new int[stride * step * 600];
        void Paint(int x, int y, int w, int h, int r, int g, int b)
        {
            for (int j = y * step; j < (y + h) * step; j++)
                Array.Fill(pixels, rgba ? r + (g<<8) + (b<<16) : b + (g<<8) + (r<<16), j * stride + x * step, w * step);
        }
        Paint(48, 505, 5, 6, 12, 144, 151);
        Paint(115, 505, 5, 6, 210, 80, 80);
        Paint(176, 505, 5, 6, 181, 85, 180);
        Assert.False(FleetPanel.Visible(pixels, stride, step, rgba));
        Paint(75, 265, 22, 4, 192, 198, 185);
        Paint(176, 265, 22, 4, 192, 198, 185);
        Paint(140, 488, 195, 6, 24, 43, 36);
        Assert.True(FleetPanel.Visible(pixels, stride, step, rgba));
    }
}
