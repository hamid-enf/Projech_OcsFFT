using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentLiveReadbackTests
    {
        private sealed class Host
        {
            internal LabProject Current=Source();
            internal int Publications;
            internal LabProject Read()=>ProjectPhysicalEdits.Copy(Current);
            internal void Publish(LabProject candidate)
            {
                Check(BenchInstrumentPresentationUpdate.TryPrepare(Current,candidate,out var update),"presentation host receives only authorized layout changes");
                Current.InstrumentLayout=update.Layout(Current);
                Publications++;
                Check(update.MatchesAfter(Current),"presentation host verifies complete document after layout replacement");
            }
        }
        public static void Run()
        {
            ScopeFramePreserved();
            ScopeHoldPreserved();
            SupplyReadbackPreserved();
            ProtectionLatchPreserved();
            UndoKeepsRuntimeObjects();
            RedoKeepsRuntimeObjects();
            RecoveryKeepsRuntimeObjects();
            ElectricalEditCannotUseHost();
        }
        private static ProjectPublicationReceipt MoveHost(Host host,ProjectPublicationJournal journal)
        {
            return journal.Apply("instrument layout only",host.Read(),
                p=>BenchInstrumentMotion.MoveTo(p,Scope,-.145,.4).After(),host.Read,host.Publish);
        }
        private static void ScopeFramePreserved()
        {
            var host=new Host();
            var frame=new ScopeFrame("authored retained frame witness");
            host.Current.Scope.Accept(frame);
            var scope=host.Current.Scope;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            Check(ReferenceEquals(host.Current.Scope,scope),"body publication does not replace live scope object");
            Check(ReferenceEquals(host.Current.Scope.LastFrame,frame),"body publication does not discard captured frame reference");
            Near(host.Current.InstrumentLayout.Y(Scope),.4,"frame-preserving publication still adopts body layout");
            Check(host.Publications==1,"frame preservation needs no hidden second adoption");
        }
        private static void ScopeHoldPreserved()
        {
            var host=new Host();
            host.Current.Scope.SetHold(true);
            var settings=host.Current.Scope.Settings;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            Check(host.Current.Scope.Hold,"presentation-only move retains Hold even though Hold is not serialized");
            Check(ReferenceEquals(host.Current.Scope.Settings,settings),"presentation-only move does not rebuild acquisition settings");
            Check(journal.Matches(host.Read()),"nonserialized Hold retention does not weaken document readback");
        }
        private static void SupplyReadbackPreserved()
        {
            var host=new Host();
            var channel=host.Current.DcSupply.Channel(1);
            channel.HasReadback=true;
            channel.Mode=DcSupplyMode.CC;
            channel.MeasuredVoltage=4.75;
            channel.MeasuredCurrent=.12;
            var supply=host.Current.DcSupply;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            Check(ReferenceEquals(host.Current.DcSupply,supply),"layout publication keeps live supply object");
            Check(ReferenceEquals(host.Current.DcSupply.Channel(1),channel),"layout publication keeps exact live channel object");
            Check(channel.HasReadback&&channel.Mode==DcSupplyMode.CC,"layout publication retains accepted supply mode/readback flag");
            Near(channel.MeasuredVoltage,4.75,"layout publication retains measured voltage");
            Near(channel.MeasuredCurrent,.12,"layout publication retains measured current");
        }
        private static void ProtectionLatchPreserved()
        {
            var host=new Host();
            host.Current.DcSupply.Channel(2).Trip=DcSupplyTrip.OverCurrent;
            host.Current.DcSupply.Channel(2).Mode=DcSupplyMode.Tripped;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            Check(host.Current.DcSupply.Channel(2).Trip==DcSupplyTrip.OverCurrent,"moving instrument body cannot reset protection latch");
            Check(host.Current.DcSupply.Channel(2).Mode==DcSupplyMode.Tripped,"moving body does not reinterpret live tripped mode");
            Check(journal.Matches(host.Read()),"protection-preserving body move has valid canonical readback");
        }
        private static void UndoKeepsRuntimeObjects()
        {
            var host=new Host();
            var frame=new ScopeFrame("retained across body Undo");
            host.Current.Scope.Accept(frame);
            host.Current.Scope.SetHold(true);
            var scope=host.Current.Scope;
            var generator=host.Current.Generator;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            journal.Undo(host.Read,host.Publish).RequireAccepted();
            Check(ReferenceEquals(host.Current.Scope,scope),"Undo body layout does not replace live scope");
            Check(ReferenceEquals(host.Current.Generator,generator),"Undo body layout does not replace live generator");
            Check(ReferenceEquals(host.Current.Scope.LastFrame,frame),"Undo body layout retains captured frame");
            Check(host.Current.Scope.Hold,"Undo body layout retains live Hold");
            Near(host.Current.InstrumentLayout.Y(Scope),.132,"runtime-preserving Undo restores original body position");
            Check(journal.CanRedo,"runtime-preserving Undo retains redo body command");
        }
        private static void RedoKeepsRuntimeObjects()
        {
            var host=new Host();
            var supply=host.Current.DcSupply;
            var channel=supply.Channel(1);
            channel.HasReadback=true;
            channel.MeasuredVoltage=3.3;
            var journal=new ProjectPublicationJournal(host.Read());
            MoveHost(host,journal).RequireAccepted();
            journal.Undo(host.Read,host.Publish).RequireAccepted();
            journal.Redo(host.Read,host.Publish).RequireAccepted();
            Check(ReferenceEquals(host.Current.DcSupply,supply),"Redo layout retains live supply instance");
            Check(channel.HasReadback,"Redo layout retains readback availability");
            Near(channel.MeasuredVoltage,3.3,"Redo layout preserves measured voltage");
            Near(host.Current.InstrumentLayout.Y(Scope),.4,"runtime-preserving Redo restores accepted destination");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"runtime-preserving Redo has ordinary history semantics");
        }
        private static void RecoveryKeepsRuntimeObjects()
        {
            var host=new Host();
            var scope=host.Current.Scope;
            var frame=new ScopeFrame("retained during synthetic redraw rollback");
            scope.Accept(frame);
            scope.SetHold(true);
            var source=host.Read();
            var journal=new ProjectPublicationJournal(source);
            int calls=0;
            Action<LabProject> publish=p=>
            {
                host.Publish(p);
                if(++calls==1) throw new InvalidOperationException("synthetic instrument-only redraw failure");
            };
            var receipt=journal.Apply("layout rollback",source,
                p=>BenchInstrumentMotion.MoveTo(p,Scope,-.145,.4).After(),host.Read,publish);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"presentation-only renderer can recover through same narrow host");
            Same(host.Current,source,"presentation-only rollback restores original complete document");
            Check(ReferenceEquals(host.Current.Scope,scope),"presentation-only rollback preserves live scope instance");
            Check(ReferenceEquals(scope.LastFrame,frame)&&scope.Hold,"presentation-only rollback preserves frame and Hold");
            Check(journal.UndoCount==0,"rolled-back body movement creates no Undo entry");
        }
        private static void ElectricalEditCannotUseHost()
        {
            var host=new Host();
            var candidate=ProjectPhysicalEdits.Copy(host.Current);
            candidate.State=null;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(host.Current,candidate,out var update),"runtime invalidation cannot use frame-preserving shortcut");
            Check(update==null,"runtime invalidation has no presentation-only permission");
            candidate=ProjectPhysicalEdits.Copy(host.Current);
            candidate.AmbientCelsius=40;
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(host.Current,candidate,out update),"thermal model edit cannot use instrument-only host");
            Check(host.Publications==0,"rejected electrical candidates invoke no layout replacement");
        }
    }
}
