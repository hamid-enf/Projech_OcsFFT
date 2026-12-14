using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerHistory
    {
        public IReadOnlyList<OpticalCouplerInterval> Intervals { get; }
        public double TerminalWork => Intervals.Sum(p=>p.TerminalWork);
        public double FieldIncrement => Intervals.Sum(p=>p.FieldIncrement);
        public double FieldDefect => Intervals.Sum(p=>p.FieldDefect);
        public double OpticalIncrement => Intervals.Sum(p=>p.OpticalIncrement);
        public double ThermalIncrement => Intervals.Sum(p=>p.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.AmbientWork);
        public double EmittedWork => Intervals.Sum(p=>p.Step*p.Emitted);
        public double AbsorbedWork => Intervals.Sum(p=>p.Step*p.Absorbed);
        public double EscapedWork => Intervals.Sum(p=>p.Step*p.Escaped);
        public double LedHeatWork => Intervals.Sum(p=>p.Step*p.LedHeat);
        public double DetectorHeatWork => Intervals.Sum(p=>p.Step*p.OutputHeat);
        public double BarrierHeatWork => Intervals.Sum(p=>p.Step*p.BarrierHeat);
        public double InterdieWork => Intervals.Sum(p=>p.Step*p.InterdieWatts);
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-OpticalIncrement-ThermalIncrement-AmbientWork-EscapedWork;
        public OpticalCouplerHistory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty optical-coupler work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new OpticalCouplerInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual four-pin electrical / optical / two-die thermal history\n");
            text.AppendLine("Window ["+N(Intervals[0].Start)+", "+N(Intervals.Last().End)+"] s; accepted intervals "+Intervals.Count);
            text.AppendLine("All-terminal input work "+N(TerminalWork)+" J; electrical field increment "+N(FieldIncrement)+" J; BE field defect "+N(FieldDefect)+" J");
            text.AppendLine("Optical inventory increment "+N(OpticalIncrement)+" J; emitted/absorbed/escaped work "+N(EmittedWork)+" / "+N(AbsorbedWork)+" / "+N(EscapedWork)+" J");
            text.AppendLine("LED/output/barrier physical heat work "+N(LedHeatWork)+" / "+N(DetectorHeatWork)+" / "+N(BarrierHeatWork)+" J; signed internal LED-to-detector transfer "+N(InterdieWork)+" J");
            text.AppendLine("Total die sensible-energy increment "+N(ThermalIncrement)+" J; signed ambient export "+N(AmbientWork)+" J; total closure "+N(Closure)+" J");
            text.AppendLine("Maximum accepted electrical closure "+N(Intervals.Max(p=>Math.Abs(p.ElectricalClosure)))+" J; optical closure "+N(Intervals.Max(p=>Math.Abs(p.OpticalClosure)))+" J; total closure "+N(Intervals.Max(p=>Math.Abs(p.CombinedClosure)))+" J");
            text.AppendLine("Maximum independently reconstructed pin-current residual "+N(Intervals.Max(p=>p.MaximumPinResidual))+" A; mixed-unit observation residual "+N(Intervals.Max(p=>p.MaximumObservationResidual)));
            text.AppendLine("Emitted/absorbed optical work and interdie heat are internal transfers, not extra external energy sources. Escaped light is exported energy. Detector electrical dissipation comes from the real output circuit; this is not optical power gain or CTR efficiency. Initial optical inventory can discharge with the LED off and must not be called generated input energy. Signed ambient work may be inward; method defect is never heat.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,input_V,junction_V,led_A,output_V,output_A,output_S,led_K,detector_K,ambient_K,optical_J,optical_increment_J,emitted_W,absorbed_W,escaped_W,terminal_J,field_increment_J,field_defect_J,thermal_increment_J,ambient_J,total_closure_J\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.InputVolts),N(p.JunctionVolts),N(p.LedCurrent),N(p.OutputVolts),N(p.OutputCurrent),N(p.OutputSiemens),N(p.LedKelvin),N(p.DetectorKelvin),N(p.Ambient),N(p.OpticalEnergy),N(p.OpticalIncrement),N(p.Emitted),N(p.Absorbed),N(p.Escaped),N(p.TerminalWork),N(p.FieldIncrement),N(p.FieldDefect),N(p.ThermalIncrement),N(p.AmbientWork),N(p.CombinedClosure)));
            return text.ToString();
        }
    }
}
