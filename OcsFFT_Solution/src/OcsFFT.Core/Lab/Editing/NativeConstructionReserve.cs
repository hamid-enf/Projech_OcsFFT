using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Dedicated reserves for construction-backed native parts. These include
    /// the declared finish and the full actuator travel, not a fallback cube.
    /// Unimplemented geometries deliberately remain unresolved.
    /// </summary>
    internal static class NativeConstructionReserve
    {
        internal static bool TryCreate(ComponentInstance component, PartValue value,
            PartFootprint footprint, Placement pose, out PhysicalBodySet bodies,
            out string reason)
        {
            bodies = null;
            reason = null;
            if(value.Potentiometer != null)
            {
                var package = PotentiometerPackage.ForDefinition(component.Definition.Value);
                package.RequireEnvelope(footprint);
                double halfLength = Math.Max(package.Length * .5,
                    package.Travel * .5 + package.ActuatorWidth * .5);
                double halfWidth = Math.Max(package.Width * .5, package.ActuatorWidth * .8);
                double bottom = -footprint.BodyHeightM * .5;
                double top = footprint.BodyHeightM * .5;
                // Native visual has finish ribs, terminal pads and a small
                // pointer slot above its declared complete actuator envelope.
                const double finish = .0006;
                var local = new ProjectPhysicalEnvelope(
                    -halfLength - finish, halfLength + finish,
                    -halfWidth - finish, halfWidth + finish,
                    bottom - finish, top + finish);
                bodies = new PhysicalBodySet(new[]
                {
                    PlanarBodyBox.FromLocal(local, pose, "native-potentiometer-full-actuator-travel")
                });
                reason = "Dedicated potentiometer fixed-body and full actuator-travel reserve, including finish allowance. The shaft fraction does not change the interaction reserve.";
                return true;
            }
            if(NativeCompoundReserve.TryCreate(component,value,footprint,pose,out bodies,out reason))
                return true;
            var layered = value.Passive?.Layered;
            if(layered == null) return false;
            var geometry = LayeredCapacitorGeometry.Create(layered, footprint);
            double x = Math.Max(footprint.BodyLengthM * .5,
                geometry.HalfLength + geometry.EdgeReserve + footprint.LeadDiameterM);
            double y = footprint.BodyWidthM * .5;
            double z = footprint.BodyHeightM * .5;
            if(layered.IsCarrier)
            {
                y = Math.Max(y, geometry.HalfWidth);
                z = Math.Max(z, Math.Abs(geometry.CarrierHeight) + layered.StackThickness * .5);
            }
            else
            {
                y = Math.Max(y, layered.StackThickness * .5);
                z = Math.Max(z, geometry.HalfWidth);
            }
            double allowance = .0003 + .05 * Math.Max(x * 2, Math.Max(y * 2, z * 2));
            var reserve = new ProjectPhysicalEnvelope(
                -x - allowance, x + allowance,
                -y - allowance, y + allowance,
                -z - allowance, z + allowance);
            bodies = new PhysicalBodySet(new[]
            {
                PlanarBodyBox.FromLocal(reserve, pose, "native-layered-capacitor-construction-and-shell")
            });
            reason = "Dedicated validated layer-stack, collector-edge and declared enclosure reserve with finish allowance. Layer coordinates are not rescaled to fit an invented footprint.";
            return true;
        }
    }
}
