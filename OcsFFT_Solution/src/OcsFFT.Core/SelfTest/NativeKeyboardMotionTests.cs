using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeKeyboardMotionTests
    {
        public static void Run()
        {
            ExactColumn();
            ReverseColumn();
            MultipleColumns();
            ZeroIsNoOp();
            PrivatePreparation();
            DetachedEndpoints();
            LogicalIdentity();
            ValuesPreserved();
            StaleGuard();
            InvalidDisplacement();
            NullSource();
            MissingOwner();
            UnseatedOwner();
            RetainedOwner();
            MarkerOwner();
            SupplyRefusal();
            GeneratorRefusal();
            ScopeRefusal();
            BudgetDoesNotMove();
            RotationPreserved();
            RotatedBoard();
            ReportedFamilyMatrix();
            History();
            FailureRecovery();
            RepeatedRoundTrip();
        }

        internal static LabProject Centre(string definition = "resistor.metal-film", double boardAngle = 0)
        {
            var source = Native(definition);
            Board(source).SetPlacement(new Placement(0, 0, 0, boardAngle));
            var report = PlacementSearchFixture.Search(source, p =>
            {
                Board(source).WorldToLocal(p.X, p.Y, p.Z, out var x, out var y, out _);
                return Math.Abs(x) < .015 && Math.Abs(y) > .009 && Math.Abs(y) < .013 ? null : "choose interior fixture aperture";
            });
            Check(report.Found, "keyboard regression owns an interior actual native destination: " + definition);
            var insertion = NativeProjectInsertion.Prepare(source, Owner, report.Plan().Placement);
            Check(insertion.Ready, "keyboard fixture exact insertion prepares: " + definition);
            return insertion.Candidate();
        }

        private static void ExactColumn()
        {
            var source = Centre();
            source.Placements.TryGet(Owner, out var old);
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            Check(move.Owner == Owner && move.Board == Board(source).Id, "keyboard command owns explicit selected part and actual board");
            Check(move.Columns == 1 && move.Rows == 0, "ordinary right arrow is one actual column");
            Near(move.Accepted.X, old.X + .00254, "accepted right arrow cannot snap back to original x");
            Near(move.Accepted.Y, old.Y, "accepted right arrow does not drift rows");
            Check(move.ChangesDocument, "accepted column move produces a document delta");
            Check(move.Candidate().BreadboardSeats.ContainsOwner(Owner), "accepted column move keeps actual contacts");
        }

        private static void ReverseColumn()
        {
            var source = Centre();
            var forward = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0).Candidate();
            var reverse = NativeKeyboardMotion.Prepare(forward, Owner, -.00254, 0).Candidate();
            source.Placements.TryGet(Owner, out var old);
            reverse.Placements.TryGet(Owner, out var actual);
            Near(actual.X, old.X, "left after right returns exact original column");
            Near(actual.Y, old.Y, "opposite column keys do not drift row");
            SameSeats(source, reverse, Owner);
            SameNets(source, reverse, Owner);
        }

        private static void MultipleColumns()
        {
            var source = Centre();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00508, 0);
            Check(move.Columns == 2 && move.Rows == 0, "explicit two-column request remains two columns");
            source.Placements.TryGet(Owner, out var before);
            Near(move.Accepted.X - before.X, .00508, "two-column destination is exact requested distance");
        }

        private static void ZeroIsNoOp()
        {
            var source = Centre();
            source.Scope.SetHold(true);
            var move = NativeKeyboardMotion.Prepare(source, Owner, 0, 0);
            Check(!move.ChangesDocument, "zero keyboard motion creates no serialized document or history delta");
            Equal(move.Candidate(), source, "zero keyboard motion retains exact full source");
            Check(move.Columns == 0 && move.Rows == 0, "zero keyboard motion reports zero board steps");
        }

        private static void PrivatePreparation()
        {
            var source = Centre();
            string saved = source.ToJson();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            Check(source.ToJson() == saved, "keyboard preparation cannot change live pose or seats");
            Check(move.Matches(source), "keyboard preparation retains exact authoritative before guard");
            Check(LabProject.FromJson(move.Candidate().ToJson()).Ok, "keyboard candidate strictly reopens with actual contacts");
        }

        private static void DetachedEndpoints()
        {
            var move = NativeKeyboardMotion.Prepare(Centre(), Owner, .00254, 0);
            var expected = move.Candidate();
            var candidate = move.Candidate();
            candidate.Values.Remove(Owner);
            candidate.BreadboardSeats.RemoveComponent(Owner);
            Equal(move.Candidate(), expected, "keyboard candidate accessor does not alias private contacts or values");
            var original = move.Original();
            original.AmbientCelsius += 1;
            Check(!move.Matches(original), "editing detached keyboard original cannot alter private before fingerprint");
        }

        private static void LogicalIdentity()
        {
            var source = Centre();
            var candidate = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0).Candidate();
            SameNets(source, candidate, Owner);
            Check(candidate.Graph.Component(Owner).Definition == source.Graph.Component(Owner).Definition, "keyboard motion retains native definition");
            Check(candidate.Graph.Component(Owner).Reference == source.Graph.Component(Owner).Reference, "keyboard motion retains displayed owner reference");
            Check(candidate.Graph.Component(Owner).Pins.Select(p => p.Name).SequenceEqual(source.Graph.Component(Owner).Pins.Select(p => p.Name)), "keyboard motion retains terminal ordering");
        }

        private static void ValuesPreserved()
        {
            var source = Centre();
            var candidate = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0).Candidate();
            var changes = ProjectDocumentChangeInventory.Inspect(source, candidate);
            Check(changes.ChangedValueRecords.Count == 0, "keyboard movement cannot retune authored model coefficients");
            Check(!changes.LogicalGraphRecordsChanged, "keyboard movement cannot silently reconnect named wires");
            Check(changes.AddedOwners.Count == 0 && changes.RemovedOwners.Count == 0, "keyboard movement cannot replace native owner by carrier");
        }

        private static void StaleGuard()
        {
            var source = Centre();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            source.AmbientCelsius += 1;
            var workspace = new Workspace(source);
            var receipt = new ProjectDocumentPublisher().Publish(move.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale native keyboard publication");
            Check(workspace.Publications == 0, "stale keyboard command cannot overwrite later workspace input");
        }

        private static void InvalidDisplacement()
        {
            var source = Centre();
            foreach(double bad in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                Reject(() => NativeKeyboardMotion.Prepare(source, Owner, bad, 0), "keyboard command requires finite x displacement");
                Reject(() => NativeKeyboardMotion.Prepare(source, Owner, 0, bad), "keyboard command requires finite y displacement");
            }
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, 1, 0), "keyboard command refuses excessive board travel");
        }

        private static void NullSource()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => NativeKeyboardMotion.Prepare(null, Owner, .00254, 0), "keyboard command requires whole source document");
        }
        private static void MissingOwner()
        {
            Reject(() => NativeKeyboardMotion.Prepare(Centre(), Other, .00254, 0), "keyboard command cannot resurrect missing selection");
        }
        private static void UnseatedOwner()
        {
            Reject(() => NativeKeyboardMotion.Prepare(Native(), Owner, .00254, 0), "exact seated motion cannot bypass bench-drop policy");
        }
        private static void RetainedOwner()
        {
            Reject(() => NativeKeyboardMotion.Prepare(Project(Primitive()), Owner, .00254, 0), "native keyboard command cannot replace retained lead geometry");
        }
        private static void MarkerOwner()
        {
            var source = Reference(new LabProject()).After();
            Reject(() => NativeKeyboardMotion.Prepare(source, new ComponentInstanceId("reference.one"), .00254, 0), "datum uses its own single-contact motion policy");
        }

        private static void Occupied(Action<LabProject, BreadboardContactLocation> occupy, string detail)
        {
            var source = Centre();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            var beforeSeats = source.BreadboardSeats.Seats.Select(s => s.Location).ToArray();
            var destination = move.Candidate().BreadboardSeats.Seats.First(s => !beforeSeats.Contains(s.Location)).Location;
            occupy(source, destination);
            string saved = source.ToJson();
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, .00254, 0), detail + " refuses occupied exact target instead of distant snap");
            Check(source.ToJson() == saved, detail + " retains original owner and instrument contact");
        }
        private static void SupplyRefusal()
        {
            Occupied((p, hole) => p.DcSupply.Channel(1).Attach(true, hole), "supply-blocked keyboard move");
        }
        private static void GeneratorRefusal()
        {
            Occupied((p, hole) => p.Generator.Channel(1).Attach(true, hole), "generator-blocked keyboard move");
        }
        private static void ScopeRefusal()
        {
            Occupied((p, hole) => p.Scope.Channel(1).Attach(true, hole), "scope-blocked keyboard move");
        }

        private static void BudgetDoesNotMove()
        {
            var source = Centre();
            string saved = source.ToJson();
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, .00254 * 101, 0), "native keyboard step budget is enforced before adoption");
            Check(source.ToJson() == saved, "excessive native keyboard motion preserves exact current document");
        }

        private static void RotationPreserved()
        {
            var source = Centre();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            Near(move.Accepted.RotationRadians, move.Requested.RotationRadians, "keyboard motion cannot reverse polarity by rotating native body");
            Near(move.Accepted.Z, move.Requested.Z, "keyboard motion cannot silently raise or lower package");
            Check(move.Describe().Contains("Exact actual destination"), "keyboard diagnostic distinguishes exact motion from nearest search");
            Check(move.Describe().Contains("not solver"), "keyboard diagnostic does not claim accepted trajectory");
        }

        private static void RotatedBoard()
        {
            foreach(double angle in new[] {.2, .7, Math.PI / 4, Math.PI / 2})
            {
                var source = Centre(boardAngle: angle);
                var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
                Check(Math.Abs(move.Columns) + Math.Abs(move.Rows) == 1, "rotated board arrow remains one actual lattice step");
                source.Placements.TryGet(Owner, out var before);
                double distance = Math.Sqrt(Math.Pow(move.Accepted.X - before.X, 2) + Math.Pow(move.Accepted.Y - before.Y, 2));
                Near(distance, Board(source).Definition.PitchM, "rotated board arrow has exact actual physical travel");
                Check(LabProject.FromJson(move.Candidate().ToJson()).Ok, "rotated keyboard candidate preserves actual seat validation");
            }
        }

        private static void ReportedFamilyMatrix()
        {
            var templates = PartLibrary.All.Where(t => t.Definition.Value == "capacitor.ceramic.x7r"
                || t.NewValue().Potentiometer != null || t.Footprint.Style == FootprintStyle.LedRadial).ToArray();
            Check(templates.Length >= 3, "reported-family keyboard matrix includes capacitor, LED and potentiometers");
            foreach(var template in templates)
            {
                var source = Centre(template.Definition.Value);
                var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
                SameNets(source, move.Candidate(), Owner);
                Check(move.Candidate().BreadboardSeats.Seats.Count(s => s.Pin.Owner == Owner) == source.Graph.Component(Owner).Pins.Count, "reported-family exact movement retains all actual terminals");
                Check(move.Candidate().Graph.Component(Owner).Definition == template.Definition, "reported-family exact movement keeps compatible native option");
            }
        }

        private static void History()
        {
            var workspace = new Workspace(Centre());
            var before = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(before, Owner, .00254, 0);
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(move.Label, before, p => move.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "keyboard undo restores exact previous physical contacts");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, move.Candidate(), "keyboard redo restores exact requested destination");
        }

        private static void FailureRecovery()
        {
            var workspace = new Workspace(Centre());
            var before = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(before, Owner, .00254, 0);
            workspace.OnPublish = (candidate, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(call == 1) throw new InvalidOperationException("synthetic scene failure after partial adoption");
            };
            var receipt = new ProjectDocumentPublisher().Publish(move.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "keyboard failed-render document recovery");
            Equal(workspace.Current, before, "keyboard recovery restores exact original source after publisher failure");
        }

        private static void RepeatedRoundTrip()
        {
            var original = Centre();
            var current = original;
            for(int i = 0; i < 5; i++)
            {
                current = NativeKeyboardMotion.Prepare(current, Owner, .00254, 0).Candidate();
                current = NativeKeyboardMotion.Prepare(current, Owner, -.00254, 0).Candidate();
            }
            SameSeats(original, current, Owner);
            SameNets(original, current, Owner);
            original.Placements.TryGet(Owner, out var before);
            current.Placements.TryGet(Owner, out var after);
            Near(before.X, after.X, "repeated opposite keyboard movement does not accumulate snapback drift");
            Near(before.Y, after.Y, "repeated opposite keyboard movement does not accumulate transverse drift");
        }
    }
}
