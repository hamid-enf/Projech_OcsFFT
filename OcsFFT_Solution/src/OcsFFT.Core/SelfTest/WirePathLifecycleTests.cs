using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathLifecycleTests
    {
        public static void Run()
        {
            PreparedIsTerminal();
            CancelledIsTerminal();
            RefusedIsTerminal();
            StaleTitle();
            StaleGeometry();
            StaleMissingRoute();
            SourceAlias();
            PreviewAlias();
        }
        private static void PreparedIsTerminal()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            session.Prepare(source);
            Check(session.State==WirePathSessionState.Prepared&&!session.CanPrepare,"prepared session closes publication permission");
            Closed(()=>session.TryEdit(WirePathEdit.Clear()),"prepared session rejects edits");
            Closed(()=>session.Undo(),"prepared session rejects private Undo");
            Closed(()=>session.Redo(),"prepared session rejects private Redo");
            Closed(()=>session.ReviewCurrent(),"prepared session cannot be reviewed again");
            Closed(()=>session.Preview(),"prepared session cannot render new private endpoints");
            Closed(()=>session.Prepare(source),"prepared session cannot prepare second release");
            Closed(()=>session.Cancel(),"prepared session cannot be relabeled cancelled");
        }
        private static void CancelledIsTerminal()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            session.Cancel();
            session.Cancel();
            Check(session.State==WirePathSessionState.Cancelled&&!session.CanPrepare,"cancel is idempotent terminal state");
            Closed(()=>session.TryEdit(WirePathEdit.Clear()),"cancelled session rejects edit");
            Closed(()=>session.Undo(),"cancelled session rejects Undo");
            Closed(()=>session.Redo(),"cancelled session rejects Redo");
            Closed(()=>session.Prepare(source),"cancelled session cannot publish old private preview");
            Same(session.OriginalDocument(),source,"cancelled session retains frozen restoration document");
        }
        private static void RefusedIsTerminal()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Remove(100));
            Bad(()=>session.Prepare(source),"invalid final sequence refuses release");
            Closed(()=>session.TryEdit(WirePathEdit.Clear()),"refused session cannot edit again");
            Closed(()=>session.Undo(),"refused session cannot Undo again");
            Closed(()=>session.ReviewCurrent(),"refused session cannot reauthorize itself");
            Closed(()=>session.Cancel(),"refused session cannot hide refusal as cancellation");
            Check(session.State==WirePathSessionState.Refused,"refused state remains visible");
        }
        private static void StaleTitle()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            source.Title="new workspace title";
            Check(!session.Matches(source),"newer title invalidates whole-document path precondition");
            Bad(()=>session.Prepare(source),"path release refuses newer metadata rather than restoring old title");
            Check(source.Title=="new workspace title","stale path refusal preserves newer metadata");
            Check(Route(source).ControlPoints.Count==2,"stale path refusal preserves newer source path");
        }
        private static void StaleGeometry()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            source.WireRoutes.Set(Route(source).WithControlPoints(new[] {P(.04)}));
            Check(!session.Matches(source),"newer authored route invalidates session");
            Bad(()=>session.Prepare(source),"path release cannot overwrite newer controls");
            Point(Route(source).ControlPoints[0],P(.04),"stale refusal retains newer exact control");
        }
        private static void StaleMissingRoute()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            source.WireRoutes.Remove(Id);
            Check(!session.Matches(source),"removed route invalidates session");
            Bad(()=>session.Prepare(source),"session cannot resurrect explicitly removed authored route");
            Check(source.WireRoutes.Count==0,"stale route removal remains authoritative");
        }
        private static void SourceAlias()
        {
            var source=Source();
            var session=Session(source);
            source.Title="caller changed source";
            session.TryEdit(WirePathEdit.Append(P()));
            Check(session.Preview().Title!="caller changed source","later source mutation does not rebase private editing");
            Check(session.OriginalDocument().Title!="caller changed source","later source mutation cannot corrupt restoration document");
            Check(!session.Matches(source),"later source mutation is visible to stale check");
        }
        private static void PreviewAlias()
        {
            var session=Session();
            session.TryEdit(WirePathEdit.Append(P()));
            var preview=session.Preview();
            preview.Title="mutated export";
            preview.WireRoutes.Remove(Id);
            Check(session.Preview().Title!="mutated export","preview exports do not alias internal metadata");
            Check(Route(session.Preview()).ControlPoints.Count==3,"preview exports do not alias internal route map");
            var original=session.OriginalDocument();
            original.WireRoutes.Remove(Id);
            Check(Route(session.OriginalDocument()).ControlPoints.Count==2,"restoration exports do not alias original route map");
        }
    }
}
