using System;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition.V2;
namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public struct RawDisplayBucketV2
    {
        public ulong First,End; public int Count; public short Min,Max;
        public bool HasData {get{return Count!=0;}}
        public bool HasGap {get{return (ulong)Count<End-First;}}
    }
    public interface IRawDisplayFrameV2 { int Count {get;} int[] Channels {get;} RawDisplayBucketV2[][] Buckets {get;} }
    public class RawDisplayFrameV2 : IRawDisplayFrameV2
    {
        public int Count {get;set;} public int[] Channels {get;set;} public RawDisplayBucketV2[][] Buckets {get;set;}
    }
}
sealed class Harness
{
    private const int LineCount=7;
    private enum LineKind {None,RollingEnvelope}
    private sealed class LineRenderState
    {
        public double[] BucketX,BucketMin,BucketMax; public bool[] BucketHas,BucketGap;
        public int BucketCount; public double BucketLeftX,BucketRightX; public bool BucketDirectPlanar;
        public LineKind Kind; public double[] StaticY; public object StaticOverview;
    }
    private readonly LineRenderState[] _renderLines=new LineRenderState[LineCount];
    private readonly int[] _lineSincFactor=new int[LineCount];
    private readonly double[] _lastDrawnLatestX=new double[LineCount],_lastDrawnSpanSec=new double[LineCount],_lastDrawnCoverage=new double[LineCount];
    private int _appendCount,_lastPassSharedMask; private double _lastPassAnchorSpreadSeconds; private bool _streamPassEverRan;
    private readonly RawRenderTimingV2 _rawRenderTiming=new RawRenderTimingV2(System.Diagnostics.Stopwatch.Frequency);
    public RawRenderTimingSnapshotV2 Timing {get{return _rawRenderTiming.Snapshot();}}
    public int Invalidations;
    private void InvalidateTraces(){Invalidations++;}
    public Harness(){for(int i=0;i<LineCount;i++)_renderLines[i]=new LineRenderState();}
    public double Min(int line,int i){return _renderLines[line].BucketMin[i];}
    public double Max(int line,int i){return _renderLines[line].BucketMax[i];}
    public bool Has(int line,int i){return _renderLines[line].BucketHas[i];}
    public bool Gap(int line,int i){return _renderLines[line].BucketGap[i];}
    public double X(int line,int i){return _renderLines[line].BucketX[i];}
    // INSERT_METHOD
}
static class Program
{
    static int Main()
    {
        var frame=new RawDisplayFrameV2 {Count=2,Channels=new[]{0,2},Buckets=new RawDisplayBucketV2[2][]};
        frame.Buckets[0]=new[]{new RawDisplayBucketV2{First=100,End=104,Count=4,Min=-5,Max=6},new RawDisplayBucketV2{First=104,End=108,Count=2,Min=-2,Max=4}};
        frame.Buckets[1]=new[]{new RawDisplayBucketV2{First=100,End=104,Count=4,Min=1,Max=8},new RawDisplayBucketV2{First=104,End=108,Count=0}};
        var h=new Harness(); int[] lines={1,0};double[] slope={2,-1},offset={1,0},div={2,1},position={1,0};
        bool ok=h.TryApplyRawDisplayFrame(frame,lines,slope,offset,div,position,100,0,.5)
            && h.Min(1,0)==-5 && h.Max(1,0)==6 && h.Min(0,0)==-8 && h.Max(0,0)==-1
            && h.Has(1,1) && h.Gap(1,1) && !h.Has(0,1) && h.Gap(0,1) && h.X(0,0)==1 && h.X(0,1)==3 && h.Invalidations==1 && h.Timing.Accepted==1 && h.Timing.Pending;
        frame.Buckets[1][0].End=105;
        bool bad=!h.TryApplyRawDisplayFrame(frame,lines,slope,offset,div,position,100,0,.5) && h.Invalidations==1 && h.Min(1,0)==-5;
        frame.Buckets[1][0].End=104; div[0]=0;
        bad &= !h.TryApplyRawDisplayFrame(frame,lines,slope,offset,div,position,100,0,.5) && h.Invalidations==1;
        div[0]=2; lines[0]=0;
        bad &= !h.TryApplyRawDisplayFrame(frame,lines,slope,offset,div,position,100,0,.5) && h.Invalidations==1 && h.Timing.Accepted==1;
        var three=new RawDisplayFrameV2 {Count=2,Channels=new[]{0,1,2},Buckets=new RawDisplayBucketV2[3][]};
        for(int ch=0;ch<3;ch++)three.Buckets[ch]=new[]{
            new RawDisplayBucketV2 {First=1000,End=1004,Count=4,Min=(short)(-10-ch),Max=(short)(10+ch)},
            new RawDisplayBucketV2 {First=1004,End=1008,Count=ch==2?0:4,Min=(short)(-5-ch),Max=(short)(5+ch)}};
        var h3=new Harness();int[] lines3={0,1,2};double[] slope3={1,1,1},zero3={0,0,0},div3={1,1,1};
        bool third=h3.TryApplyRawDisplayFrame(three,lines3,slope3,zero3,div3,zero3,1000,0,0.25) &&
            h3.Min(2,0)==-12 && h3.Max(2,0)==12 && h3.X(0,0)==h3.X(1,0) && h3.X(1,0)==h3.X(2,0) &&
            h3.X(0,1)==h3.X(2,1) && !h3.Has(2,1) && h3.Gap(2,1);
        double[] viewDiv={64,16,128},viewPos={-96,32,-32};var view=new Harness();
        bool transform=view.TryApplyRawDisplayFrame(three,lines3,slope3,zero3,viewDiv,viewPos,1000,0,0.25) &&
            view.Min(0,0)==(-10.0/64+1.5) && view.Max(0,0)==(10.0/64+1.5) &&
            view.Min(1,0)==(-11.0/16-2) && view.Max(1,0)==(11.0/16-2) &&
            view.Min(2,0)==(-12.0/128+0.25) && view.Max(2,0)==(12.0/128+0.25);
        Console.WriteLine((transform?"PASS":"FAIL")+" independent raw scale and display-position transforms (extracted handoff, fake WPF)");
        Console.WriteLine((ok&&bad?"PASS":"FAIL")+" raw multi-channel native chart handoff/calibration/gaps/transactionality (fake WPF)");
        Console.WriteLine((third?"PASS":"FAIL")+" aligned CH0/CH1/CH2 handoff, time anchor and explicit gap (fake WPF)");
        return ok&&bad&&third&&transform?0:1;
    }
}
