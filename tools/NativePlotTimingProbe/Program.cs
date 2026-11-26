using System;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition.V2;

struct Point { public Point(double x,double y){} }
struct Rect
{
    public double Left,Top,Width,Height;
    public Rect(double x,double y,double w,double h){Left=x;Top=y;Width=w;Height=h;}
    public double Right {get{return Left+Width;}} public double Bottom {get{return Top+Height;}}
    public bool IsEmpty {get{return Width<=0 || Height<=0;}}
    public static Rect Empty {get{return new Rect();}}
}
sealed class RectangleGeometry {public RectangleGeometry(Rect r){}}
sealed class DrawingGroup {}
sealed class DrawingContext
{
    public int Drawings;
    public void DrawRectangle(object b,object p,Rect r){}
    public void DrawLine(object p,Point a,Point b){}
    public void PushClip(RectangleGeometry r){}
    public void DrawDrawing(DrawingGroup d){Drawings++;}
    public void Pop(){}
}
sealed class Harness
{
    private readonly RawRenderTimingV2 _rawRenderTiming=new RawRenderTimingV2(Stopwatch.Frequency);
    private readonly object SurfaceBrush=new object(),BgBrush=new object(),GridPen=new object(),ZeroPen=new object(),BorderPen=new object();
    private double _xMin=-1,_xMax=1,_yMin=-1,_yMax=1,_cachedW,_cachedH,_drawMaxMs;
    private bool _sceneDirty=true;
    private DrawingGroup _cachedTraceScene;
    private int _renderCount;
    public bool ThrowBuild;
    private Rect PlotRect(double w,double h){return w<100 || h<100?Rect.Empty:new Rect(54,12,w-68,h-48);}
    private double XToScreen(double x,Rect p){return x;}
    private double YToScreen(double y,Rect p){return y;}
    private void DrawRegionMarkers(DrawingContext dc,Rect p){}
    private DrawingGroup BuildTraceScene(Rect p){if(ThrowBuild)throw new InvalidOperationException();return new DrawingGroup();}
    private void DrawGuidesAndMarkers(DrawingContext dc,Rect p){}
    private void DrawCursors(DrawingContext dc,Rect p){}
    private void DrawAxes(DrawingContext dc,Rect p,double w,double h){}
    public void Handoff(){_rawRenderTiming.Handoff(Stopwatch.GetTimestamp());_sceneDirty=true;}
    public void Cancel(){_rawRenderTiming.Cancel();}
    public RawRenderTimingSnapshotV2 Timing {get{return _rawRenderTiming.Snapshot();}}
    public void Render(DrawingContext dc,double w,double h){RenderPlot(dc,w,h);}
    // INSERT_METHOD
}
static class Program
{
    static int Main()
    {
        var h=new Harness();var dc=new DrawingContext();h.Handoff();h.Render(dc,1,1);h.Render(dc,50,50);
        bool small=h.Timing.Pending && h.Timing.Callbacks==0;
        h.Handoff();h.Render(dc,640,480);
        var a=h.Timing;bool drawn=a.Conserved && a.Accepted==2 && a.Superseded==1 && a.Callbacks==1 && !a.Pending && dc.Drawings==1;
        h.Render(dc,640,480);bool overlay=h.Timing.Callbacks==1 && dc.Drawings==2;
        h.Handoff();h.ThrowBuild=true;bool threw=false;
        try{h.Render(dc,640,480);}catch(InvalidOperationException){threw=true;}
        bool failed=threw && h.Timing.Pending && h.Timing.Callbacks==1;
        h.Cancel();bool cancelled=h.Timing.Conserved && h.Timing.Cancelled==1 && !h.Timing.Pending;
        Console.WriteLine((small&&drawn&&overlay&&failed&&cancelled?"PASS":"FAIL")+" actual plot callback timing hook (fake WPF drawing; no presentation)");
        return small&&drawn&&overlay&&failed&&cancelled?0:1;
    }
}
