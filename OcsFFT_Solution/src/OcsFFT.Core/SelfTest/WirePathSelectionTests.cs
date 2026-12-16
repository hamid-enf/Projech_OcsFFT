using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathSelectionTests
    {
        internal static readonly WireRouteId Second=new WireRouteId("path.second");
        internal static readonly WireRouteId Third=new WireRouteId("path.third");
        internal static LabProject Multi()
        {
            var source=Source();
            var first=Route(source);
            source.WireRoutes.Add(new WireRoute(Second,first.EndPin,first.StartPin,new[] {P(-.03),P(.04)},WireRoutingMode.Polyline,0xFF223344u,.0005));
            source.WireRoutes.Add(new WireRoute(Third,first.StartPin,first.EndPin,new[] {P(.2)},WireRoutingMode.Orthogonal,0xFF445566u,.0006));
            return ProjectPhysicalEdits.Copy(source);
        }
        internal static WirePathSelectionDraft Selected(LabProject source,params WirePathEdit[] edits)
            =>WirePathSelectionDraft.Prepare(source,new[] {Id,Second},edits);
        public static void Run()
        {
            ClearSelected();
            AppearanceSelected();
            TranslateSelected();
            OrderIndependent();
            MissingIdentity();
            DuplicateIdentity();
            CallerCollectionsPrivate();
            NoOpSelection();
        }
        private static void ClearSelected()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Clear());
            var next=draft.Candidate();
            Check(draft.Routes.Count==2&&draft.ChangedRouteCount==2,"selection review records complete changed route inventory");
            Check(Route(next).ControlPoints.Count==0,"selection clears first selected path");
            Check(Route(next,Second).ControlPoints.Count==0,"selection clears second selected path");
            Check(Route(next,Third).ControlPoints.Count==1,"selection leaves unselected path controls intact");
            Point(Route(next,Third).ControlPoints[0],Route(source,Third).ControlPoints[0],"selection does not perturb unselected authored position");
            Identity(Route(source),Route(next));
            Identity(Route(source,Second),Route(next,Second));
            Sections(source,next);
        }
        private static void AppearanceSelected()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Appearance(0xAA112233u,.0009),WirePathEdit.Mode(WireRoutingMode.Pcb45));
            var next=draft.Candidate();
            foreach(var id in draft.Routes)
            {
                Check(Route(next,id).ColorArgb==0xAA112233u,"selection applies common explicit colour");
                Near(Route(next,id).RadiusMetres,.0009,"selection applies common explicit insulation radius");
                Check(Route(next,id).Mode==WireRoutingMode.Pcb45,"selection applies common explicit routing mode");
                Check(Route(next,id).ControlPoints.Count==2,"selection appearance retains each authored control inventory");
                Identity(Route(source,id),Route(next,id));
            }
            Check(Route(next,Third).ColorArgb==Route(source,Third).ColorArgb,"unselected route retains original colour");
            Check(Route(next,Third).Mode==WireRoutingMode.Orthogonal,"unselected route retains routing mode");
        }
        private static void TranslateSelected()
        {
            var source=Multi();
            var next=Selected(source,WirePathEdit.Translate(.02,-.01,.03)).Candidate();
            foreach(var id in new[] {Id,Second})
                for(int i=0;i<Route(source,id).ControlPoints.Count;i++)
                {
                    var p=Route(source,id).ControlPoints[i];
                    Point(Route(next,id).ControlPoints[i],P(p.X+.02,p.Y-.01,p.Z+.03),"selection translation preserves individual path shape");
                }
            Point(Route(next,Third).ControlPoints[0],Route(source,Third).ControlPoints[0],"selection translation leaves unselected route fixed");
            Sections(source,next);
        }
        private static void OrderIndependent()
        {
            var source=Multi();
            var edits=new[] {WirePathEdit.Append(P(.05)),WirePathEdit.Appearance(0xFF123456u,.0007)};
            var forward=WirePathSelectionDraft.Prepare(source,new[] {Id,Second},edits);
            var reverse=WirePathSelectionDraft.Prepare(source,new[] {Second,Id},edits);
            Same(forward.Candidate(),reverse.Candidate(),"route selection enumeration order cannot change serialized endpoint");
            Check(forward.Routes[0]==Id&&reverse.Routes[0]==Id,"selected route review uses stable ordinal order");
            Check(forward.Authorize(source).AfterFingerprint==reverse.Authorize(source).AfterFingerprint,"selection ordering cannot change history integrity fingerprint");
        }
        private static void MissingIdentity()
        {
            var source=Multi();
            Bad(()=>WirePathSelectionDraft.Prepare(source,new[] {Id,new WireRouteId("absent")},new[] {WirePathEdit.Clear()}),"late absent identity refuses whole selection");
            Bad(()=>WirePathSelectionDraft.Prepare(source,new[] {Id,default(WireRouteId)},new[] {WirePathEdit.Clear()}),"empty identity cannot select default route");
            Check(Route(source).ControlPoints.Count==2,"missing selected member never clears preceding valid member");
            Check(source.WireRoutes.Count==3,"missing selected member never creates a replacement route");
        }
        private static void DuplicateIdentity()
        {
            var source=Multi();
            Bad(()=>WirePathSelectionDraft.Prepare(source,new[] {Id,Id},new[] {WirePathEdit.Append(P())}),"duplicate identity cannot append twice to same route");
            Bad(()=>WirePathSelectionDraft.Prepare(source,Array.Empty<WireRouteId>(),new[] {WirePathEdit.Clear()}),"empty selection is not treated as all routes");
            Check(Route(source).ControlPoints.Count==2,"invalid selection leaves all routes intact");
        }
        private static void CallerCollectionsPrivate()
        {
            var source=Multi();
            var ids=new List<WireRouteId> {Id,Second};
            var edits=new List<WirePathEdit> {WirePathEdit.Clear()};
            var draft=WirePathSelectionDraft.Prepare(source,ids,edits);
            ids.Clear();
            edits.Clear();
            Check(draft.Routes.Count==2,"caller selected collection cannot rewrite frozen route review");
            Check(Route(draft.Candidate()).ControlPoints.Count==0,"caller edit collection cannot rewrite accepted candidate");
            var export=draft.Candidate();
            export.WireRoutes.Remove(Id);
            Check(Route(draft.Candidate()).ControlPoints.Count==0,"selection candidate export cannot mutate frozen endpoint");
        }
        private static void NoOpSelection()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Translate(0,0,0));
            Check(!draft.ChangesDocument&&draft.ChangedRouteCount==0,"zero selection delta is exact no-op");
            Same(draft.Candidate(),source,"no-op selection preserves full original document");
            var empty=Selected(source);
            Check(!empty.ChangesDocument,"empty instruction sequence with explicit nonempty selection is no-op");
            Check(empty.Routes.Count==2,"no-op selection still retains explicit reviewed identities");
        }
    }
}
