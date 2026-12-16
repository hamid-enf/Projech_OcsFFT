using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardJumperTransformTests
    {
        public static void Run()
        {
            InternalLocalAnchors();
            ExactPolyline();
            CrossingStartBoard();
            CrossingEndBoard();
            AppearanceAndModel();
            UndoRestoresWorldPath();
            PreviewDoesNotRewriteLocalPath();
        }
        private static LabProject Source(bool crossing=false,bool exact=false,bool reverse=false)
        {
            var source=Empty();
            var a=WorkbenchCommandFixture.Hole(source,20,0);
            var b=WorkbenchCommandFixture.Hole(source,21,0);
            if(crossing)
            {
                var second=MountMotionFixture.AddBoard(source,"jumper.remote",new Placement(.25,0,0,0));
                b=new BreadboardContactLocation(second.Id,b.StripId,b.Position,b.Kind);
            }
            var estimate=BreadboardJumper.Estimated("moving.jumper",a,b,JumperRole.Signal,"#113355");
            source.Breadboards.AddJumper(new BreadboardJumper(estimate.Id,reverse?b:a,reverse?a:b,
                estimate.Role,estimate.ColorHex,estimate.Resistance,
                new[] {new WireRoutePoint(.01,.02,.006),new WireRoutePoint(.02,.02,.006)},exactPolyline:exact));
            return ProjectPhysicalEdits.Copy(source);
        }
        private static BreadboardJumper Wire(LabProject source)=>source.Breadboards.Jumpers[0];
        private static void InternalLocalAnchors()
        {
            var source=Source();
            var next=Draft(source,.10,.08,Math.PI/2).Candidate();
            Check(Wire(next).Bends.Count==Wire(source).Bends.Count,"internal jumper keeps complete local bend inventory");
            for(int i=0;i<Wire(source).Bends.Count;i++)
                Check(Wire(next).Bends[i].Equals(Wire(source).Bends[i]),"local jumper bend is not transformed twice");
            var oldPath=JumperAuthoredPath.ControlPath(source.Breadboards,Wire(source));
            var newPath=JumperAuthoredPath.ControlPath(next.Breadboards,Wire(next));
            Check(oldPath.Count==newPath.Count,"internal jumper display path retains anchor count");
            for(int i=0;i<oldPath.Count;i++)
            {
                Near(newPath[i].X,.10-oldPath[i].Y,"local jumper path rigid world X");
                Near(newPath[i].Y,.08+oldPath[i].X,"local jumper path rigid world Y");
                Near(newPath[i].Z,oldPath[i].Z,"local jumper path rigid height");
            }
            SameSection(source,next,"breadboardJumpers");
        }
        private static void ExactPolyline()
        {
            var source=Source(exact:true);
            var next=Draft(source).Candidate();
            Check(Wire(next).ExactPolyline,"board movement retains authored exact-polyline intent");
            var old=JumperAuthoredPath.ControlPath(source.Breadboards,Wire(source));
            var moved=JumperAuthoredPath.ControlPath(next.Breadboards,Wire(next));
            Check(moved.Count==old.Count,"exact polyline does not grow helper bends during board movement");
            for(int i=0;i<old.Count;i++)
            {
                Near(moved[i].X,old[i].X+.10,"exact polyline follows board X once");
                Near(moved[i].Y,old[i].Y+.08,"exact polyline follows board Y once");
            }
        }
        private static void CrossingStartBoard()
        {
            var source=Source(crossing:true,exact:true);
            var draft=Draft(source,-.10,.08);
            var next=draft.Candidate();
            Check(draft.Inventory.CrossingJumpers.Count==1,"cross-board jumper disclosed as external connection");
            var old=JumperAuthoredPath.ControlPath(source.Breadboards,Wire(source));
            var moved=JumperAuthoredPath.ControlPath(next.Breadboards,Wire(next));
            Near(moved[0].X,old[0].X-.10,"moving start-board aperture follows selected frame");
            Near(moved[1].X,old[1].X-.10,"authored bend follows start-board local frame");
            Near(moved[moved.Count-1].X,old[old.Count-1].X,"remote endpoint stays fixed in its independent board frame");
            Check(Wire(next).End.Equals(Wire(source).End),"cross-board endpoint identity is never retargeted to fit");
        }
        private static void CrossingEndBoard()
        {
            var source=Source(crossing:true,exact:true,reverse:true);
            var next=Draft(source,-.10,.08).Candidate();
            var old=JumperAuthoredPath.ControlPath(source.Breadboards,Wire(source));
            var moved=JumperAuthoredPath.ControlPath(next.Breadboards,Wire(next));
            Check(moved[0].Equals(old[0]),"remote start-board endpoint stays fixed");
            Check(moved[1].Equals(old[1]),"remote start-board local bend stays fixed when only end board moves");
            Near(moved[moved.Count-1].X,old[old.Count-1].X-.10,"moving end-board endpoint follows selected frame");
            Near(moved[moved.Count-1].Y,old[old.Count-1].Y+.08,"moving end-board endpoint retains requested Y displacement");
            SameSection(source,next,"breadboardJumpers");
        }
        private static void AppearanceAndModel()
        {
            var source=Source();
            var next=Draft(source).Candidate();
            Check(Wire(next).Id==Wire(source).Id,"jumper stable identity retained");
            Check(Wire(next).ColorHex==Wire(source).ColorHex,"jumper insulation colour retained");
            Check(Wire(next).Role==Wire(source).Role,"jumper role is not converted into a voltage source");
            Near(Wire(next).Resistance.Typ,Wire(source).Resistance.Typ,"board movement does not recalculate jumper resistance");
            Check(Wire(next).Start.Equals(Wire(source).Start)&&Wire(next).End.Equals(Wire(source).End),"both actual jumper aperture identities retained");
        }
        private static void UndoRestoresWorldPath()
        {
            var source=Source(exact:true);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo board restores exact original jumper document and frame");
            var path=JumperAuthoredPath.ControlPath(workspace.Current.Breadboards,Wire(workspace.Current));
            var old=JumperAuthoredPath.ControlPath(source.Breadboards,Wire(source));
            for(int i=0;i<path.Count;i++) Check(path[i].Equals(old[i]),"Undo restores exact original jumper world anchor");
        }
        private static void PreviewDoesNotRewriteLocalPath()
        {
            var source=Source(exact:true);
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=Drag(source);
            Move(drag);
            SameSection(source,drag.Preview(),"breadboardJumpers");
            drag.Cancel();
            Same(source,saved,"cancelled jumper-bearing board preview rewrites no local path");
        }
    }
}
