using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class RetainedPassiveConstructionVisual
    {
        public static Model3DGroup Create(PartValue value, PartFootprint footprint,
            bool cutaway, double? kelvin = null, string definition = null)
        {
            if(value?.Passive == null || footprint == null)
                throw new ArgumentException("Actual retained passive and independent physical footprint required.");
            // Keep the signature for existing inspection callers, but do not
            // expose internals from a remembered cutaway flag in this phase.
            // Temperature is numerical evidence, not cosmetic swelling or a
            // claim that the enclosure has become transparent when hot.
            var group = PackageExteriorVisual.Create(footprint, definition);
            var silver = PackageExteriorVisual.Material(Color.FromRgb(178, 190, 201));
            foreach(int sign in new[] {-1, 1})
            {
                Point3D anchor;
                if(footprint.AxialLeads)
                    anchor = new Point3D(sign * footprint.BodyLengthM * .5, 0, 0);
                else
                    anchor = new Point3D(sign * Math.Min(footprint.BodyLengthM * .35,
                        footprint.PinPitchM * .5), 0, -footprint.BodyHeightM * .5);
                var end = new Point3D(sign * footprint.PinPitchM * .5, 0, 0);
                if((end - anchor).Length > 1e-12)
                    PhysicalAssemblyVisual.AddRod(group, anchor, end, footprint.LeadDiameterM * .5, silver);
            }
            return group;
        }
    }
}
