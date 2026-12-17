using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class LinearPassIcVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.LinearPass??throw new ArgumentException("Actual retained LinearPass construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Accepted sample requires its authoritative run.");
            var package=part.Analog.Package;
            // Exterior-only phase. Historical cutaway flags do not expose an
            // invented die, thermal field, optical barrier or bond topology.
            // Electrical/thermal/gate observations remain numerical evidence.
            // The retained regulator construction is an explicitly inline
            // educational macro package, not an LM317/78xx DIP footprint.
            // Keep the molded exterior consistent with other generic ICs and
            // leave all terminal positions owned by the independent package record.
            return MoldedIcPackageVisual.Create(package.Length,package.Width,package.Height,model.Sign>0?"POS REGULATOR":"NEG REGULATOR");
        }
    }
}
