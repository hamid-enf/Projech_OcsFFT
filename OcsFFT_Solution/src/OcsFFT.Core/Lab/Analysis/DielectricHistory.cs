using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricEndpoint
    {
        public double Seconds { get; }
        public bool HasInterval { get; }
        public double Volts { get; }
        public double Polarization { get; }
        public double Temperature { get; }
        public double FastCharge { get; }
        public double PolarizationCharge { get; }
        public double StoredFieldEnergy { get; }
        public DielectricIntervalReceipt Interval { get; }
        internal DielectricEndpoint(PhysicalAssemblyRun run,AssemblyComponent part,DielectricRelaxationPath path,int index)
        {
            var sample=run.Samples[index];
            Seconds=sample.Seconds;
            HasInterval=sample.HasIntervalReceipt;
            Volts=sample.NodeVolts[part.Node(path.PositivePin)]-sample.NodeVolts[part.Node(path.NegativePin)];
            Polarization=sample.State(run.Layout,part,path.PolarizationKey);
            Temperature=sample.State(run.Layout,part,path.TemperatureKey);
            FastCharge=path.Value("fastCapacitance")*Volts;
            PolarizationCharge=path.Value("relaxationCapacitance")*Polarization;
            StoredFieldEnergy=.5*(FastCharge*Volts+PolarizationCharge*Polarization);
            if(index>0) Interval=new DielectricIntervalReceipt(run,part.Id,path.Id,index);
            else if(HasInterval) throw new ArgumentException("Initial dielectric endpoint unexpectedly carries an interval receipt.");
        }
    }
    public sealed class DielectricHistory
    {
        public string Component { get; }
        public string Path { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<DielectricEndpoint> Points { get; }
        public double RepresentedSeconds { get; }
        public double TerminalWork { get; }
        public double FieldIncrement { get; }
        public double MethodDefect { get; }
        public double RelaxationHeat { get; }
        public double RetainedLeakageHeat { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ElectricalClosure => TerminalWork-FieldIncrement-MethodDefect-RelaxationHeat-RetainedLeakageHeat;
        public double ThermalClosure => RelaxationHeat+RetainedLeakageHeat-ThermalIncrement-AmbientWork;
        public double CombinedClosure => TerminalWork-FieldIncrement-MethodDefect-ThermalIncrement-AmbientWork;
        public double MaximumAbsoluteIntervalClosure { get; }
        public double MaximumAbsolutePolarizationResidual { get; }
        public double MaximumAbsoluteThermalResidual { get; }
        public double MaximumAbsoluteVoltage { get; }
        public double MaximumKelvin { get; }
        public bool LeakageRetained { get; }
        public DielectricHistory(PhysicalAssemblyRun run,string componentId,string pathId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted dielectric trajectory required.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var path=component.Coupled?.Dielectrics?.Paths.SingleOrDefault(p=>p.Id==pathId)??throw new ArgumentException("Existing actual dielectric path required.");
            Component=componentId;
            Path=pathId;
            var points=Enumerable.Range(0,run.Samples.Count).Select(i=>new DielectricEndpoint(run,component,path,i)).ToArray();
            var intervals=points.Skip(1).Select(p=>p.Interval).ToArray();
            for(int index=1;index<intervals.Length;index++)
                if(intervals[index].Start!=intervals[index-1].End) throw new ArgumentException("Accepted dielectric interval inventory has a gap.");
            Points=Array.AsReadOnly(points);
            CompleteRun=run.IsComplete;
            RepresentedSeconds=points.Last().Seconds-points.First().Seconds;
            TerminalWork=intervals.Sum(i=>i.TerminalWork);
            FieldIncrement=points.Last().StoredFieldEnergy-points.First().StoredFieldEnergy;
            MethodDefect=intervals.Sum(i=>i.MethodDefect);
            RelaxationHeat=intervals.Sum(i=>i.RelaxationHeat);
            RetainedLeakageHeat=intervals.Sum(i=>i.LeakageHeat);
            ThermalIncrement=path.Value("thermalCapacity")*(points.Last().Temperature-points.First().Temperature);
            AmbientWork=intervals.Sum(i=>i.AmbientWork);
            MaximumAbsoluteIntervalClosure=intervals.Max(i=>Math.Abs(i.CombinedClosure));
            MaximumAbsolutePolarizationResidual=intervals.Max(i=>Math.Abs(i.PolarizationResidual));
            MaximumAbsoluteThermalResidual=intervals.Max(i=>Math.Abs(i.ThermalResidual));
            MaximumAbsoluteVoltage=points.Max(i=>Math.Abs(i.Volts));
            MaximumKelvin=points.Max(i=>i.Temperature);
            LeakageRetained=path.HasRetainedConductiveLeakage;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented dielectric history / "+Component+" / "+Path+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; represented endpoints = "+Points.Count+"; represented duration = "+N(RepresentedSeconds)+" s");
            text.AppendLine("Terminal absorbed work = "+N(TerminalWork)+" J; actual field storage increment = "+N(FieldIncrement)+" J");
            text.AppendLine("Explicit BE defect = "+N(MethodDefect)+" J; relaxation resistor heat = "+N(RelaxationHeat)+" J");
            text.AppendLine("Retained conductive leakage heat = "+(LeakageRetained?N(RetainedLeakageHeat)+" J":"Unknown / omitted from modeled heat, not verified zero"));
            text.AppendLine("Actual thermal storage increment = "+N(ThermalIncrement)+" J; signed ambient export = "+N(AmbientWork)+" J");
            text.AppendLine("Cumulative electrical / thermal / combined closures = "+N(ElectricalClosure)+" / "+N(ThermalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Maximum absolute accepted interval combined closure = "+N(MaximumAbsoluteIntervalClosure)+" J");
            text.AppendLine("Maximum absolute polarization / thermal residual = "+N(MaximumAbsolutePolarizationResidual)+" A / "+N(MaximumAbsoluteThermalResidual)+" W");
            text.AppendLine("Maximum represented absolute terminal V = "+N(MaximumAbsoluteVoltage)+" V; maximum represented T = "+N(MaximumKelvin)+" K");
            text.AppendLine("Heat generated in the explicit resistors flows into the independent thermal state. It must NOT also be subtracted as an external loss in the combined field+thermal identity. Ambient export is signed and may be negative when the prescribed environment supplies heat.");
            text.AppendLine("These are actual accepted endpoint/bounded-model receipts, not measured common-mode immunity, certified insulation, a manufacturer dielectric rating or a claim about unrepresented time.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,path,time_s,has_interval,voltage_v,polarization_v,temperature_k,fast_charge_c,polarization_charge_c,stored_field_j,total_added_a,fast_displacement_a,relaxation_a,retained_leakage_a,terminal_work_j,field_increment_j,BE_defect_j,relaxation_heat_j,retained_leakage_heat_j,thermal_increment_j,ambient_export_j,electrical_closure_j,thermal_closure_j,combined_closure_j,polarization_residual_a,thermal_residual_w\n");
            foreach(var point in Points)
            {
                var fields=new List<string> {Q(Component),Q(Path),N(point.Seconds),point.HasInterval?"true":"false",N(point.Volts),N(point.Polarization),N(point.Temperature),N(point.FastCharge),N(point.PolarizationCharge),N(point.StoredFieldEnergy)};
                if(point.Interval!=null)
                {
                    var r=point.Interval;
                    fields.AddRange(new[] {r.TotalAmps,r.FastAmps,r.RelaxationAmps}.Select(N));
                    fields.Add(r.RetainedLeakageAmps.HasValue?N(r.RetainedLeakageAmps.Value):"");
                    fields.AddRange(new[] {r.TerminalWork,r.FieldIncrement,r.MethodDefect,r.RelaxationHeat}.Select(N));
                    fields.Add(LeakageRetained?N(r.LeakageHeat):"");
                    fields.AddRange(new[] {r.ThermalIncrement,r.AmbientWork,r.ElectricalClosure,r.ThermalClosure,r.CombinedClosure,r.PolarizationResidual,r.ThermalResidual}.Select(N));
                }
                else fields.AddRange(Enumerable.Repeat("",16));
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
