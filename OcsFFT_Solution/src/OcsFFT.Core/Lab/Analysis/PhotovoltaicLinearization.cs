using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicFrequencyPoint
    {
        public double Hertz { get; }
        public Complex ElectricalAdmittance { get; }
        public Complex LightCurrentGain { get; }
        public Complex CarrierLightGain { get; }
        public Complex JunctionLightGain { get; }
        public Complex CarrierResidual { get; }
        public Complex JunctionResidual { get; }
        internal PhotovoltaicFrequencyPoint(double hz,Complex admittance,Complex current,Complex carrier,Complex junction,Complex carrierResidual,Complex junctionResidual)
        {
            foreach(var value in new[] {admittance,current,carrier,junction,carrierResidual,junctionResidual})
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite frozen-temperature optical/electrical response required.");
            Hertz=hz;
            ElectricalAdmittance=admittance;
            LightCurrentGain=current;
            CarrierLightGain=carrier;
            JunctionLightGain=junction;
            CarrierResidual=carrierResidual;
            JunctionResidual=junctionResidual;
        }
    }
    public sealed class PhotovoltaicLinearization
    {
        public PhotovoltaicModel Model { get; }
        public double JunctionVolts { get; }
        public double Kelvin { get; }
        public double CarrierCharge { get; }
        public double LeadSiemens { get; }
        public double DarkSiemens { get; }
        public double DepletionFarads { get; }
        public double CarrierDecayRate { get; }
        public double GenerationPerIrradiance { get; }
        public double CarrierPole => -CarrierDecayRate;
        public double JunctionPole => -(LeadSiemens+DarkSiemens)/DepletionFarads;
        public PhotovoltaicLinearization(PhotovoltaicModel model,double junction,double carrier,double kelvin)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequireJunction(junction);
            model.RequireCarrier(carrier);
            model.RequireKelvin(kelvin);
            JunctionVolts=junction;
            CarrierCharge=carrier;
            Kelvin=kelvin;
            LeadSiemens=1/model.LeadResistance(kelvin);
            DarkSiemens=model.Conductance(junction,kelvin);
            DepletionFarads=model.Capacitance(junction);
            CarrierDecayRate=1/model.V("collectionSeconds")+1/model.V("recombinationSeconds")+2*model.V("bimolecular")*carrier;
            GenerationPerIrradiance=model.V("activeArea")*model.V("windowTransmission")*model.V("absorptivity")*model.V("quantumYield")/model.V("photonEv");
        }
        public PhotovoltaicFrequencyPoint At(double hertz)
        {
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e12) throw new ArgumentException("Bounded explicit nonnegative frequency required.");
            Complex s=Complex.ImaginaryOne*2*Math.PI*hertz;
            Complex carrier=GenerationPerIrradiance/(s+CarrierDecayRate);
            Complex a=LeadSiemens+DarkSiemens+s*DepletionFarads;
            Complex junction=-carrier/(Model.V("collectionSeconds")*a);
            Complex photoCurrent=-LeadSiemens*junction;
            Complex electrical=LeadSiemens*(1-LeadSiemens/a)+1/Model.V("pinLeakOhms")+s*Model.V("pinFarads");
            return new PhotovoltaicFrequencyPoint(hertz,electrical,photoCurrent,carrier,junction,(s+CarrierDecayRate)*carrier-GenerationPerIrradiance,a*junction+carrier/Model.V("collectionSeconds"));
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Frozen-temperature local photovoltaic two-store response\n");
            text.AppendLine("Actual junction "+N(JunctionVolts)+" V; excess charge "+N(CarrierCharge)+" C; die "+N(Kelvin)+" K");
            text.AppendLine("Lead / dark conductance "+N(LeadSiemens)+" / "+N(DarkSiemens)+" S; depletion "+N(DepletionFarads)+" F");
            text.AppendLine("Internal carrier / fixed-terminal junction poles "+N(CarrierPole)+" / "+N(JunctionPole)+" 1/s");
            text.AppendLine("Light perturbation is incident irradiance W/m². Optical current gain includes finite carrier relaxation and internal junction RC, not just a static responsivity coefficient. Terminal voltage is held fixed for light response. Electrical admittance holds irradiance fixed. Temperature perturbation, surrounding source/load/reservoir, diffusion transport and avalanche gain are excluded. A retained transient point need not be equilibrium; these frozen poles do not prove full electrothermal/network stability or detector bandwidth qualification.");
            return text.ToString();
        }
    }
    public sealed class PhotovoltaicFrequencyReview
    {
        public PhotovoltaicLinearization Local { get; }
        public IReadOnlyList<PhotovoltaicFrequencyPoint> Points { get; }
        public PhotovoltaicFrequencyReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<double> frequencies)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count||frequencies==null) throw new ArgumentException("Actual retained point and explicit frequencies required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic junction required.");
            var p=run.Samples[endpoint];
            Local=new PhotovoltaicLinearization(m,p.State(run.Layout,part,PhotovoltaicModel.Junction),p.State(run.Layout,part,PhotovoltaicModel.Carrier),p.State(run.Layout,part,PhotovoltaicModel.Temperature));
            var values=frequencies.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit frequencies required.");
            Points=Array.AsReadOnly(values.Select(hz=>Local.At(hz)).ToArray());
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,Y_real_S,Y_imag_S,light_current_real_A_per_W_m2,light_current_imag_A_per_W_m2,carrier_real_C_per_W_m2,carrier_imag_C_per_W_m2,junction_real_V_per_W_m2,junction_imag_V_per_W_m2,carrier_residual,junction_residual\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),N(p.ElectricalAdmittance.Real),N(p.ElectricalAdmittance.Imaginary),N(p.LightCurrentGain.Real),N(p.LightCurrentGain.Imaginary),N(p.CarrierLightGain.Real),N(p.CarrierLightGain.Imaginary),N(p.JunctionLightGain.Real),N(p.JunctionLightGain.Imaginary),N(p.CarrierResidual.Magnitude),N(p.JunctionResidual.Magnitude)));
            return text.ToString();
        }
    }
}
