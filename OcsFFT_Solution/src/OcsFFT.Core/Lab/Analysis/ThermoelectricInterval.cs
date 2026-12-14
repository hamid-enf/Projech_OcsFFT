using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ThermoelectricConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CombinedClosure => TerminalWork-Reconstructed.FieldIncrement-Reconstructed.FieldDefect-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork;
        public ThermoelectricInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial thermoelectric receipt required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.Thermoelectric??throw new ArgumentException("Independent thermoelectric module required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double S(string key) => point.State(run.Layout,part,key);
            double P(string key) => previous.State(run.Layout,part,key);
            double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            double old=previous.NodeVolts[part.Node("P")]-previous.NodeVolts[part.Node("N")];
            Reconstructed=new ThermoelectricConstitutive(model,Step,volts,old,S(ThermoelectricModel.Current),P(ThermoelectricModel.Current),S(ThermoelectricModel.Hot),P(ThermoelectricModel.Hot),S(ThermoelectricModel.Cold),P(ThermoelectricModel.Cold),part.Environment.At((Start+End)*.5));
            TerminalWork=Step*ThermoelectricModel.Pins.Sum(pin=>point.NodeVolts[part.Node(pin)]*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(point.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(point.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!point.Observations.TryGetValue(component+".thermoelectric."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing actual thermoelectric observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual reciprocal two-face interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; actual branch current "+N(p.BranchAmps)+" A, total terminal current "+N(p.TerminalAmps)+" A");
            text.AppendLine("Hot/cold face "+N(p.HotKelvin)+" / "+N(p.ColdKelvin)+" K; hot/cold reservoir "+N(p.HotReservoir)+" / "+N(p.ColdReservoir)+" K");
            text.AppendLine("Actual electrical voltage / opposing Seebeck voltage "+N(p.Volts)+" / "+N(p.SeebeckVolts)+" V");
            text.AppendLine("Joule / insulation heat "+N(p.JouleHeat)+" / "+N(p.LeakHeat)+" W; hot/cold Peltier transport "+N(p.HotPeltier)+" / "+N(p.ColdPeltier)+" W");
            text.AppendLine("Internal conduction hot-to-cold "+N(p.Conduction)+" W; signed hot/cold reservoir exports "+N(p.HotAmbient)+" / "+N(p.ColdAmbient)+" W");
            text.AppendLine("Actual all-terminal input "+N(TerminalWork)+" J; field increment / numerical BE defect "+N(p.FieldIncrement)+" / "+N(p.FieldDefect)+" J");
            text.AppendLine("Two-face sensible increment / reservoir export "+N(p.ThermalIncrement)+" / "+N(p.AmbientWork)+" J; combined closure "+N(CombinedClosure)+" J");
            text.AppendLine("Electrical / hot / cold residual "+N(p.ElectricalResidual)+" V / "+N(p.HotResidual)+" W / "+N(p.ColdResidual)+" W; algebraic residual-work identity "+N(p.ResidualIdentity)+" J");
            text.AppendLine("Entropy production "+N(p.EntropyGeneration)+" W/K; entropy balance with explicit method defect "+N(p.EntropyClosure)+" J/K");
            text.AppendLine("Pin reconstruction "+N(MaximumPinResidual)+" A; maximum mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("Reuses the published stamp evaluator: this is receipt consistency, not independent law verification. Positive P-to-N current pumps from geometrically cold face to hot face for positive alpha. Face names do not force temperature ordering. Initial energy is not a source receipt. Peltier transport is signed internal transfer/conversion, not extra dissipated heat. Numerical field and entropy defects are not thermal generation. Reservoir exports can be negative and are explicit external thermal work boundaries.");
            return text.ToString();
        }
    }
    public sealed class ThermoelectricHistory
    {
        public System.Collections.Generic.IReadOnlyList<ThermoelectricInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.Reconstructed.FieldDefect);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public ThermoelectricHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Nonempty actual thermoelectric history required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ThermoelectricInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual reciprocal module energy and entropy window\n");
            text.AppendLine("Terminal work "+N(TerminalWork)+" J; field increment "+N(FieldIncrement)+" J; BE defect "+N(FieldDefect)+" J");
            text.AppendLine("Two-face sensible increment "+N(ThermalIncrement)+" J; reservoir export "+N(AmbientWork)+" J; energy closure "+N(Closure)+" J");
            text.AppendLine("Internal irreversible heat "+N(Intervals.Sum(p=>p.Step*(p.Reconstructed.JouleHeat+p.Reconstructed.LeakHeat)))+" J (already included in thermal balance; do not subtract twice)");
            text.AppendLine("Entropy generated "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.EntropyGeneration))+" J/K; entropy change "+N(Intervals.Sum(p=>p.Reconstructed.EntropyIncrement))+" J/K; entropy export "+N(Intervals.Sum(p=>p.Reconstructed.EntropyExport))+" J/K");
            text.AppendLine("Entropy method defect "+N(Intervals.Sum(p=>p.Reconstructed.EntropyMethodDefect))+" J/K; entropy closure "+N(Intervals.Sum(p=>p.Reconstructed.EntropyClosure))+" J/K");
            text.AppendLine("Finite windows may release initial electric, magnetic or thermal energy. Signed power alone does not qualify cooling performance or generator efficiency. No absolute temperature reference energy is counted as newly delivered work.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,field_increment_J,BE_defect_J,thermal_increment_J,reservoir_export_J,closure_J,entropy_generation_JpK,entropy_change_JpK,entropy_export_JpK,entropy_method_defect_JpK\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.FieldIncrement),N(p.FieldDefect),N(p.ThermalIncrement),N(p.AmbientWork),N(interval.CombinedClosure),N(interval.Step*p.EntropyGeneration),N(p.EntropyIncrement),N(p.EntropyExport),N(p.EntropyMethodDefect)));
            }
            return text.ToString();
        }
    }
}
