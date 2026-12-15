using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicPortRow
    {
        public double Seconds { get; }
        public double CathodeAmps { get; }
        public double AnodeAmps { get; }
        public double CathodeVolts { get; }
        public double AnodeVolts { get; }
        public double Kcl => CathodeAmps+AnodeAmps;
        public double AllPinPower => CathodeVolts*CathodeAmps+AnodeVolts*AnodeAmps;
        public double DifferentialPower => (CathodeVolts-AnodeVolts)*CathodeAmps;
        public double ReferenceDifference => AllPinPower-DifferentialPower;
        public double CommonModeVolts => .5*(CathodeVolts+AnodeVolts);
        public double ShiftedPower { get; }
        public double GaugeDifference => ShiftedPower-AllPinPower;
        internal PhotovoltaicPortRow(PhysicalAssemblyRun run,string component,int endpoint,double shift)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.Photovoltaic==null) throw new ArgumentException("Independent two-terminal illuminated junction required.");
            var sample=run.Samples[endpoint];
            Seconds=sample.Seconds;
            CathodeAmps=sample.TerminalCurrents[component+":P"];
            AnodeAmps=sample.TerminalCurrents[component+":N"];
            CathodeVolts=sample.NodeVolts[part.Node("P")];
            AnodeVolts=sample.NodeVolts[part.Node("N")];
            ShiftedPower=(CathodeVolts+shift)*CathodeAmps+(AnodeVolts+shift)*AnodeAmps;
        }
    }
    public sealed class PhotovoltaicPortReview
    {
        public IReadOnlyList<PhotovoltaicPortRow> Rows { get; }
        public double GaugeShift { get; }
        public PhotovoltaicPortReview(PhysicalAssemblyRun run,string component,double gaugeShift)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(gaugeShift)||Math.Abs(gaugeShift)>1000) throw new ArgumentException("Actual retained port receipts and explicit bounded gauge shift required.");
            GaugeShift=gaugeShift;
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new PhotovoltaicPortRow(run,component,i,gaugeShift)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual illuminated photovoltaic all-pin electrical port review\n");
            text.AppendLine("Maximum terminal KCL "+N(Rows.Max(p=>Math.Abs(p.Kcl)))+" A");
            text.AppendLine("Maximum all-pin versus differential power difference "+N(Rows.Max(p=>Math.Abs(p.ReferenceDifference)))+" W");
            text.AppendLine("Explicit common reference shift "+N(GaugeShift)+" V; maximum power change "+N(Rows.Max(p=>Math.Abs(p.GaugeDifference)))+" W");
            text.AppendLine("Cathode P and anode N are both actual graph terminals. No global ground is silently attached to N. All-pin power is gauge invariant when terminal KCL closes; finite differences can expose KCL or floating-point errors rather than constitutive heat. A uniform voltage-reference shift is an algebraic receipt operation only, not a rewired or rerun circuit, isolation proof, common-mode withstand or commercial package certification. Negative input power can convert absorbed light or release declared initial stores and is not negative junction dissipation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,cathode_V,anode_V,cathode_A,anode_A,KCL_A,all_pin_W,differential_W,power_difference_W,common_mode_V,shifted_power_W,gauge_difference_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.CathodeVolts),N(p.AnodeVolts),N(p.CathodeAmps),N(p.AnodeAmps),N(p.Kcl),N(p.AllPinPower),N(p.DifferentialPower),N(p.ReferenceDifference),N(p.CommonModeVolts),N(p.ShiftedPower),N(p.GaugeDifference)));
            return text.ToString();
        }
    }
}
