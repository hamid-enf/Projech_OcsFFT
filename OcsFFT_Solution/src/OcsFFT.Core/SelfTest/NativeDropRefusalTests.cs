using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropRefusalTests
    {
        public static void Run()
        {
            UnsupportedOwner();
            DatumOwnerNotNative();
            OverlayNotNative();
            MissingOwner();
            MissingPose();
            NullSource();
            InvalidPose();
            BenchBounds();
            KnownBodyConflict();
            SupplyOccupied();
            ScopeOccupied();
            RefusedDraftCanCancel();
            UnsupportedTerminalInventory();
        }
        private static void UnsupportedOwner()
        {
            var source = Free();
            source.Graph.Component(Owner).Definition = new ComponentDefinitionId("unknown.native.package");
            Reject(() => NativeDropDraft.Prepare(source, Owner, Bench(source)), "unknown package is not allowed through native bench shortcut");
            Check(source.Graph.Component(Owner).Definition.Value == "unknown.native.package", "unsupported refusal never replaces original definition");
        }
        private static void DatumOwnerNotNative()
        {
            var source = Datum();
            Reject(() => NativeDropDraft.Prepare(source, DatumOwner, DatumTarget(source)), "single datum terminal cannot use two-terminal native drop");
            Check(source.BreadboardSeats.ContainsOwner(DatumOwner), "wrong-path refusal preserves actual voltage reference contact");
        }
        private static void OverlayNotNative()
        {
            var source = Overlay();
            Reject(() => NativeDropDraft.Prepare(source, Probe, new Placement(.1, .1, .003, 0)), "measurement overlay cannot fabricate native seating by drop");
            Check(!source.BreadboardSeats.ContainsOwner(Probe), "overlay wrong-path refusal invents no contacts");
        }
        private static void MissingOwner()
        {
            var source = Free();
            Reject(() => NativeDropDraft.Prepare(source, Other, Bench(source)), "native drop requires exact existing selection owner");
        }
        private static void MissingPose()
        {
            var source = Free();
            source.Placements.Remove(Owner);
            Reject(() => NativeDropDraft.Prepare(source, Owner, new Placement(.2, .1, .03, 0)), "native mouse-up cannot infer missing saved origin");
            Check(!source.Placements.TryGet(Owner, out _), "missing-origin refusal does not repair document silently");
        }
        private static void NullSource()
        {
            Reject(() => NativeDropDraft.Prepare(null, Owner, default(Placement)), "null native drop source");
        }
        private static void InvalidPose()
        {
            var source = Free();
            var pose = Pose(source);
            pose.X = double.NaN;
            Reject(() => NativeDropDraft.Prepare(source, Owner, pose), "NaN native drop x");
            pose = Pose(source);
            pose.RotationRadians = double.PositiveInfinity;
            Reject(() => NativeDropDraft.Prepare(source, Owner, pose), "infinite native drop heading");
        }
        private static void BenchBounds()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, new Placement(.51, .2, .03, 0));
            Is(draft, NativeDropOutcome.Refused, "out-of-workspace complete package reserve");
            Check(!draft.Prepared && !draft.ChangesDocument, "out-of-workspace body has no publishable candidate");
            Reject(() => Accept(draft, source), "out-of-workspace draft cannot be authorized as ordinary move");
            Check(draft.Detail.Length > 0 && draft.Remedy.Length > 0, "out-of-workspace review explains refusal and correction");
        }
        private static void KnownBodyConflict()
        {
            var source = Free();
            var target = Bench(source);
            source = MixedBodyFixture.AddNative(source, Other, target);
            var draft = NativeDropDraft.Prepare(source, Owner, target);
            Is(draft, NativeDropOutcome.Refused, "known free-package collision");
            Check(!draft.Prepared, "known collision cannot be mistaken for free bench acceptance");
            Check(draft.Detail.Contains(Other.Value), "known body conflict identifies actual obstacle owner");
        }
        private static void SupplyOccupied()
        {
            var source = Free();
            var target = Destination(source);
            var insertion = NativeProjectInsertion.Prepare(source, Owner, target);
            source.DcSupply.Channel(1).Attach(true, insertion.Plan.Contacts[0]);
            var draft = NativeDropDraft.Prepare(source, Owner, target);
            Is(draft, NativeDropOutcome.Refused, "supply tip blocks destination hole");
            Check(!draft.Prepared && draft.InsertionEvidence != null, "instrument refusal retains detached insertion evidence but no candidate");
            Reject(() => Accept(draft, source), "instrument-blocked target cannot become ordinary acceptance");
        }
        private static void ScopeOccupied()
        {
            var source = Free();
            var target = Destination(source);
            var insertion = NativeProjectInsertion.Prepare(source, Owner, target);
            source.Scope.Channel(1).Attach(false, insertion.Plan.Contacts[1]);
            var draft = NativeDropDraft.Prepare(source, Owner, target);
            Is(draft, NativeDropOutcome.Refused, "scope return occupies destination hole");
            Check(source.Scope.Channel(1).Ground.HasValue, "scope refusal preserves existing instrument contact");
        }
        private static void RefusedDraftCanCancel()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, new Placement(.51, .2, .03, 0));
            var cancel = draft.Authorize(source, NativeDropDecision.KeepOriginal);
            Check(!cancel.ChangesDocument, "refused but frozen review still permits explicit no-op cancellation");
            PublicationFixture.Equal(cancel.After(), source, "cancelling refused review preserves exact original document");
            Check(!draft.Prepared, "cancelling refusal does not retroactively mark destination prepared");
        }
        private static void UnsupportedTerminalInventory()
        {
            var source = Free();
            source.Graph.SetPins(Owner, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2),
                new PinDefinition("extra", PinElectricalType.Passive, 3)
            });
            Reject(() => NativeDropDraft.Prepare(source, Owner, Bench(source)), "arbitrary three-terminal resistor cannot bypass supported native inventory via free bench drop");
            Reject(() => NativeDropDraft.Prepare(source, Owner, Pose(source)), "no-travel shortcut cannot certify unsupported native inventory");
            Check(source.Graph.Component(Owner).Pins.Count == 3, "inventory refusal leaves source correction explicit rather than deleting extra terminals");
        }
    }
}
