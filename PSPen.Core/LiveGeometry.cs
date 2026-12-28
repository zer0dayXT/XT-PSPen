using System.Numerics;

namespace PSPen.Core;

// Reticle-relative display pixels. The PS5 recordings are 16:9 inside the
// tablet screen, so both axes in the original clips scale by 2960 / 3840.
public static class LiveGeometry
{
    // At fixed pitch a circular landmark's diameter scales as 1 + k*y.
    // Uranus in the 085437 recording gives k ≈ .00108. Limit extrapolation
    // beyond the steepest usable view. Near overhead, k approaches zero.
    public static float Gradient(float pitch)
    {
        float p = Math.Clamp(pitch, .32f, .99f);
        return Math.Min(.00108f, .00038f * MathF.Sqrt(1-p*p)/p);
    }

    public static float Pitch(float k)
    {
        float ratio = k/.00038f;
        return Math.Clamp(1/MathF.Sqrt(1+ratio*ratio), .34f, .99f);
    }

    // Extrapolate over a short remaining coast on the map plane. Velocity is
    // measured in screen pixels, so transform its tangent before projecting.
    public static Vector2 Predict(Vector2 point, Vector2 step, float k)
    {
        float d = 1+k*point.Y;
        if (d < .15f || k <= 0 || step.LengthSquared() < 1) return point+step;
        // Exact projective tangent update. Bound the correction on a noisy step.
        float factor = 1 / Math.Clamp(1-k*step.Y/d,.8f,1.25f);
        return point+step*factor;
    }

    const int W = SpatialTracker.Width;
    // Inspect the origin only once. Pointlike stars have little local extent.
    // Long ridges and extended surface texture can support a new acquisition.
    internal static bool HasStructure(byte[] image)
    {
        int textured = 0, ridges = 0, left=W, right=0, top=600, bottom=0;
        for (int y=90;y<470;y+=16)
            for (int x=84;x<734;x+=16)
            {
                if (!SpatialTracker.Field(x+8,y+8)) continue;
                int detail=0, lines=0;
                for (int j=y;j<y+16;j++)
                    for (int i=x;i<x+16;i++)
                    {
                        int z = j*W+i, v=image[z];
                        if (v==0 || image[z-1]==0 || image[z-W]==0) continue;
                        if (Math.Abs(v-image[z-1])+Math.Abs(v-image[z-W])>12) detail++;
                        if (v is >=5 and <100 && (v>Math.Max(image[z-3],image[z+3])+3 ||
                            v>Math.Max(image[z-3*W],image[z+3*W])+3)) lines++;
                    }
                if (detail<34 && lines<14) continue;
                if (detail>=34) textured++;
                if (lines>=14) ridges++;
                left=Math.Min(left,x); right=Math.Max(right,x);
                top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                // A fleet badge alone occupies roughly 60 x 16 samples.
                if ((textured>=5 || ridges>=14) &&
                    (right-left>=112 || bottom-top>=80 || textured>=14)) return true;
            }
        return false;
    }

    // Fit several incomplete orbit lines jointly when Sol is visible. A
    // bright compact core only proposes a center. Concentration of ridges at
    // distinct radii across angular sectors must also favor one projection.
    internal static float? OrbitPitch(byte[] image)
    {
        int best=0,bx=0,by=0;
        for (int y=98;y<459;y+=5)
            for (int x=105;x<725;x+=5)
            {
                if (image[y*W+x]<175) continue;
                int mass=0;
                for (int j=-6;j<=6;j+=2)
                    for (int i=-6;i<=6;i+=2)
                        if (image[(y+j)*W+x+i]>=165) mass++;
                if (mass>best) { best=mass; bx=x; by=y; }
            }
        if (best<24) return null;
        int n=0,sx=0,sy=0;
        for (int y=by-44;y<=by+44;y++)
            for (int x=bx-44;x<=bx+44;x++)
                if (image[y*W+x]>=175) { sx+=x; sy+=y; n++; }
        if (n is < 90 or > 6000) return null;
        Vector2 unit = new(2960f/960,1848f/600);
        var star = (new Vector2((float)sx/n,(float)sy/n)-new Vector2(480,300))*unit;
        // Small displaced cores under the fleet banners are too uncertain.
        // At the crosshairs the reticle supplies a more stable center.
        if (star.LengthSquared()<36*36) star=default;
        var points = new List<Vector2>();
        for (int y=85;y<485;y+=2)
            for (int x=80;x<745;x+=2)
            {
                if (!SpatialTracker.Field(x,y)) continue;
                int z=y*W+x,v=image[z];
                if (v is < 4 or > 94) continue;
                int left=image[z-3],right=image[z+3],up=image[z-3*W],down=image[z+3*W];
                if (left==0 || right==0 || up==0 || down==0) continue;
                int diff=v-Math.Min(Math.Max(left,right),Math.Max(up,down));
                if (diff is < 3 or > 26) continue;
                points.Add(new Vector2(x-480,y-300)*unit);
                if (points.Count>3600) return null;
            }
        if (points.Count<100) return null;
        Span<float> scores = stackalloc float[34];
        Span<uint> bins = stackalloc uint[126];
        int winner=0;
        for (int i=0;i<scores.Length;i++)
        {
            float pitch = .33f+.02f*i;
            var plane = new PlaneWarp(Gradient(pitch),default);
            var center = plane.Flatten(star);
            bins.Clear();
            foreach (var point in points)
            {
                var q = plane.Flatten(point)-center;
                q.Y /= pitch;
                float r=q.Length();
                if (r<120 || r>=984) continue;
                // 32 sectors without atan2. One vote per sector at each
                // radius, independent of line intensity and arc length.
                float ax=Math.Abs(q.X),ay=Math.Abs(q.Y);
                int sector = (q.X<0?16:0)+(q.Y<0?8:0)+Math.Min(7,(int)(8*ay/(ax+ay)));
                bins[(int)(r/8)] |= 1u<<sector;
            }
            float total=0;
            int peaks=0;
            for (int j=16;j<122;j++)
            {
                int count=BitOperations.PopCount(bins[j]|bins[j-1]);
                if (count<9 || count<BitOperations.PopCount(bins[j-2]|bins[j-1]) ||
                    count<=BitOperations.PopCount(bins[j]|bins[j+1])) continue;
                int sides=BitOperations.PopCount(bins[j-3]|bins[j-2])+BitOperations.PopCount(bins[j+1]|bins[j+2]);
                float excess=count-sides*.5f;
                if (excess<5) continue;
                total+=excess*excess;
                peaks++;
            }
            scores[i]=peaks>=2 ? total : 0;
            if (scores[i]>scores[winner]) winner=i;
        }
        float rival=0;
        for (int i=0;i<scores.Length;i++)
            if (Math.Abs(i-winner)>3) rival=Math.Max(rival,scores[i]);
        return scores[winner]>=150 && scores[winner]>rival*1.35f ? .33f+.02f*winner : null;
    }
}
