using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePoseOccupancyTests
    {
        public static void Run()
        {
            SupplyTip();
            SupplyReturn();
            GeneratorTip();
            GeneratorReturn();
            ScopeTip();
            ScopeGround();
            JumperEnd();
            OtherComponent();
            OwnContact();
            MultipleCauses();
            RemovedInstrument();
            UnrelatedInstrument();
        }
        private static void Block(Action<LabProject, BreadboardContactLocation> occupy,
            NativePoseProblem problem, string label)
        {
            var source = NativeReviewFixture.Seated();
            var next = Next(source);
            var hole = Target(source, next);
            occupy(source, hole);
            string saved = source.ToJson();
            var review = Review(source, next);
            Has(review, problem, label + " typed occupancy cause");
            Check(review.Terminals[0].Occupied, label + " exact named terminal marked occupied");
            Check(review.Terminals[0].Hole.Value.Equals(hole), label + " actual destination aperture retained");
            Check(!review.ReadyForPreparation, label + " cannot be bypassed by nearby alternate holes");
            Check(review.HasBlockingFindings, label + " reports blocking physical contact");
            Check(source.ToJson() == saved, label + " inspection preserves original body and instrument contact");
            Check(review.Findings.Any(f => f.Problem == problem && f.Pin == Pin(source)), label + " finding associates selected terminal identity");
        }
        private static void SupplyTip()
        {
            Block((p, h) => p.DcSupply.Channel(1).Attach(true, h), NativePoseProblem.OccupiedBySupply, "positive supply contact");
        }
        private static void SupplyReturn()
        {
            Block((p, h) => p.DcSupply.Channel(1).Attach(false, h), NativePoseProblem.OccupiedBySupply, "supply return contact");
        }
        private static void GeneratorTip()
        {
            Block((p, h) => p.Generator.Channel(1).Attach(true, h), NativePoseProblem.OccupiedByGenerator, "generator signal contact");
        }
        private static void GeneratorReturn()
        {
            Block((p, h) => p.Generator.Channel(1).Attach(false, h), NativePoseProblem.OccupiedByGenerator, "generator return contact");
        }
        private static void ScopeTip()
        {
            Block((p, h) => p.Scope.Channel(1).Attach(true, h), NativePoseProblem.OccupiedByScope, "scope probe contact");
        }
        private static void ScopeGround()
        {
            Block((p, h) => p.Scope.Channel(1).Attach(false, h), NativePoseProblem.OccupiedByScope, "scope ground clip");
        }
        private static void JumperEnd()
        {
            Block((p, h) => p.Breadboards.AddJumper(BreadboardJumper.Estimated("rotation.guard", h,
                Hole(p, 45, 4), JumperRole.Signal, "#3388AA")), NativePoseProblem.OccupiedByJumper, "jumper endpoint");
        }
        private static void OtherComponent()
        {
            var source = NativeReviewFixture.Seated();
            var next = Next(source);
            var hole = Target(source, next);
            source = MixedBodyFixture.AddNative(source, Other, new Placement(.3, .2, .04, 0),
                PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
            var otherPin = PinId.Of(Other, source.Graph.Component(Other).Pins[0].Name);
            // Diagnostic-only inconsistent draft. Do not publish this deliberate
            // contact collision as a valid physical project fixture.
            source.BreadboardSeats.Seat(otherPin, hole);
            var review = Review(source, next);
            Has(review, NativePoseProblem.OccupiedByComponent, "named component blocks exact aperture");
            Check(review.Findings.Any(f => f.Problem == NativePoseProblem.OccupiedByComponent && f.Obstacle == Other), "component blocker retains actual other owner");
            Check(!review.ReadyForPreparation, "component-blocked target cannot become reviewed exact move");
        }
        private static void OwnContact()
        {
            var source = NativeReviewFixture.Seated();
            var review = Review(source);
            Check(!review.Has(NativePoseProblem.OccupiedByComponent), "own complete existing contacts are ignored as obstacles");
            Check(review.Terminals.All(t => !t.Occupied), "own contacts remain explicitly free for same rigid owner");
            Check(source.BreadboardSeats.ContainsOwner(Owner), "own-seat review never unseats live package first");
        }
        private static void MultipleCauses()
        {
            var source = NativeReviewFixture.Seated();
            var next = Next(source);
            source.Scope.Channel(1).Attach(true, Target(source, next));
            source.Generator.Channel(1).Attach(true, Target(source, next, 1));
            var review = Review(source, next);
            Has(review, NativePoseProblem.OccupiedByScope, "first terminal scope conflict is retained");
            Has(review, NativePoseProblem.OccupiedByGenerator, "second terminal generator conflict is also retained");
            Check(review.Terminals.All(t => t.Occupied), "all conflicting terminal axes are reviewed, not only first failure");
            Check(review.Findings.Count(f => f.Pin == Pin(source)) >= 1, "first terminal evidence remains inspectable");
            Check(review.Findings.Count(f => f.Pin == Pin(source, 1)) >= 1, "second terminal evidence remains inspectable");
        }
        private static void RemovedInstrument()
        {
            var source = NativeReviewFixture.Seated();
            var next = Next(source);
            source.Scope.Channel(1).Attach(true, Target(source, next));
            var blocked = Review(source, next);
            source.Scope.Channel(1).Attach(true, null);
            var clear = Review(source, next);
            Check(blocked.Has(NativePoseProblem.OccupiedByScope), "frozen blocked review keeps original probe evidence");
            Check(!clear.Has(NativePoseProblem.OccupiedByScope), "new review observes explicitly detached scope probe");
            Check(clear.ReadyForPreparation, "detaching probe restores ordinary exact target preparation");
        }
        private static void UnrelatedInstrument()
        {
            var source = NativeReviewFixture.Seated();
            source.Scope.Channel(2).Attach(true, Hole(source, 48, 4));
            var next = Next(source);
            var review = Review(source, next);
            Check(!review.Has(NativePoseProblem.OccupiedByScope), "remote probe never blocks unrelated aperture");
            Check(review.ReadyForPreparation, "remote instrument configuration does not fabricate local conflict");
            Check(source.Scope.Channel(2).Tip.HasValue, "inspection keeps unrelated probe attached");
        }
    }
}
