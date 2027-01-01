using System.Text.Json.Serialization;

namespace PSPen.Core;

public enum MapView { Auto, System, Galaxy }
public enum GalaxySize { Tiny, Small, Medium, Large, Huge }

public readonly record struct ZoomScale(double In, double Out)
{
    public static ZoomScale System => new(1, 1);
    public double Factor(int sign) => sign > 0 ? In : Out;
}

public sealed class GalaxySettings
{
    // PS5c full-pressure medians in ms, ordered by duration and star density.
    // Ratios transfer the PS5b system pressure curve to each galaxy view.
    static readonly (int In, int Out)[] Sweeps =
        [(667, 784), (767, 900), (851, 1001), (967, 1134), (1067, 1234)];

    public MapView Mode { get; set; }
    public GalaxySize Size { get; set; } = GalaxySize.Medium;
    public int TimingPercent { get; set; } = 100;
    public ZoomDial Dial { get; set; } = new();
    public SnapZoom Zoom { get; set; } = new();
    public CameraMap Rates { get; set; } = new();
    public CameraStats Camera { get; set; } = new();
    public bool LastGalaxy { get; set; }
    public GalaxySettings() => RestoreTiming();
    [JsonIgnore] public bool Active => Mode == MapView.Galaxy || Mode == MapView.Auto && LastGalaxy;
    [JsonIgnore] public ZoomScale Scale
    {
        get
        {
            var pair = Sweeps[Math.Clamp((int)Size, 0, Sweeps.Length - 1)];
            double trim = Math.Clamp(TimingPercent, 50, 180) * .01;
            return new(pair.In / 485d * trim, pair.Out / 726d * trim);
        }
    }

    public void RestoreTiming()
    {
        Dial.InMs = (int)Math.Round(ZoomHold.ProInMs * Scale.In);
        Dial.OutMs = (int)Math.Round(ZoomHold.ProOutMs * Scale.Out);
    }
}

// Inspect only the lower-right game HUD in the normalized 960 x 600 frame.
// System view has a turquoise planet. Galaxy view has the empire crest and
// name. The gray PXPlay stick overlaps the left edge of the crest.
public sealed class ViewDetector
{
    MapView last;
    int count;

    public MapView Observe(MapView view)
    {
        count = view == last ? Math.Min(2, count + 1) : 1;
        last = view;
        return count == 2 ? view : MapView.Auto;
    }

    public static MapView Read(ReadOnlySpan<int> pixels, int stride = 960, int step = 1, bool rgba = false)
    {
        if (step is not (1 or 2) || stride < 960 * step || pixels.Length < stride * 570 * step) return MapView.Auto;
        int planet = 0, crest = 0, lettering = 0, lit = 0;
        for (int y = 546; y < 567; y++)
        for (int x = 718; x < 853; x++)
        {
            int p = pixels[(y * step + step / 2) * stride + x * step + step / 2];
            int r = (p >> (rgba ? 0 : 16)) & 255, g = (p >> 8) & 255, b = (p >> (rgba ? 16 : 0)) & 255;
            if (x < 738 && y >= 551 && g - r > 10 && b - r > 12 && g > 88) planet++;
            if (x is >= 764 and < 780 && y < 565)
            {
                if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g,b)) > 20) crest++;
                if (r + g + b > 210) lit++;
            }
            if (x >= 787 && y is >= 550 and < 563 && Math.Min(r, Math.Min(g,b)) > 135) lettering++;
        }
        if (planet >= 13 && lettering < 64) return MapView.System;
        if (planet < 10 && lettering >= 62 && (crest >= 38 || lit >= 100)) return MapView.Galaxy;
        return MapView.Auto;
    }
}
