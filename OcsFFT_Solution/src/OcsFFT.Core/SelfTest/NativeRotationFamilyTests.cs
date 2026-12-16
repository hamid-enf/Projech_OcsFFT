using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationFamilyTests
    {
        public static void Run()
        {
            CeramicFree();
            ClassTwoFree();
            LedFree();
            RotaryFree();
            SlideFree();
            TrimmerFree();
            CeramicNativeSeat();
            LedNativeSeat();
            RotaryNativeSeat();
            AllFamilyCentreNoOps();
            TerminalTurnHalf();
            FamilyNoncardinalRefusal();
        }
        private static void FreeFamily(string definition)
        {
            var source = Native(definition);
            var old = Pose(source);
            var component = source.Graph.Component(Owner);
            string original = source.ToJson();
            var draft = NativeRotationDraft.Prepare(source, Owner, Math.PI / 2);
            var next = draft.Candidate();
            Check(next.Graph.Component(Owner).Definition.Value == definition, "family rotation preserves original compatible native definition: " + definition);
            Check(!next.PhysicalParts.TryGet(Owner, out _), "family native rotation never fabricates retained adapter: " + definition);
            Check(!next.BreadboardSeats.ContainsOwner(Owner), "free family rotation never fabricates actual contacts: " + definition);
            Check(next.Graph.Component(Owner).Pins.Count == component.Pins.Count, "family rotation retains full declared terminal count: " + definition);
            Near(draft.Accepted.X, old.X, "free family centre turn exact x: " + definition);
            Near(draft.Accepted.Y, old.Y, "free family centre turn exact y: " + definition);
            Near(draft.Accepted.Z, old.Z, "free family centre turn exact z: " + definition);
            Check(source.ToJson() == original, "family preparation never mutates live source: " + definition);
            SameNets(source, next, Owner);
            var reverse = NativeRotationDraft.Prepare(next, Owner, -Math.PI / 2).Candidate();
            Check(NativePoseGeometry.Same(old, Pose(reverse)), "family inverse turn restores original rigid pose: " + definition);
        }
        private static void CeramicFree()
        {
            FreeFamily("capacitor.ceramic.x7r");
        }
        private static void ClassTwoFree()
        {
            var templates = PartLibrary.All.Where(t => t.Definition.Value.StartsWith("capacitor.", StringComparison.Ordinal)
                && (t.Definition.Value.Contains("class2") || t.Definition.Value.Contains("x7r"))).ToArray();
            Check(templates.Length > 0, "reported ceramic class-two family exists in native library");
            foreach(var template in templates) FreeFamily(template.Definition.Value);
        }
        private static void LedFree()
        {
            FreeFamily("led.red.generic");
        }
        private static void RotaryFree()
        {
            FreeFamily("potentiometer.rotary.educational");
        }
        private static void SlideFree()
        {
            FreeFamily("potentiometer.slide.educational");
        }
        private static void TrimmerFree()
        {
            FreeFamily("potentiometer.trimmer.educational");
        }
        private static void NativeSeatFamily(string definition)
        {
            var source = Seated(definition);
            var review = Review(source);
            Check(review.ReadyForPreparation, "family compatible native seating remains accepted: " + definition);
            Check(review.Terminals.Count == source.Graph.Component(Owner).Pins.Count, "family diagnostic includes every native lead: " + definition);
            Check(review.Terminals.All(t => t.Hole.HasValue), "family actual apertures retained: " + definition);
            Check(!review.Has(NativePoseProblem.UnsupportedPackage), "family no-adapter option not mislabeled unsupported: " + definition);
            Check(!source.PhysicalParts.TryGet(Owner, out _), "compatible native family does not need synthetic carrier: " + definition);
            for(int index = 0; index < review.Terminals.Count; index++)
            {
                var lead = Lead(source, index: index);
                Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "family external lead terminates in its actual aperture: " + definition);
                Check(lead.Pin == review.Terminals[index].Pin, "diagnostic and exterior terminal identity agree: " + definition);
                Check(lead.Seat.Value.Equals(review.Terminals[index].Hole.Value), "diagnostic and exterior actual aperture agree: " + definition);
            }
        }
        private static void CeramicNativeSeat()
        {
            NativeSeatFamily("capacitor.ceramic.x7r");
        }
        private static void LedNativeSeat()
        {
            NativeSeatFamily("led.red.generic");
        }
        private static void RotaryNativeSeat()
        {
            NativeSeatFamily("potentiometer.rotary.educational");
        }
        private static void AllFamilyCentreNoOps()
        {
            foreach(string definition in new[] {"capacitor.ceramic.x7r", "led.red.generic", "potentiometer.rotary.educational", "potentiometer.slide.educational", "potentiometer.trimmer.educational"})
            {
                var source = Seated(definition);
                var zero = NativeRotationDraft.Prepare(source, Owner, 0);
                Check(!zero.ChangesDocument, "seated family no-op preserves exact physical document: " + definition);
                Equal(zero.Candidate(), source, "seated family zero turn preserves all configured data: " + definition);
                SameSeats(source, zero.Candidate(), Owner);
                SameNets(source, zero.Candidate(), Owner);
            }
        }
        private static void TerminalTurnHalf()
        {
            var source = TerminalFixture("led.red.generic", Math.PI);
            var pivot = Pin(source);
            var original = Contact(source);
            var draft = NativeRotationDraft.Prepare(source, Owner, Math.PI, NativeRotationPivot.SelectedTerminal, pivot);
            var next = draft.Candidate();
            Check(next.BreadboardSeats.TryGet(pivot, out var actual) && original.Equals(actual), "accepted LED terminal-pivot half-turn keeps selected lead in original actual hole");
            Check(draft.WasSeated, "LED half-turn remains explicit actual seating operation");
            Check(draft.Board == Board(source).Id, "LED pivot turn retains original board");
            Check(next.Graph.Component(Owner).Pins.Count == 2, "LED pivot turn does not add adapter pins");
            SameNets(source, next, Owner);
            Check(NativePoseGeometry.Same(draft.Requested, draft.Accepted), "LED pivot half-turn cannot adopt nearby centre instead");
        }
        private static void FamilyNoncardinalRefusal()
        {
            foreach(string definition in new[] {"capacitor.ceramic.x7r", "led.red.generic", "potentiometer.rotary.educational"})
            {
                var source = Seated(definition);
                string saved = source.ToJson();
                Reject(() => NativeRotationDraft.Prepare(source, Owner, .19), "family noncardinal seated turn refuses instead of snapback: " + definition);
                Check(source.ToJson() == saved, "family refused turn retains original seats and external body pose: " + definition);
                var requested = Pose(source);
                requested.RotationRadians += .19;
                var review = Review(source, requested);
                Check(!review.ReadyForPreparation, "family rejected angle is not misreported ready: " + definition);
                Check(review.Findings.Any(f => f.Blocks), "family rotation refusal has typed explanatory evidence: " + definition);
            }
        }
    }
}
