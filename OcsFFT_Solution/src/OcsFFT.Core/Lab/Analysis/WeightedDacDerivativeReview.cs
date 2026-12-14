using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacDerivativeRow
    {
        public int Channel { get; }
        public double Gate { get; }
        public double AnalyticGateSlope { get; }
        public double NumericGateSlope { get; }
        public double AnalyticThermalSlope { get; }
        public double NumericThermalSlope { get; }
        public double GateSlopeDifference => NumericGateSlope-AnalyticGateSlope;
        public double ThermalSlopeDifference => NumericThermalSlope-AnalyticThermalSlope;
        internal WeightedDacDerivativeRow(WeightedDacModel m,int channel,double gate,double kelvin,double gateDelta,double thermalDelta)
        {
            Channel=channel;
            Gate=gate;
            double w=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
            double r=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
            AnalyticGateSlope=gate>m.V("gateThreshold")&&gate<m.V("gateFull")?2*w/(r*(m.V("gateFull")-m.V("gateThreshold"))):0;
            AnalyticThermalSlope=-w*w*m.V("onOhms")*m.V("channelAlpha")/(r*r);
            NumericGateSlope=(m.Siemens(gate+gateDelta,kelvin)-m.Siemens(gate-gateDelta,kelvin))/(2*gateDelta);
            NumericThermalSlope=(m.Siemens(gate,kelvin+thermalDelta)-m.Siemens(gate,kelvin-thermalDelta))/(2*thermalDelta);
        }
    }
    public sealed class WeightedDacDerivativeReview
    {
        public IReadOnlyList<WeightedDacDerivativeRow> Rows { get; }
        public IReadOnlyList<string> RefusedChannels { get; }
        public double GateDelta { get; }
        public double ThermalDelta { get; }
        public WeightedDacDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint,double gateDelta,double thermalDelta)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count||!double.IsFinite(gateDelta)||!double.IsFinite(thermalDelta)||gateDelta<=0||thermalDelta<=0) throw new ArgumentException("Actual endpoint and explicit finite positive derivative perturbations required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Independent actual weighted-dac required.");
            var point=run.Samples[endpoint];
            double kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature);
            m.RequireKelvin(kelvin-thermalDelta);
            m.RequireKelvin(kelvin+thermalDelta);
            GateDelta=gateDelta;
            ThermalDelta=thermalDelta;
            var rows=new List<WeightedDacDerivativeRow>();
            var refusals=new List<string>();
            for(int channel=0;channel<5;channel++)
            {
                double gate=point.State(run.Layout,part,WeightedDacModel.Gate(channel));
                if(Math.Abs(gate)+gateDelta>m.V("maximumGateVolts")) {refusals.Add("VREF"+": gate perturbation outside declared support");continue;}
                if(Math.Abs(gate-m.V("gateFull"))<=gateDelta) {refusals.Add("VREF"+": perturbation touches full-conduction derivative corner");continue;}
                if(Math.Abs(gate-m.V("gateThreshold"))<=gateDelta) {refusals.Add("VREF"+": perturbation crosses onset branch; centered truncation comparison omitted");continue;}
                rows.Add(new WeightedDacDerivativeRow(m,channel,gate,kelvin,gateDelta,thermalDelta));
            }
            Rows=rows.AsReadOnly();
            RefusedChannels=refusals.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate local channel-law derivative consistency review\n");
            text.AppendLine("Centered gate/thermal perturbations "+N(GateDelta)+" V / "+N(ThermalDelta)+" K");
            foreach(var row in Rows) text.AppendLine("X"+row.Channel+" at actual gate "+N(row.Gate)+" V | analytic/numeric gate slope "+N(row.AnalyticGateSlope)+" / "+N(row.NumericGateSlope)+" S/V | difference "+N(row.GateSlopeDifference)+" | analytic/numeric thermal slope "+N(row.AnalyticThermalSlope)+" / "+N(row.NumericThermalSlope)+" S/K | difference "+N(row.ThermalSlopeDifference));
            foreach(string refusal in RefusedChannels) text.AppendLine("NotCompared: "+refusal);
            text.AppendLine("Closed-form derivatives are written independently; centered evaluations use the public scalar conductance law. This is a local algebra consistency comparison with caller-chosen perturbations, not a finite-difference Jacobian of the complete transient network or a calibrated transistor model. Roundoff dominates overly small perturbations. Refused channels are not counted as passed. No accepted state, memory or external node is changed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("channel,actual_gate_V,analytic_gate_S_per_V,numeric_gate_S_per_V,gate_difference,analytic_thermal_S_per_K,numeric_thermal_S_per_K,thermal_difference\n");
            foreach(var row in Rows) text.AppendLine(string.Join(",",row.Channel,N(row.Gate),N(row.AnalyticGateSlope),N(row.NumericGateSlope),N(row.GateSlopeDifference),N(row.AnalyticThermalSlope),N(row.NumericThermalSlope),N(row.ThermalSlopeDifference)));
            return text.ToString();
        }
    }
}
