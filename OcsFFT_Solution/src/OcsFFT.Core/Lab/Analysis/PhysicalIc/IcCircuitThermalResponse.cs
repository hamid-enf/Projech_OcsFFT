using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitThermalResponse
    {
        public double Capacity { get; }
        public double Conductance { get; }
        public double Hertz { get; }
        public Complex AppliedHeat { get; }
        public Complex AppliedAmbient { get; }
        public Complex Junction { get; }
        public Complex AmbientExport { get; }
        public Complex StoragePower { get; }
        public Complex Residual => AppliedHeat-AmbientExport-StoragePower;
        public double? TimeConstant => Conductance>0?Capacity/Conductance:(double?)null;
        public IcCircuitThermalResponse(GeneralIcModel model,double hertz,Complex heatWatts,Complex ambientKelvin)
        {
            if(model==null||!double.IsFinite(hertz)||hertz<0||hertz>1e10||!double.IsFinite(heatWatts.Real)||!double.IsFinite(heatWatts.Imaginary)||!double.IsFinite(ambientKelvin.Real)||!double.IsFinite(ambientKelvin.Imaginary)) throw new ArgumentException("Explicit model, bounded separate frequency and finite thermal peak perturbations required.");
            Capacity=model.V("thermalCapacity");
            Conductance=model.V("ambientConductance");
            Hertz=hertz;
            AppliedHeat=heatWatts;
            AppliedAmbient=ambientKelvin;
            Complex s=new Complex(0,2*Math.PI*hertz);
            Complex denominator=Conductance+s*Capacity;
            if(denominator.Magnitude<1e-30) throw new ArgumentException("Isolated thermal mass has no finite zero-frequency heat response; no hidden ambient sink is inserted.");
            Junction=(heatWatts+Conductance*ambientKelvin)/denominator;
            AmbientExport=Conductance*(Junction-ambientKelvin);
            StoragePower=s*Capacity*Junction;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string C(Complex value) => N(value.Real)+" + j"+N(value.Imaginary);
            var text=new StringBuilder("Separate fixed-heat scalar die/chamber response\n");
            text.AppendLine("C "+N(Capacity)+" J/K; G "+N(Conductance)+" W/K; frequency "+N(Hertz)+" Hz; thermal RC time "+(TimeConstant.HasValue?N(TimeConstant.Value)+" s":"NoFiniteAmbientTimeConstant"));
            text.AppendLine("Explicit applied heat "+C(AppliedHeat)+" W; chamber "+C(AppliedAmbient)+" K; die "+C(Junction)+" K");
            text.AppendLine("Ambient export "+C(AmbientExport)+" W; sensible storage rate "+C(StoragePower)+" W; complex balance residual "+C(Residual)+" W");
            text.AppendLine("Temperature and heat inputs are peak infinitesimal perturbations, not absolute Kelvin/current operating states. The response is C*dT/dt + G*(T-Tambient)=P with heat held independent of electrical temperature. Coupled electrothermal feedback is intentionally absent; use GeneralIcFrozenResponse for its declared electrical derivative. This is not package multi-pole thermal impedance, a new chamber program, stability proof or a source of extra accepted heat. With zero G, ambient modulation does not couple and zero-frequency heat response is singular.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,real,imaginary,unit\n");
            foreach(var p in new[] {("applied_heat",AppliedHeat,"W"),("ambient",AppliedAmbient,"K"),("junction",Junction,"K"),("ambient_export",AmbientExport,"W"),("storage_rate",StoragePower,"W"),("residual",Residual,"W")}) text.AppendLine(string.Join(",",p.Item1,N(p.Item2.Real),N(p.Item2.Imaginary),p.Item3));
            return text.ToString();
        }
    }
}
