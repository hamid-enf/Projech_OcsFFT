using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void OpticalCollection(PartTemplate template,PartValue value)
        {
            var optical=value.Junction?.Illumination;
            if(optical==null) return;
            optical.ValidatePackage(template.Definition.Value,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Active collection area",N(optical.ActiveArea.Typ),"m2",
                "Circular scene aperture and photocurrent use this same area; no body-area substitution",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Active aperture diameter",N(2*optical.ApertureRadiusMetres),"m",
                "Dimension derived from the configured active area, not a manufacturer drawing",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Incidence from front normal",N(optical.IncidenceAngle.Typ),"rad",
                "Fixed collimated direction; front-only cosine projection; backside collects zero",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Package-relative azimuth",N(optical.AzimuthAngle.Typ),"rad",
                "Direction shown in the aperture preview; no spatial ray tracing or enclosure shadowing",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Transmitted optical input",N(optical.TotalTransmittedPower()),"W",
                "Prescribed input after window, not a measurement or accepted optical trajectory",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Derived photocurrent",N(optical.TotalPhotocurrent()),"A",
                "Sum of supplied spectral-line powers times QE*q*wavelength/(h*c), cathode to anode",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Linear collection ceiling",N(optical.MaximumPhotocurrent.Typ),"A",
                "Out-of-range inputs are refused, not extrapolated through an invented saturation law",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Electrical frequency ceiling",N(optical.MaximumFrequency.Typ),"Hz",
                "Explicit validity ceiling, not a measured transit bandwidth or optical modulation response",DiscretePropertyState.Declared));
            int index=0;
            foreach(var line in optical.Lines)
            {
                index++;
                rows.Add(new DiscretePropertyRow("Supplied line "+index,N(line.Wavelength.Typ),"m",
                    "Irradiance "+N(line.Irradiance.Typ)+" W/m2; QE "+N(line.QuantumEfficiency.Typ)+"; transmission "+N(line.Transmission.Typ),DiscretePropertyState.Declared));
                rows.Add(new DiscretePropertyRow("Line responsivity "+index,N(optical.Responsivity(line)),"A/W",
                    "Derived only at this supplied wavelength; no interpolated manufacturer sensitivity",DiscretePropertyState.Modelled));
            }
            rows.Add(new DiscretePropertyRow("Optical qualification","Not established","",
                "No calibrated spectrum, lux conversion, avalanche gain, optical waveform, noise spectrum or thermal safety rating",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Stationary photodiode optical collection",rows));
        }
    }
}
