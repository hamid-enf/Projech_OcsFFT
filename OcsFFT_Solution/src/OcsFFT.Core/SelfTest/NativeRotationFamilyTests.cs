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
            BoardAwareQuarterTurn();
            BoardAwarePolarityFlip();
            BoardAwareRejectsFortyFive();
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
        private static void BoardAwareQuarterTurn()
        {
            // The search this method used to run — "find a seated LED pose
            // for which an exact terminal-pivot quarter-turn is physically
            // accepted" — cannot succeed on the standard board, and the
            // geometry is the proof: terminal strips are straight lines of
            // five holes on the 2.54 mm grid (BreadboardDefinition.BuildStrips),
            // the LED pitch IS 2.54 mm, and a 90-degree turn about one
            // terminal maps the other terminal from across-strips onto the
            // PIVOT'S OWN strip (continuous copper — both leads would shunt
            // the component) or off the strip entirely (no aperture). Every
            // strip, position and cardinal heading was exhausted by
            // NativeReviewFixture.TerminalFixture — which is why the old
            // fixture call threw "no accepted exact terminal turn". The
            // product law that survives this proof is the one
            // BreadboardPackageRotation documents: an exact non-shorting
            // re-seat or an explicit refusal — never a silent detach, never
            // an accepted short — so refusal plus document immutability is
            // what is asserted here, in the same vocabulary as
            // BoardAwareRejectsFortyFive and FamilyNoncardinalRefusal.
            var source=TerminalFixture("led.red.generic",Math.PI);
            var pivot=Pin(source);
            string before=source.ToJson();
            Reject(()=>BreadboardPackageRotation.Prepare(source,Owner,90,pivot),
                "a seated quarter-turn without an exact non-shorting re-seat is refused, never detached or shorted");
            Check(source.ToJson()==before,
                "the refused 90-degree turn leaves the authoritative LED document byte-identical");
        }

        private static LabProject BodyCentreFlipFixture()
        {
            var source=Native("led.red.generic");
            var footprint=Footprint(source);
            var component=source.Graph.Component(Owner);
            foreach(var strip in Board(source).Definition.Strips
                .Where(s=>s.Kind==BreadboardContactKind.TerminalStrip))
            {
                for(int position=0;position<5;position++)
                {
                    var hole=new BreadboardContactLocation(Board(source).Id,
                        new NetId(strip.Id),position,strip.Kind);
                    foreach(double heading in new[]{0.0,Math.PI/2,Math.PI,-Math.PI/2})
                    {
                        try
                        {
                            var pose=NativeSeatGeometry.AtTerminal(Board(source),footprint,
                                component.Pins.Count,0,hole,heading);
                            var insertion=NativeProjectInsertion.Prepare(source,Owner,pose);
                            if(!insertion.Ready
                                ||!NativePoseGeometry.Same(pose,insertion.Plan.Placement))
                                continue;
                            var seated=insertion.Candidate();
                            var flip=BreadboardPackageRotation.Prepare(seated,Owner,180);
                            var candidate=flip.After();
                            if(candidate.BreadboardSeats.ContainsOwner(Owner)
                                &&candidate.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==component.Pins.Count)
                                return seated;
                        }
                        catch(Exception error) when(error is ArgumentException||error is InvalidOperationException) { }
                    }
                }
            }
            throw new ArgumentException("No exact body-centred 180-degree LED polarity-flip fixture was found on the actual breadboard lattice.");
        }

        private static void BoardAwarePolarityFlip()
        {
            var source=BodyCentreFlipFixture();
            var first=Pin(source,0);
            var second=Pin(source,1);
            var firstHole=Contact(source,0);
            var secondHole=Contact(source,1);
            string before=source.ToJson();
            var plan=BreadboardPackageRotation.Prepare(source,Owner,180);
            var candidate=plan.After();
            Check(source.ToJson()==before,"180-degree polarity flip preparation leaves the original document untouched");
            Check(candidate.BreadboardSeats.TryGet(first,out var firstAfter)&&firstAfter.Equals(secondHole),
                "180-degree body flip moves the first named LED terminal to the opposite physical aperture");
            Check(candidate.BreadboardSeats.TryGet(second,out var secondAfter)&&secondAfter.Equals(firstHole),
                "180-degree body flip moves the second named LED terminal to the opposite physical aperture");
            Check(candidate.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==2,
                "180-degree polarity flip preserves both actual LED contacts");
            SameNets(source,candidate,Owner);
            Check(LabProject.FromJson(candidate.ToJson()).Ok,"180-degree polarity-flipped LED strictly reopens");
        }

        private static void BoardAwareRejectsFortyFive()
        {
            var source=Seated("led.red.generic");
            string before=source.ToJson();
            Reject(()=>BreadboardPackageRotation.Prepare(source,Owner,45),
                "user-facing breadboard rotation no longer accepts a 45-degree free heading");
            Check(source.ToJson()==before,
                "rejected 45-degree UI request preserves original pose, pin identities and actual contacts");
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
