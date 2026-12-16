using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathPrecisionTests
    {
        public static void Run()
        {
            SmallEditNotSnapped();
            BoundaryNotClamped();
            ZeroLengthEvidence();
            TinyLegPicking();
            ExactAppearanceNoOp();
            ExactReplacementNoOp();
            UnrepresentableLengthRefused();
        }
        private static void SmallEditNotSnapped()
        {
            var source=Controls(P(0,0,0));
            var next=Draft(source,WirePathEdit.Replace(0,P(1e-10,2e-10,3e-10))).Candidate();
            Check(Route(next).ControlPoints[0].X==1e-10,"tiny authored X edit is not snapped to breadboard pitch");
            Check(Route(next).ControlPoints[0].Y==2e-10,"tiny authored Y edit retained without placement tolerance collapse");
            Check(Route(next).ControlPoints[0].Z==3e-10,"tiny authored height retained exactly");
            Check(Draft(source,WirePathEdit.Replace(0,P(1e-10,2e-10,3e-10))).ChangesDocument,"represented tiny point change is real serialized geometry edit");
        }
        private static void BoundaryNotClamped()
        {
            var source=Controls(P(0,0,0));
            double requested=.5-1e-12;
            var next=Draft(source,WirePathEdit.Replace(0,P(requested,0,0))).Candidate();
            Check(Route(next).ControlPoints[0].X==requested,"near-boundary point retains exact requested coordinate");
            Bad(()=>Draft(source,WirePathEdit.Replace(0,P(.5+1e-12,0,0))),"just-outside point is refused instead of safety-clamped");
            Check(Route(source).ControlPoints[0].X==0,"near-boundary preparation never mutates original point");
        }
        private static void ZeroLengthEvidence()
        {
            var source=Poly(P(0,0,0),P(0,0,0));
            var inspection=Inspect(Route(source));
            Check(inspection.Findings.Count==1,"exact duplicate control has deterministic one zero-leg finding");
            Check(inspection.Findings[0].Kind==WirePathFindingKind.DuplicateLeg,"zero-leg observation remains distinct from outside bounds");
            Check(double.IsFinite(inspection.ControlPolygonLength),"duplicate control does not cause NaN polygon length");
            Check(inspection.ExcessControlPolygonLength>=0,"numerical detour evidence never reports negative excess distance");
        }
        private static void TinyLegPicking()
        {
            var source=Poly(P(1e-10,0,0));
            var inspection=Inspect(Route(source),P(0,0,0),P(.1,0,0));
            var pick=WirePathPicking.Leg(inspection,P(5e-11,0,0),1e-12);
            Check(pick!=null,"represented nonzero tiny authored leg remains pickable above degenerate threshold");
            Check(pick.Leg==0,"tiny leg picking retains original polygon index");
            Near(pick.Fraction,.5,"tiny leg projection retains correct normalized fraction");
        }
        private static void ExactAppearanceNoOp()
        {
            var source=Source();
            var old=Route(source);
            var draft=Draft(source,WirePathEdit.Appearance(old.ColorArgb,old.RadiusMetres));
            Check(!draft.ChangesDocument,"identical colour and radius are canonical no-op");
            Same(draft.Candidate(),source,"identical appearance retains complete exact original");
            Check(draft.Publication().BeforeFingerprint==draft.Publication().AfterFingerprint,"appearance no-op does not perturb integrity fingerprint");
        }
        private static void ExactReplacementNoOp()
        {
            var source=Controls(P(.012345678901234,.023456789012345,.034567890123456));
            var draft=Draft(source,WirePathEdit.Replace(0,Route(source).ControlPoints[0]));
            Check(!draft.ChangesDocument,"exact non-grid control replacement is canonical no-op");
            Same(draft.Candidate(),source,"exact non-grid replacement preserves roundtrip coordinates");
            Check(draft.InstructionCount==1,"instruction count remains independent from serialized endpoint difference");
        }
        private static void UnrepresentableLengthRefused()
        {
            var source=Poly();
            Bad(()=>Inspect(Route(source),P(-double.MaxValue,0,0),P(double.MaxValue,0,0)),
                "unrepresentable imported polygon length refuses report instead of yielding NaN certificate");
            var route=Route(Controls(P(double.MaxValue,0,0)));
            Check(WirePathPicking.Control(route,P(-double.MaxValue,0,0),1)==null,
                "overflowing finite control separation cannot become accidental nearest pick");
        }
    }
}
