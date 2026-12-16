using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathSessionTests
    {
        public static void Run()
        {
            PrivateEdits();
            LocalUndoRedo();
            Branching();
            InvalidEditRevokes();
            ReviewAfterFailure();
            UndoAfterFailure();
            EmptySteps();
            NoOpSession();
        }
        private static void PrivateEdits()
        {
            var source=Source();
            var original=ProjectPhysicalEdits.Copy(source);
            var session=Session(source);
            Check(session.State==WirePathSessionState.Active,"session begins active");
            Check(session.CanPrepare&&!session.ChangesDocument,"initial route session is authorized no-op");
            Check(session.TryEdit(WirePathEdit.Append(P())),"first valid private edit accepted");
            Check(session.TryEdit(WirePathEdit.Replace(0,P(-.02))),"second valid private edit accepted");
            Check(session.UndoCount==2&&session.RedoCount==0,"local instruction cursor tracks accepted commands only");
            Same(source,original,"private route editing does not publish or alias authoritative source");
            Check(Route(session.Preview()).ControlPoints.Count==3,"preview contains complete private control inventory");
            Point(Route(session.Preview()).ControlPoints[0],P(-.02),"preview includes latest replacement");
        }
        private static void LocalUndoRedo()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P(.03)));
            var first=session.Preview();
            session.TryEdit(WirePathEdit.Clear());
            Check(session.Undo(),"private Undo available after clear");
            Same(session.Preview(),first,"private Undo restores exact preceding path");
            Check(session.Undo(),"private second Undo available");
            Same(session.Preview(),source,"private second Undo restores original");
            Check(session.RedoCount==2&&session.UndoCount==0,"private history cursor exposes full redo sequence");
            session.Redo();
            Same(session.Preview(),first,"private Redo replays original command not current UI text");
            session.Redo();
            Check(Route(session.Preview()).ControlPoints.Count==0,"private final Redo restores clear");
        }
        private static void Branching()
        {
            var session=Session();
            session.TryEdit(WirePathEdit.Clear());
            session.TryEdit(WirePathEdit.Append(P(.03)));
            session.Undo();
            Check(session.RedoCount==1,"branch setup retains undone append");
            session.TryEdit(WirePathEdit.Append(P(-.03)));
            Check(session.RedoCount==0&&session.UndoCount==2,"new accepted instruction discards only private redo tail");
            Point(Route(session.Preview()).ControlPoints[0],P(-.03),"new branch owns own signed world destination");
            Check(!session.Redo(),"discarded private branch cannot be replayed");
            session.Undo();
            Check(Route(session.Preview()).ControlPoints.Count==0,"branch Undo returns exact branch point");
        }
        private static void InvalidEditRevokes()
        {
            var session=Session();
            session.TryEdit(WirePathEdit.Append(P()));
            var accepted=session.Preview();
            Check(!session.TryEdit(WirePathEdit.Remove(99)),"bad private index produces explicit refusal");
            Check(!session.CanPrepare&&session.Failure!=null,"bad private index revokes publication permission");
            Check(session.UndoCount==1&&session.RedoCount==0,"bad private index creates no local instruction");
            Same(session.Preview(),accepted,"last good private geometry may remain drawable, not publishable");
            Bad(()=>session.Prepare(Source()),"refused latest instruction cannot publish previous good geometry");
            Check(session.State==WirePathSessionState.Refused,"invalid final preparation closes session refused");
        }
        private static void ReviewAfterFailure()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            session.TryEdit(null);
            Check(!session.CanPrepare,"missing instruction revokes prepare");
            session.ReviewCurrent();
            Check(session.CanPrepare&&session.Failure==null,"explicit review restores authorization of current exact private sequence");
            var plan=session.Prepare(source);
            Check(Route(plan.After()).ControlPoints.Count==3,"reviewed private sequence can be frozen");
        }
        private static void UndoAfterFailure()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            session.TryEdit(WirePathEdit.Remove(99));
            Check(session.Undo(),"explicit valid Undo can recover from rejected instruction");
            Check(session.CanPrepare&&session.Failure==null,"successful private Undo clears stale failure evidence");
            Same(session.Preview(),source,"recovering Undo restores original endpoint");
            Check(session.RedoCount==1,"recovering Undo retains accepted instruction as redo");
        }
        private static void EmptySteps()
        {
            var session=Session();
            Check(!session.Undo()&&!session.Redo(),"empty local history steps do nothing");
            session.TryEdit(WirePathEdit.Remove(99));
            Check(!session.Undo()&&!session.Redo(),"empty history steps cannot acknowledge refused geometry");
            Check(!session.CanPrepare,"empty history steps do not restore release permission");
            session.ReviewCurrent();
            Check(session.CanPrepare,"explicit no-op review acknowledges original geometry");
        }
        private static void NoOpSession()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Append(P()));
            session.TryEdit(WirePathEdit.Remove(2));
            Check(!session.ChangesDocument,"private instruction history can end at exact original document");
            Check(session.UndoCount==2,"local instruction cursor is separate from document endpoint difference");
            var plan=session.Prepare(source);
            Check(!plan.ChangesDocument,"round-trip session freezes exact no-op document publication");
            Same(plan.After(),source,"round-trip session does not perturb other route fields");
        }
    }
}
