using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceProjectionRow
    {
        public double Seconds { get; }
        public double ActualVolts { get; }
        public double JunctionVolts { get; }
        public double ThermalKnee { get; }
        public double LeadDrop { get; }
        public double SignedOverdrive { get; }
        public double DecompositionResidual => ActualVolts-ThermalKnee-LeadDrop-SignedOverdrive;
        public double ActualAmps { get; }
        public double StaticAmps { get; }
        public double ChargeAmps { get; }
        public double PinChargeAmps { get; }
        public double CurrentDecomposition => ActualAmps-StaticAmps-ChargeAmps-PinChargeAmps;
        public double StaticLeadDrop { get; }
        public double ChargingLeadDrop { get; }
        public double LeadDecomposition => LeadDrop-StaticLeadDrop-ChargingLeadDrop;
        public bool AvalancheActive { get; }
        internal ShuntReferenceProjectionRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(candidate=>candidate.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            var p=new ShuntReferenceInterval(run,component,endpoint).Reconstructed;
            Seconds=run.Samples[endpoint].Seconds;
            ActualVolts=p.Volts;
            JunctionVolts=p.JunctionVolts;
            ThermalKnee=m.Knee(p.Kelvin);
            LeadDrop=p.Volts-p.JunctionVolts;
            SignedOverdrive=p.JunctionVolts-ThermalKnee;
            ActualAmps=run.Samples[endpoint].TerminalCurrents[component+":P"];
            StaticAmps=p.JunctionAmps+p.Volts/m.V("pinLeakOhms");
            ChargeAmps=p.ChargeAmps;
            double old=run.Samples[endpoint-1].NodeVolts[part.Node("P")]-run.Samples[endpoint-1].NodeVolts[part.Node("N")];
            PinChargeAmps=m.V("pinFarads")*(p.Volts-old)/p.Step;
            StaticLeadDrop=m.LeadResistance(p.Kelvin)*p.JunctionAmps;
            ChargingLeadDrop=m.LeadResistance(p.Kelvin)*p.ChargeAmps;
            AvalancheActive=p.AvalancheAmps>0;
        }
    }
    public sealed class ShuntReferenceProjectionReview
    {
        public IReadOnlyList<ShuntReferenceProjectionRow> Rows { get; }
        public ShuntReferenceProjectionReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial projected window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new ShuntReferenceProjectionRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual versus static local shunt-reference decompositions\n");
            text.AppendLine("Maximum terminal voltage decomposition residual "+N(Rows.Max(p=>Math.Abs(p.DecompositionResidual)))+" V");
            text.AppendLine("Maximum terminal current decomposition residual "+N(Rows.Max(p=>Math.Abs(p.CurrentDecomposition)))+" A");
            text.AppendLine("Maximum lead static+charging drop residual "+N(Rows.Max(p=>Math.Abs(p.LeadDecomposition)))+" V");
            text.AppendLine("Avalanche-active endpoint count "+Rows.Count(p=>p.AvalancheActive)+" / "+Rows.Count);
            text.AppendLine("Terminal voltage splits into temperature-shifted knee, actual lead drop and signed junction overdrive even below onset. Current splits into local static conduction/insulation plus two distinct field-storage currents. The internal charge current crosses the lead resistance; external pin capacitance does not. These are identities at actual retained states, not rerun counterfactual trajectories, regulator efficiency, settled behavior or independent validation of the fitted law. KCL residuals remain visible rather than being forced into the charging current.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,actual_V,junction_V,thermal_knee_V,lead_drop_V,signed_overdrive_V,voltage_identity_V,actual_A,local_static_A,depletion_A,pin_charge_A,current_identity_A,static_lead_drop_V,charging_lead_drop_V,lead_identity_V,avalanche_active\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.ActualVolts),N(p.JunctionVolts),N(p.ThermalKnee),N(p.LeadDrop),N(p.SignedOverdrive),N(p.DecompositionResidual),N(p.ActualAmps),N(p.StaticAmps),N(p.ChargeAmps),N(p.PinChargeAmps),N(p.CurrentDecomposition),N(p.StaticLeadDrop),N(p.ChargingLeadDrop),N(p.LeadDecomposition),p.AvalancheActive));
            return text.ToString();
        }
    }
}
