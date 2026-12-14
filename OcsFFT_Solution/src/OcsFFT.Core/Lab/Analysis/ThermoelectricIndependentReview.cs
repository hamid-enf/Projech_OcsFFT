using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricIndependentRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double TerminalResidual { get; }
        public double OppositePinResidual { get; }
        public double BranchResidual { get; }
        public double HotResidual { get; }
        public double ColdResidual { get; }
        public double EnergyResidual { get; }
        public double EntropyResidual { get; }
        public double ReversibleEntropyResidual { get; }
        public double JouleEntropy { get; }
        public double ConductionEntropy { get; }
        public double ContactEntropy { get; }
        public double PeltierDifference { get; }
        public double SeebeckWork { get; }
        public ThermoelectricIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial module receipt required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Reciprocal two-face module required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Seconds=point.Seconds;
            Step=point.Seconds-previous.Seconds;
            double S(string key) => point.State(run.Layout,part,key);
            double P(string key) => previous.State(run.Layout,part,key);
            double v=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            double old=previous.NodeVolts[part.Node("P")]-previous.NodeVolts[part.Node("N")];
            double amps=S(ThermoelectricModel.Current),oldAmps=P(ThermoelectricModel.Current);
            double hot=S(ThermoelectricModel.Hot),cold=S(ThermoelectricModel.Cold);
            double oldHot=P(ThermoelectricModel.Hot),oldCold=P(ThermoelectricModel.Cold);
            double alpha=m.V("seebeck");
            double r=m.V("resistance")*(1+m.V("resistanceAlpha")*((hot+cold)/2-m.V("referenceKelvin")));
            double emf=alpha*(hot-cold);
            double leak=v/m.V("leakOhms");
            double cap=m.V("pinFarads")*(v-old)/Step;
            TerminalResidual=point.TerminalCurrents[component+":P"]-amps-leak-cap;
            OppositePinResidual=point.TerminalCurrents[component+":P"]+point.TerminalCurrents[component+":N"];
            BranchResidual=v-emf-r*amps-m.V("inductance")*(amps-oldAmps)/Step;
            double chamber=part.Environment.At((point.Seconds+previous.Seconds)/2);
            double reservoirHot=chamber+m.V("hotAmbientOffset"),reservoirCold=chamber+m.V("coldAmbientOffset");
            double hotExport=m.V("hotAmbientConductance")*(hot-reservoirHot);
            double coldExport=m.V("coldAmbientConductance")*(cold-reservoirCold);
            double q=m.V("conductance")*(hot-cold);
            double irreversible=r*amps*amps+v*leak;
            double hotStorage=m.V("hotCapacity")*(hot-oldHot);
            double coldStorage=m.V("coldCapacity")*(cold-oldCold);
            HotResidual=hotStorage/Step-alpha*hot*amps-irreversible/2+q+hotExport;
            ColdResidual=coldStorage/Step+alpha*cold*amps-irreversible/2-q+coldExport;
            double field=.5*m.V("inductance")*(amps*amps-oldAmps*oldAmps)+.5*m.V("pinFarads")*(v*v-old*old);
            double defect=.5*m.V("inductance")*(amps-oldAmps)*(amps-oldAmps)+.5*m.V("pinFarads")*(v-old)*(v-old);
            double terminal=Step*ThermoelectricModel.Pins.Sum(pin=>point.NodeVolts[part.Node(pin)]*point.TerminalCurrents[component+":"+pin]);
            EnergyResidual=terminal-field-defect-hotStorage-coldStorage-Step*(hotExport+coldExport);
            JouleEntropy=irreversible*.5*(1/hot+1/cold);
            ConductionEntropy=m.V("conductance")*(hot-cold)*(hot-cold)/(hot*cold);
            ContactEntropy=m.V("hotAmbientConductance")*(hot-reservoirHot)*(hot-reservoirHot)/(hot*reservoirHot)+m.V("coldAmbientConductance")*(cold-reservoirCold)*(cold-reservoirCold)/(cold*reservoirCold);
            double entropy=m.V("hotCapacity")*Math.Log(hot/oldHot)+m.V("coldCapacity")*Math.Log(cold/oldCold);
            double entropyDefect=entropy-hotStorage/hot-coldStorage/cold;
            EntropyResidual=entropy+Step*(hotExport/reservoirHot+coldExport/reservoirCold)-Step*(JouleEntropy+ConductionEntropy+ContactEntropy)-entropyDefect;
            ReversibleEntropyResidual=alpha*hot*amps/hot-alpha*cold*amps/cold;
            PeltierDifference=Step*alpha*(hot-cold)*amps;
            SeebeckWork=Step*emf*amps;
        }
    }
    public sealed class ThermoelectricIndependentReview
    {
        public IReadOnlyList<ThermoelectricIndependentRow> Rows { get; }
        public ThermoelectricIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Retained actual module run required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ThermoelectricIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent reciprocal module equations (no stamping evaluator)\n");
            text.AppendLine("Maximum terminal-current / opposite-pin residual "+N(Rows.Max(p=>Math.Abs(p.TerminalResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.OppositePinResidual)))+" A");
            text.AppendLine("Maximum branch electrical residual "+N(Rows.Max(p=>Math.Abs(p.BranchResidual)))+" V; hot / cold heat residual "+N(Rows.Max(p=>Math.Abs(p.HotResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.ColdResidual)))+" W");
            text.AppendLine("Signed accumulated energy / entropy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J / "+N(Rows.Sum(p=>p.EntropyResidual))+" J/K");
            text.AppendLine("Integrated irreversible electrical entropy "+N(Rows.Sum(p=>p.Step*p.JouleEntropy))+" J/K; internal conduction entropy "+N(Rows.Sum(p=>p.Step*p.ConductionEntropy))+" J/K; finite-contact entropy "+N(Rows.Sum(p=>p.Step*p.ContactEntropy))+" J/K");
            text.AppendLine("Integrated Peltier difference / Seebeck work "+N(Rows.Sum(p=>p.PeltierDifference))+" / "+N(Rows.Sum(p=>p.SeebeckWork))+" J; maximum reversible entropy residual "+N(Rows.Max(p=>Math.Abs(p.ReversibleEntropyResidual)))+" W/K");
            text.AppendLine("Constant alpha satisfies Kelvin reciprocity Pi=alpha*T, so signed Peltier transfer carries no net entropy generation. Joule, internal conduction and finite contacts are nonnegative within positive resistance/temperature support. Numerical entropy defect is kept separate. Residuals have no automatic acceptance threshold; independent source reconstruction is not experimental validation, convergence evidence or proof of temperature-independent alpha in a real device.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,terminal_residual_A,pin_KCL_A,branch_residual_V,hot_residual_W,cold_residual_W,energy_residual_J,entropy_residual_JpK,joule_entropy_WpK,conduction_entropy_WpK,contact_entropy_WpK,peltier_difference_J,seebeck_work_J,reversible_entropy_residual_WpK\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.TerminalResidual),N(p.OppositePinResidual),N(p.BranchResidual),N(p.HotResidual),N(p.ColdResidual),N(p.EnergyResidual),N(p.EntropyResidual),N(p.JouleEntropy),N(p.ConductionEntropy),N(p.ContactEntropy),N(p.PeltierDifference),N(p.SeebeckWork),N(p.ReversibleEntropyResidual)));
            return text.ToString();
        }
    }
}
