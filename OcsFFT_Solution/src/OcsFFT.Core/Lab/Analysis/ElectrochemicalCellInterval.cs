using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ElectrochemicalCellConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CombinedClosure => TerminalWork-Reconstructed.ChemicalIncrement-Reconstructed.PolarizationIncrement-Reconstructed.PinIncrement-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork-Reconstructed.MethodDefect;
        public ElectrochemicalCellInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial electrochemical-cell interval required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Component=component;
            Start=old.Seconds;
            End=p.Seconds;
            double State(string key) => p.State(run.Layout,part,key);
            double Old(string key) => old.State(run.Layout,part,key);
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            double ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            Reconstructed=new ElectrochemicalCellConstitutive(m,Step,v,ov,State(ElectrochemicalCellModel.Charge),Old(ElectrochemicalCellModel.Charge),State(ElectrochemicalCellModel.Fast),Old(ElectrochemicalCellModel.Fast),State(ElectrochemicalCellModel.Slow),Old(ElectrochemicalCellModel.Slow),State(ElectrochemicalCellModel.Temperature),Old(ElectrochemicalCellModel.Temperature),part.Environment.At((Start+End)*.5));
            TerminalWork=Step*ElectrochemicalCellModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(p.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(p.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!p.Observations.TryGetValue(component+".electrochemical-cell."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing/differently dimensioned actual cell observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual finite-charge two-polarization interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; actual terminal / reversible OCV "+N(p.Volts)+" / "+N(p.OpenCircuitVolts)+" V");
            text.AppendLine("Remaining fraction "+N(p.Fraction)+"; fast / slow polarization "+N(p.FastVolts)+" / "+N(p.SlowVolts)+" V; die / chamber "+N(p.Kelvin)+" / "+N(p.Ambient)+" K");
            text.AppendLine("Electrochemical delivered / terminal-entering / pin displacement / insulation current "+N(p.DeliveredAmps)+" / "+N(p.TerminalAmps)+" / "+N(p.PinChargeAmps)+" / "+N(p.InsulationAmps)+" A");
            text.AppendLine("Internal series / fast relaxation / slow relaxation / insulation heat "+N(p.SeriesHeat)+" / "+N(p.FastHeat)+" / "+N(p.SlowHeat)+" / "+N(p.InsulationHeat)+" W");
            text.AppendLine("All-pin input work "+N(TerminalWork)+" J; chemical / polarization / pin / sensible increments "+N(p.ChemicalIncrement)+" / "+N(p.PolarizationIncrement)+" / "+N(p.PinIncrement)+" / "+N(p.ThermalIncrement)+" J");
            text.AppendLine("Chemical / polarization / pin BE defects "+N(p.ChemicalDefect)+" / "+N(p.PolarizationDefect)+" / "+N(p.PinDefect)+" J; chamber export "+N(p.AmbientWork)+" J");
            text.AppendLine("Charge / fast / slow residuals "+N(p.ChargeResidual)+" / "+N(p.FastResidual)+" / "+N(p.SlowResidual)+" C; thermal residual "+N(p.ThermalResidual)+" J");
            text.AppendLine("Combined work closure "+N(CombinedClosure)+" J; closure minus residual-work identity "+N(p.Closure-p.ResidualWork)+" J");
            text.AppendLine("Pin reconstruction "+N(MaximumPinResidual)+" A; maximum mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("Positive electrochemical delivered current leaves P and decreases charge; terminal currents are positive entering the cell. Terminal leakage/pin charge are separate, so terminal coulomb flow is not automatically equal to electrochemical charge loss. Chemical energy is the integral of OCV, not nominal voltage times charge. No SOC clipping, ideal charger, BMS, gas, aging, damage or chemistry qualification is hidden in this shared-evaluator receipt.");
            return text.ToString();
        }
    }
    public sealed class ElectrochemicalCellHistory
    {
        public IReadOnlyList<ElectrochemicalCellInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double ChemicalIncrement => Intervals.Sum(p=>p.Reconstructed.ChemicalIncrement);
        public double PolarizationIncrement => Intervals.Sum(p=>p.Reconstructed.PolarizationIncrement);
        public double PinIncrement => Intervals.Sum(p=>p.Reconstructed.PinIncrement);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double MethodDefect => Intervals.Sum(p=>p.Reconstructed.MethodDefect);
        public double Closure => TerminalWork-ChemicalIncrement-PolarizationIncrement-PinIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        public ElectrochemicalCellHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty cell work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ElectrochemicalCellInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained electrochemical-cell work history\n");
            text.AppendLine("All-terminal input "+N(TerminalWork)+" J; chemical / polarization / pin increments "+N(ChemicalIncrement)+" / "+N(PolarizationIncrement)+" / "+N(PinIncrement)+" J");
            text.AppendLine("Sensible increment / signed chamber export "+N(ThermalIncrement)+" / "+N(AmbientWork)+" J; numerical defects "+N(MethodDefect)+" J");
            text.AppendLine("Physical internal heat "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Heat))+" J (already enters sensible/chamber accounting); closure "+N(Closure)+" J");
            text.AppendLine("Initial chemical, polarization and electrostatic inventory can supply negative electrical input work. Numerical charge/RC dissipation remains separate from physical heat. Window work is not a complete charge/discharge cycle efficiency, usable ampere-hour rating, state-of-health estimate, experimental validation or timestep convergence result.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,chemical_increment_J,polarization_increment_J,pin_increment_J,sensible_increment_J,ambient_J,chemical_BE_J,polarization_BE_J,pin_BE_J,heat_W,closure_J,charge_residual_C,fast_residual_C,slow_residual_C,thermal_residual_J\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.ChemicalIncrement),N(p.PolarizationIncrement),N(p.PinIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.ChemicalDefect),N(p.PolarizationDefect),N(p.PinDefect),N(p.Heat),N(interval.CombinedClosure),N(p.ChargeResidual),N(p.FastResidual),N(p.SlowResidual),N(p.ThermalResidual)));
            }
            return text.ToString();
        }
    }
}
