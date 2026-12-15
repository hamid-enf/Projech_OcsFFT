using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceLinearization
    {
        public double TerminalVolts { get; }
        public double JunctionVolts { get; }
        public double Kelvin { get; }
        public double LeadSiemens { get; }
        public double JunctionSiemens { get; }
        public double JunctionFarads { get; }
        public double CurrentKelvinSlope { get; }
        public double LeadCurrentKelvinSlope { get; }
        public double HeatVoltsSlope { get; }
        public double HeatJunctionSlope { get; }
        public double HeatKelvinSlope { get; }
        public ShuntReferenceModel Model { get; }
        public ShuntReferenceLinearization(ShuntReferenceModel model,double volts,double junction,double kelvin)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequireJunction(volts);
            model.RequireJunction(junction);
            model.RequireKelvin(kelvin);
            TerminalVolts=volts;
            JunctionVolts=junction;
            Kelvin=kelvin;
            LeadSiemens=1/model.LeadResistance(kelvin);
            JunctionSiemens=model.Conductance(junction,kelvin);
            JunctionFarads=model.Capacitance(junction);
            double over=Math.Max(0,junction-model.Knee(kelvin)),s=model.V("kneeRounding");
            double gav=model.V("avalancheSiemens")*over*(over+2*s)/((over+s)*(over+s));
            double vt=model.ThermalVoltage(kelvin);
            double forwardT=junction<0?-model.V("forwardAmps")*Math.Exp(-junction/vt)*junction/(vt*kelvin):0;
            CurrentKelvinSlope=-gav*model.V("kneeSlope")+forwardT;
            double lead=LeadSiemens*(volts-junction);
            LeadCurrentKelvinSlope=-lead*model.V("leadOhms")*model.V("leadAlpha")*LeadSiemens;
            HeatVoltsSlope=2*lead+2*volts/model.V("pinLeakOhms");
            HeatJunctionSlope=-2*lead+model.ConductiveCurrent(junction,kelvin)+junction*JunctionSiemens;
            HeatKelvinSlope=(volts-junction)*LeadCurrentKelvinSlope+junction*CurrentKelvinSlope;
        }
        public ShuntReferenceFrequencyPoint At(double hertz,bool thermalFeedback)
        {
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e12) throw new ArgumentException("Finite bounded nonnegative local frequency required.");
            Complex s=Complex.ImaginaryOne*2*Math.PI*hertz;
            Complex a=LeadSiemens+JunctionSiemens+s*JunctionFarads;
            Complex b=CurrentKelvinSlope-LeadCurrentKelvinSlope;
            Complex c=-HeatJunctionSlope;
            Complex d=Model.V("ambientConductance")+s*Model.V("thermalCapacity")-HeatKelvinSlope;
            Complex junction,temperature;
            if(thermalFeedback)
            {
                Complex determinant=a*d-b*c;
                if(determinant.Magnitude<1e-30) throw new ArgumentException("Singular local coupled avalanche/thermal linearization.");
                junction=(LeadSiemens*d-b*HeatVoltsSlope)/determinant;
                temperature=(a*HeatVoltsSlope-c*LeadSiemens)/determinant;
            }
            else
            {
                junction=LeadSiemens/a;
                temperature=Complex.Zero;
            }
            Complex admittance=LeadSiemens*(1-junction)+LeadCurrentKelvinSlope*temperature+1/Model.V("pinLeakOhms")+s*Model.V("pinFarads");
            return new ShuntReferenceFrequencyPoint(hertz,thermalFeedback,admittance,junction,temperature,a*junction+b*temperature-LeadSiemens,thermalFeedback?c*junction+d*temperature-HeatVoltsSlope:Complex.Zero);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Frozen actual shunt-reference local differential model\nTerminal / junction "+N(TerminalVolts)+" / "+N(JunctionVolts)+" V; die "+N(Kelvin)+" K\nLead / junction conductance "+N(LeadSiemens)+" / "+N(JunctionSiemens)+" S; depletion capacitance "+N(JunctionFarads)+" F\nJunction / lead thermal current slope "+N(CurrentKelvinSlope)+" / "+N(LeadCurrentKelvinSlope)+" A/K\nThis is the continuous differential constitutive Jacobian at a retained point, not a claim that a transient point is an equilibrium or that the surrounding network is stable. Thermal feedback includes the local power derivatives; ambient perturbation is held zero. External ballast, output reservoir and load are excluded. No diffusion storage, transit time or avalanche noise spectrum is invented.";
        }
    }
    public sealed class ShuntReferenceFrequencyPoint
    {
        public double Hertz { get; }
        public bool ThermalFeedback { get; }
        public Complex Admittance { get; }
        public Complex JunctionGain { get; }
        public Complex KelvinPerVolt { get; }
        public Complex JunctionResidual { get; }
        public Complex ThermalResidual { get; }
        public Complex Impedance => Admittance.Magnitude>1e-30?1/Admittance:throw new InvalidOperationException("Unbounded local impedance.");
        internal ShuntReferenceFrequencyPoint(double hertz,bool thermal,Complex admittance,Complex junction,Complex kelvin,Complex jr,Complex tr)
        {
            foreach(var value in new[] {admittance,junction,kelvin,jr,tr})
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite local coupled frequency result required.");
            Hertz=hertz;
            ThermalFeedback=thermal;
            Admittance=admittance;
            JunctionGain=junction;
            KelvinPerVolt=kelvin;
            JunctionResidual=jr;
            ThermalResidual=tr;
        }
    }
    public sealed class ShuntReferenceFrequencyReview
    {
        public ShuntReferenceLinearization Local { get; }
        public IReadOnlyList<ShuntReferenceFrequencyPoint> Points { get; }
        public ShuntReferenceFrequencyReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<double> frequencies,bool thermalFeedback)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count||frequencies==null) throw new ArgumentException("Actual retained shunt reference and explicit frequencies required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var sample=run.Samples[endpoint];
            var model=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            Local=new ShuntReferenceLinearization(model,sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")],sample.State(run.Layout,part,ShuntReferenceModel.Junction),sample.State(run.Layout,part,ShuntReferenceModel.Temperature));
            var values=frequencies.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit local frequencies required.");
            Points=Array.AsReadOnly(values.Select(f=>Local.At(f,thermalFeedback)).ToArray());
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,thermal_feedback,Y_real_S,Y_imag_S,Z_real_ohm,Z_imag_ohm,junction_gain_real,junction_gain_imag,temperature_gain_real_K_per_V,temperature_gain_imag_K_per_V,junction_residual_S,thermal_residual_W_per_V\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),p.ThermalFeedback,N(p.Admittance.Real),N(p.Admittance.Imaginary),N(p.Impedance.Real),N(p.Impedance.Imaginary),N(p.JunctionGain.Real),N(p.JunctionGain.Imaginary),N(p.KelvinPerVolt.Real),N(p.KelvinPerVolt.Imaginary),N(p.JunctionResidual.Magnitude),N(p.ThermalResidual.Magnitude)));
            return text.ToString();
        }
    }
}
