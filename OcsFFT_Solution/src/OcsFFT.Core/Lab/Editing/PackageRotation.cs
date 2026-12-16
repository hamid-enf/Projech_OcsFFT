using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Shared discrete heading policy for native packages, retained constructions
    /// and measurement overlays. Electrical insertion is never approximated to
    /// make a diagonal package look seated on a rectangular hole lattice.
    /// </summary>
    public static class PackageRotation
    {
        public const double StepDegrees = 45;
        public const double StepRadians = Math.PI / 4;

        public static void RequireStep(double degrees)
        {
            if(!double.IsFinite(degrees) || Math.Abs(degrees)>360 || degrees%StepDegrees!=0)
                throw new ArgumentException("Rotation requires finite 45-degree steps within one full turn.");
        }

        public static ProjectPublicationPlan Exact(LabProject source, ComponentInstanceId owner,
            double degrees, NativeRotationPivot pivot = NativeRotationPivot.BodyCentre,
            PinId pin = default(PinId))
        {
            RequireStep(degrees);
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(source.PhysicalParts.TryGet(owner,out _))
            {
                if(pivot!=NativeRotationPivot.BodyCentre || !pin.IsEmpty)
                    throw new ArgumentException("Retained packages rotate rigidly about their body centre.");
                return new ProjectPublicationPlan("Rotate package 45-degree steps",source,
                    PhysicalRetainedMotion.Rotate(source,owner,
                        NativePoseGeometry.IsWholeTurn(degrees*Math.PI/180)?0:degrees*Math.PI/180));
            }
            if(ReferenceMarkerPlacement.IsMarker(source.Graph.Component(owner)))
            {
                if(pivot!=NativeRotationPivot.BodyCentre || !pin.IsEmpty)
                    throw new ArgumentException("Single-contact reference glyph rotates about its existing datum only.");
                return ReferenceMarkerMotion.Rotate(source,owner,degrees);
            }
            if(MeasurementOverlayMotion.Supports(source.Graph.Component(owner)))
            {
                if(pivot!=NativeRotationPivot.BodyCentre || !pin.IsEmpty)
                    throw new ArgumentException("Measurement overlays have no mechanical terminal pivot.");
                return MeasurementOverlayMotion.Rotate(source,owner,degrees*Math.PI/180);
            }
            var draft=NativeRotationDraft.Prepare(source,owner,degrees*Math.PI/180,pivot,pin);
            return new ProjectPublicationPlan(draft.Label,draft.Original(),draft.Candidate());
        }

        /// <summary>
        /// Prepares, but never applies, an explicit alternative for a seated
        /// package that cannot keep its real contacts at the requested heading.
        /// The UI must disclose the relocation and contact removal and obtain
        /// confirmation before publishing this candidate. Cancel discards it.
        /// </summary>
        public static ProjectPublicationPlan ToBench(LabProject source, ComponentInstanceId owner,
            double degrees)
        {
            RequireStep(degrees);
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(NativePoseGeometry.IsWholeTurn(degrees*Math.PI/180))
                throw new ArgumentException("A full turn does not require detachment.");
            if(!source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Only an actually seated package needs a detachment alternative.");
            if(!source.Placements.TryGet(owner,out var original))
                throw new ArgumentException("Package has no authoritative placement.");
            // Validate the original contacts before removing them. Corrupt
            // documents must be repaired, not concealed by a relocation.
            bool retained=source.PhysicalParts.TryGet(owner,out _);
            if(retained) PhysicalRetainedMotion.SeatedBoard(source,owner);
            else NativeRotationDraft.Prepare(source,owner,0);
            double heading=NativePoseGeometry.Normalize(original.RotationRadians+degrees*Math.PI/180);
            // Search an explicit, finite beside-board area. Every candidate goes
            // through existing package-specific bounds and body checks. This is
            // not a nearest-hole search or permission to synthesize a footprint.
            for(int row=0;row<9;row++)
            {
                double y=-.36+row*.08;
                for(int column=0;column<9;column++)
                {
                    double x=-.36+column*.08;
                    var pose=new Placement(x,y,.03,heading);
                    if(NativeBenchMotion.IsOverBoard(source,pose)) continue;
                    try
                    {
                        var after=retained
                            ?PhysicalRetainedMotion.DetachTo(source,owner,pose)
                            :NativeBenchMotion.Prepare(source,owner,pose);
                        if(after.BreadboardSeats.ContainsOwner(owner)
                            ||after.Breadboards.TryGetMount(owner,out _))
                            throw new InvalidOperationException("Bench rotation retained an invalid board attachment.");
                        return new ProjectPublicationPlan("Detach and rotate package on bench",source,after);
                    }
                    catch(ArgumentException)
                    {
                        // A blocked location is not a successful rotation.
                        // Continue only through the finite reviewed candidates.
                    }
                }
            }
            throw new ArgumentException("No clear supported bench position was found. Move nearby parts or boards before detaching and rotating.");
        }
    }
}
