using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// User-facing orientation commands for physical packages. Unlike free CAD
    /// rotation, this accepts only quarter- or half-turns and requires an exact
    /// physical re-seat. A seated quarter-turn is anchored at one real terminal;
    /// a half-turn is about the package datum and reverses the physical terminal positions where the package is polarized.
    /// No command silently detaches a package or moves it to the bench.
    /// </summary>
    public static class BreadboardPackageRotation
    {
        private const double AngleToleranceDegrees = 1e-8;

        public static ProjectPublicationPlan Prepare(LabProject source,
            ComponentInstanceId owner,double degrees,PinId selectedTerminal=default(PinId))
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            RequireUserStep(degrees);
            var component=source.Graph.Component(owner)
                ??throw new ArgumentException("Selected package no longer exists in the authoritative graph.");
            double radians=degrees*Math.PI/180.0;
            bool seated=source.BreadboardSeats.ContainsOwner(owner);

            if(source.PhysicalParts.TryGet(owner,out var retained))
            {
                if(!selectedTerminal.IsEmpty&&selectedTerminal.Owner!=owner)
                    throw new ArgumentException("Selected rotation anchor belongs to a different component.");
                LabProject candidate;
                if(seated&&Math.Abs(Math.Abs(degrees)-90.0)<AngleToleranceDegrees)
                {
                    string anchor=ResolveRetainedAnchor(source,retained,owner,selectedTerminal);
                    candidate=PhysicalRetainedMotion.RotateAroundTerminal(source,owner,anchor,radians);
                }
                else candidate=PhysicalRetainedMotion.Rotate(source,owner,radians);
                return new ProjectPublicationPlan("Board-aware retained package rotation",source,candidate);
            }

            // Single-contact markers and measurement overlays have dedicated
            // orientation contracts and no physical two-lead re-seat inventory.
            if(ReferenceMarkerPlacement.IsMarker(component)||MeasurementOverlayMotion.Supports(component))
                return PackageRotation.Exact(source,owner,degrees);

            NativeRotationPivot pivot=NativeRotationPivot.BodyCentre;
            PinId anchorPin=default(PinId);
            if(seated&&Math.Abs(Math.Abs(degrees)-90.0)<AngleToleranceDegrees)
            {
                anchorPin=ResolveNativeAnchor(source,component,owner,selectedTerminal);
                pivot=NativeRotationPivot.SelectedTerminal;
            }
            var draft=NativeRotationDraft.Prepare(source,owner,radians,pivot,anchorPin);
            return new ProjectPublicationPlan("Board-aware native package rotation",draft.Original(),draft.Candidate());
        }

        public static void RequireUserStep(double degrees)
        {
            if(!double.IsFinite(degrees)
                ||Math.Abs(Math.Abs(degrees)-90.0)>AngleToleranceDegrees
                    &&Math.Abs(Math.Abs(degrees)-180.0)>AngleToleranceDegrees)
                throw new ArgumentException("Workbench package rotation accepts only ±90° orientation changes or a 180° package half-turn. 45° free rotation is not a breadboard placement command.");
        }

        private static PinId ResolveNativeAnchor(LabProject source,ComponentInstance component,
            ComponentInstanceId owner,PinId selected)
        {
            if(!selected.IsEmpty)
            {
                if(selected.Owner!=owner||!component.Pins.Any(p=>p.Name==selected.PinName))
                    throw new ArgumentException("Selected rotation anchor is not a terminal of the selected package.");
                if(!source.BreadboardSeats.TryGet(selected,out _))
                    throw new ArgumentException("Selected rotation anchor has no actual breadboard aperture.");
                return selected;
            }
            foreach(var definition in component.Pins)
            {
                var pin=PinId.Of(owner,definition.Name);
                if(source.BreadboardSeats.TryGet(pin,out _)) return pin;
            }
            throw new ArgumentException("A board-aware quarter-turn requires at least one actual terminal contact.");
        }

        private static string ResolveRetainedAnchor(LabProject source,ProjectPhysicalPart part,
            ComponentInstanceId owner,PinId selected)
        {
            if(!selected.IsEmpty)
            {
                if(selected.Owner!=owner||!part.Pins.Contains(selected.PinName,StringComparer.Ordinal))
                    throw new ArgumentException("Selected rotation anchor is not a terminal of the retained package.");
                if(!source.BreadboardSeats.TryGet(selected,out _))
                    throw new ArgumentException("Selected rotation anchor has no actual breadboard aperture.");
                return selected.PinName;
            }
            foreach(string name in part.Pins)
                if(source.BreadboardSeats.TryGet(PinId.Of(owner,name),out _)) return name;
            throw new ArgumentException("A board-aware quarter-turn requires at least one actual terminal contact.");
        }
    }
}
