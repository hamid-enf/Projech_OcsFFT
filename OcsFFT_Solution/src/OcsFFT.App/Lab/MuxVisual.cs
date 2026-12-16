using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class MuxVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Multiplexer??throw new ArgumentException("Actual independent gate-charge multiplexer required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual retained mux display needs authoritative run.");
            var package=part.Analog.Package;
            // Exterior-only policy: historical cutaway flags never expose dies,
            // capacitors or internal bond paths in the component artwork.
            return MoldedIcPackageVisual.CreateCad(package.Length,package.Width,package.Height,"ANALOG MUX");
        }
    }
}
