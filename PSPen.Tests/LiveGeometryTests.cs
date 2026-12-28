using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class LiveGeometryTests
{
    [Theory]
    [InlineData(.34f)]
    [InlineData(.75f)]
    [InlineData(.985f)]
    public void TiltAndPerspectiveAgree(float pitch)
    {
        float k=LiveGeometry.Gradient(pitch);
        Assert.InRange(k,.00005f,.00108f);
        Assert.InRange(Math.Abs(LiveGeometry.Pitch(k)-pitch),0,.001f);
    }

    [Fact]
    public void SteepViewAgreesWithUranusScale()
    {
        const float k=.00108f;
        float Scale(float y) => 1+k*(y-1079.5f)*2960/3840;
        Assert.InRange(Math.Abs(Scale(1250)/Scale(718)-30.43f/18.69f),0,.025f);
        Assert.InRange(LiveGeometry.Gradient(.34f),.00103f,k);
    }

    [Theory]
    [InlineData(0,40)]
    [InlineData(35,-25)]
    [InlineData(-40,0)]
    public void BrakingProjectsThePlaneTangent(float dx,float dy)
    {
        const float k=.00104f;
        Vector2 p=new(-320,-360),step=new(dx,dy);
        float d=1+k*p.Y;
        var inverse=new Vector2(dx/d-k*p.X*dy/(d*d),dy/(d*d));
        var end=new PlaneWarp(k,inverse).Apply(p);
        Assert.InRange(Vector2.Distance(end,LiveGeometry.Predict(p,step,k)),0,.001f);
    }

    [Fact]
    public void StarsAloneDoNotLaunchTheStick()
    {
        byte[] sky=new byte[960*600];
        Array.Fill(sky,(byte)10);
        for (int y=95;y<470;y+=39)
            for (int x=100;x<710;x+=42)
            {
                int i=y*960+x;
                sky[i]=108; sky[i+1]=68; sky[i+960]=38;
            }
        var tracker=new SpatialTracker(sky,new(180,-450),.76f);
        var servo=new SpatialServo(.76f);
        var s=tracker.Observe(sky);
        Assert.True(s.BackgroundOnly);
        Assert.False(s.Reliable);
        var g=servo.Update(s,0,0);
        Assert.Equal(DrivePhase.Lost,g.Phase);
        Assert.Equal(Vector2.Zero,g.Stick);
    }

    [Fact]
    public void LossOfMapEvidenceCannotSelectOrKeepSteering()
    {
        var servo=new SpatialServo(.76f);
        var s=new SpatialSample(new(250,40),new Vector2[25],1,0,1,1);
        for (int t=0;t<80;t+=20) servo.Update(s,t,0);
        Assert.NotEqual(Vector2.Zero,servo.Update(s,80,0).Stick);
        var g=servo.Update(s with { Target=Vector2.Zero, BackgroundOnly=true },100,0);
        Assert.Equal(Vector2.Zero,g.Stick);
        Assert.Equal(DrivePhase.Lost,g.Phase);
        Assert.Equal(DrivePhase.Lost,servo.Update(s,120,0).Phase);
    }

    [Fact]
    public void MovingMapCanOutvoteStationaryStars()
    {
        Vector2 tap=new(-480,-160);
        var warp=new PlaneWarp(.00104f,new(38,7));
        List<FlowPair> pairs=[];
        for (int i=0;i<140;i++)
        {
            Vector2 star=new(i*9-620,100-i%19*20);
            pairs.Add(new(star,star));
        }
        for (int i=0;i<10;i++)
        {
            Vector2 marker=new(i*122-560,i%2==1?-150:220);
            pairs.Add(new(marker,warp.Apply(marker)));
        }
        var sample=SpatialTracker.Fit(pairs.ToArray(),tap,warp.K,tap);
        Assert.True(sample.Reliable);
        Assert.InRange(Vector2.Distance(warp.Apply(tap),sample.Target),0,.02f);
    }

    static byte[] Arcs(float dx,float dy)
    {
        byte[] a=new byte[960*600];
        Array.Fill(a,(byte)8);
        var noise=new Random(24);
        for (int i=0;i<200;i++)
        {
            int z=noise.Next(100,470)*960+noise.Next(90,735);
            a[z]=76; a[z+1]=42; a[z+960]=38;
        }
        var warp=new PlaneWarp(LiveGeometry.Gradient(.97f),new(dx,dy));
        foreach (float slope in new[] { -.61f,.72f })
        {
            for (int y=100;y<470;y++)
            {
                float x=(slope<0?-320:340)+slope*(y-260)*3;
                var p=warp.Apply(new(x,(y-300)*3.08f));
                float u=p.X*960/2960+480;
                int v=(int)Math.Round(p.Y/3.08f+300);
                int z=v*960+(int)u;
                a[z]=(byte)(8+11*(1-u%1));
                a[z+1]=(byte)(8+11*(u%1));
            }
        }
        return a;
    }

    [Fact]
    public void HorizontalArcFallbackPreservesTheEmptyCoordinate()
    {
        Vector2 tap=new(-460,0);
        var tracker=new SpatialTracker(Arcs(0,0),tap,.97f);
        for (int i=0;i<4;i++) tracker.Observe(Arcs(0,0));
        SpatialSample? sample=null;
        for (int i=1;i<=5;i++) sample=tracker.Observe(Arcs(i*9,i*.6f));
        Assert.True(sample!.Orbit,sample.ToString());
        Assert.True(sample.Reliable);
        var expected=new PlaneWarp(LiveGeometry.Gradient(.97f),new(45,3)).Apply(tap);
        Assert.InRange(Vector2.Distance(expected,sample.Target),0,4);
        Assert.False(tracker.Observe(new byte[960*600]).Reliable);
    }
}
