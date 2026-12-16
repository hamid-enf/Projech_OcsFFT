using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropConsentTests
    {
        public static void Run()
        {
            IntentionalShortRequiresConsent();
            ConfirmedFrozenCandidate();
            CancelShort();
            CancelOrdinary();
            UnexpectedShortConsent();
            UndefinedDecision();
            StalePose();
            StaleInstrument();
            StaleModel();
            NullReadback();
            SourceAfterConfirmation();
            StaleCancel();
        }
        private static NativeDropDraft Short(LabProject source)
        {
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            Is(draft, NativeDropOutcome.IntentionalShuntReview, "authored intentional copper sharing");
            return draft;
        }
        private static void IntentionalShortRequiresConsent()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            Check(draft.Prepared && draft.ChangesDocument, "shunt candidate exists privately for exact review");
            Reject(() => draft.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop), "ordinary drop consent never implies deliberate short approval");
            Check(source.BreadboardSeats.Seats.Count == 0, "unconfirmed short preparation creates no authoritative contact");
            Check(draft.InsertionEvidence.ShuntsComponent, "shunt flag is backed by original insertion plan");
            Check(!draft.InsertionEvidence.ShuntApproved, "private candidate preparation cannot claim that user already confirmed the short");
            Check(!draft.InsertionEvidence.Ready, "public unapproved insertion evidence does not expose ready-for-publication short permission");
        }
        private static void ConfirmedFrozenCandidate()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            var plan = draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt);
            var next = plan.After();
            Check(next.BreadboardSeats.ContainsOwner(Owner), "explicit shunt authorization yields complete actual-contact candidate");
            Check(next.BreadboardSeats.Seats.Count == 2, "explicit short never substitutes a one-terminal pseudo component");
            Check(NativePoseGeometry.Same(Pose(next), draft.Destination.Value), "confirmed candidate is exact frozen pose shown before modal decision");
            SameNets(source, next, Owner);
        }
        private static void CancelShort()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            var cancellation = draft.Authorize(source, NativeDropDecision.KeepOriginal);
            Check(!cancellation.ChangesDocument, "declining short produces explicit no-change plan");
            PublicationFixture.Equal(cancellation.After(), source, "declining short preserves original full native document");
            Check(cancellation.BeforeFingerprint == cancellation.AfterFingerprint, "cancellation fingerprints cannot hide contact changes");
        }
        private static void CancelOrdinary()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            var cancellation = draft.Authorize(source, NativeDropDecision.KeepOriginal);
            Check(!cancellation.ChangesDocument, "cancelled bench detachment does not remove contacts");
            SameSeats(source, cancellation.After(), Owner);
            Check(cancellation.After().Breadboards.TryGetMount(Owner, out _), "cancelled bench detachment retains original mount");
        }
        private static void UnexpectedShortConsent()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Reject(() => draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "short approval cannot be reused as an ordinary bench-move decision");
            var insertion = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Reject(() => insertion.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "short approval cannot be silently reused on an independent-copper insertion");
        }
        private static void UndefinedDecision()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Reject(() => draft.Authorize(source, (NativeDropDecision)99), "unknown modal drop decision");
            Check(draft.Matches(source), "invalid decision cannot alter frozen source identity");
            Check(draft.Prepared, "invalid decision cannot corrupt prepared candidate inventory");
        }
        private static void StalePose()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            source.Placements.Set(Owner, new Placement(.3, .2, .03, .3));
            string saved = source.ToJson();
            Check(!draft.Matches(source), "pose mutation invalidates exact confirmation review");
            Reject(() => draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "modal short consent against stale body pose");
            Check(source.ToJson() == saved, "stale consent preserves newer authoritative pose");
        }
        private static void StaleInstrument()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            source.Scope.Channel(1).Attach(true, draft.Contacts[0]);
            Check(!draft.Matches(source), "new scope contact invalidates frozen short confirmation");
            Reject(() => draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "modal short consent cannot overwrite newly attached probe");
            Check(source.Scope.Channel(1).Tip.Value.Equals(draft.Contacts[0]), "stale short refusal preserves newer actual instrument contact");
        }
        private static void StaleModel()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            source.AmbientCelsius += 2;
            Reject(() => draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "ambient model edit invalidates whole-document confirmation");
            Check(!draft.Matches(source), "confirmation is tied to complete frozen document, not only selected owner's XY");
        }
        private static void NullReadback()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Reject(() => draft.Matches(null), "null confirmation readback");
            Reject(() => draft.Authorize(null, NativeDropDecision.AcceptOrdinaryDrop), "null authoritative document cannot authorize frozen candidate");
        }
        private static void SourceAfterConfirmation()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = Short(source);
            Unchanged(source, () => draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt), "explicit approval alone still cannot publish source contacts");
            Unchanged(source, () => draft.Describe(), "review text generation cannot perform short experiment");
        }
        private static void StaleCancel()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            source.AmbientCelsius += 1;
            Reject(() => draft.Authorize(source, NativeDropDecision.KeepOriginal), "stale cancellation must not return older before-document for adoption");
            Check(source.AmbientCelsius != draft.Original().AmbientCelsius, "cancel refusal preserves newer workspace metadata");
        }
    }
}
