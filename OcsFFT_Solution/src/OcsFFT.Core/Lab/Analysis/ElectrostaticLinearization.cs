using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticFrequencyPoint
    {
        public double Hertz { get; }
        public Complex TerminalAdmittance { get; }
        public Complex MotionAdmittance { get; }
        public Complex AbsorptionAdmittance { get; }
        public Complex DisplacementPerVolt { get; }
        public Complex ShortCircuitCurrentPerOpposingForce { get; }
        public Complex MechanicalDynamicStiffness { get; }
        public Complex MechanicalResidual { get; }
        internal ElectrostaticFrequencyPoint(double hz,Complex admittance,Complex motion,Complex absorption,Complex displacement,Complex forceCurrent,Complex stiffness,Complex residual)
        {
            foreach(var value in new[] {admittance,motion,absorption,displacement,forceCurrent,stiffness,residual})
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite local coupled electrostatic response required.");
            Hertz=hz;
            TerminalAdmittance=admittance;
            MotionAdmittance=motion;
            AbsorptionAdmittance=absorption;
            DisplacementPerVolt=displacement;
            ShortCircuitCurrentPerOpposingForce=forceCurrent;
            MechanicalDynamicStiffness=stiffness;
            MechanicalResidual=residual;
        }
    }
    public sealed class ElectrostaticLinearization
    {
        public ElectrostaticModel Model { get; }
        public double Position { get; }
        public double BiasVolts { get; }
        public double Transduction { get; }
        public double LocalCapacitance { get; }
        public double Kelvin { get; }
        public double TangentSpring { get; }
        public double ShortCircuitHertz { get; }
        public double OpenCircuitFrozenAbsorptionHertz { get; }
        public double DampingRatio { get; }
        public ElectrostaticLinearization(ElectrostaticModel model,double position,double kelvin,double biasVolts)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequirePosition(position);
            model.RequireKelvin(kelvin);
            model.RequireVolts(biasVolts);
            BiasVolts=biasVolts;
            Transduction=model.ForceVoltageSlope(biasVolts,position);
            LocalCapacitance=model.Capacitance(position);
            Position=position;
            Kelvin=kelvin;
            TangentSpring=model.EffectiveStiffness(biasVolts,position);
            if(TangentSpring<=0) throw new ArgumentException("Frozen voltage bias has nonpositive effective stiffness; stable frequency interpretation is refused.");
            double theta=Transduction,mass=model.V("mass");
            ShortCircuitHertz=Math.Sqrt(TangentSpring/mass)/(2*Math.PI);
            OpenCircuitFrozenAbsorptionHertz=Math.Sqrt((TangentSpring+theta*theta/LocalCapacitance)/mass)/(2*Math.PI);
            DampingRatio=model.TotalDamping/(2*Math.Sqrt(mass*TangentSpring));
        }
        public ElectrostaticFrequencyPoint At(double hertz)
        {
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e12) throw new ArgumentException("Bounded explicit nonnegative local frequency required.");
            Complex s=Complex.ImaginaryOne*2*Math.PI*hertz;
            double theta=Transduction,ca=Model.V("absorptionFarads"),ra=Model.AbsorptionResistance(Kelvin);
            Complex dynamic=TangentSpring+s*Model.TotalDamping+s*s*Model.V("mass");
            if(dynamic.Magnitude<1e-24) throw new ArgumentException("Singular lossless mechanical resonance cannot have a bounded frozen frequency response.");
            Complex displacement=theta/dynamic,motion=s*theta*displacement,absorption=s*ca/(1+s*ra*ca);
            Complex admittance=s*LocalCapacitance+1/Model.V("leakOhms")+absorption+motion;
            Complex forceCurrent=-s*theta/dynamic;
            return new ElectrostaticFrequencyPoint(hertz,admittance,motion,absorption,displacement,forceCurrent,dynamic,dynamic*displacement-theta);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual-point frozen-temperature reciprocal electrostatic frequency model\n");
            text.AppendLine("Bias "+N(BiasVolts)+" V; local C "+N(LocalCapacitance)+" F; signed transduction "+N(Transduction)+" N/V; coordinate "+N(Position)+" m; die "+N(Kelvin)+" K; tangent spring "+N(TangentSpring)+" N/m");
            text.AppendLine("Ideal short-circuit mechanical frequency "+N(ShortCircuitHertz)+" Hz; open-circuit frozen-absorption/no-leak reference "+N(OpenCircuitFrozenAbsorptionHertz)+" Hz; mechanical damping ratio "+N(DampingRatio));
            text.AppendLine("Y=s*C(xbias)+1/Rleak+s*Cabs/(1+s*Rabs*Cabs)+s*theta²/(M*s²+b*s+ktangent). Force-to-short-circuit-current uses signed opposing force. Reference frequencies exclude actual finite source/load, electrical leakage/relaxation and thermal feedback, so they are not measured resonance/antiresonance or network pole certificates. Here theta=Cprime(xbias)*vbias and ktangent=kspring-.5*Csecond(xbias)*vbias². At zero bias the linear motion coupling vanishes; voltage polarity reverses the local signed transduction but not the DC attraction. The same theta appears in linearized force and motion current; no acoustic field, dielectric hysteresis, microscopic domains or manufacturer bandwidth is inferred.");
            return text.ToString();
        }
    }
    public sealed class ElectrostaticFrequencyReview
    {
        public ElectrostaticLinearization Local { get; }
        public IReadOnlyList<ElectrostaticFrequencyPoint> Points { get; }
        public ElectrostaticFrequencyReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<double> frequencies)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count||frequencies==null) throw new ArgumentException("Actual retained electrostatic point and explicit frequencies required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal transducer required.");
            var p=run.Samples[endpoint];
            Local=new ElectrostaticLinearization(m,p.State(run.Layout,part,ElectrostaticModel.Position),p.State(run.Layout,part,ElectrostaticModel.Temperature),p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")]);
            var values=frequencies.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit local frequencies required.");
            Points=Array.AsReadOnly(values.Select(hz=>Local.At(hz)).ToArray());
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,Y_real_S,Y_imag_S,motion_Y_real_S,motion_Y_imag_S,absorption_Y_real_S,absorption_Y_imag_S,displacement_real_m_V,displacement_imag_m_V,force_current_real_A_N,force_current_imag_A_N,mechanical_residual\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),N(p.TerminalAdmittance.Real),N(p.TerminalAdmittance.Imaginary),N(p.MotionAdmittance.Real),N(p.MotionAdmittance.Imaginary),N(p.AbsorptionAdmittance.Real),N(p.AbsorptionAdmittance.Imaginary),N(p.DisplacementPerVolt.Real),N(p.DisplacementPerVolt.Imaginary),N(p.ShortCircuitCurrentPerOpposingForce.Real),N(p.ShortCircuitCurrentPerOpposingForce.Imaginary),N(p.MechanicalResidual.Magnitude)));
            return text.ToString();
        }
    }
}
