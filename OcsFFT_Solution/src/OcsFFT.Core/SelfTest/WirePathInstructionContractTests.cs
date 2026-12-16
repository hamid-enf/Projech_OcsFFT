using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathInstructionContractTests
    {
        public static void Run()
        {
            FactoryKinds();
            ReusableInstruction();
            NullRouteRejected();
            GeometryPreservesAppearance();
            AppearancePreservesGeometry();
            CapacityRepairSequence();
            RejectedBranchKeepsPrivateRedo();
        }
        private static void FactoryKinds()
        {
            var edits=new[] {WirePathEdit.Append(P()),WirePathEdit.Insert(1,P()),WirePathEdit.Replace(1,P()),WirePathEdit.Remove(1),
                WirePathEdit.Clear(),WirePathEdit.Translate(.1,.2,.3),WirePathEdit.ReverseControls(),WirePathEdit.Appearance(0xFFFFFFFFu,.0004),WirePathEdit.Mode(WireRoutingMode.Orthogonal)};
            var kinds=new[] {WirePathEditKind.Append,WirePathEditKind.Insert,WirePathEditKind.Replace,WirePathEditKind.Remove,
                WirePathEditKind.Clear,WirePathEditKind.Translate,WirePathEditKind.ReverseControls,WirePathEditKind.Appearance,WirePathEditKind.Mode};
            Check(edits.Length==kinds.Length,"every declared route instruction has explicit factory contract");
            for(int i=0;i<edits.Length;i++)
            {
                Check(edits[i].Kind==kinds[i],"factory retains exact instruction kind");
                Check(edits[i].Describe().Length>10&&edits[i].Describe().Length<300,"instruction history label is nonempty and bounded");
            }
            Check(edits[1].Index==1&&edits[2].Index==1&&edits[3].Index==1,"index-bearing factories retain exact requested control index");
            Point(edits[5].Point,P(.1,.2,.3),"translation factory captures all three displacement components");
        }
        private static void ReusableInstruction()
        {
            var source=Source();
            var edit=WirePathEdit.Append(P(.04));
            var first=edit.Apply(Route(source));
            var second=edit.Apply(Route(source));
            Check(first.ControlPoints.Count==3&&second.ControlPoints.Count==3,"instruction has no applied state and can prepare separate candidates");
            Point(first.ControlPoints[2],second.ControlPoints[2],"reused instruction yields deterministic exact point");
            Check(Route(source).ControlPoints.Count==2,"reused instruction never mutates route argument");
            Identity(first,second);
        }
        private static void NullRouteRejected()
        {
            foreach(var edit in new[] {WirePathEdit.Append(P()),WirePathEdit.Clear(),WirePathEdit.Remove(0),WirePathEdit.Mode(WireRoutingMode.Polyline)})
                Bad(()=>edit.Apply(null),"every instruction requires explicit existing route argument");
        }
        private static void GeometryPreservesAppearance()
        {
            var source=Source();
            foreach(var edit in new[] {WirePathEdit.Append(P()),WirePathEdit.Insert(0,P()),WirePathEdit.Replace(0,P()),WirePathEdit.Remove(0),WirePathEdit.Clear(),WirePathEdit.ReverseControls(),WirePathEdit.Translate(.01,.02,.03)})
            {
                var route=edit.Apply(Route(source));
                Check(route.ColorArgb==Route(source).ColorArgb,"control edit retains explicit route ARGB");
                Near(route.RadiusMetres,Route(source).RadiusMetres,"control edit retains explicit insulation radius");
                Check(route.Mode==Route(source).Mode,"control edit never implicitly changes rendering policy");
                Identity(Route(source),route);
            }
        }
        private static void AppearancePreservesGeometry()
        {
            var source=Source();
            foreach(var edit in new[] {WirePathEdit.Appearance(0xFF123456u,.0008),WirePathEdit.Mode(WireRoutingMode.Pcb45)})
            {
                var route=edit.Apply(Route(source));
                Check(route.ControlPoints.Count==2,"appearance/policy instruction does not change control count");
                for(int i=0;i<2;i++) Point(route.ControlPoints[i],Route(source).ControlPoints[i],"appearance/policy instruction retains each authored point exactly");
                Identity(Route(source),route);
            }
        }
        private static void CapacityRepairSequence()
        {
            var points=new WireRoutePoint[WireRoute.MaximumControlPoints];
            for(int i=0;i<points.Length;i++) points[i]=P(i*.001);
            var source=Controls(points);
            Bad(()=>WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Append(P()),WirePathEdit.Remove(0)}),"temporary overflow not hidden by later deletion");
            var valid=WirePathDraft.Batch(source,Id,new[] {WirePathEdit.Remove(0),WirePathEdit.Append(P(.2))});
            Check(valid.ControlsAfter==64,"explicit remove-before-append can repair full route within persisted budget");
            Point(Route(valid.Candidate()).ControlPoints[63],P(.2),"capacity repair retains requested final new control");
        }
        private static void RejectedBranchKeepsPrivateRedo()
        {
            var session=Session();
            session.TryEdit(WirePathEdit.Clear());
            session.TryEdit(WirePathEdit.Append(P()));
            session.Undo();
            Check(!session.TryEdit(WirePathEdit.Remove(0)),"invalid replacement branch refused against empty private path");
            Check(session.RedoCount==1,"invalid replacement branch does not discard old private redo");
            Check(!session.CanPrepare,"invalid replacement branch still revokes release");
            Check(session.Redo(),"original private redo remains executable after branch refusal");
            Check(session.CanPrepare&&session.Failure==null,"explicit valid Redo restores release permission");
            Point(Route(session.Preview()).ControlPoints[0],P(),"preserved private Redo restores original point");
        }
    }
}
