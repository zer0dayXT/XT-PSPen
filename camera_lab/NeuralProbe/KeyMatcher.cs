using System.Numerics;
using PSPen.Core;
using static NeuralProbe.Accelerator.FeatureGraph;

namespace NeuralProbe;

// Independent origin-to-current descriptor matching. No pixels, predictions or
// correspondence seeds from Sharpshooter. Reuse its plane fit and confidence gate.
internal sealed class KeyMatcher(Accelerator.FeatureGraph net, Vector2 tap, float pitch)
{
    const int Limit = 500;
    readonly float[] scores = new float[W*H];
    readonly float[][] levels = net.XFeat ? [] : [new float[W*H], new float[W*H/4], new float[W*H/64], new float[W*H/1024]];
    static readonly int[] Stride = [1,2,8,32];
    readonly List<(float Score,int X,int Y)> peaks = [];
    readonly float gradient = SystemProjection.Gradient(pitch);
    sealed class Set
    {
        internal readonly Vector2[] Positions = new Vector2[Limit];
        internal readonly float[] Data = new float[Limit*64];
        internal int Size;
    }
    readonly Set first = new(), current = new();
    bool initialized;
    internal int Count { get; private set; }

    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        Vector<float> sum = default;
        for (int i=0;i<a.Length;i+=Vector<float>.Count)
            sum += new Vector<float>(a[i..])*new Vector<float>(b[i..]);
        return Vector.Sum(sum);
    }
    static void Normalize(Span<float> a)
    {
        float inv = 1/MathF.Sqrt(Math.Max(1e-20f,Dot(a,a)));
        for (int i=0;i<a.Length;i++) a[i] *= inv;
    }
    static float Sigmoid(float x) => 1/(1+MathF.Exp(-x));
    static float Linear(float[] a, int w, float x, float y)
    {
        int i = (int)y*w+(int)x;
        float u = x-(int)x, v = y-(int)y;
        return (a[i]*(1-u)+a[i+1]*u)*(1-v)+(a[i+w]*(1-u)+a[i+w+1]*u)*v;
    }

    void XScores()
    {
        var (desc,heat,logits) = (net.Results[0],net.Results[1],net.Results[2]);
        for (int k=0;k<heat.Length;k++)
        {
            Normalize(desc.AsSpan(k*64,64));
            heat[k] = Sigmoid(heat[k]);
            int offset = k*65;
            float max = logits[offset];
            for (int j=1;j<65;j++) max = Math.Max(max,logits[offset+j]);
            float sum = 0;
            for (int j=0;j<65;j++) sum += logits[offset+j] = MathF.Exp(logits[offset+j]-max);
            int start = k/(W/8)*8*W + k%(W/8)*8;
            for (int j=0;j<64;j++) scores[start+j/8*W+j%8] = logits[offset+j]/sum;
        }
    }

    static float Cubic(float x)
    {
        x = MathF.Abs(x);
        return x<1 ? (1.25f*x-2.25f)*x*x+1 : ((-.75f*x+3.75f)*x-6)*x+3;
    }
    static float XGrid(int x) => x*(W/8f)/(W-1)-.5f;
    static float YGrid(int y) => y*(H/8f)/(H-1)-.5f;
    void XDescriptor(int x, int y, Span<float> dst)
    {
        dst.Clear();
        float u = XGrid(x), v = YGrid(y);
        for (int j=(int)v-1;j<=(int)v+2;j++)
            for (int i=(int)u-1;i<=(int)u+2;i++)
            {
                if ((uint)i>=W/8 || (uint)j>=H/8) continue;
                float weight = Cubic(u-i)*Cubic(v-j);
                int start = (j*(W/8)+i)*64;
                for (int c=0;c<64;c++) dst[c] += weight*net.Results[0][start+c];
            }
        Normalize(dst);
    }

    // ALIKE-T's 1x1 linear head commutes with bilinear upsampling. Evaluate
    // only the score plane densely, then the 64 descriptor rows at each peak.
    void AlikeScores()
    {
        Array.Clear(scores);
        for (int l=0;l<4;l++)
        {
            int w=W/Stride[l], h=H/Stride[l];
            var layer = levels[l];
            var weights = net.Head.AsSpan(4096+16*l,16);
            for (int i=0;i<layer.Length;i++) layer[i] = Dot(weights,net.Results[l].AsSpan(i*16,16));
            if (l==0) { layer.CopyTo(scores,0); continue; }
            for (int y=1;y<H-1;y++)
                for (int x=1;x<W-1;x++)
                    scores[y*W+x] += Linear(layer,w,x*(w-1f)/(W-1),y*(h-1f)/(H-1));
        }
        for (int i=0;i<scores.Length;i++) scores[i] = Sigmoid(scores[i]);
    }

    void AlikeDescriptor(int x, int y, Span<float> dst)
    {
        Span<float> combined = stackalloc float[64];
        for (int l=0;l<4;l++)
        {
            int w=W/Stride[l], h=H/Stride[l];
            float u=x*(w-1f)/(W-1), v=y*(h-1f)/(H-1);
            int start = ((int)v*w+(int)u)*16;
            u -= (int)u; v -= (int)v;
            var a = net.Results[l];
            for (int j=0;j<16;j++)
            {
                int i = start+j, b = i+16*w;
                combined[l*16+j] = (a[i]*(1-u)+a[i+16]*u)*(1-v)+(a[b]*(1-u)+a[b+16]*u)*v;
            }
        }
        for (int i=0;i<64;i++) dst[i] = Dot(net.Head.AsSpan(64*i,64),combined);
        Normalize(dst);
    }

    bool Peak(int x, int y, byte[] gray)
    {
        float v = scores[y*W+x];
        if (!SpatialTracker.Field(x+X,y+Y)) return false;
        for (int j=-2;j<=2;j++)
            for (int i=-2;i<=2;i++)
                if (scores[(y+j)*W+x+i]>v) return false;
        for (int j=-8;j<=8;j+=2)
            for (int i=-8;i<=8;i+=2)
                if (gray[(y+Y+j)*960+x+X+i]==0) return false;
        return true;
    }

    void Extract(Set set, byte[] gray)
    {
        if (net.XFeat) XScores(); else AlikeScores();
        peaks.Clear();
        float threshold = net.XFeat ? .05f : .001f;
        for (int y=6;y<H-6;y++)
            for (int x=6;x<W-6;x++)
            {
                float v = scores[y*W+x];
                if (!(v>threshold) || !Peak(x,y,gray)) continue;
                if (net.XFeat) v *= Linear(net.Results[1],W/8,XGrid(x),YGrid(y));
                peaks.Add((v,x,y));
            }
        peaks.Sort((a,b) => b.Score.CompareTo(a.Score));
        set.Size = Count = Math.Min(Limit,peaks.Count);
        for (int i=0;i<Count;i++)
        {
            var (_,x,y) = peaks[i];
            var dst = set.Data.AsSpan(i*64,64);
            if (net.XFeat) XDescriptor(x,y,dst);
            else AlikeDescriptor(x,y,dst);
            set.Positions[i] = new((x+X-480)*(2960f/960),(y+Y-300)*(1848f/600));
        }
    }

    internal SpatialSample Observe(byte[] gray)
    {
        var next = initialized ? current : first;
        Extract(next,gray);
        initialized = true;
        Span<int> forward = stackalloc int[first.Size];
        Span<int> reverse = stackalloc int[next.Size];
        Span<float> best = stackalloc float[next.Size];
        best.Fill(.7f);
        reverse.Fill(-1);
        for (int i=0;i<first.Size;i++)
        {
            float max = .7f;
            forward[i] = -1;
            var source = first.Data.AsSpan(i*64,64);
            for (int j=0;j<next.Size;j++)
            {
                float score = Dot(source,next.Data.AsSpan(j*64,64));
                if (score>max) { max=score; forward[i]=j; }
                if (score>best[j]) { best[j]=score; reverse[j]=i; }
            }
        }
        Span<FlowPair> pairs = stackalloc FlowPair[first.Size];
        var plane = new PlaneWarp(gradient,default);
        Span<Vector2> shifts = stackalloc Vector2[first.Size];
        int n=0;
        for (int i=0;i<first.Size;i++)
        {
            int j = forward[i];
            if (j<0 || reverse[j]!=i) continue;
            var a = first.Positions[i];
            var b = next.Positions[j];
            pairs[n] = new(a,b);
            shifts[n++] = plane.Flatten(b)-plane.Flatten(a);
        }
        // Seed the shared estimator from descriptor consensus alone. Do not
        // supply the stick command, reference displacement or intended travel.
        Vector2 delta = default;
        int votes = 4;
        for (int i=0;i<n;i++)
        {
            if (shifts[i].LengthSquared()<9) continue;
            int k=0;
            for (int j=0;j<n;j++)
                if (shifts[j].LengthSquared()>=9 && Vector2.DistanceSquared(shifts[i],shifts[j])<36) k++;
            if (k>votes) { votes=k; delta=shifts[i]; }
        }
        return SpatialTracker.Fit(pairs[..n],tap,gradient,new PlaneWarp(gradient,delta).Apply(tap));
    }
}
