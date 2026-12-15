using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ShuntReferenceConstitutive Reconstructed { get; }
        public double TerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double CombinedClosure => TerminalWork-Reconstructed.FieldIncrement-Reconstructed.FieldDefect-Reconstructed.ThermalIncrement-Reconstructed.AmbientWork;
        public ShuntReferenceInterval(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial shunt-reference interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent depletion shunt reference required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Component=component;
            Start=old.Seconds;
            End=p.Seconds;
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            double ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            Reconstructed=new ShuntReferenceConstitutive(m,Step,v,ov,p.State(run.Layout,part,ShuntReferenceModel.Junction),old.State(run.Layout,part,ShuntReferenceModel.Junction),p.State(run.Layout,part,ShuntReferenceModel.Temperature),old.State(run.Layout,part,ShuntReferenceModel.Temperature),part.Environment.At((Start+End)*.5));
            TerminalWork=Step*ShuntReferenceModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=Math.Max(Math.Abs(p.TerminalCurrents[component+":P"]-Reconstructed.TerminalAmps),Math.Abs(p.TerminalCurrents[component+":N"]+Reconstructed.TerminalAmps));
            double maximum=0;
            foreach(var observation in Reconstructed.Observations)
            {
                if(!p.Observations.TryGetValue(component+".shunt-reference."+observation.Key,out var actual)||actual.Unit!=observation.Value.Unit) throw new ArgumentException("Missing/differently dimensioned actual shunt-reference observation "+observation.Key);
                maximum=Math.Max(maximum,Math.Abs(actual.Value-observation.Value.Value));
            }
            MaximumObservationResidual=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Reconstructed;
            var text=new StringBuilder(Component+" actual avalanche/depletion reference interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; actual terminal / junction "+N(p.Volts)+" / "+N(p.JunctionVolts)+" V; die/chamber "+N(p.Kelvin)+" / "+N(p.Ambient)+" K");
            text.AppendLine("Terminal / lead / conductive junction current "+N(p.TerminalAmps)+" / "+N(p.LeadAmps)+" / "+N(p.JunctionAmps)+" A");
            text.AppendLine("Avalanche / forward / depletion-charge current "+N(p.AvalancheAmps)+" / "+N(p.ForwardAmps)+" / "+N(p.ChargeAmps)+" A");
            text.AppendLine("Lead / junction / insulation heat "+N(p.LeadHeat)+" / "+N(p.JunctionHeat)+" / "+N(p.InsulationHeat)+" W");
            text.AppendLine("All-pin input "+N(TerminalWork)+" J; stored field increment "+N(p.FieldIncrement)+" J; nonlinear charge BE defect "+N(p.FieldDefect)+" J");
            text.AppendLine("Sensible increment / ambient export "+N(p.ThermalIncrement)+" / "+N(p.AmbientWork)+" J; combined closure "+N(CombinedClosure)+" J");
            text.AppendLine("Junction KCL "+N(p.JunctionResidual)+" A; thermal equation "+N(p.ThermalResidual)+" J; closure minus residual-work identity "+N(p.Closure-p.ResidualWork)+" J");
            text.AppendLine("Pin reconstruction "+N(MaximumPinResidual)+" A; maximum mixed-unit observation difference "+N(MaximumObservationResidual));
            text.AppendLine("Reuses the published constitutive evaluator for receipt consistency, not independent law validation. Neither source EMF nor knee parameter is substituted for actual terminal voltage. Charge is integrated as q(V), not frozen C(V)*deltaV. Its numerical method defect is not physical junction heating. Initial charge/temperature is explicit inventory, not input work. Reverse/forward terminal polarity is supported only within declared model bounds; no precision reference, noise, safety or device-rating certification is implied.");
            return text.ToString();
        }
    }
    public sealed class ShuntReferenceHistory
    {
        public IReadOnlyList<ShuntReferenceInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.Reconstructed.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.Reconstructed.FieldDefect);
        public double ThermalIncrement => Intervals.Sum(p=>p.Reconstructed.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.Reconstructed.AmbientWork);
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public ShuntReferenceHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty shunt-reference window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ShuntReferenceInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual shunt-reference accepted energy history\nTerminal input "+N(TerminalWork)+" J; field increment "+N(FieldIncrement)+" J; charge-method defect "+N(FieldDefect)+" J\nSensible increment "+N(ThermalIncrement)+" J; signed ambient export "+N(AmbientWork)+" J; closure "+N(Closure)+" J\nPhysical internal heat "+N(Intervals.Sum(p=>p.Step*p.Reconstructed.Heat))+" J (already enters thermal storage/export; do not subtract twice)\nMaximum interval closure "+N(Intervals.Max(p=>Math.Abs(p.CombinedClosure)))+" J\nStored initial charge can return energy to a source even though the conductive law is passive. Signed transient work is not a reference efficiency or long-term thermal rating. This reconstruction does not establish timestep convergence or experimental calibration.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,terminal_J,field_increment_J,charge_BE_J,sensible_increment_J,ambient_export_J,heat_W,closure_J,junction_KCL_A,thermal_residual_J\n");
            foreach(var interval in Intervals)
            {
                var p=interval.Reconstructed;
                text.AppendLine(string.Join(",",N(interval.Start),N(interval.End),N(interval.TerminalWork),N(p.FieldIncrement),N(p.FieldDefect),N(p.ThermalIncrement),N(p.AmbientWork),N(p.Heat),N(interval.CombinedClosure),N(p.JunctionResidual),N(p.ThermalResidual)));
            }
            return text.ToString();
        }
    }
}
