using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceMarkerHeadingTests
    {
        private static readonly ComponentInstanceId Datum=new ComponentInstanceId("reference.one");
        internal static void Run()
        {
            EveryHeading();
            FullTurn();
            InvalidInput();
            WrongFamily();
            ContactRequired();
            InvalidContact();
            NudgeRetainsHeading();
            BetweenBoards();
            DropReportsActualHeading();
            History();
            StalePlan();
        }
        private static LabProject Source() => Reference(new LabProject(),strip:10,position:2).After();
        private static Placement Pose(LabProject source)
        {
            if(!source.Placements.TryGet(Datum,out var pose)) throw new ArgumentException("Heading fixture lost datum pose.");
            return pose;
        }
        private static void EveryHeading()
        {
            var source=Source();
            string before=source.ToJson();
            var original=Pose(source);
            foreach(int direction in new[]{-1,1})
                for(int step=1;step<=8;step++)
                {
                    var plan=PackageRotation.Exact(source,Datum,direction*step*45);
                    var result=plan.After();
                    var actual=Pose(result);
                    Near(actual.X,original.X,"datum heading keeps its exact contact X");
                    Near(actual.Y,original.Y,"datum heading keeps its exact contact Y");
                    Near(actual.Z,original.Z,"datum heading keeps declared glyph height");
                    Near(NativePoseGeometry.Normalize(actual.RotationRadians-original.RotationRadians-direction*step*Math.PI/4),0,
                        "datum accepts every actual 45-degree heading");
                    SameSeats(source,result,Datum);
                    SameNets(source,result,Datum);
                    Check(source.Graph.Ground.Id==result.Graph.Ground.Id,"datum heading keeps the same reference domain");
                    ProjectDocumentChangeInventory.Inspect(source,result).RequireOnlySections(new[]{"placements"});
                    Check(LabProject.FromJson(result.ToJson()).Ok,"rotated single-contact datum strictly reopens");
                    Check(source.ToJson()==before,"datum heading planning leaves original untouched");
                }
        }
        private static void FullTurn()
        {
            var source=Source();
            foreach(double degrees in new[]{-360.0,0,360})
            {
                var plan=ReferenceMarkerMotion.Rotate(source,Datum,degrees);
                Check(!plan.ChangesDocument,"whole-turn reference glyph is a true no-op");
                Equal(plan.After(),source,"whole-turn reference preserves complete original document");
            }
        }
        private static void InvalidInput()
        {
            var source=Source();
            string before=source.ToJson();
            foreach(double degrees in new[]{double.NaN,double.PositiveInfinity,22.5,-405.0})
                Reject(()=>ReferenceMarkerMotion.Rotate(source,Datum,degrees),"invalid reference heading is refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ReferenceMarkerMotion.Rotate(null,Datum,45),
                "datum heading requires original document");
            Reject(()=>PackageRotation.Exact(source,Datum,45,NativeRotationPivot.SelectedTerminal,PinId.Of(Datum,"ref")),
                "datum cannot masquerade as a multi-terminal mechanical pivot");
            Check(source.ToJson()==before,"invalid datum heading never edits reference topology");
        }
        private static void WrongFamily()
        {
            var source=NativeSource();
            Reject(()=>ReferenceMarkerMotion.Rotate(source,Owner,45),"a native package does not inherit single-contact glyph exemption");
            Reject(()=>ReferenceMarkerMotion.Rotate(source,Datum,45),"missing datum owner is refused");
        }
        private static void ContactRequired()
        {
            var source=Source();
            source.BreadboardSeats.RemoveComponent(Datum);
            Reject(()=>ReferenceMarkerMotion.Rotate(source,Datum,45),"detached marker cannot gain a fabricated contact by rotation");
        }
        private static void InvalidContact()
        {
            var source=Source();
            var pose=Pose(source);
            pose.X+=.001;
            source.Placements.Set(Datum,pose);
            Reject(()=>ReferenceMarkerMotion.Rotate(source,Datum,45),"bad original contact is not concealed by glyph heading");
        }
        private static void NudgeRetainsHeading()
        {
            var source=ReferenceMarkerMotion.Rotate(Source(),Datum,45).After();
            var before=Pose(source);
            var moved=ReferenceMarkerMotion.Nudge(source,Datum,.00254,0).After();
            Near(NativePoseGeometry.Normalize(Pose(moved).RotationRadians-before.RotationRadians),0,
                "datum nudge does not erase a user-selected diagonal heading");
            Check(!NativePoseGeometry.Same(before,Pose(moved)),"heading-preserving datum nudge actually moves to another aperture");
            Check(LabProject.FromJson(moved.ToJson()).Ok,"heading-preserving datum nudge strictly reopens");
        }
        private static void BetweenBoards()
        {
            var source=Source();
            var main=Board(source);
            var id=new BoardId("board.heading.target");
            double angle=Math.PI/4;
            source.Breadboards.Add(new BreadboardInstance(id,"Diagonal board",BreadboardInstance.FullSize830DefinitionId,
                new Placement(.22,-.2,.01,angle),main.ElectricalProfile));
            source=ReferenceMarkerMotion.Rotate(source,Datum,45).After();
            var hole=Hole(source,14,2);
            var target=new BreadboardContactLocation(id,hole.StripId,hole.Position,hole.Kind);
            var moved=ReferenceMarkerMotion.MoveTo(source,Datum,target).After();
            Near(NativePoseGeometry.Normalize(Pose(moved).RotationRadians-angle),Math.PI/4,
                "inter-board datum movement preserves user heading relative to its new board");
            Check(moved.BreadboardSeats.TryGet(PinId.Of(Datum,"ref"),out var actual)&&actual.Equals(target),
                "heading preservation never substitutes the requested datum aperture");
            SameNets(source,moved,Datum);
        }
        private static void DropReportsActualHeading()
        {
            var source=ReferenceMarkerMotion.Rotate(Source(),Datum,45).After();
            var target=Hole(source,14,2);
            var proposed=ReferenceMarkerPlacement.AtHole(source.Breadboards,target);
            var drop=ReferenceMarkerDrop.Prepare(source,Datum,target.BoardId,proposed);
            var actual=Pose(drop.Authorize(source).After());
            Check(NativePoseGeometry.Same(drop.Destination,actual),"datum drop preview advertises the actual heading-preserving candidate");
            Near(NativePoseGeometry.Normalize(actual.RotationRadians-Pose(source).RotationRadians),0,
                "mouse drop does not reset a rotated datum glyph");
        }
        private static void History()
        {
            var source=Source();
            var plan=PackageRotation.Exact(source,Datum,45);
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,plan.After(),"datum heading journal publishes requested ink rotation");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            SameSeats(source,workspace.Current,Datum);
            Equal(workspace.Current,source,"datum heading undo restores entire original document");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            SameSeats(source,workspace.Current,Datum);
            Equal(workspace.Current,plan.After(),"datum heading redo restores exact diagonal glyph");
        }
        private static void StalePlan()
        {
            var source=Source();
            var plan=PackageRotation.Exact(source,Datum,45);
            var changed=ReferenceMarkerMotion.Nudge(source,Datum,.00254,0).After();
            var workspace=new Workspace(changed);
            var receipt=new ProjectDocumentPublisher().Publish(plan,workspace.Read,workspace.Publish);
            Check(receipt.Outcome==ProjectPublicationOutcome.RefusedBeforePublication,
                "stale glyph rotation cannot overwrite a newer copper contact relocation");
            Check(workspace.Publications==0,"stale glyph heading performs no publication");
        }
    }
}
