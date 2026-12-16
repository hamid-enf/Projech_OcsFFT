using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentDragTests
    {
        public static void Run()
        {
            InitialState();
            EachInstrumentPreview();
            PrepareEachInstrument();
            DragThreshold();
            AbsoluteMotion();
            ReturnToOrigin();
            Cancellation();
            CompletionLifecycle();
            OffCentreGrab();
        }
        private static void InitialState()
        {
            var source=Source();
            var drag=Drag(source);
            Check(drag.Instrument==Scope,"gesture binds explicit original body");
            Check(drag.State==BenchInstrumentDragState.Active,"new instrument gesture active");
            Check(!drag.HasMotion&&!drag.CanPrepare,"new gesture has no accepted release");
            Check(drag.Failure==null,"new gesture has no refusal detail");
            Near(drag.ProposedX,source.InstrumentLayout.X(Scope),"initial proposed X matches body centre");
            Near(drag.ProposedY,source.InstrumentLayout.Y(Scope),"initial proposed Y matches body centre");
            Layout(drag.PreviewLayout(),source.InstrumentLayout,"new preview matches original layout");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"new original layout export matches source");
            Check(drag.Matches(source),"new gesture binds complete source document");
        }
        private static void EachInstrumentPreview()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                var saved=ProjectPhysicalEdits.Copy(source);
                var drag=Drag(source,id);
                Check(MoveClear(drag,source),"clear preview accepted for "+id);
                Check(drag.HasMotion&&drag.CanPrepare,"valid preview ready for release for "+id);
                Near(drag.PreviewLayout().Y(id),.4,"preview reaches exact projected Y for "+id);
                Near(drag.PreviewLayout().X(id),source.InstrumentLayout.X(id),"vertical drag retains exact body X for "+id);
                Near(drag.PreviewLayout().Angle(id),0,"preview does not rotate body for "+id);
                Check(drag.State==BenchInstrumentDragState.Active,"preview alone does not consume gesture for "+id);
                Same(source,saved,"preview does not mutate authoritative document for "+id);
                foreach(string other in Instruments)
                    if(other!=id)
                    {
                        Near(drag.PreviewLayout().X(other),source.InstrumentLayout.X(other),"other body X stays fixed");
                        Near(drag.PreviewLayout().Y(other),source.InstrumentLayout.Y(other),"other body Y stays fixed");
                    }
            }
        }
        private static void PrepareEachInstrument()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                var drag=Drag(source,id);
                MoveClear(drag,source);
                var plan=drag.Prepare(source);
                Check(drag.State==BenchInstrumentDragState.Prepared,"prepare closes instrument gesture for "+id);
                Check(!drag.CanPrepare,"prepared gesture cannot authorize another edit for "+id);
                Check(plan.MatchesBefore(source),"prepared plan retains exact Undo source for "+id);
                Near(plan.After().InstrumentLayout.Y(id),.4,"prepared plan retains exact preview destination for "+id);
                Near(source.InstrumentLayout.Y(id),.132,"prepare never mutates caller's source for "+id);
                OnlyLayout(plan,"instrument drag "+id);
            }
        }
        private static void DragThreshold()
        {
            var source=Source();
            var drag=Drag(source);
            Check(!drag.Propose(Frame(),403.999,300),"subthreshold instrument jitter has no preview");
            Check(!drag.HasMotion&&!drag.CanPrepare,"subthreshold instrument jitter cannot publish");
            Check(drag.Failure==null,"subthreshold jitter is not an error");
            Check(drag.Propose(Frame(),404,300),"exact four-DIP threshold starts instrument movement");
            Check(drag.HasMotion&&drag.CanPrepare,"threshold crossing permits release");
            Near(drag.ProposedX,source.InstrumentLayout.X(Scope)+.01,"threshold is not subtracted from world movement");
            Near(drag.ProposedY,source.InstrumentLayout.Y(Scope),"horizontal threshold movement preserves Y");
        }
        private static void AbsoluteMotion()
        {
            var source=Source();
            var drag=Drag(source);
            for(int i=0;i<100;i++) Check(MoveClear(drag,source),"repeated absolute instrument sample accepted");
            Near(drag.ProposedY,.4,"repeated input cannot integrate drift");
            Check(Move(drag,source,-.10,.45),"second independent absolute pointer accepted");
            Near(drag.ProposedX,-.10,"second pointer uses original anchor for X");
            Near(drag.ProposedY,.45,"second pointer uses original anchor for Y");
            Check(MoveClear(drag,source),"return to earlier pointer accepted");
            Near(drag.ProposedY,.4,"returning sample restores exact absolute destination");
            Near(drag.OriginalLayout().Y(Scope),.132,"absolute previews never move frozen source");
        }
        private static void ReturnToOrigin()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            Check(drag.Propose(Frame(),400,300),"dragging back to down coordinate remains valid after threshold");
            Check(drag.HasMotion&&drag.CanPrepare,"return-to-origin is motion with valid no-op release");
            var plan=drag.Prepare(source);
            Check(!plan.ChangesDocument,"return-to-origin emits no document delta");
            Same(plan.After(),source,"round-trip instrument drag preserves complete source");
            Check(drag.State==BenchInstrumentDragState.Prepared,"no-op preparation still closes gesture");
        }
        private static void Cancellation()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            drag.Cancel();
            Check(drag.State==BenchInstrumentDragState.Cancelled,"cancel has explicit terminal state");
            Check(!drag.CanPrepare,"cancelled instrument cannot publish");
            Layout(drag.OriginalLayout(),source.InstrumentLayout,"cancel keeps original layout available for UI restoration");
            drag.Cancel();
            Check(drag.State==BenchInstrumentDragState.Cancelled,"repeated capture-loss cancellation idempotent");
            Closed(()=>drag.PreviewLayout(),"cancelled gesture cannot expose active preview");
            Closed(()=>MoveClear(drag,source),"cancelled gesture cannot accept another pointer");
            Closed(()=>drag.Prepare(source),"cancelled gesture cannot be prepared later");
        }
        private static void CompletionLifecycle()
        {
            var source=Source();
            var drag=Drag(source);
            MoveClear(drag,source);
            var plan=drag.Prepare(source);
            Closed(()=>drag.Prepare(source),"prepared gesture cannot publish twice");
            Closed(()=>MoveClear(drag,source),"prepared gesture cannot change candidate");
            Closed(()=>drag.Cancel(),"prepared gesture cannot masquerade as cancelled");
            Closed(()=>drag.PreviewLayout(),"prepared gesture cannot be reused for rendering mutable preview");
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"terminal-state calls do not rewrite frozen candidate");
        }
        private static void OffCentreGrab()
        {
            var source=Source();
            var drag=new BenchInstrumentDragSession(source,Scope,Frame(),450,310);
            Check(drag.Propose(Frame(),450,202.8),"off-centre grab can move body vertically");
            Near(drag.ProposedX,source.InstrumentLayout.X(Scope),"off-centre grab does not snap body centre to pointer X");
            Near(drag.ProposedY,.4,"off-centre grab uses displacement, not absolute bench point");
            var plan=drag.Prepare(source);
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"off-centre release keeps accepted world displacement");
            OnlyLayout(plan,"off-centre instrument grab");
        }
    }
}
