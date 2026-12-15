using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellProjectionRow
    {
        public double Seconds { get; }
        public double Volts { get; }
        public double OpenCircuit { get; }
        public double Fast { get; }
        public double Slow { get; }
        public double OhmicDrop { get; }
        public double VoltageIdentity => OpenCircuit-Fast-Slow-OhmicDrop-Volts;
        public double TerminalAmps { get; }
        public double DeliveredAmps { get; }
        public double PinAmps { get; }
        public double InsulationAmps { get; }
        public double CurrentIdentity => TerminalAmps+DeliveredAmps-PinAmps-InsulationAmps;
        internal ElectrochemicalCellProjectionRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var interval=new ElectrochemicalCellInterval(run,component,endpoint);
            var p=interval.Reconstructed;
            Seconds=run.Samples[endpoint].Seconds;
            Volts=p.Volts;
            OpenCircuit=p.OpenCircuitVolts;
            Fast=p.FastVolts;
            Slow=p.SlowVolts;
            OhmicDrop=p.OpenCircuitVolts-p.FastVolts-p.SlowVolts-p.Volts;
            TerminalAmps=run.Samples[endpoint].TerminalCurrents[component+":P"];
            DeliveredAmps=p.DeliveredAmps;
            PinAmps=p.PinChargeAmps;
            InsulationAmps=p.InsulationAmps;
        }
    }
    public sealed class ElectrochemicalCellProjectionReview
    {
        public IReadOnlyList<ElectrochemicalCellProjectionRow> Rows { get; }
        public ElectrochemicalCellProjectionReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted cell intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrochemicalCellProjectionRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual terminal versus reversible OCV and polarization decomposition\n");
            text.AppendLine("Maximum voltage decomposition arithmetic residual "+N(Rows.Max(p=>Math.Abs(p.VoltageIdentity)))+" V; maximum actual terminal-current decomposition "+N(Rows.Max(p=>Math.Abs(p.CurrentIdentity)))+" A");
            text.AppendLine("Actual terminal range "+N(Rows.Min(p=>p.Volts))+" .. "+N(Rows.Max(p=>p.Volts))+" V; reversible OCV range "+N(Rows.Min(p=>p.OpenCircuit))+" .. "+N(Rows.Max(p=>p.OpenCircuit))+" V");
            text.AppendLine("The ohmic drop is reconstructed from the same accepted voltage identity, so that voltage residual is bookkeeping, not an independent constitutive validation. Actual pin current is independently retained and includes pin storage/leakage. Fast and slow polarization can have opposite signs after current reversal. A terminal voltage rebound need not indicate increased stored chemical charge. No OCV-based SOC estimator, internal-resistance pulse identification, independent intervention or chemistry calibration is claimed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,terminal_V,OCV_V,fast_V,slow_V,ohmic_drop_V,voltage_identity_V,terminal_entering_A,delivered_A,pin_A,insulation_A,current_identity_A\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Volts),N(p.OpenCircuit),N(p.Fast),N(p.Slow),N(p.OhmicDrop),N(p.VoltageIdentity),N(p.TerminalAmps),N(p.DeliveredAmps),N(p.PinAmps),N(p.InsulationAmps),N(p.CurrentIdentity)));
            return text.ToString();
        }
    }
}
