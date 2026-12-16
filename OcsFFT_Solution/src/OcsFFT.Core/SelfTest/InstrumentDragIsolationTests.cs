using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentDragIsolationTests
    {
        public static void Run()
        {
            SourceAlias();
            PreviewAlias();
            OriginalAlias();
            CandidateAlias();
            MetadataChange();
            OtherBodyChange();
            ParameterChange();
            StateChange();
            InvalidNewDocument();
            IndependentGestures();
            RefusedGestureCannotRestart();
        }
        private static void SourceAlias()
        {
            var source=Source();
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            source.Title="newer title";
            Check(source.InstrumentLayout.TryPlace(Scope,-.145,.45),"caller source can be independently edited");
            Check(MoveClear(drag,saved),"preview remains relative to private original after caller alias mutation");
            Near(drag.PreviewLayout().Y(Scope),.4,"source alias cannot move frozen drag origin");
            Check(!drag.Matches(source),"source alias mutation is recognized as stale authoritative document");
            Check(drag.Matches(saved),"private original still matches independent original copy");
            Bad(()=>drag.Prepare(source),"caller cannot rewrite precondition through source alias");
            Near(source.InstrumentLayout.Y(Scope),.45,"stale refusal preserves caller's newer destination");
        }
        private static void PreviewAlias()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var exported=drag.PreviewLayout();
            Check(exported.TryPlace(Scope,-.145,.5),"exported preview can be edited independently");
            Near(drag.PreviewLayout().Y(Scope),.4,"preview export is not internal accepted layout");
            Near(drag.ProposedY,.4,"preview export cannot rewrite projected proposal");
            Near(drag.Prepare(source).After().InstrumentLayout.Y(Scope),.4,"publication uses frozen proposal, not mutated preview export");
        }
        private static void OriginalAlias()
        {
            var source=Source();
            var drag=Drag(source);
            var exported=drag.OriginalLayout();
            Check(exported.TryPlace(Scope,-.145,.5),"original layout export independently mutable");
            Near(drag.OriginalLayout().Y(Scope),.132,"original export cannot rewrite private cancellation layout");
            MoveClear(drag,source);
            drag.Cancel();
            Near(drag.OriginalLayout().Y(Scope),.132,"cancel retains true original after export mutation");
            Near(source.InstrumentLayout.Y(Scope),.132,"export mutation cannot affect source document");
        }
        private static void CandidateAlias()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var plan=drag.Prepare(source);
            var exported=plan.After();
            Check(exported.InstrumentLayout.TryPlace(Scope,-.145,.5),"prepared candidate export independently mutable");
            Check(!plan.MatchesAfter(exported),"changed exported candidate no longer matches publication endpoint");
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"export cannot change prepared destination");
            Near(plan.Before().InstrumentLayout.Y(Scope),.132,"export cannot change Undo source");
        }
        private static void MetadataChange()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            source.Title="metadata edited while dragging";
            Check(!drag.Matches(source),"metadata is part of complete drag precondition");
            Bad(()=>drag.Prepare(source),"drag cannot overwrite newer metadata with original snapshot");
            Check(source.Title=="metadata edited while dragging","stale gesture leaves newer title untouched");
            Check(drag.State==BenchInstrumentDragState.Refused,"stale metadata closes gesture refused");
        }
        private static void OtherBodyChange()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(source.InstrumentLayout.TryPlace(Supply,.125,-.3),"another body can have newer independent layout");
            Check(!drag.Matches(source),"other body layout participates in precondition");
            Bad(()=>drag.Prepare(source),"scope drag cannot restore obsolete supply position");
            Near(source.InstrumentLayout.Y(Supply),-.3,"refusal preserves newer supply position");
            Near(source.InstrumentLayout.Y(Scope),.132,"refusal does not install scope preview");
        }
        private static void ParameterChange()
        {
            var source=WorkbenchCommandFixture.Native();
            var drag=Drag(source);
            MoveClear(drag,source);
            source.Values.Set(CarrierBoundaryFixture.Owner,WorkbenchCommandFixture.Resistor(2200));
            Check(!drag.Matches(source),"component parameter edit invalidates frozen gesture precondition");
            Bad(()=>drag.Prepare(source),"instrument drag cannot undo a newer resistor value");
            Near(WorkbenchCommandFixture.Value(source).Primary.Typ,2200,"refused instrument drag preserves newer parameter");
        }
        private static void StateChange()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            source.State.Set(new StateVariableId("saved.capacitor.voltage"),1.25);
            Check(!drag.Matches(source),"new saved runtime snapshot invalidates old complete document baseline");
            Bad(()=>drag.Prepare(source),"instrument drag cannot replace a newer accepted saved state");
            Check(source.State.TryGet(new StateVariableId("saved.capacitor.voltage"),out var value)&&value==1.25,"refusal preserves newer state value");
        }
        private static void InvalidNewDocument()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Bad(()=>drag.Matches(null),"null authoritative document cannot match original");
            Bad(()=>drag.Prepare(null),"null authoritative document cannot authorize instrument publication");
            Check(drag.State==BenchInstrumentDragState.Refused,"null publication attempt closes refused");
            Near(source.InstrumentLayout.Y(Scope),.132,"null publication attempt does not alter source");
        }
        private static void IndependentGestures()
        {
            var source=Source();
            var scope=Drag(source,Scope);
            var supply=Drag(source,Supply);
            MoveClear(scope,source);
            MoveClear(supply,source);
            scope.Cancel();
            Check(supply.CanPrepare,"cancelling scope gesture does not close independent supply gesture");
            Near(supply.PreviewLayout().Y(Supply),.4,"independent supply preview retained");
            Near(supply.PreviewLayout().Y(Scope),.132,"supply private preview does not include another gesture's uncommitted scope pose");
            var plan=supply.Prepare(source);
            Near(plan.After().InstrumentLayout.Y(Supply),.4,"independent supply gesture can still prepare");
            Near(plan.After().InstrumentLayout.Y(Scope),.132,"supply publication does not publish cancelled scope preview");
        }
        private static void RefusedGestureCannotRestart()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            source.Title="newer edit";
            Bad(()=>drag.Prepare(source),"stale preparation refused");
            Closed(()=>drag.Propose(Frame(),400,180),"refused gesture cannot restart on next pointer");
            Closed(()=>drag.Prepare(Source()),"restoring old source does not reopen refused gesture");
            Closed(()=>drag.Cancel(),"refused gesture cannot be relabelled cancelled");
            Check(!drag.CanPrepare,"refused gesture stays terminal");
        }
    }
}
