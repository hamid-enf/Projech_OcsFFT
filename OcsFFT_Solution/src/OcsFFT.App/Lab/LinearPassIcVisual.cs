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
            return MoldedIcPackageVisual.CreateCad(package.Length,package.Width,package.Height,model.Sign>0?"POS REGULATOR":"NEG REGULATOR");
        }
    }
}
