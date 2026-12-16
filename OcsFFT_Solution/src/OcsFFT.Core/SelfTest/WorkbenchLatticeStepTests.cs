using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchLatticeStepTests
    {
        private const double Pitch = .00254;
        public static void Run()
        {
            CardinalDirections();
            QuarterTurn();
            DiagonalTie();
            TinyDirection();
            Zero();
            MultipleSteps();
            ExplicitDiagonal();
            OppositeDirections();
            RotatedProjection();
            InvalidInputs();
            StepBudget();
            FreeBody();
            FreeBodyIsolation();
            MissingOwner();
            MissingPose();
            RetainedOwner();
            IncompleteSeats();
        }

        private static void AssertStep(WorkbenchLatticeStep step, int columns, int rows, string detail)
        {
            Check(step.Columns == columns, detail + " columns");
            Check(step.Rows == rows, detail + " rows");
            Check(step.IsZero == (columns == 0 && rows == 0), detail + " zero classification");
        }

        private static void CardinalDirections()
        {
            AssertStep(WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, 0), 1, 0, "right key");
            AssertStep(WorkbenchLatticeStep.FromWorld(-Pitch, 0, Pitch, 0), -1, 0, "left key");
            AssertStep(WorkbenchLatticeStep.FromWorld(0, Pitch, Pitch, 0), 0, 1, "down key");
            AssertStep(WorkbenchLatticeStep.FromWorld(0, -Pitch, Pitch, 0), 0, -1, "up key");
        }

        private static void QuarterTurn()
        {
            AssertStep(WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, Math.PI / 2), 0, -1, "quarter-turn right key");
            AssertStep(WorkbenchLatticeStep.FromWorld(0, Pitch, Pitch, Math.PI / 2), 1, 0, "quarter-turn down key");
            var step = WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, Math.PI / 2);
            Near(step.WorldX, Pitch, "quarter-turn step preserves intended screen direction");
            Near(step.WorldY, 0, "quarter-turn step does not introduce transverse drift");
        }

        private static void DiagonalTie()
        {
            foreach(double angle in new[] {Math.PI / 4, -Math.PI / 4, Math.PI * 3 / 4})
            {
                var step = WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, angle);
                Check(Math.Abs(step.Columns) + Math.Abs(step.Rows) == 1, "single key never becomes two-hole diagonal at tie");
                Check(step.Rows == 0, "exact diagonal tie consistently selects board columns");
                Near(Math.Sqrt(step.WorldX * step.WorldX + step.WorldY * step.WorldY), Pitch, "tie step travels exactly one actual pitch");
            }
        }

        private static void TinyDirection()
        {
            AssertStep(WorkbenchLatticeStep.FromWorld(Pitch * .1, Pitch * .2, Pitch, 0), 0, 1, "tiny direction chooses dominant local row");
            AssertStep(WorkbenchLatticeStep.FromWorld(-Pitch * .2, Pitch * .1, Pitch, 0), -1, 0, "tiny direction chooses signed dominant column");
            AssertStep(WorkbenchLatticeStep.FromWorld(Pitch * .1, Pitch * .1, Pitch, 0), 1, 0, "tiny diagonal has deterministic tie");
        }

        private static void Zero()
        {
            foreach(double angle in new[] {0.0, .2, Math.PI / 4, Math.PI})
            {
                var step = WorkbenchLatticeStep.FromWorld(0, 0, Pitch, angle);
                AssertStep(step, 0, 0, "zero input remains stationary");
                Near(step.WorldX, 0, "zero input has zero world x");
                Near(step.WorldY, 0, "zero input has zero world y");
            }
        }

        private static void MultipleSteps()
        {
            AssertStep(WorkbenchLatticeStep.FromWorld(5 * Pitch, 0, Pitch, 0), 5, 0, "explicit five-column displacement");
            AssertStep(WorkbenchLatticeStep.FromWorld(0, -7 * Pitch, Pitch, 0), 0, -7, "explicit seven-row displacement");
            AssertStep(WorkbenchLatticeStep.FromWorld(1.5 * Pitch, 0, Pitch, 0), 2, 0, "positive half step rounds away from zero");
            AssertStep(WorkbenchLatticeStep.FromWorld(-1.5 * Pitch, 0, Pitch, 0), -2, 0, "negative half step rounds away from zero");
        }

        private static void ExplicitDiagonal()
        {
            var step = WorkbenchLatticeStep.FromWorld(2 * Pitch, -3 * Pitch, Pitch, 0);
            AssertStep(step, 2, -3, "explicit multiaxis request remains multiaxis");
            Near(step.WorldX, 2 * Pitch, "multiaxis displacement x");
            Near(step.WorldY, -3 * Pitch, "multiaxis displacement y");
        }

        private static void OppositeDirections()
        {
            foreach(double angle in new[] {0.0, .2, .7, Math.PI / 4, 1.9, 3.5, -2.1})
            {
                var forward = WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, angle);
                var reverse = WorkbenchLatticeStep.FromWorld(-Pitch, 0, Pitch, angle);
                Check(forward.Columns == -reverse.Columns && forward.Rows == -reverse.Rows, "opposite arrows exactly reverse local lattice displacement");
                Near(forward.WorldX + reverse.WorldX, 0, "opposite arrows cancel world x");
                Near(forward.WorldY + reverse.WorldY, 0, "opposite arrows cancel world y");
            }
        }

        private static void RotatedProjection()
        {
            foreach(double angle in new[] {-.8, -.1, .1, .8, 1.3, 2.7})
            {
                var step = WorkbenchLatticeStep.FromWorld(0, Pitch, Pitch, angle);
                Check(Math.Abs(step.Columns) + Math.Abs(step.Rows) == 1, "rotated ordinary key chooses one actual lattice axis");
                double localX = step.WorldX * Math.Cos(angle) + step.WorldY * Math.Sin(angle);
                double localY = -step.WorldX * Math.Sin(angle) + step.WorldY * Math.Cos(angle);
                Near(localX, step.Columns * Pitch, "rotated world displacement reconstructs integer column");
                Near(localY, step.Rows * Pitch, "rotated world displacement reconstructs integer row");
                Check(step.WorldY > 0, "rotated down key never travels opposite requested screen half-plane");
            }
        }

        private static void InvalidInputs()
        {
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                Reject(() => WorkbenchLatticeStep.FromWorld(invalid, 0, Pitch, 0), "lattice refuses invalid world x");
                Reject(() => WorkbenchLatticeStep.FromWorld(0, invalid, Pitch, 0), "lattice refuses invalid world y");
                Reject(() => WorkbenchLatticeStep.FromWorld(Pitch, 0, invalid, 0), "lattice refuses invalid actual pitch");
                Reject(() => WorkbenchLatticeStep.FromWorld(Pitch, 0, Pitch, invalid), "lattice refuses invalid board angle");
            }
            foreach(double invalid in new[] {-1.0, 0, .1001})
                Reject(() => WorkbenchLatticeStep.FromWorld(Pitch, 0, invalid, 0), "lattice requires positive supported physical pitch");
        }

        private static void StepBudget()
        {
            AssertStep(WorkbenchLatticeStep.FromWorld(100 * Pitch, 0, Pitch, 0), 100, 0, "inclusive column step budget");
            Reject(() => WorkbenchLatticeStep.FromWorld(101 * Pitch, 0, Pitch, 0), "column step budget refuses excessive travel");
            Reject(() => WorkbenchLatticeStep.FromWorld(0, -101 * Pitch, Pitch, 0), "row step budget refuses excessive travel");
            Reject(() => WorkbenchLatticeStep.FromWorld(double.MaxValue, double.MaxValue, Pitch, .7), "transformed overflow cannot become represented lattice displacement");
        }

        private static void FreeBody()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var before);
            var after = WorkbenchLatticeStep.NativeProposal(source, Owner, .001, -.003);
            Near(after.X, before.X + .001, "unseated native package uses explicit free world x");
            Near(after.Y, before.Y - .003, "unseated native package uses explicit free world y");
            Near(after.Z, before.Z, "keyboard proposal preserves native body height");
            Near(after.RotationRadians, before.RotationRadians, "keyboard proposal preserves native orientation");
        }

        private static void FreeBodyIsolation()
        {
            var source = Native();
            string saved = source.ToJson();
            WorkbenchLatticeStep.NativeProposal(source, Owner, Pitch, 0);
            Check(source.ToJson() == saved, "keyboard proposal does not mutate live maps");
            Reject(() => WorkbenchLatticeStep.NativeProposal(source, Owner, double.NaN, 0), "native keyboard proposal refuses nonfinite world direction");
            Check(source.ToJson() == saved, "invalid keyboard proposal does not mutate live maps");
        }

        private static void MissingOwner()
        {
            Reject(() => WorkbenchLatticeStep.NativeProposal(Native(), Other, Pitch, 0), "keyboard proposal requires actual selected owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchLatticeStep.NativeProposal(null, Owner, Pitch, 0), "keyboard proposal requires original document");
        }

        private static void MissingPose()
        {
            var source = Native();
            source.Placements.Remove(Owner);
            Reject(() => WorkbenchLatticeStep.NativeProposal(source, Owner, Pitch, 0), "keyboard proposal cannot invent missing native origin");
        }

        private static void RetainedOwner()
        {
            Reject(() => WorkbenchLatticeStep.NativeProposal(Project(Primitive()), Owner, Pitch, 0), "retained package cannot bypass its own rigid contact command");
        }

        private static void IncompleteSeats()
        {
            var source = Native();
            var pin = source.Graph.Component(Owner).Pins[0];
            source.BreadboardSeats.Seat(PinId.Of(Owner, pin.Name), Hole(source));
            string saved = source.ToJson();
            Reject(() => WorkbenchLatticeStep.NativeProposal(source, Owner, Pitch, 0), "partially seated native body cannot guess one board frame");
            Check(source.ToJson() == saved, "incomplete-seat proposal refusal retains every contact");
        }
    }
}
