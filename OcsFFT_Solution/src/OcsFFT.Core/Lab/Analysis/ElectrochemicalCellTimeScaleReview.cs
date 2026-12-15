using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellTimeScaleRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double FastRatio { get; }
        public double SlowRatio { get; }
        public double ChemicalRatio { get; }
        public double? ThermalRatio { get; }
        public double ChargeToSupportSeconds { get; }
        public double DischargeToSupportSeconds { get; }
        internal ElectrochemicalCellTimeScaleRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=new ElectrochemicalCellInterval(run,component,endpoint).Reconstructed;
            Seconds=run.Samples[endpoint].Seconds;
            Step=p.Step;
            FastRatio=Step/(m.V("fastOhms")*m.V("fastFarads"));
            SlowRatio=Step/(m.V("slowOhms")*m.V("slowFarads"));
            double chemicalFarads=m.V("capacityCoulombs")/m.OpenCircuitSlope(p.Fraction);
            ChemicalRatio=Step/(m.SeriesResistance(p.Kelvin)*chemicalFarads);
            ThermalRatio=m.V("ambientConductance")>0?Step*m.V("ambientConductance")/m.V("thermalCapacity"):null;
            ChargeToSupportSeconds=p.DeliveredAmps<0?m.V("capacityCoulombs")*(m.V("maximumFraction")-p.Fraction)/(-p.DeliveredAmps):double.PositiveInfinity;
            DischargeToSupportSeconds=p.DeliveredAmps>0?m.V("capacityCoulombs")*(p.Fraction-m.V("minimumFraction"))/p.DeliveredAmps:double.PositiveInfinity;
        }
    }
    public sealed class ElectrochemicalCellTimeScaleReview
    {
        public IReadOnlyList<ElectrochemicalCellTimeScaleRow> Rows { get; }
        public ElectrochemicalCellTimeScaleReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual cell accepted intervals required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrochemicalCellTimeScaleRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted-step ratios to declared local cell time scales\n");
            text.AppendLine("Maximum step/fast-RC / step/slow-RC / step/(Rseries*Cchemical) "+N(Rows.Max(p=>p.FastRatio))+" / "+N(Rows.Max(p=>p.SlowRatio))+" / "+N(Rows.Max(p=>p.ChemicalRatio)));
            var thermal=Rows.Where(p=>p.ThermalRatio.HasValue).ToArray();
            text.AppendLine("Maximum step/passive-thermal-time "+(thermal.Length>0?N(thermal.Max(p=>p.ThermalRatio.Value)):"undefined with no chamber conductance"));
            text.AppendLine("Minimum frozen-current time to upper / lower charge support "+N(Rows.Min(p=>p.ChargeToSupportSeconds))+" / "+N(Rows.Min(p=>p.DischargeToSupportSeconds))+" s");
            text.AppendLine("Support times extrapolate only the instantaneous actual electrochemical current and are infinite when current points away from that boundary. They are not remaining-runtime predictions, charge termination events, safe operation limits or capacity measurements. RC/thermal ratios are diagnostics, not automatic acceptance tolerances or proof of timestep adequacy. Surrounding electrical capacitance, nonlinear load feedback and temperature response can introduce other scales. No solver or extrapolated state is installed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,step_over_fast_RC,step_over_slow_RC,step_over_series_chemical_RC,step_over_thermal_time,frozen_charge_support_s,frozen_discharge_support_s\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.FastRatio),N(p.SlowRatio),N(p.ChemicalRatio),p.ThermalRatio.HasValue?N(p.ThermalRatio.Value):"",N(p.ChargeToSupportSeconds),N(p.DischargeToSupportSeconds)));
            return text.ToString();
        }
    }
}
