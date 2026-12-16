using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropContactTests
    {
        public static void Run()
        {
            OriginalOrder();
            InteriorLead();
            NativeNoOpOrder();
            OriginalApertures();
            NewApertures();
            EffectiveCopper();
            FrozenCollections();
            ContactText();
            PartialOriginalRefused();
            ForeignOriginalPin();
            DuplicateApertureRefused();
            CompleteDeclaredCount();
        }
        private static void OriginalOrder()
        {
            var source = Free("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var component = source.Graph.Component(Owner);
            Check(draft.TerminalContacts.Count == component.Pins.Count, "drop review includes all declared pot terminals");
            for(int index = 0; index < component.Pins.Count; index++)
            {
                var c = draft.TerminalContacts[index];
                Check(c.Index == index, "drop terminal inventory retains original index");
                Check(c.Pin == PinId.Of(Owner, component.Pins[index].Name), "drop terminal inventory retains named original order");
                Check(c.ProposedHole.Equals(draft.Contacts[index]), "named terminal evidence matches frozen insertion plan order");
            }
        }
        private static void InteriorLead()
        {
            var source = Free("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Check(draft.TerminalContacts.Count == 3, "pot target is not reduced to an endpoint pair");
            var middle = draft.TerminalContacts[1];
            Check(middle.Pin == Pin(source, 1), "wiper contact has exact original named terminal");
            Check(!middle.ProposedHole.Equals(draft.Contacts[0]) && !middle.ProposedHole.Equals(draft.Contacts[2]), "interior wiper owns a distinct actual aperture");
            Check(!middle.OriginalHole.HasValue, "unseated pot wiper has no invented original physical contact");
        }
        private static void NativeNoOpOrder()
        {
            var source = Seated("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Pose(source));
            for(int index = 0; index < 3; index++)
            {
                Check(draft.TerminalContacts[index].Pin == Pin(source, index), "no-op contact order follows declaration, not seat-map lexical sorting");
                Check(draft.TerminalContacts[index].OriginalHole.Value.Equals(Contact(source, Owner, index)), "no-op original named aperture preserved");
                Check(draft.TerminalContacts[index].RetainsOriginalAperture, "no-op explicitly records unchanged aperture for each terminal");
            }
        }
        private static void OriginalApertures()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Next(source));
            foreach(var contact in draft.TerminalContacts)
            {
                Check(source.BreadboardSeats.TryGet(contact.Pin, out var old), "reseat evidence terminal existed in original map");
                Check(contact.OriginalHole.HasValue && contact.OriginalHole.Value.Equals(old), "reseat evidence stores original exact aperture");
                Check(!contact.RetainsOriginalAperture, "one-column reseat honestly reports aperture changes");
            }
        }
        private static void NewApertures()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var candidate = Accept(draft, source).After();
            foreach(var contact in draft.TerminalContacts)
                Check(candidate.BreadboardSeats.TryGet(contact.Pin, out var hole) && hole.Equals(contact.ProposedHole), "frozen proposed named aperture agrees with authorized complete candidate");
            Check(draft.TerminalContacts.All(c => !c.OriginalHole.HasValue), "new native insertion cannot claim prior actual seating history");
        }
        private static void EffectiveCopper()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            Check(draft.TerminalContacts.Select(c => c.EffectiveCopper).Distinct().Count() == 1, "shunt evidence freezes common effective copper rather than visual hole names");
            foreach(var contact in draft.TerminalContacts)
                Check(contact.EffectiveCopper == Board(source).ElectricalProfile.EffectiveStripId(contact.ProposedHole), "frozen copper identity comes from original selected board electrical profile");
        }
        private static void FrozenCollections()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Check(!(draft.Contacts is BreadboardContactLocation[]), "public proposed contacts do not expose mutable backing array");
            Check(!(draft.TerminalContacts is NativeDropContact[]), "public named contact evidence does not expose mutable backing array");
            string text = draft.Describe();
            source.Placements.Set(Owner, Bench(source));
            source.BreadboardSeats.RemoveComponent(Owner);
            Check(draft.Describe() == text, "later source edits cannot change frozen contact evidence text");
        }
        private static void ContactText()
        {
            var source = Free("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            string text = draft.Describe(64);
            foreach(var contact in draft.TerminalContacts)
            {
                Check(text.Contains(contact.Pin.Value), "consent text identifies each proposed named terminal");
                Check(text.Contains(contact.ProposedHole.ToString()), "consent text identifies actual proposed aperture");
                Check(text.Contains(contact.EffectiveCopper.Value), "consent text identifies effective copper strip");
            }
        }
        private static void PartialOriginalRefused()
        {
            var source = DropFixture.Seated();
            var first = source.BreadboardSeats.Seats.First(s => s.Pin.Owner == Owner);
            source.BreadboardSeats.RemoveComponent(Owner);
            source.BreadboardSeats.Seat(first.Pin, first.Location);
            Reject(() => NativeDropDraft.Prepare(source, Owner, Bench(source)), "partial original native seat pattern cannot become complete drop evidence by guessing");
            Check(source.BreadboardSeats.Seats.Count == 1, "partial-seat refusal leaves explicit source state untouched");
        }
        private static void ForeignOriginalPin()
        {
            var source = DropFixture.Seated();
            var old = Contact(source, Owner);
            source.BreadboardSeats.RemoveComponent(Owner);
            source.BreadboardSeats.Seat(PinId.Of(Owner, "invented"), old);
            Reject(() => NativeDropDraft.Prepare(source, Owner, Bench(source)), "unknown original terminal cannot masquerade as package seating evidence");
        }
        private static void DuplicateApertureRefused()
        {
            var source = DropFixture.Seated();
            source.BreadboardSeats.Seat(Pin(source, 1), Contact(source, Owner));
            Reject(() => NativeDropDraft.Prepare(source, Owner, Pose(source)), "invalid duplicate actual aperture is refused before no-op consent");
        }
        private static void CompleteDeclaredCount()
        {
            foreach(string definition in new[] {"resistor.metal-film", "capacitor.ceramic.x7r", "led.red.generic", "potentiometer.slide.educational"})
            {
                var source = Free(definition);
                var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
                Check(draft.Contacts.Count == source.Graph.Component(Owner).Pins.Count, "frozen contact inventory is complete for native family: " + definition);
                Check(draft.TerminalContacts.Select(c => c.Pin).Distinct().Count() == draft.Contacts.Count, "frozen terminal identities are distinct: " + definition);
            }
        }
    }
}
