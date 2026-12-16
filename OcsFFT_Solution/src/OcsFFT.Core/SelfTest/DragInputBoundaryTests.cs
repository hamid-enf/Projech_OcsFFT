using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DragInputBoundaryTests
    {
        public static void Run()
        {
            Defaults();
            ViewportDimensions();
            PointerCoordinates();
            ThresholdBounds();
            ViewportEdges();
            RejectedSamplesAreAtomic();
        }
        private static void Defaults()
        {
            var input=Input();
            Check(input.State==WorkbenchDragInputState.Armed,"new gesture is armed, not moving");
            Check(input.LastOutcome==WorkbenchDragSampleOutcome.BelowThreshold,"new gesture has no accepted release");
            Check(!input.HasAcceptedSample&&!input.CanComplete,"new gesture cannot complete a click as a move");
            Near(input.Width,800,"frozen viewport width");
            Near(input.Height,600,"frozen viewport height");
            Near(input.DownX,200,"frozen down X");
            Near(input.DownY,150,"frozen down Y");
            Near(input.Threshold,3.5,"default threshold uses DIP");
            Pose(input.Proposed,Original,"new gesture preserves original pose");
            Near(input.OffsetX,0,"new gesture has no horizontal displacement");
            Near(input.OffsetY,0,"new gesture has no vertical displacement");
        }
        private static void ViewportDimensions()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,0,-1,1000001})
            {
                Bad(()=>new WorkbenchDragInput(Original,0,0,bad,600,Anchor),"invalid viewport width "+bad);
                Bad(()=>new WorkbenchDragInput(Original,0,0,800,bad,Anchor),"invalid viewport height "+bad);
                Bad(()=>WorkbenchDragInput.RequireViewport(bad,600),"public width validation "+bad);
                Bad(()=>WorkbenchDragInput.RequireViewport(800,bad),"public height validation "+bad);
            }
            var smallest=new WorkbenchDragInput(Original,0,0,double.Epsilon,double.Epsilon,Anchor);
            Check(smallest.MatchesViewport(double.Epsilon,double.Epsilon),"positive subpixel viewport remains representable to input layer");
            var largest=new WorkbenchDragInput(Original,0,0,1000000,1000000,Anchor);
            Check(largest.MatchesViewport(1000000,1000000),"documented viewport upper bound is inclusive");
            Check(!largest.MatchesViewport(999999,1000000),"one dimension change is detected");
        }
        private static void PointerCoordinates()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                Bad(()=>new WorkbenchDragInput(Original,bad,150,800,600,Anchor),"invalid pointer down X "+bad);
                Bad(()=>new WorkbenchDragInput(Original,200,bad,800,600,Anchor),"invalid pointer down Y "+bad);
                var input=Input();
                Bad(()=>input.Sample(bad,150,800,600,true,Anchor),"invalid pointer sample X "+bad);
                Bad(()=>input.Sample(200,bad,800,600,true,Anchor),"invalid pointer sample Y "+bad);
                Pose(input.Proposed,Original,"invalid pointer cannot change pose");
                Check(input.State==WorkbenchDragInputState.Armed,"invalid pointer cannot start gesture");
            }
            Bad(()=>new WorkbenchDragInput(Original,-.001,0,800,600,Anchor),"pointer cannot begin left of viewport");
            Bad(()=>new WorkbenchDragInput(Original,0,-.001,800,600,Anchor),"pointer cannot begin above viewport");
            Bad(()=>new WorkbenchDragInput(Original,800.001,0,800,600,Anchor),"pointer cannot begin right of viewport");
            Bad(()=>new WorkbenchDragInput(Original,0,600.001,800,600,Anchor),"pointer cannot begin below viewport");
        }
        private static void ThresholdBounds()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-.001,100.001})
                Bad(()=>Input(bad),"unsupported drag threshold "+bad);
            Near(Input(0).Threshold,0,"zero threshold explicitly supported");
            Near(Input(100).Threshold,100,"maximum threshold explicitly supported");
            var immediate=Input(0);
            Check(Move(immediate,0,0,200,150)==WorkbenchDragSampleOutcome.Accepted,"zero threshold accepts down coordinate");
            Pose(immediate.Complete(),Original,"explicit zero-threshold no-op preserves pose");
            var delayed=Input(100);
            Check(Move(delayed,.1,0,299.999,150)==WorkbenchDragSampleOutcome.BelowThreshold,"maximum threshold still enforced");
            Check(Move(delayed,.1,0,300,150)==WorkbenchDragSampleOutcome.Accepted,"maximum threshold inclusive boundary");
        }
        private static void ViewportEdges()
        {
            foreach(var edge in new[] {(0d,0d),(800d,0d),(0d,600d),(800d,600d),(0d,150d),(800d,150d),(200d,0d),(200d,600d)})
            {
                var input=Input();
                Check(Move(input,.01,.02,edge.Item1,edge.Item2)==WorkbenchDragSampleOutcome.Accepted,"viewport edge is a valid release coordinate");
                Check(input.CanComplete,"edge sample authorizes completion");
                input.Complete();
                Check(input.State==WorkbenchDragInputState.Completed,"edge release closes input once");
                var down=new WorkbenchDragInput(Original,edge.Item1,edge.Item2,800,600,Anchor);
                Pose(down.Original,Original,"edge down preserves package origin");
            }
            foreach(var outside in new[] {(-.001,150d),(800.001,150d),(200d,-.001),(200d,600.001)})
            {
                var input=Input();
                Check(Move(input,.01,.02,outside.Item1,outside.Item2)==WorkbenchDragSampleOutcome.OutsideViewport,"outside sample is explicitly classified");
                Check(!input.CanComplete&&!input.HasAcceptedSample,"outside first sample cannot publish");
                Pose(input.Proposed,Original,"outside sample preserves original proposed pose");
            }
        }
        private static void RejectedSamplesAreAtomic()
        {
            var input=Input();
            Move(input);
            var accepted=input.Proposed;
            var outcome=input.LastOutcome;
            Bad(()=>input.Sample(230,150,801,600,true,World(.2,0)),"resized viewport refused before mutation");
            Pose(input.Proposed,accepted,"resize refusal preserves preview");
            Check(input.LastOutcome==outcome,"throwing viewport validation preserves last outcome");
            Bad(()=>input.Sample(230,150,800,600,true,World(.2,0,.01)),"different plane refused before mutation");
            Pose(input.Proposed,accepted,"plane refusal preserves preview");
            Check(input.State==WorkbenchDragInputState.Moving,"rejected frame does not implicitly close tracker");
            input.Cancel();
            Check(!input.CanComplete,"caller can cancel after validation failure");
        }
    }
}
