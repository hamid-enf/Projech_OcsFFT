using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeDropOutcome
    {
        Refused,
        FreeBench,
        SeatOnBoard,
        IntentionalShuntReview,
        NoChange
    }
    public enum NativeDropDecision
    {
        KeepOriginal,
        AcceptOrdinaryDrop,
        ConfirmIntentionalShunt
    }
    /// <summary>
    /// One frozen mouse-up proposal, including the exact candidate that a modal
    /// confirmation describes. Reopening a dialog never reruns nearest-fit search.
    /// Preparation is not authorization and authorization is not publication.
    /// </summary>
    public sealed class NativeDropDraft
    {
        private readonly LabProject _original;
        private readonly ProjectPublicationPlan _publication;
        private readonly string _encoded;
        public ComponentInstanceId Owner { get; }
        public Placement Proposed { get; }
        public Placement? Destination { get; }
        public BoardId Board { get; }
        public NativeDropOutcome Outcome { get; }
        public IReadOnlyList<BreadboardContactLocation> Contacts { get; }
        public IReadOnlyList<NativeDropContact> TerminalContacts { get; }
        public int OriginalContactCount { get; }
        public string Detail { get; }
        public string Remedy { get; }
        public NativeInsertionEvidence InsertionEvidence { get; }
        public bool Prepared => _publication != null;
        public bool RequiresShuntConfirmation => Outcome == NativeDropOutcome.IntentionalShuntReview;
        public bool ChangesDocument => _publication != null && _publication.ChangesDocument;
        private NativeDropDraft(LabProject source, ComponentInstanceId owner, Placement proposed)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            PhysicalMountGeometry.RequirePose(proposed);
            _original = ProjectPhysicalEdits.Copy(source);
            _encoded = ProjectPublicationPlan.Encode(_original);
            Owner = owner;
            Proposed = proposed;
            Contacts = Array.AsReadOnly(Array.Empty<BreadboardContactLocation>());
            var component = _original.Graph.Component(owner)
                ?? throw new ArgumentException("Native drop owner no longer exists.");
            if(_original.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained original packages require retained drop preparation.");
            if(ReferenceMarkerPlacement.IsMarker(component))
                throw new ArgumentException("Voltage datum drops require their single-contact path.");
            if(MeasurementOverlayMotion.Supports(component))
                throw new ArgumentException("Measurement glyph drops do not create native package contacts.");
            if(PartLibrary.Resolve(component, _original.Values)?.Footprint == null)
                throw new ArgumentException("Unsupported native package; no overlay or generic body is substituted.");
            int count = component.Pins.Count;
            bool supported = count == 2
                || count == 3 && PotentiometerModel.Supports(component.Definition.Value)
                || count == 4 && RgbLedModel.IsDefinition(component.Definition.Value)
                || count >= 2 && count <= 64 && MagneticAssemblyModel.IsDefinition(component.Definition.Value);
            if(!supported || count > 64)
                throw new ArgumentException("Native drop requires a complete explicitly supported terminal inventory, even for a bench move or no-op.");
            if(!_original.Placements.TryGet(owner, out var originalPose))
                throw new ArgumentException("Native drop requires original authoritative placement.");
            var originalContacts = NativeDropContact.OriginalContacts(_original, owner);
            OriginalContactCount = originalContacts.Count;
            TerminalContacts = NativeDropContact.Freeze(_original, owner, Array.Empty<BreadboardContactLocation>());
            // A click/no-travel release is a true no-op. Do not re-plan or detach
            // seats just because mouse-up arrived over the original body.
            if(NativePoseGeometry.Same(originalPose, proposed))
            {
                Outcome = NativeDropOutcome.NoChange;
                Contacts = Array.AsReadOnly(originalContacts.ToArray());
                TerminalContacts = NativeDropContact.Freeze(_original, owner, Contacts);
                var originalBoards = originalContacts.Select(h => h.BoardId).Distinct().ToArray();
                if(originalBoards.Length == 1) Board = originalBoards[0];
                Destination = originalPose;
                Detail = "Release did not change the native pose; original contacts and redo retained.";
                Remedy = "";
                _publication = new ProjectPublicationPlan("Native drop no change", _original, _original);
                return;
            }
            if(!NativeBenchMotion.IsOverBoard(_original, proposed))
            {
                try
                {
                    var candidate = NativeBenchMotion.Prepare(_original, owner, proposed);
                    Outcome = NativeDropOutcome.FreeBench;
                    Destination = proposed;
                    Detail = "Move onto bench; detach only selected owner's actual seats and mount. Named wire nets remain unchanged.";
                    Remedy = "";
                    _publication = new ProjectPublicationPlan("Move native package onto bench", _original, candidate);
                }
                catch(ArgumentException error)
                {
                    Outcome = NativeDropOutcome.Refused;
                    Detail = error.Message;
                    Remedy = "Choose a clear supported bench location; original document has not changed.";
                }
                return;
            }
            // This privately prepares a deliberate shunt too, but a complete
            // candidate cannot escape until Authorize receives its exact consent.
            var insertion = NativeProjectInsertion.Prepare(_original, owner, proposed);
            // Public evidence describes the unapproved review. A private second
            // preparation must not masquerade as the user's short confirmation.
            InsertionEvidence = insertion.Evidence;
            if(!insertion.Ready && insertion.Plan?.ShuntsComponent == true)
                insertion = NativeProjectInsertion.Prepare(_original, owner, proposed, true);
            var plan = insertion.Plan;
            if(plan != null)
            {
                Board = plan.Board;
                Destination = plan.Placement;
                Contacts = new ReadOnlyCollection<BreadboardContactLocation>(plan.Contacts.ToArray());
                TerminalContacts = NativeDropContact.Freeze(_original, owner, Contacts);
            }
            if(!insertion.Ready)
            {
                Outcome = NativeDropOutcome.Refused;
                Detail = insertion.Result.Detail;
                Remedy = insertion.Result.Remedy;
                return;
            }
            Outcome = plan.ShuntsComponent ? NativeDropOutcome.IntentionalShuntReview : NativeDropOutcome.SeatOnBoard;
            Detail = plan.ShuntsComponent
                ? "Complete physical drop would put two or more terminals on shared continuous copper. Explicit intentional-short confirmation required."
                : "Complete native drop fits its actual destination apertures and known body checks.";
            Remedy = plan.ShuntsComponent ? "Confirm only this frozen deliberate short experiment, or keep the original document." : "";
            _publication = insertion.Publication("Drop native package onto board");
        }
        public static NativeDropDraft Prepare(LabProject source, ComponentInstanceId owner, Placement proposed)
        {
            return new NativeDropDraft(source, owner, proposed);
        }
        public LabProject Original() => ProjectPhysicalEdits.Copy(_original);
        public bool Matches(LabProject authoritative)
        {
            if(authoritative == null) throw new ArgumentNullException(nameof(authoritative));
            try { return string.Equals(_encoded, ProjectPublicationPlan.Encode(authoritative), StringComparison.Ordinal); }
            catch(ArgumentException) { return false; }
        }
        public ProjectPublicationPlan Authorize(LabProject authoritative, NativeDropDecision decision)
        {
            if(!Enum.IsDefined(typeof(NativeDropDecision), decision))
                throw new ArgumentException("Explicit supported native drop decision required.");
            if(!Matches(authoritative))
                throw new ArgumentException("Workspace changed after drop review. Confirmation is stale; restart from the current document.");
            if(decision == NativeDropDecision.KeepOriginal)
                return new ProjectPublicationPlan("Cancel native drop", _original, _original);
            if(!Prepared)
                throw new ArgumentException("No complete native drop candidate: " + Detail + " " + Remedy);
            if(RequiresShuntConfirmation && decision != NativeDropDecision.ConfirmIntentionalShunt)
                throw new ArgumentException("This frozen drop requires explicit intentional-shunt confirmation.");
            if(!RequiresShuntConfirmation && decision == NativeDropDecision.ConfirmIntentionalShunt)
                throw new ArgumentException("Short-circuit approval does not match this ordinary drop review.");
            return new ProjectPublicationPlan(_publication.Label, _publication.Before(), _publication.After());
        }
        public string Describe(int maximumContacts = 8)
        {
            if(maximumContacts < 1 || maximumContacts > 64)
                throw new ArgumentOutOfRangeException(nameof(maximumContacts));
            var text = new StringBuilder();
            text.Append("Native drop ").Append(Owner).Append(": ").Append(Outcome).Append(". ")
                .Append(Detail).Append(' ').Append(Remedy)
                .Append("\nDestination board: ").Append(Board.IsEmpty ? "none" : Board.Value)
                .Append("; proposed terminal inventory: ").Append(Contacts.Count)
                .Append("; original actual contacts: ").Append(OriginalContactCount).Append('.');
            foreach(var contact in TerminalContacts.Take(maximumContacts))
                text.Append("\n").Append(contact.Pin).Append(" -> ").Append(contact.ProposedHole)
                    .Append("; effective copper ").Append(contact.EffectiveCopper)
                    .Append(contact.RetainsOriginalAperture ? "; retains original aperture" : "; changes aperture");
            if(TerminalContacts.Count > maximumContacts)
                text.Append("\nAdditional terminal evidence omitted from this summary; the frozen complete candidate is unchanged.");
            text.Append("\nPreparation and confirmation never mutate the authoritative document. Verified publication is still required.");
            return text.ToString();
        }
    }
}
