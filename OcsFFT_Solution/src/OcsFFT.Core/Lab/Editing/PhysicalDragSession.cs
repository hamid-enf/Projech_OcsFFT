using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum PhysicalDragState
    {
        Active,
        Cancelled,
        Committed,
        Refused
    }
    /// <summary>
    /// A retained drag owns a private baseline, not the mutable selection or a live
    /// project reference. Preview cannot alter contacts or publish a solved sample.
    /// </summary>
    public sealed class PhysicalDragSession
    {
        private readonly LabProject _baseline;
        private readonly string _fingerprint;
        public ComponentInstanceId Owner { get; }
        public Placement Original { get; }
        public Placement Proposed { get; private set; }
        public PhysicalDragState State { get; private set; }
        public string Failure { get; private set; }
        public double PreviewLift { get; }
        public PhysicalDragSession(LabProject source,ComponentInstanceId owner,double previewLift=.003)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(!double.IsFinite(previewLift)||previewLift<0||previewLift>.02)
                throw new ArgumentException("Preview lift must be an explicit 0..20 mm visual offset.");
            _baseline=ProjectPhysicalEdits.Copy(source);
            Owner=owner;
            Original=PhysicalRetainedMotion.Pose(_baseline,owner);
            Proposed=Original;
            PreviewLift=previewLift;
            _fingerprint=ProjectPhysicalRun.Fingerprint(_baseline);
            State=PhysicalDragState.Active;
        }
        private void RequireActive()
        {
            if(State!=PhysicalDragState.Active)
                throw new InvalidOperationException("A completed, cancelled or refused drag cannot mutate another document.");
        }
        public Placement ProposeOffset(double dx,double dy)
        {
            RequireActive();
            if(!double.IsFinite(dx)||!double.IsFinite(dy))
                throw new ArgumentException("Finite world-plane drag offsets required.");
            var pose=new Placement(Original.X+dx,Original.Y+dy,Original.Z,Original.RotationRadians);
            PhysicalMountGeometry.RequireWorkspace(_baseline.PhysicalParts.Require(Owner),pose);
            Proposed=pose;
            return Proposed;
        }
        public Placement RenderPose()
        {
            RequireActive();
            return new Placement(Proposed.X,Proposed.Y,Proposed.Z+PreviewLift,Proposed.RotationRadians);
        }
        public IDictionary<ComponentInstanceId,Placement> PreviewPlacements()
        {
            RequireActive();
            var placements=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var component in _baseline.Graph.Components)
                if(_baseline.Placements.TryGet(component.Id,out var pose))
                    placements.Add(component.Id,pose);
            placements[Owner]=RenderPose();
            return placements;
        }
        public BreadboardSeatMap PreviewSeats()
        {
            RequireActive();
            var seats=_baseline.BreadboardSeats.Clone();
            seats.RemoveComponent(Owner);
            return seats;
        }
        public MixedBodyClearance Review()
        {
            RequireActive();
            // Acceptance uses the unlifted physical proposal, not the render pose.
            return MixedBodyClearance.Inspect(_baseline,Owner,Proposed);
        }
        public bool Matches(LabProject current)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            return string.Equals(_fingerprint,ProjectPhysicalRun.Fingerprint(current),StringComparison.Ordinal);
        }
        public LabProject OriginalSnapshot()
        {
            return ProjectPhysicalEdits.Copy(_baseline);
        }
        public void Cancel()
        {
            if(State==PhysicalDragState.Cancelled) return;
            RequireActive();
            Proposed=Original;
            State=PhysicalDragState.Cancelled;
        }
        public PhysicalMountResult Commit(LabProject current,BoardId preferredBoard)
        {
            RequireActive();
            try
            {
                if(!Matches(current))
                    throw new ArgumentException("The authoritative document changed during drag. Restart the gesture; no stale pose or contact edit was applied.");
                var result=PhysicalCarrierPlacement.Drop(_baseline,Owner,Proposed,preferredBoard);
                if(ReferenceEquals(result.Project,_baseline))
                    throw new ArgumentException(result.Notice);
                State=PhysicalDragState.Committed;
                return result;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                Failure=error.Message;
                State=PhysicalDragState.Refused;
                throw;
            }
        }
        public string Describe()
        {
            return "Retained drag "+Owner+" · "+State+"\nOriginal: "+Original+
                "\nPhysical proposal: "+Proposed+"\nPreview lift (visual only): "+
                PreviewLift.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+
                " m\nNo graph contacts, original package data or accepted run are changed by preview."+
                (Failure==null?"":"\nRefusal: "+Failure);
        }
    }
}
