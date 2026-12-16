using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeDragState
    {
        Active,
        Cancelled,
        Prepared,
        Refused
    }

    /// <summary>
    /// Native drag owns an immutable baseline just like retained drag. Pointer
    /// previews cannot mutate live placements, and a delayed mouse-up cannot
    /// seat a replaced component into a document changed by another control.
    /// </summary>
    public sealed class NativeDragSession
    {
        private readonly LabProject _baseline;
        private readonly string _encoded;
        public ComponentInstanceId Owner { get; }
        public Placement Original { get; }
        public Placement Proposed { get; private set; }
        public double PreviewLift { get; }
        public NativeDragState State { get; private set; }
        public string Failure { get; private set; }

        public NativeDragSession(LabProject source, ComponentInstanceId owner,
            double previewLift = .003)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(!double.IsFinite(previewLift) || previewLift < 0 || previewLift > .02)
                throw new ArgumentOutOfRangeException(nameof(previewLift));
            _baseline = ProjectPhysicalEdits.Copy(source);
            if(_baseline.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained construction requires a retained drag session.");
            var component = _baseline.Graph.Component(owner);
            if(component == null || PartLibrary.Resolve(component, _baseline.Values)?.Footprint == null)
                throw new ArgumentException("A native drag requires an existing supported library footprint.");
            if(!_baseline.Placements.TryGet(owner, out var original))
                throw new ArgumentException("Native drag requires an authoritative original placement.");
            Original = original;
            Proposed = original;
            Owner = owner;
            PreviewLift = previewLift;
            _encoded = ProjectPublicationPlan.Encode(_baseline);
            State = NativeDragState.Active;
        }

        private void RequireActive()
        {
            if(State != NativeDragState.Active)
                throw new InvalidOperationException("A completed native gesture cannot edit another workspace.");
        }

        public Placement ProposeOffset(double dx, double dy)
        {
            RequireActive();
            if(!double.IsFinite(dx) || !double.IsFinite(dy))
                throw new ArgumentException("Finite pointer-plane offsets required.");
            var proposed = new Placement(Original.X + dx, Original.Y + dy,
                Original.Z, Original.RotationRadians);
            // Physical pose never includes the temporary visual hover offset.
            Proposed = proposed;
            return proposed;
        }

        public Placement RenderPose()
        {
            RequireActive();
            return new Placement(Proposed.X, Proposed.Y,
                Proposed.Z + PreviewLift, Proposed.RotationRadians);
        }

        private Dictionary<ComponentInstanceId, Placement> Placements()
        {
            var result = new Dictionary<ComponentInstanceId, Placement>();
            foreach(var id in _baseline.Placements.Ids)
                if(_baseline.Placements.TryGet(id, out var pose)) result.Add(id, pose);
            return result;
        }

        public IDictionary<ComponentInstanceId, Placement> PreviewPlacements()
        {
            RequireActive();
            var result = Placements();
            result[Owner] = RenderPose();
            return result;
        }

        public BreadboardSeatMap PreviewSeats()
        {
            RequireActive();
            var result = _baseline.BreadboardSeats.Clone();
            result.RemoveComponent(Owner);
            return result;
        }

        public EditResult Review(out BreadboardInsertionPlan plan)
        {
            RequireActive();
            return BreadboardInsertion.Plan(_baseline.Graph, Placements(),
                _baseline.Breadboards, _baseline.BreadboardSeats, Owner, Proposed,
                out plan, _baseline.DcSupply, _baseline.Generator,
                _baseline.Scope, _baseline.Values);
        }

        public bool Matches(LabProject current)
        {
            if(current == null) throw new ArgumentNullException(nameof(current));
            try { return string.Equals(_encoded, ProjectPublicationPlan.Encode(current), StringComparison.Ordinal); }
            catch(ArgumentException) { return false; }
        }

        public LabProject OriginalSnapshot()
        {
            return ProjectPhysicalEdits.Copy(_baseline);
        }

        public NativeProjectInsertion Prepare(LabProject current, bool allowShunt)
        {
            RequireActive();
            try
            {
                if(!Matches(current))
                    throw new ArgumentException("Workspace changed during native drag. Restart the gesture; original contacts were not replaced.");
                var prepared = NativeProjectInsertion.Prepare(_baseline, Owner, Proposed, allowShunt);
                if(!prepared.Ready)
                {
                    Failure = prepared.Result.Detail;
                    State = NativeDragState.Refused;
                    return prepared;
                }
                State = NativeDragState.Prepared;
                return prepared;
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                Failure = error.Message;
                State = NativeDragState.Refused;
                throw;
            }
        }

        public NativeDropDraft ReviewDrop(LabProject authoritative)
        {
            RequireActive();
            if(!Matches(authoritative))
                throw new ArgumentException("Workspace changed before mouse-up review; restart native drag.");
            return NativeDropDraft.Prepare(_baseline, Owner, Proposed);
        }

        public ProjectPublicationPlan CompleteDrop(NativeDropDraft draft, LabProject authoritative,
            NativeDropDecision decision)
        {
            RequireActive();
            try
            {
                if(draft == null) throw new ArgumentNullException(nameof(draft));
                if(draft.Owner != Owner || !NativePoseGeometry.Same(draft.Proposed, Proposed)
                    || !draft.Matches(_baseline))
                    throw new ArgumentException("Drop review does not belong to this gesture and exact pointer proposal.");
                if(!Matches(authoritative))
                    throw new ArgumentException("Workspace changed during drop confirmation; original gesture cannot overwrite newer edits.");
                var plan = draft.Authorize(authoritative, decision);
                State = decision == NativeDropDecision.KeepOriginal ? NativeDragState.Cancelled : NativeDragState.Prepared;
                return plan;
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                Failure = error.Message;
                State = NativeDragState.Refused;
                throw;
            }
        }

        public void Cancel()
        {
            if(State == NativeDragState.Cancelled) return;
            RequireActive();
            Proposed = Original;
            State = NativeDragState.Cancelled;
        }
    }
}
