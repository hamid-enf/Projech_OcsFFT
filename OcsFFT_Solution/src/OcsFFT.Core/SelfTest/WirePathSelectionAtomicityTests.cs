using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;
using static Enf.OcsFFT.Core.WirePathSelectionTests;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathSelectionAtomicityTests
    {
        public static void Run()
        {
            LateIndexFailure();
            LateBoundsFailure();
            LateBudgetFailure();
            NullArguments();
            SelectionBudget();
            ChangedCounts();
            StaleSource();
            SinglePublication();
        }
        private static void LateIndexFailure()
        {
            var source=Multi();
            source.WireRoutes.Set(Route(source,Second).WithControlPoints(Array.Empty<WireRoutePoint>()));
            string before=source.ToJson();
            Bad(()=>Selected(source,WirePathEdit.Remove(0)),"instruction legal for first selected route but invalid for second refuses complete selection");
            Check(source.ToJson()==before,"late selected-member index failure leaves all members intact");
            Check(Route(source).ControlPoints.Count==2,"late selected-member index failure does not delete first route control");
            Check(Route(source,Second).ControlPoints.Count==0,"late selected-member index failure does not synthesize second control");
        }
        private static void LateBoundsFailure()
        {
            var source=Multi();
            source.WireRoutes.Set(Route(source,Second).WithControlPoints(new[] {P(.49)}));
            string before=source.ToJson();
            Bad(()=>Selected(source,WirePathEdit.Translate(.02,0,0)),"translation legal for first member but outside on second refuses all");
            Check(source.ToJson()==before,"selected translation never publishes early members before checking late bounds");
            Point(Route(source).ControlPoints[0],P(0,.02,.01),"selected translation late failure preserves first member original");
        }
        private static void LateBudgetFailure()
        {
            var source=Multi();
            var points=new List<WireRoutePoint>();
            for(int i=0;i<WireRoute.MaximumControlPoints;i++) points.Add(P(i*.001));
            source.WireRoutes.Set(Route(source,Second).WithControlPoints(points));
            string before=source.ToJson();
            Bad(()=>Selected(source,WirePathEdit.Append(P())),"full late route refuses selected append for all members");
            Check(source.ToJson()==before,"selected append cannot partially publish before late control-budget failure");
            Check(Route(source).ControlPoints.Count==2,"early route receives no appended trial point on late budget refusal");
        }
        private static void NullArguments()
        {
            var source=Multi();
            Bad(()=>WirePathSelectionDraft.Prepare(null,new[] {Id},Array.Empty<WirePathEdit>()),"missing selection source refused");
            Bad(()=>WirePathSelectionDraft.Prepare(source,null,Array.Empty<WirePathEdit>()),"missing selection identity collection refused");
            Bad(()=>WirePathSelectionDraft.Prepare(source,new[] {Id},null),"missing selection instruction collection refused");
            Bad(()=>Selected(source,WirePathEdit.Clear(),null),"missing late instruction refuses selected batch");
            Bad(()=>WirePathSelectionDraft.Prepare(source,new[] {Id},TooMany()),"selection instruction enumeration budget bounded");
            Check(Route(source).ControlPoints.Count==2,"missing arguments never mutate selected source");
        }
        private static void SelectionBudget()
        {
            var source=Multi();
            var ids=new List<WireRouteId> {Id};
            var first=Route(source);
            for(int i=1;i<=WirePathSelectionDraft.MaximumRoutes;i++)
            {
                var id=new WireRouteId("budget."+i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                source.WireRoutes.Add(new WireRoute(id,first.StartPin,first.EndPin,Array.Empty<WireRoutePoint>(),first.Mode,first.ColorArgb,first.RadiusMetres));
                ids.Add(id);
            }
            Bad(()=>WirePathSelectionDraft.Prepare(source,ids,new[] {WirePathEdit.Clear()}),"one route over selection budget refused");
            ids.RemoveAt(ids.Count-1);
            var allowed=WirePathSelectionDraft.Prepare(source,ids,new[] {WirePathEdit.Clear()});
            Check(allowed.Routes.Count==WirePathSelectionDraft.MaximumRoutes,"exact selection budget accepted");
            Check(allowed.ChangedRouteCount==1,"review counts actual changed endpoints, not selection size");
        }
        private static void ChangedCounts()
        {
            var source=Multi();
            source.WireRoutes.Set(Route(source,Second).WithControlPoints(Array.Empty<WireRoutePoint>()));
            var draft=Selected(source,WirePathEdit.Clear());
            Check(draft.Routes.Count==2&&draft.ChangedRouteCount==1,"mixed no-op and changed selection review distinguishes members");
            Check(draft.ChangesDocument,"one changed selected member creates real document edit");
            Check(Route(draft.Candidate(),Second).ControlPoints.Count==0,"no-op member remains exact empty list");
            Check(draft.Describe().Contains("One document history operation"),"selection review discloses shared publication semantics");
        }
        private static void StaleSource()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Clear());
            source.Title="newer selected-route workspace";
            Bad(()=>draft.Authorize(source),"selected path edit cannot overwrite newer metadata");
            Check(source.Title=="newer selected-route workspace","selection stale refusal preserves newer title");
            Bad(()=>draft.Authorize(null),"null workspace cannot authorize selection draft");
            Check(Route(source).ControlPoints.Count==2,"selection authorization never changes source route geometry");
        }
        private static void SinglePublication()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Clear());
            var plan=draft.Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Publications==1&&journal.UndoCount==1,"selected path batch publishes one complete reversible operation");
            Check(Route(workspace.Current).ControlPoints.Count==0&&Route(workspace.Current,Second).ControlPoints.Count==0,"all selected endpoints adopted together");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"one selection Undo restores all original authored controls");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,plan.After(),"one selection Redo restores exact multi-route endpoint");
        }
    }
}
