using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricLocalReview
    {
        public double Hot { get; }
        public double Cold { get; }
        public double Amps { get; }
        public double Resistance { get; }
        public double DifferentialEmfHot { get; }
        public double DifferentialEmfCold { get; }
        public double ElectricalHot { get; }
        public double ElectricalCold { get; }
        public double ElectricalCurrent { get; }
        public double HotCurrent { get; }
        public double ColdCurrent { get; }
        public double HotHot { get; }
        public double HotCold { get; }
        public double ColdHot { get; }
        public double ColdCold { get; }
        public double MagneticRc { get; }
        public double HotFrozenTau { get; }
        public double ColdFrozenTau { get; }
        public ThermoelectricLocalReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained module state required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent module required.");
            var point=run.Samples[endpoint];
            Hot=point.State(run.Layout,part,ThermoelectricModel.Hot);
            Cold=point.State(run.Layout,part,ThermoelectricModel.Cold);
            Amps=point.State(run.Layout,part,ThermoelectricModel.Current);
            Resistance=m.Resistance(Hot,Cold);
            double derivative=m.V("resistance")*m.V("resistanceAlpha")*.5;
            double alpha=m.V("seebeck"),k=m.V("conductance");
            DifferentialEmfHot=alpha;
            DifferentialEmfCold=-alpha;
            ElectricalHot=-alpha-derivative*Amps;
            ElectricalCold=alpha-derivative*Amps;
            ElectricalCurrent=-Resistance;
            HotCurrent=alpha*Hot+Resistance*Amps;
            ColdCurrent=-alpha*Cold+Resistance*Amps;
            HotHot=alpha*Amps+.5*derivative*Amps*Amps-k-m.V("hotAmbientConductance");
            HotCold=.5*derivative*Amps*Amps+k;
            ColdHot=.5*derivative*Amps*Amps+k;
            ColdCold=-alpha*Amps+.5*derivative*Amps*Amps-k-m.V("coldAmbientConductance");
            MagneticRc=m.V("inductance")/Resistance;
            HotFrozenTau=HotHot<0?-m.V("hotCapacity")/HotHot:double.PositiveInfinity;
            ColdFrozenTau=ColdCold<0?-m.V("coldCapacity")/ColdCold:double.PositiveInfinity;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Analytic local continuous-state coefficients at actual endpoint\n");
            text.AppendLine("Actual hot/cold/current "+N(Hot)+" K / "+N(Cold)+" K / "+N(Amps)+" A; resistance "+N(Resistance)+" ohm");
            text.AppendLine("d(Seebeck EMF)/dTh,dTc "+N(DifferentialEmfHot)+", "+N(DifferentialEmfCold)+" V/K");
            text.AppendLine("d(electrical branch drive)/dI,dTh,dTc "+N(ElectricalCurrent)+" ohm, "+N(ElectricalHot)+" V/K, "+N(ElectricalCold)+" V/K");
            text.AppendLine("d(hot heat drive)/dI,dTh,dTc "+N(HotCurrent)+" W/A, "+N(HotHot)+" W/K, "+N(HotCold)+" W/K");
            text.AppendLine("d(cold heat drive)/dI,dTh,dTc "+N(ColdCurrent)+" W/A, "+N(ColdHot)+" W/K, "+N(ColdCold)+" W/K");
            text.AppendLine("Frozen-face magnetic L/R "+N(MagneticRc)+" s; individual frozen-other-coordinate hot/cold decay coefficients "+N(HotFrozenTau)+" / "+N(ColdFrozenTau)+" s");
            text.AppendLine("Drive derivatives hold terminal voltage and reservoir temperatures fixed. Leak heat is therefore fixed under these state partials. The full coupled current/temperature/circuit Jacobian can behave differently. Infinity denotes a nondecaying scalar frozen-coordinate coefficient, not a proven system instability. These are not eigenvalues, AC network solution, timestep acceptance rule or settling certificate; no additional solver runs are launched.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "electrical_I_ohm,electrical_Th_VpK,electrical_Tc_VpK,hot_I_WpA,hot_Th_WpK,hot_Tc_WpK,cold_I_WpA,cold_Th_WpK,cold_Tc_WpK,magnetic_LpR_s,hot_frozen_tau_s,cold_frozen_tau_s\n"+string.Join(",",N(ElectricalCurrent),N(ElectricalHot),N(ElectricalCold),N(HotCurrent),N(HotHot),N(HotCold),N(ColdCurrent),N(ColdHot),N(ColdCold),N(MagneticRc),N(HotFrozenTau),N(ColdFrozenTau))+"\n";
        }
    }
}
