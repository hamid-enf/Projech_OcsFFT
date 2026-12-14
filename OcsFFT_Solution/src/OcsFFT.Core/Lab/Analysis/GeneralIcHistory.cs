using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcHistory
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<GeneralIcInterval> Intervals { get; }
        public double InitialPinCapacitorEnergy { get; }
        public double InitialJunctionKelvin { get; }
        public double InitialThermalReferenceEnergy { get; }
        public double InitialDrivenWord { get; }
        public double InitialShiftWord { get; }
        public double TerminalWork { get; }
        public double ThermalIncrement { get; }
        public double CapacitorIncrement { get; }
        public double MethodDefect { get; }
        public double AmbientWork { get; }
        public double PhysicalHeatWork { get; }
        public double CombinedClosure => TerminalWork-ThermalIncrement-CapacitorIncrement-MethodDefect-AmbientWork;
        public double MaximumPinResidual { get; }
        public int GrayEndpoints { get; }
        public double RepresentedGraySeconds { get; }
        public double EnabledSeconds { get; }
        public double RepresentedSeconds { get; }
        public GeneralIcHistory(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted general IC trajectory required.");
            var values=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new GeneralIcInterval(run,component,i)).ToArray();
            for(int i=1;i<values.Length;i++)
                if(values[i].Start!=values[i-1].End) throw new ArgumentException("Accepted general IC interval inventory is not contiguous.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.GeneralIc;
            var initial=run.Samples[0];
            InitialJunctionKelvin=initial.State(run.Layout,part,GeneralIcModel.Junction);
            InitialThermalReferenceEnergy=model.V("thermalCapacity")*(InitialJunctionKelvin-model.V("referenceKelvin"));
            InitialPinCapacitorEnergy=model.Pins.Where(p=>p!="VDD"&&p!="VSS").Sum(pin=>.5*model.V("pinCapacitance")*Math.Pow(initial.NodeVolts[part.Node(pin)]-initial.NodeVolts[part.Node("VSS")],2));
            InitialDrivenWord=initial.NextMemory.Get(GeneralIcHybrid.Key(component,"driven"));
            InitialShiftWord=initial.NextMemory.Get(GeneralIcHybrid.Key(component,"shift"));
            Component=component;
            Function=values[0].Function;
            CompleteRun=run.IsComplete;
            Intervals=Array.AsReadOnly(values);
            TerminalWork=values.Sum(p=>p.ActualTerminalWork);
            ThermalIncrement=values.Sum(p=>p.ThermalIncrement);
            CapacitorIncrement=values.Sum(p=>p.PinCapacitorIncrement);
            MethodDefect=values.Sum(p=>p.PinCapacitorDefect);
            AmbientWork=values.Sum(p=>p.AmbientWork);
            PhysicalHeatWork=values.Sum(p=>p.Step*p.HeatWatts);
            MaximumPinResidual=values.Max(p=>p.MaximumPinReconstructionResidual);
            GrayEndpoints=values.Count(p=>p.GrayInputs>0);
            RepresentedGraySeconds=values.Where(p=>p.GrayInputs>0).Sum(p=>p.Step);
            EnabledSeconds=values.Where(p=>p.IntervalEnabled).Sum(p=>p.Step);
            RepresentedSeconds=values.Sum(p=>p.Step);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite-pin general IC represented history / "+Component+" / "+Function+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; represented intervals = "+Intervals.Count+"; duration = "+N(RepresentedSeconds)+" s");
            text.AppendLine("Explicit initial pin-capacitor field energy = "+N(InitialPinCapacitorEnergy)+" J; junction state = "+N(InitialJunctionKelvin)+" K; signed thermal offset from retained reference = "+N(InitialThermalReferenceEnergy)+" J");
            text.AppendLine("Explicit initial driven / shift words = "+N(InitialDrivenWord)+" / "+N(InitialShiftWord)+"; these are assumptions, not a manufacturer power-up or solved DC equilibrium guarantee.");
            text.AppendLine("Actual terminal work = "+N(TerminalWork)+" J");
            text.AppendLine("Junction thermal / pin-capacitor increments = "+N(ThermalIncrement)+" / "+N(CapacitorIncrement)+" J");
            text.AppendLine("Signed ambient export / pin-capacitor method defect = "+N(AmbientWork)+" / "+N(MethodDefect)+" J");
            text.AppendLine("Combined closure = "+N(CombinedClosure)+" J; max absolute represented interval closure = "+N(Intervals.Max(p=>Math.Abs(p.CombinedClosure)))+" J");
            text.AppendLine("Actual physical resistor/idle heat transferred internally = "+N(PhysicalHeatWork)+" J; do not add it again as an external loss.");
            text.AppendLine("Actual junction temperature range = "+N(Intervals.Min(p=>p.Kelvin))+" .. "+N(Intervals.Max(p=>p.Kelvin))+" K");
            text.AppendLine("Represented enabled duration = "+N(EnabledSeconds)+" s; gray-band endpoint count = "+GrayEndpoints+"; endpoint-held gray exposure = "+N(RepresentedGraySeconds)+" s");
            text.AppendLine("Maximum independently reconstructed pin-current residual = "+N(MaximumPinResidual)+" A");
            text.AppendLine("Gray exposure and digital changes are represented accepted endpoint evidence, not analog metastability duration or localization of hidden input crossings. Digital logical correctness does not establish manufacturer thresholds, delays, noise immunity or current ratings.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,function,start_s,end_s,supply_V,junction_K,ambient_K,interval_word,next_word,next_latch,next_shift,enabled,gray_inputs,pending,due_s,heat_W,terminal_work_J,pin_C_increment_J,pin_C_defect_J,thermal_increment_J,ambient_export_J,electrical_closure_J,combined_closure_J,max_pin_residual_A\n");
            foreach(var p in Intervals)
            {
                var fields=new List<string> {InstrumentationComplexSystem.Quote(Component),Function.ToString()};
                fields.AddRange(new[] {p.Start,p.End,p.Supply,p.Kelvin,p.Ambient}.Select(N));
                fields.AddRange(new[] {p.DrivenWord,p.CommittedWord,p.CommittedLatch,p.CommittedShift}.Select(v=>v.ToString(CultureInfo.InvariantCulture)));
                fields.Add(p.IntervalEnabled?"true":"false");
                fields.Add(p.GrayInputs.ToString(CultureInfo.InvariantCulture));
                fields.Add(p.CommittedPending?"true":"false");
                fields.Add(p.CommittedDue.HasValue?N(p.CommittedDue.Value):"");
                fields.AddRange(new[] {p.HeatWatts,p.ActualTerminalWork,p.PinCapacitorIncrement,p.PinCapacitorDefect,p.ThermalIncrement,p.AmbientWork,p.ElectricalClosure,p.CombinedClosure,p.MaximumPinReconstructionResidual}.Select(N));
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
        public string PinsCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,pin,relative_to_VSS_V,actual_into_device_A,displacement_A,remaining_conduction_A\n");
            foreach(var p in Intervals)
                foreach(var pin in p.ActualPinCurrents)
                    text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),N(p.Start),N(p.End),pin.Key,N(p.PinVoltages[pin.Key]),N(pin.Value),N(p.DisplacementCurrents[pin.Key]),N(pin.Value-p.DisplacementCurrents[pin.Key])}));
            return text.ToString();
        }
        public string BranchesCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,branch,from,to,voltage_V,current_A,resistance_ohms,heat_W,heat_J\n");
            foreach(var p in Intervals)
                foreach(var branch in p.Branches)
                    text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),N(p.Start),N(p.End),branch.Name,branch.From,branch.To,N(branch.Voltage),N(branch.Amps),N(branch.Ohms),N(branch.Watts),N(p.Step*branch.Watts)}));
            return text.ToString();
        }
    }
}
