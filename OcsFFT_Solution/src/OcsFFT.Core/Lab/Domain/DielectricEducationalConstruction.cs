using System;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class DielectricEducationalConstruction
    {
        public static DielectricRelaxationPath Create(IsolatedFamilyPackage package,string id,string positivePin,string negativePin)
        {
            if(package==null||!package.Pins.Any(p=>p.Id==positivePin)||!package.Pins.Any(p=>p.Id==negativePin)) throw new ArgumentException("Two actual explicitly selected package pins required; no isolation boundary is guessed.");
            var evidence=new Provenance(SourceKind.UserDefined,"Explicitly selected educational dielectric path: assumed fast C, series RC absorption, thermal capacity/conductance and illustrative independent electrodes; not manufacturer material, measured leakage or withstand rating");
            var coefficients=DielectricRelaxationPath.Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)).ToArray();
            double separation=Math.Min(package.Length,Math.Min(package.Width,package.Height))*.16;
            var geometry=new DielectricElectrodeGeometry(new IsolatedPackagePoint(separation*.5,0,0),new IsolatedPackagePoint(-separation*.5,0,0),package.Width*.22,package.Height*.22,"Assumed insulating polymer between illustrative separate metal electrodes",evidence);
            return new DielectricRelaxationPath(id,positivePin,negativePin,coefficients,null,geometry);
        }
    }
}
