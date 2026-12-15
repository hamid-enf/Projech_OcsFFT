using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellPortRow
    {
        public double Seconds { get; }
        public double PositiveAmps { get; }
        public double NegativeAmps { get; }
        public double PositiveVolts { get; }
        public double NegativeVolts { get; }
        public double Kcl => PositiveAmps+NegativeAmps;
        public double AllPinPower => PositiveVolts*PositiveAmps+NegativeVolts*NegativeAmps;
        public double DifferentialPower => (PositiveVolts-NegativeVolts)*PositiveAmps;
        public double ReferenceDifference => AllPinPower-DifferentialPower;
        public double CommonModeVolts => .5*(PositiveVolts+NegativeVolts);
        public double ShiftedPower { get; }
        public double GaugeDifference => ShiftedPower-AllPinPower;
        internal ElectrochemicalCellPortRow(PhysicalAssemblyRun run,string component,int endpoint,double shift)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.ElectrochemicalCell==null) throw new ArgumentException("Independent two-terminal electrochemical cell required.");
            var sample=run.Samples[endpoint];
            Seconds=sample.Seconds;
            PositiveAmps=sample.TerminalCurrents[component+":P"];
            NegativeAmps=sample.TerminalCurrents[component+":N"];
            PositiveVolts=sample.NodeVolts[part.Node("P")];
            NegativeVolts=sample.NodeVolts[part.Node("N")];
            ShiftedPower=(PositiveVolts+shift)*PositiveAmps+(NegativeVolts+shift)*NegativeAmps;
        }
    }
    public sealed class ElectrochemicalCellPortReview
    {
        public IReadOnlyList<ElectrochemicalCellPortRow> Rows { get; }
        public double GaugeShift { get; }
        public ElectrochemicalCellPortReview(PhysicalAssemblyRun run,string component,double gaugeShift)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(gaugeShift)||Math.Abs(gaugeShift)>1000) throw new ArgumentException("Actual retained port receipts and explicit bounded gauge shift required.");
            GaugeShift=gaugeShift;
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrochemicalCellPortRow(run,component,i,gaugeShift)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite-charge cell all-pin electrical port review\n");
            text.AppendLine("Maximum terminal KCL "+N(Rows.Max(p=>Math.Abs(p.Kcl)))+" A");
            text.AppendLine("Maximum all-pin versus differential power difference "+N(Rows.Max(p=>Math.Abs(p.ReferenceDifference)))+" W");
            text.AppendLine("Explicit common reference shift "+N(GaugeShift)+" V; maximum power change "+N(Rows.Max(p=>Math.Abs(p.GaugeDifference)))+" W");
            text.AppendLine("Positive P and negative N are both actual graph terminals. No global ground is silently attached to N. All-pin power is gauge invariant when terminal KCL closes; finite differences can expose KCL or floating-point errors rather than constitutive heat. A uniform voltage-reference shift is an algebraic receipt operation only, not a rewired or rerun circuit, isolation proof, common-mode withstand or commercial package certification. Negative input power can release declared chemical, polarization and pin energy and is not negative physical dissipation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,positive_V,negative_V,positive_A,negative_A,KCL_A,all_pin_W,differential_W,power_difference_W,common_mode_V,shifted_power_W,gauge_difference_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.PositiveVolts),N(p.NegativeVolts),N(p.PositiveAmps),N(p.NegativeAmps),N(p.Kcl),N(p.AllPinPower),N(p.DifferentialPower),N(p.ReferenceDifference),N(p.CommonModeVolts),N(p.ShiftedPower),N(p.GaugeDifference)));
            return text.ToString();
        }
    }
}
