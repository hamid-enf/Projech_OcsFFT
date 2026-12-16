using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class TrackHoldVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.TrackHold??throw new ArgumentException("Actual independent track/hold package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual sample requires authoritative retained layout.");
            var package=part.Analog.Package;
            // Exterior-only policy: historical cutaway flags never expose dies,
            // capacitors or internal bond paths in the component artwork.
            return MoldedIcPackageVisual.CreateCad(package.Length,package.Width,package.Height,"TRACK / HOLD");
        }
    }
}
