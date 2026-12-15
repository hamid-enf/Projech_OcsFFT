using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Interaction bounds, not device validity or electrical ratings.</summary>
    public sealed class PhysicalMountSearchLimits
    {
        public double MaximumPlanarSnap { get; }
        public double MaximumAngleChange { get; }
        public bool CheckRetainedBodies { get; }
        public int AnchorPairBudget { get; }
        public static PhysicalMountSearchLimits Discovery { get; }=
            new PhysicalMountSearchLimits(1,Math.PI,true);
        public PhysicalMountSearchLimits(double maximumPlanarSnap,double maximumAngleChange,
            bool checkRetainedBodies=true,int anchorPairBudget=250000)
        {
            if(!double.IsFinite(maximumPlanarSnap)||maximumPlanarSnap<0||maximumPlanarSnap>1)
                throw new ArgumentException("Planar snap bound must be a finite 0..1 metre interaction distance.");
            if(!double.IsFinite(maximumAngleChange)||maximumAngleChange<0||maximumAngleChange>Math.PI)
                throw new ArgumentException("Angle-change bound must be a finite 0..pi radians.");
            if(anchorPairBudget<1||anchorPairBudget>5000000)
                throw new ArgumentException("Explicit anchor-pair work budget must be 1..5000000.");
            AnchorPairBudget=anchorPairBudget;
            MaximumPlanarSnap=maximumPlanarSnap;
            MaximumAngleChange=maximumAngleChange;
            CheckRetainedBodies=checkRetainedBodies;
        }
        public static PhysicalMountSearchLimits Pointer(BreadboardInstance board)
        {
            if(board==null) throw new ArgumentNullException(nameof(board));
            return new PhysicalMountSearchLimits(Math.Min(1,board.Definition.PitchM*.8),1e-6,true);
        }
        public bool Accepts(Placement previous,Placement proposed)
        {
            double distance=PhysicalMountGeometry.PlanarDistance(previous,proposed);
            double angle=Math.Abs(PhysicalMountGeometry.AngleDifference(proposed.RotationRadians,previous.RotationRadians));
            return distance<=MaximumPlanarSnap+1e-10&&angle<=MaximumAngleChange+1e-10;
        }
        public string Scope => "Candidate bounds apply before result truncation. Planar snap excludes deliberate insertion-height adjustment; angle bounds forbid a hidden pin-order reversal. Discovery is bounded and not a global packing proof.";
    }
}
