using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropFamilyTests
    {
        public static void Run()
        {
            Ceramic();
            ClassTwo();
            Led();
            RotaryPot();
            SlidePot();
            TrimmerPot();
            ExteriorContactAgreement();
            PotShaftPreserved();
            FamilyBenchDetachment();
        }
        private static void Family(string definition)
        {
            var source = Free(definition);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Is(draft, NativeDropOutcome.SeatOnBoard, "compatible native family drop: " + definition);
            var plan = Accept(draft, source);
            var next = plan.After();
            Check(next.Graph.Component(Owner).Definition.Value == definition, "native drop retains original family identity: " + definition);
            Check(!next.PhysicalParts.TryGet(Owner, out _), "compatible family native option never replaced by synthetic DIP: " + definition);
            Check(draft.TerminalContacts.Count == source.Graph.Component(Owner).Pins.Count, "family review retains complete named terminal inventory: " + definition);
            Check(next.BreadboardSeats.Seats.Count(s => s.Pin.Owner == Owner) == draft.TerminalContacts.Count, "authorized family candidate has exactly all reviewed actual contacts: " + definition);
            foreach(var contact in draft.TerminalContacts)
                Check(next.BreadboardSeats.TryGet(contact.Pin, out var actual) && actual.Equals(contact.ProposedHole), "family actual contact agrees with frozen named review: " + definition);
            SameNets(source, next, Owner);
            Check(LabProject.FromJson(next.ToJson()).Ok, "family drop candidate strictly reopens: " + definition);
        }
        private static void Ceramic()
        {
            Family("capacitor.ceramic.x7r");
        }
        private static void ClassTwo()
        {
            var templates = PartLibrary.All.Where(t => t.Definition.Value.StartsWith("capacitor.", StringComparison.Ordinal)
                && (t.Definition.Value.Contains("class2") || t.Definition.Value.Contains("x7r"))).ToArray();
            Check(templates.Length > 0, "reported class-two ceramic family represented in drop regression");
            foreach(var template in templates) Family(template.Definition.Value);
        }
        private static void Led()
        {
            Family("led.red.generic");
        }
        private static void RotaryPot()
        {
            Family("potentiometer.rotary.educational");
        }
        private static void SlidePot()
        {
            Family("potentiometer.slide.educational");
        }
        private static void TrimmerPot()
        {
            Family("potentiometer.trimmer.educational");
        }
        private static void ExteriorContactAgreement()
        {
            foreach(string definition in new[] {"capacitor.ceramic.x7r", "led.red.generic", "potentiometer.rotary.educational"})
            {
                var source = Free(definition);
                var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
                var next = Accept(draft, source).After();
                var component = next.Graph.Component(Owner);
                var f = PartLibrary.Resolve(component, next.Values).Footprint;
                for(int index = 0; index < component.Pins.Count; index++)
                {
                    var lead = NativeLeadGeometry.Create(component, f, Pose(next), index, next.BreadboardSeats, next.Breadboards);
                    Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "authorized family contact and external lead display agree: " + definition);
                    Check(lead.Pin == draft.TerminalContacts[index].Pin, "family lead pick identity agrees with reviewed named terminal: " + definition);
                    Check(lead.Seat.Value.Equals(draft.TerminalContacts[index].ProposedHole), "family external lead ends at authorized actual aperture: " + definition);
                }
            }
        }
        private static void PotShaftPreserved()
        {
            foreach(string definition in new[] {"potentiometer.rotary.educational", "potentiometer.slide.educational", "potentiometer.trimmer.educational"})
            {
                var source = WorkbenchPotentiometerEdit.Prepare(Free(definition), Owner, 1, true);
                Check(WorkbenchPotentiometerEdit.TryPosition(source, Owner, out var before), "family pot owns explicit fine-adjusted shaft");
                var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
                var next = Accept(draft, source).After();
                Check(WorkbenchPotentiometerEdit.TryPosition(next, Owner, out var after), "family drop preserves manual shaft model");
                Near(after, before, "native family drop cannot reset fine shaft setting");
                Check(next.Graph.Component(Owner).Pins.Count == 3, "pot family native seating never degrades to endpoint-only pair");
            }
        }
        private static void FamilyBenchDetachment()
        {
            foreach(string definition in new[] {"capacitor.ceramic.x7r", "led.red.generic", "potentiometer.rotary.educational"})
            {
                var source = Seated(definition);
                var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
                var next = Accept(draft, source).After();
                Check(!next.BreadboardSeats.ContainsOwner(Owner), "family bench drop detaches every actual native terminal: " + definition);
                Check(!next.Breadboards.TryGetMount(Owner, out _), "family bench drop detaches original mount: " + definition);
                Check(draft.OriginalContactCount == source.Graph.Component(Owner).Pins.Count, "family detachment review discloses complete original actual contact count: " + definition);
                SameNets(source, next, Owner);
            }
        }
    }
}
