using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentContactPreservationTests
    {
        public static void Run()
        {
            MoveWithAllCables();
            RotateWithAllCables();
            DragWithAllCables();
            UndoWithAllCables();
            NewContactMakesDragStale();
            ContactChangeCannotUsePresentationPath();
            FailedMoveKeepsCables();
            CancelPreviewKeepsCables();
        }
        private static LabProject Attached()
        {
            var source=Source();
            for(int n=1;n<=4;n++)
            {
                int start=(n-1)*6;
                source.DcSupply.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,start,0));
                source.DcSupply.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,start+1,0));
                source.Generator.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,start+2,0));
                source.Generator.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,start+3,0));
                source.Scope.Channel(n).Attach(true,WorkbenchCommandFixture.Hole(source,start+4,0));
                source.Scope.Channel(n).Attach(false,WorkbenchCommandFixture.Hole(source,start+5,0));
            }
            return ProjectPhysicalEdits.Copy(source);
        }
        private static void Contacts(LabProject after,LabProject before,string detail)
        {
            for(int n=1;n<=4;n++)
            {
                Check(Nullable.Equals(after.DcSupply.Channel(n).Positive,before.DcSupply.Channel(n).Positive),detail+" supply positive "+n);
                Check(Nullable.Equals(after.DcSupply.Channel(n).Negative,before.DcSupply.Channel(n).Negative),detail+" supply negative "+n);
                Check(Nullable.Equals(after.Generator.Channel(n).Positive,before.Generator.Channel(n).Positive),detail+" generator positive "+n);
                Check(Nullable.Equals(after.Generator.Channel(n).Negative,before.Generator.Channel(n).Negative),detail+" generator negative "+n);
                Check(Nullable.Equals(after.Scope.Channel(n).Tip,before.Scope.Channel(n).Tip),detail+" scope tip "+n);
                Check(Nullable.Equals(after.Scope.Channel(n).Ground,before.Scope.Channel(n).Ground),detail+" scope return "+n);
                Check(after.DcSupply.Channel(n).Settings.Voltage==before.DcSupply.Channel(n).Settings.Voltage,detail+" supply voltage unchanged");
                Check(after.Scope.Channel(n).Settings.ProbeFactor==before.Scope.Channel(n).Settings.ProbeFactor,detail+" probe factor unchanged");
            }
        }
        private static void MoveWithAllCables()
        {
            var source=Attached();
            foreach(string id in Instruments)
            {
                var plan=BenchInstrumentMotion.MoveTo(source,id,source.InstrumentLayout.X(id),.4);
                Contacts(plan.After(),source,"body translation");
                OnlyLayout(plan,"all cables attached translation");
                Check(plan.After().Scope.HasTips,"scope tips stay attached after body translation");
                Check(plan.After().Scope.HasRequiredReturns,"scope return topology survives body translation");
                Check(plan.After().State!=null,"presentation-only translation retains saved state with cables attached");
            }
        }
        private static void RotateWithAllCables()
        {
            var source=Attached();
            foreach(string id in Instruments)
            {
                var plan=BenchInstrumentMotion.Rotate(source,id,90);
                Contacts(plan.After(),source,"body rotation");
                OnlyLayout(plan,"all cables attached rotation");
                Near(plan.After().InstrumentLayout.Angle(id),90,"rotation applies to chosen body, not cable ends");
                Check(plan.After().Scope.InputTopology==source.Scope.InputTopology,"body rotation retains shared-input hardware topology");
            }
        }
        private static void DragWithAllCables()
        {
            var source=Attached();
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            MoveClear(drag,source);
            Same(source,saved,"cable-attached preview does not mutate authoritative instruments");
            var plan=drag.Prepare(source);
            Contacts(plan.After(),source,"body drag release");
            OnlyLayout(plan,"all cables attached drag");
            Near(plan.After().InstrumentLayout.Y(Scope),.4,"cable-attached drag reaches requested body destination");
        }
        private static void UndoWithAllCables()
        {
            var source=Attached();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            Contacts(workspace.Current,source,"published cable-attached body move");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo cable-attached body move restores exact source");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Contacts(workspace.Current,source,"Redo cable-attached body move");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"Redo attached body move restores body destination only");
        }
        private static void NewContactMakesDragStale()
        {
            var source=Attached();
            var drag=Drag(source);
            MoveClear(drag,source);
            var newer=WorkbenchCommandFixture.Hole(source,30,0);
            source.Scope.Channel(1).Attach(true,newer);
            Check(!drag.Matches(source),"tip retarget makes body drag's complete source stale");
            Bad(()=>drag.Prepare(source),"body drag cannot revert newer tip attachment");
            Check(Nullable.Equals(source.Scope.Channel(1).Tip,newer),"stale drag refusal preserves new tip aperture");
            Near(source.InstrumentLayout.Y(Scope),.132,"stale cable edit does not install body preview");
        }
        private static void ContactChangeCannotUsePresentationPath()
        {
            var source=Attached();
            var candidate=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            candidate.Generator.Channel(1).Attach(true,WorkbenchCommandFixture.Hole(source,31,0));
            Check(!BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var permission),"body movement plus cable retarget cannot use layout-only fast path");
            Check(permission==null,"combined cable change has no runtime-preserving presentation permission");
            Contacts(source,Attached(),"permission refusal does not retarget original cable");
        }
        private static void FailedMoveKeepsCables()
        {
            var source=Attached();
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>BenchInstrumentMotion.MoveTo(source,Scope,.125,.132),"body collision refused with attached cables");
            Contacts(source,saved,"failed body move");
            Same(source,saved,"failed cable-attached body move leaves complete source intact");
        }
        private static void CancelPreviewKeepsCables()
        {
            var source=Attached();
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            MoveClear(drag,source);
            drag.Cancel();
            Contacts(source,saved,"cancelled cable-attached preview");
            Same(source,saved,"cancelled cable-attached preview has no hidden document effect");
            Check(drag.State==BenchInstrumentDragState.Cancelled,"cable-attached cancellation reaches explicit terminal state");
        }
    }
}
