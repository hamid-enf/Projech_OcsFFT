using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class GeneralIcVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.GeneralIc??throw new ArgumentException("Actual retained GeneralIc construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Accepted sample requires its authoritative run.");
            var package=part.Analog.Package;
            // Exterior-only phase. Historical cutaway flags do not expose an
            // invented die, thermal field, optical barrier or bond topology.
            // Electrical/thermal/gate observations remain numerical evidence.
            // GeneralIcRecipes currently declares an inline single-row package.
            // The KiCad DIP mesh is a two-row body and would falsely imply a DIP
            // footprint/pin arrangement. Use the same molded, beveled educational
            // exterior as the other generic ICs; actual leads remain document-owned.
            return MoldedIcPackageVisual.Create(package.Length,package.Width,package.Height,model.Function.ToString());
        }
    }
}
