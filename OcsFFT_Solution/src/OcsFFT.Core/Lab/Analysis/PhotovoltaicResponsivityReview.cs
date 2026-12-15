using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicResponsivityPoint
    {
        public double Irradiance { get; }
        public double IncidentWatts { get; }
        public double ReflectedWatts { get; }
        public double TransmittedWatts { get; }
        public double AbsorbedWatts { get; }
        public double GeneratedAmps { get; }
        public double SteadyCarrier { get; }
        public double CollectedAmps { get; }
        public double RecombinedAmps { get; }
        public double? IncidentResponsivity { get; }
        public double DifferentialResponsivity { get; }
        public double? CollectionYield { get; }
        public double CarrierRelaxationSeconds { get; }
        public double PartitionResidual => IncidentWatts-ReflectedWatts-TransmittedWatts-AbsorbedWatts;
        public double CarrierResidual => GeneratedAmps-CollectedAmps-RecombinedAmps;
        internal PhotovoltaicResponsivityPoint(PhotovoltaicModel m,double irradiance)
        {
            m.RequireLight(irradiance);
            Irradiance=irradiance;
            IncidentWatts=irradiance*m.V("activeArea");
            ReflectedWatts=IncidentWatts*(1-m.V("windowTransmission"));
            TransmittedWatts=IncidentWatts*m.V("windowTransmission")*(1-m.V("absorptivity"));
            AbsorbedWatts=IncidentWatts*m.V("windowTransmission")*m.V("absorptivity");
            GeneratedAmps=AbsorbedWatts*m.V("quantumYield")/m.V("photonEv");
            double a=m.V("bimolecular"),b=1/m.V("collectionSeconds")+1/m.V("recombinationSeconds");
            SteadyCarrier=a>0?2*GeneratedAmps/(b+Math.Sqrt(b*b+4*a*GeneratedAmps)):GeneratedAmps/b;
            m.RequireCarrier(SteadyCarrier);
            CollectedAmps=SteadyCarrier/m.V("collectionSeconds");
            RecombinedAmps=SteadyCarrier/m.V("recombinationSeconds")+a*SteadyCarrier*SteadyCarrier;
            CarrierRelaxationSeconds=1/(b+2*a*SteadyCarrier);
            IncidentResponsivity=IncidentWatts>0?CollectedAmps/IncidentWatts:null;
            CollectionYield=GeneratedAmps>0?CollectedAmps/GeneratedAmps:null;
            DifferentialResponsivity=m.V("windowTransmission")*m.V("absorptivity")*m.V("quantumYield")/m.V("photonEv")*CarrierRelaxationSeconds/m.V("collectionSeconds");
        }
    }
    public sealed class PhotovoltaicResponsivityReview
    {
        public IReadOnlyList<PhotovoltaicResponsivityPoint> Points { get; }
        public double PhotonEv { get; }
        public double WavelengthNanometres => 1239.8419843320026/PhotonEv;
        public PhotovoltaicResponsivityReview(PhotovoltaicModel model,IEnumerable<double> irradiances)
        {
            if(model==null||irradiances==null) throw new ArgumentNullException();
            var values=irradiances.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit monochromatic irradiance probes required.");
            PhotonEv=model.V("photonEv");
            Points=Array.AsReadOnly(values.Select(i=>new PhotovoltaicResponsivityPoint(model,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared monochromatic steady carrier responsivity\n");
            text.AppendLine("Photon energy "+N(PhotonEv)+" eV; corresponding vacuum wavelength "+N(WavelengthNanometres)+" nm");
            text.AppendLine("Maximum optical partition / carrier-balance errors "+N(Points.Max(p=>Math.Abs(p.PartitionResidual)))+" W / "+N(Points.Max(p=>Math.Abs(p.CarrierResidual)))+" A");
            text.AppendLine("Differential incident-power responsivity range "+N(Points.Min(p=>p.DifferentialResponsivity))+" .. "+N(Points.Max(p=>p.DifferentialResponsivity))+" A/W");
            text.AppendLine("Bimolecular recombination makes collected current nonlinear in irradiance; secant and differential responsivity need not match. Undefined zero-light ratios are left empty, not reported as a verified zero efficiency. These are steady population assumptions, not the actual external terminal current, which also includes dark conduction, leakage and field storage. Photon energy is fixed for this model: the wavelength conversion is not a calibrated spectral response, broadband solar spectrum, avalanche gain, shot-noise model or quantum-efficiency certification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("irradiance_W_m2,incident_W,reflected_W,transmitted_W,absorbed_W,generated_A,steady_carrier_C,collected_A,recombined_A,incident_secant_A_per_W,incident_differential_A_per_W,collection_yield,carrier_relaxation_s,optical_partition_W,carrier_balance_A\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Irradiance),N(p.IncidentWatts),N(p.ReflectedWatts),N(p.TransmittedWatts),N(p.AbsorbedWatts),N(p.GeneratedAmps),N(p.SteadyCarrier),N(p.CollectedAmps),N(p.RecombinedAmps),p.IncidentResponsivity.HasValue?N(p.IncidentResponsivity.Value):"",N(p.DifferentialResponsivity),p.CollectionYield.HasValue?N(p.CollectionYield.Value):"",N(p.CarrierRelaxationSeconds),N(p.PartitionResidual),N(p.CarrierResidual)));
            return text.ToString();
        }
    }
}
