using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricOperatingPoint
    {
        public double Amps { get; }
        public double Volts { get; }
        public double TotalAmps { get; }
        public double InputWatts { get; }
        public double ColdAbsorbed { get; }
        public double HotRejected { get; }
        public double Closure => InputWatts+ColdAbsorbed-HotRejected;
        public double IrreversibleEntropy { get; }
        public double? CoolingCop { get; }
        public double? GenerationEfficiency { get; }
        public double? CarnotCooling { get; }
        public double? CarnotGeneration { get; }
        public ThermoelectricOperatingPoint(ThermoelectricModel m,double hot,double cold,double amps)
        {
            m.RequireKelvin(hot);
            m.RequireKelvin(cold);
            if(!double.IsFinite(amps)||Math.Abs(amps)>m.V("maximumAmps")) throw new ArgumentException("Supported explicit separate branch current required.");
            Amps=amps;
            double resistance=m.Resistance(hot,cold),alpha=m.V("seebeck");
            Volts=alpha*(hot-cold)+resistance*amps;
            if(Math.Abs(Volts)>m.V("maximumVolts")) throw new ArgumentException("Separate conditional voltage exceeds model support.");
            TotalAmps=amps+Volts/m.V("leakOhms");
            if(Math.Abs(TotalAmps)>m.V("maximumAmps")) throw new ArgumentException("Separate conditional terminal current exceeds support.");
            InputWatts=Volts*TotalAmps;
            double heat=resistance*amps*amps+Volts*Volts/m.V("leakOhms");
            double conduction=m.V("conductance")*(hot-cold);
            ColdAbsorbed=alpha*cold*amps-.5*heat-conduction;
            HotRejected=alpha*hot*amps+.5*heat-conduction;
            IrreversibleEntropy=.5*heat*(1/hot+1/cold)+m.V("conductance")*(hot-cold)*(hot-cold)/(hot*cold);
            if(InputWatts>0&&ColdAbsorbed>0) CoolingCop=ColdAbsorbed/InputWatts;
            if(InputWatts<0&&HotRejected<0) GenerationEfficiency=-InputWatts/-HotRejected;
            if(hot>cold)
            {
                CarnotCooling=cold/(hot-cold);
                CarnotGeneration=1-cold/hot;
            }
        }
    }
    public sealed class ThermoelectricOperatingCurve
    {
        public IReadOnlyList<ThermoelectricOperatingPoint> Points { get; }
        public double Hot { get; }
        public double Cold { get; }
        public ThermoelectricOperatingCurve(ThermoelectricModel m,double hot,double cold,double firstAmps,double lastAmps,int count)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            if(count<2||count>1001||!double.IsFinite(firstAmps)||!double.IsFinite(lastAmps)||firstAmps>=lastAmps) throw new ArgumentException("Ordered bounded separate current grid required.");
            Hot=hot;
            Cold=cold;
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new ThermoelectricOperatingPoint(m,hot,cold,firstAmps+(lastAmps-firstAmps)*i/(count-1))).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate fixed-face reciprocal module operating curve\n");
            text.AppendLine("Explicit held hot/cold faces "+N(Hot)+" / "+N(Cold)+" K; conditional branch cases "+Points.Count);
            text.AppendLine("Largest conditional cold-side absorption "+N(Points.Max(p=>p.ColdAbsorbed))+" W; largest conditional generated electrical power "+N(Points.Max(p=>-p.InputWatts))+" W");
            text.AppendLine("Maximum absolute passive/thermal power residual "+N(Points.Max(p=>Math.Abs(p.Closure)))+" W; minimum irreversible entropy "+N(Points.Min(p=>p.IrreversibleEntropy))+" W/K");
            text.AppendLine("Faces are held by ideal external thermal boundaries in this SEPARATE algebraic exercise; actual face states are not forced. ColdAbsorbed is cold reservoir-to-device heat; HotRejected is device-to-hot reservoir heat. A generator reverses both of these signs. COP and generator efficiency are defined only in their signed operating quadrant. Blank fields do not mean zero efficiency. No finite-contact steady state, transient settling, commercial maximum delta-T, mismatch or material optimum is inferred. Carnot comparisons apply only for hot>cold and those fixed-face boundaries; they do not include external source loss.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? value) => value.HasValue?N(value.Value):"";
            var text=new StringBuilder("branch_A,volts,total_A,electrical_input_W,cold_absorbed_W,hot_rejected_W,closure_W,entropy_WpK,cooling_COP,generation_efficiency,Carnot_COP,Carnot_efficiency\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Amps),N(p.Volts),N(p.TotalAmps),N(p.InputWatts),N(p.ColdAbsorbed),N(p.HotRejected),N(p.Closure),N(p.IrreversibleEntropy),Maybe(p.CoolingCop),Maybe(p.GenerationEfficiency),Maybe(p.CarnotCooling),Maybe(p.CarnotGeneration)));
            return text.ToString();
        }
    }
    public sealed class ThermoelectricGeneratorPoint
    {
        public double LoadOhms { get; }
        public double Volts { get; }
        public double BranchAmps { get; }
        public double LoadAmps { get; }
        public double LoadWatts { get; }
        public double HotAbsorbed { get; }
        public double ColdRejected { get; }
        public double Closure => HotAbsorbed-ColdRejected-LoadWatts;
        public double? Efficiency { get; }
        internal ThermoelectricGeneratorPoint(ThermoelectricModel m,double hot,double cold,double load)
        {
            LoadOhms=load;
            double emf=m.Emf(hot,cold),r=m.Resistance(hot,cold);
            double external=1/load+1/m.V("leakOhms");
            Volts=emf/(1+r*external);
            BranchAmps=-Volts*external;
            var point=new ThermoelectricOperatingPoint(m,hot,cold,BranchAmps);
            LoadAmps=Volts/load;
            LoadWatts=Volts*LoadAmps;
            HotAbsorbed=-point.HotRejected;
            ColdRejected=-point.ColdAbsorbed;
            if(HotAbsorbed>0) Efficiency=LoadWatts/HotAbsorbed;
        }
    }
    public sealed class ThermoelectricGeneratorCurve
    {
        public IReadOnlyList<ThermoelectricGeneratorPoint> Points { get; }
        public double ConditionalMatchedOhms { get; }
        public ThermoelectricGeneratorCurve(ThermoelectricModel m,double hot,double cold,double firstOhms,double lastOhms,int count)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            m.RequireKelvin(hot);
            m.RequireKelvin(cold);
            if(!double.IsFinite(firstOhms)||!double.IsFinite(lastOhms)||firstOhms<=0||firstOhms>=lastOhms||lastOhms>1e15||count<2||count>1001) throw new ArgumentException("Finite positive ordered logarithmic load grid required.");
            double r=m.Resistance(hot,cold);
            ConditionalMatchedOhms=1/(1/r+1/m.V("leakOhms"));
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new ThermoelectricGeneratorPoint(m,hot,cold,Math.Exp(Math.Log(firstOhms)+(Math.Log(lastOhms)-Math.Log(firstOhms))*i/(count-1)))).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var maximum=Points.OrderByDescending(p=>p.LoadWatts).First();
            return "Separate fixed-face generator load curve\nConditional small-signal/Thevenin matched external load "+N(ConditionalMatchedOhms)+" ohm\nLargest sampled load power "+N(maximum.LoadWatts)+" W at "+N(maximum.LoadOhms)+" ohm\nMaximum absolute heat/electrical closure "+N(Points.Max(p=>Math.Abs(p.Closure)))+" W\nThis analytic curve includes parallel insulation leakage but fixes both face temperatures. Thermal back-reaction and finite contacts generally move the true optimum in an actual graph. Sampled maximum is not an optimizer or manufacturer rating. Heat inputs and outputs are signed, not absolute values. No battery, hidden EMF source or imposed current is inserted in the actual simulation.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("load_ohm,volts,branch_A,load_A,load_W,hot_absorbed_W,cold_rejected_W,closure_W,efficiency\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.LoadOhms),N(p.Volts),N(p.BranchAmps),N(p.LoadAmps),N(p.LoadWatts),N(p.HotAbsorbed),N(p.ColdRejected),N(p.Closure),p.Efficiency.HasValue?N(p.Efficiency.Value):""));
            return text.ToString();
        }
    }
}
