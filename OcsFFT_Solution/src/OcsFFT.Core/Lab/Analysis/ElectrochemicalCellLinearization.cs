using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellFrequencyPoint
    {
        public double Hertz { get; }
        public Complex InternalImpedance { get; }
        public Complex TerminalAdmittance { get; }
        public Complex FastImpedance { get; }
        public Complex SlowImpedance { get; }
        public Complex ChemicalImpedance { get; }
        public Complex ReciprocalResidual => InternalImpedance*(TerminalAdmittance-PinAdmittance)-1;
        public Complex PinAdmittance { get; }
        internal ElectrochemicalCellFrequencyPoint(double hertz,Complex resistance,Complex fast,Complex slow,Complex chemical,Complex pin)
        {
            Hertz=hertz;
            FastImpedance=fast;
            SlowImpedance=slow;
            ChemicalImpedance=chemical;
            PinAdmittance=pin;
            InternalImpedance=resistance+fast+slow+chemical;
            if(InternalImpedance.Magnitude<1e-30) throw new ArgumentException("Nonsingular local internal cell impedance required.");
            TerminalAdmittance=1/InternalImpedance+pin;
            foreach(var value in new[] {InternalImpedance,TerminalAdmittance})
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite local cell response required.");
        }
    }
    public sealed class ElectrochemicalCellLinearization
    {
        public ElectrochemicalCellModel Model { get; }
        public double Fraction { get; }
        public double Kelvin { get; }
        public double Resistance { get; }
        public double ChemicalFarads { get; }
        public double FastSeconds { get; }
        public double SlowSeconds { get; }
        public ElectrochemicalCellLinearization(ElectrochemicalCellModel model,double fraction,double kelvin)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequireFraction(fraction);
            model.RequireKelvin(kelvin);
            Fraction=fraction;
            Kelvin=kelvin;
            Resistance=model.SeriesResistance(kelvin);
            ChemicalFarads=model.V("capacityCoulombs")/model.OpenCircuitSlope(fraction);
            FastSeconds=model.V("fastOhms")*model.V("fastFarads");
            SlowSeconds=model.V("slowOhms")*model.V("slowFarads");
        }
        public ElectrochemicalCellFrequencyPoint At(double hertz,bool includeChargeMotion)
        {
            if(!double.IsFinite(hertz)||hertz<=0||hertz>1e12) throw new ArgumentException("Strictly positive bounded explicit local frequency required; chemical integrator has no finite DC impedance.");
            Complex s=Complex.ImaginaryOne*2*Math.PI*hertz;
            Complex fast=Model.V("fastOhms")/(1+s*FastSeconds);
            Complex slow=Model.V("slowOhms")/(1+s*SlowSeconds);
            Complex chemical=includeChargeMotion?1/(s*ChemicalFarads):Complex.Zero;
            Complex pin=1/Model.V("pinLeakOhms")+s*Model.V("pinFarads");
            return new ElectrochemicalCellFrequencyPoint(hertz,Resistance,fast,slow,chemical,pin);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Frozen-temperature finite-charge cell local impedance\n");
            text.AppendLine("Remaining fraction "+N(Fraction)+"; die "+N(Kelvin)+" K; internal resistance "+N(Resistance)+" ohm");
            text.AppendLine("Differential chemical capacitance Qcapacity/OCVprime "+N(ChemicalFarads)+" F; fast / slow relaxation times "+N(FastSeconds)+" / "+N(SlowSeconds)+" s");
            text.AppendLine("Entering-terminal small-signal current charges the chemical store, so the internal impedance is Rseries + Rfast/(1+s*taufast) + Rslow/(1+s*tauslow) + 1/(s*Cchemical). Pin capacitance/leakage is outside that branch. Charge-frozen mode omits only chemical motion. Temperature perturbations, surrounding load/charger and nonlinear drift are excluded. This is not a measured electrochemical impedance spectrum, Warburg diffusion, stability proof, chemistry identification or AC safety rating.");
            return text.ToString();
        }
    }
    public sealed class ElectrochemicalCellFrequencyReview
    {
        public ElectrochemicalCellLinearization Local { get; }
        public IReadOnlyList<ElectrochemicalCellFrequencyPoint> Points { get; }
        public bool ChargeMotion { get; }
        public ElectrochemicalCellFrequencyReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<double> frequencies,bool chargeMotion=true)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count||frequencies==null) throw new ArgumentException("Actual retained cell point and explicit positive frequencies required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=run.Samples[endpoint];
            Local=new ElectrochemicalCellLinearization(m,p.State(run.Layout,part,ElectrochemicalCellModel.Charge),p.State(run.Layout,part,ElectrochemicalCellModel.Temperature));
            ChargeMotion=chargeMotion;
            var values=frequencies.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit local frequencies required.");
            Points=Array.AsReadOnly(values.Select(hz=>Local.At(hz,chargeMotion)).ToArray());
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,charge_motion,internal_Z_real_ohm,internal_Z_imag_ohm,terminal_Y_real_S,terminal_Y_imag_S,fast_Z_real_ohm,fast_Z_imag_ohm,slow_Z_real_ohm,slow_Z_imag_ohm,chemical_Z_imag_ohm,reciprocal_residual\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),ChargeMotion,N(p.InternalImpedance.Real),N(p.InternalImpedance.Imaginary),N(p.TerminalAdmittance.Real),N(p.TerminalAdmittance.Imaginary),N(p.FastImpedance.Real),N(p.FastImpedance.Imaginary),N(p.SlowImpedance.Real),N(p.SlowImpedance.Imaginary),N(p.ChemicalImpedance.Imaginary),N(p.ReciprocalResidual.Magnitude)));
            return text.ToString();
        }
    }
}
