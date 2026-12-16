using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathBatchTests
    {
        public static void Run()
        {
            SequentialIndices();
            BatchNoOp();
            AllOrNothing();
            Budget();
            NullOperands();
            MissingRoute();
            ImmutableInstructions();
        }
        private static void SequentialIndices()
        {
            var source=Source();
            var draft=WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Clear(),WirePathEdit.Append(P(-.03)),
                WirePathEdit.Append(P(.03)),WirePathEdit.Insert(1,P()),WirePathEdit.Remove(0),WirePathEdit.Replace(1,P(.04))});
            Check(draft.InstructionCount==6,"batch review records all ordered operations");
            var next=draft.Candidate();
            Check(Route(next).ControlPoints.Count==2,"batch indices resolve against preceding result, not source");
            Point(Route(next).ControlPoints[0],P(),"batch retains inserted middle point after leading deletion");
            Point(Route(next).ControlPoints[1],P(.04),"batch replacement addresses current second point");
            Check(Route(source).ControlPoints.Count==2,"batch retains original source inventory");
            Identity(Route(source),Route(next));
            Sections(source,next);
        }
        private static void BatchNoOp()
        {
            var source=Source();
            var empty=WirePathDraft.Batch(source,Id,Array.Empty<WirePathEdit>());
            Check(!empty.ChangesDocument&&empty.InstructionCount==0,"empty batch is exact document no-op");
            Same(empty.Candidate(),source,"empty batch preserves exact source");
            var cancel=WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Append(P()),WirePathEdit.Remove(2)});
            Check(!cancel.ChangesDocument,"append/delete batch canonical endpoint is no-op");
            Same(cancel.Candidate(),source,"cancelled batch exact original retained");
            var reversed=WirePathDraft.Batch(source,Id,new[] {WirePathEdit.ReverseControls(),WirePathEdit.ReverseControls()});
            Check(!reversed.ChangesDocument,"two reversals in one batch are no-op");
        }
        private static void AllOrNothing()
        {
            var source=Source();
            string before=source.ToJson();
            Bad(()=>WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Clear(),WirePathEdit.Remove(0)}),"late invalid instruction refuses entire batch");
            Check(source.ToJson()==before,"late invalid instruction never clears authoritative controls");
            Bad(()=>WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Append(P()),WirePathEdit.Append(P(2))}),"late out-of-workspace point refuses whole batch");
            Check(source.ToJson()==before,"late bounds failure never appends earlier valid point");
            Bad(()=>WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Clear(),WirePathEdit.Mode((Lab.Domain.WireRoutingMode)100)}),"invalid appearance after valid geometry refuses whole batch");
            Check(source.ToJson()==before,"late mode failure never mutates source");
        }
        private static void Budget()
        {
            var source=Source();
            var exact=new List<WirePathEdit>();
            for(int i=0;i<WirePathDraft.MaximumInstructions;i++) exact.Add(WirePathEdit.Clear());
            var allowed=WirePathDraft.Batch(source,Id,exact);
            Check(allowed.InstructionCount==WirePathDraft.MaximumInstructions,"exact instruction budget accepted");
            Check(allowed.ControlsAfter==0,"budgeted batch applies all instructions");
            Bad(()=>WirePathDraft.Batch(source,Id,TooMany()),"one instruction over budget refuses complete plan");
            Check(Route(source).ControlPoints.Count==2,"over-budget enumeration leaves source intact");
        }
        private static void NullOperands()
        {
            var source=Source();
            Bad(()=>WirePathDraft.Batch(null,Id,Array.Empty<WirePathEdit>()),"null project refused before editing");
            Bad(()=>WirePathDraft.Batch(source,Id,null),"null batch refused");
            Bad(()=>WirePathDraft.Prepare(source,Id,null),"missing single instruction refused");
            Bad(()=>WirePathDraft.Batch(source,Id,new WirePathEdit[] {WirePathEdit.Clear(),null}),"missing late instruction refuses earlier clear");
            Check(Route(source).ControlPoints.Count==2,"missing operands do not consume source controls");
        }
        private static void MissingRoute()
        {
            var source=Source();
            Bad(()=>WirePathDraft.Batch(source,default,Array.Empty<WirePathEdit>()),"empty route identity cannot fall back to selected route");
            Bad(()=>WirePathDraft.Batch(source,new Lab.Domain.WireRouteId("absent"),Array.Empty<WirePathEdit>()),"absent route cannot silently become new route");
            Check(source.WireRoutes.Count==1,"missing route requests do not create documents or route records");
        }
        private static void ImmutableInstructions()
        {
            var source=Source();
            var instructions=new List<WirePathEdit> {WirePathEdit.Append(P(.03))};
            var draft=WirePathDraft.Batch(source,Id,instructions);
            instructions.Clear();
            Check(draft.InstructionCount==1,"caller batch list cannot rewrite frozen instruction count");
            Check(Route(draft.Candidate()).ControlPoints.Count==3,"caller batch list cannot rewrite frozen endpoint");
            var point=P(.03);
            var edit=WirePathEdit.Append(point);
            point=P(.07);
            Point(edit.Point,P(.03),"value point operand captured independently");
        }
    }
}
