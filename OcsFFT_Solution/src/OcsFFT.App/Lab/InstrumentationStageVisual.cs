using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class InstrumentationStageVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var construction=part?.Analog??throw new ArgumentException("Independent actual analog instrumentation construction required.");
            var model=construction.Instrumentation??throw new ArgumentException("Actual three-stage law required, not an unrelated IC with the same external body.");
            var package=construction.Package;
            // Exterior-only policy: historical cutaway flags never expose dies,
            // capacitors or internal bond paths in the component artwork.
            return MoldedIcPackageVisual.CreateCad(package.Length,package.Width,package.Height,"3-STAGE INA");
        }
    }
}
