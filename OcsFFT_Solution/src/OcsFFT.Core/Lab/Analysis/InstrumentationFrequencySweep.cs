using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationFrequencyPoint
    {
        public double Hertz { get; }
        public Complex DifferentialTransfer { get; }
        public Complex CommonModeTransfer { get; }
        public double DifferentialDb { get; }
        public double? CommonRejectionDb { get; }
        public double PrincipalPhaseDegrees { get; }
        public double UnwrappedPhaseDegrees { get; internal set; }
        public double? LocalGroupDelaySeconds { get; internal set; }
        public double ActualDifferentialInputMagnitude { get; }
        public double ActualCommonInputMagnitude { get; }
        public double DifferentialOutputMagnitude { get; }
        public double CommonOutputMagnitude { get; }
        public double DifferentialGainResistorHeat { get; }
        public double MaximumKclResidual { get; }
        internal InstrumentationFrequencyPoint(InstrumentationLoadedPorts differential,InstrumentationLoadedPorts common)
        {
            if(differential.Matrix.Hertz!=common.Matrix.Hertz) throw new ArgumentException("Paired differential/common frozen-local characterization must share frequency.");
            Hertz=differential.Matrix.Hertz;
            DifferentialTransfer=differential.DifferentialTransfer??throw new ArgumentException("Actual local differential input is numerically zero; no gain ratio is inferred.");
            CommonModeTransfer=common.CommonTransfer??throw new ArgumentException("Actual local common-mode input is numerically zero; no rejection ratio is inferred.");
            DifferentialDb=20*Math.Log10(Math.Max(DifferentialTransfer.Magnitude,1e-300));
            CommonRejectionDb=CommonModeTransfer.Magnitude>1e-300?20*Math.Log10(DifferentialTransfer.Magnitude/CommonModeTransfer.Magnitude):null;
            PrincipalPhaseDegrees=DifferentialTransfer.Phase*180/Math.PI;
            UnwrappedPhaseDegrees=PrincipalPhaseDegrees;
            ActualDifferentialInputMagnitude=differential.ActualDifferentialInput.Magnitude;
            ActualCommonInputMagnitude=common.ActualCommonInput.Magnitude;
            DifferentialOutputMagnitude=differential.OutputRelativeReference.Magnitude;
            CommonOutputMagnitude=common.OutputRelativeReference.Magnitude;
            DifferentialGainResistorHeat=differential.GainResistorAveragePower;
            MaximumKclResidual=Math.Max(differential.MaximumKclResidual,common.MaximumKclResidual);
        }
    }
    public sealed class InstrumentationFrequencySweep
    {
        public InstrumentationOperatingPoint OperatingPoint { get; }
        public double SourceOhms { get; }
        public double LoadOhms { get; }
        public double ReferenceOhms { get; }
        public double? GainOhms { get; }
        public IReadOnlyList<InstrumentationFrequencyPoint> Points { get; }
        public double? FirstRepresentedMinusThreeDbHertz { get; }
        public double MaximumLocalKclResidual { get; }
        public InstrumentationFrequencySweep(InstrumentationOperatingPoint point,double firstHertz,double lastHertz,int count,double sourceOhms,double loadOhms,double referenceOhms,double? gainOhms)
        {
            OperatingPoint=point??throw new ArgumentNullException(nameof(point));
            point.Model.CheckFrequency(firstHertz);
            point.Model.CheckFrequency(lastHertz);
            if(firstHertz<=0||lastHertz<=firstHertz||count<3||count>401) throw new ArgumentException("Positive increasing local frequency endpoints and 3–401 explicit log samples required.");
            var differential=InstrumentationLoadedPorts.Differential(sourceOhms,loadOhms,referenceOhms);
            var common=InstrumentationLoadedPorts.CommonMode(sourceOhms,loadOhms,referenceOhms);
            var rows=new List<InstrumentationFrequencyPoint>();
            for(int index=0;index<count;index++)
            {
                double fraction=(double)index/(count-1);
                double frequency=index==0?firstHertz:index==count-1?lastHertz:Math.Exp(Math.Log(firstHertz)+(Math.Log(lastHertz)-Math.Log(firstHertz))*fraction);
                var matrix=new InstrumentationPortMatrix(point,frequency);
                var d=new InstrumentationLoadedPorts(matrix,differential,gainOhms);
                var c=new InstrumentationLoadedPorts(matrix,common,gainOhms);
                var row=new InstrumentationFrequencyPoint(d,c);
                if(rows.Count>0)
                {
                    double phase=row.PrincipalPhaseDegrees;
                    double previous=rows.Last().UnwrappedPhaseDegrees;
                    while(phase-previous>180) phase-=360;
                    while(phase-previous< -180) phase+=360;
                    row.UnwrappedPhaseDegrees=phase;
                }
                rows.Add(row);
            }
            for(int index=0;index<rows.Count;index++)
            {
                int left=Math.Max(0,index-1),right=Math.Min(rows.Count-1,index+1);
                double deltaOmega=2*Math.PI*(rows[right].Hertz-rows[left].Hertz);
                double deltaPhase=(rows[right].UnwrappedPhaseDegrees-rows[left].UnwrappedPhaseDegrees)*Math.PI/180;
                rows[index].LocalGroupDelaySeconds= -deltaPhase/deltaOmega;
            }
            double referenceDb=rows[0].DifferentialDb;
            for(int index=1;index<rows.Count;index++)
                if(rows[index].DifferentialDb<=referenceDb-3&&rows[index-1].DifferentialDb>referenceDb-3)
                {
                    double fraction=(referenceDb-3-rows[index-1].DifferentialDb)/(rows[index].DifferentialDb-rows[index-1].DifferentialDb);
                    FirstRepresentedMinusThreeDbHertz=Math.Exp(Math.Log(rows[index-1].Hertz)+fraction*Math.Log(rows[index].Hertz/rows[index-1].Hertz));
                    break;
                }
            SourceOhms=sourceOhms;
            LoadOhms=loadOhms;
            ReferenceOhms=referenceOhms;
            GainOhms=gainOhms;
            Points=rows.AsReadOnly();
            MaximumLocalKclResidual=rows.Max(r=>r.MaximumKclResidual);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            var text=new StringBuilder("LOCAL frozen-endpoint logarithmic characterization / "+OperatingPoint.Component.Id+"\n");
            text.AppendLine("Actual source endpoint = "+N(OperatingPoint.Seconds)+" s; "+Points.Count+" local frequencies from "+N(Points.First().Hertz)+" to "+N(Points.Last().Hertz)+" Hz");
            text.AppendLine("Independent per-input Thevenin resistance = "+N(SourceOhms)+" ohm; output load = "+N(LoadOhms)+" ohm; REF termination = "+N(ReferenceOhms)+" ohm");
            text.AppendLine("Local RG resistor = "+(GainOhms.HasValue?N(GainOhms.Value)+" ohm":"explicitly absent"));
            text.AppendLine("Two separate solved local excitations: differential (+0.5,-0.5) peak normalization and common (+1,+1) peak normalization. Each ratio uses the actual loaded input voltage, not the source's unloaded setting.");
            text.AppendLine("Represented first -3 dB crossing relative to FIRST sampled frequency = "+(FirstRepresentedMinusThreeDbHertz.HasValue?N(FirstRepresentedMinusThreeDbHertz.Value)+" Hz":"not represented"));
            text.AppendLine("Crossing is log-frequency interpolation between represented adjacent samples, not certified bandwidth or a DC reference. Group delay is a finite-difference derivative of unwrapped represented local phase, not measured propagation delay or a stability margin.");
            text.AppendLine("Maximum local terminal KCL residual = "+N(MaximumLocalKclResidual)+" A");
            text.AppendLine("Hz | differential dB | unwrapped phase deg | rejection dB | local delay s");
            foreach(var row in Points) text.AppendLine(N(row.Hertz)+" | "+N(row.DifferentialDb)+" | "+N(row.UnwrappedPhaseDegrees)+" | "+(row.CommonRejectionDb.HasValue?N(row.CommonRejectionDb.Value):"unresolved zero common transfer")+" | "+(row.LocalGroupDelaySeconds.HasValue?N(row.LocalGroupDelaySeconds.Value):"unavailable"));
            foreach(string warning in OperatingPoint.Warnings) text.AppendLine("LIMIT: "+warning);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_endpoint_s,local_hz,differential_real,differential_imag,common_real,common_imag,differential_db,rejection_db,principal_phase_deg,unwrapped_phase_deg,local_group_delay_s,actual_local_diff_input_v,actual_local_common_input_v,diff_output_v,common_output_v,max_local_KCL_a,scope\n");
            foreach(var row in Points)
            {
                var fields=new List<string> {InstrumentationComplexSystem.Quote(OperatingPoint.Component.Id)};
                fields.AddRange(new[] {OperatingPoint.Seconds,row.Hertz,row.DifferentialTransfer.Real,row.DifferentialTransfer.Imaginary,row.CommonModeTransfer.Real,row.CommonModeTransfer.Imaginary,row.DifferentialDb}.Select(InstrumentationComplexSystem.Number));
                fields.Add(row.CommonRejectionDb.HasValue?InstrumentationComplexSystem.Number(row.CommonRejectionDb.Value):"");
                fields.Add(InstrumentationComplexSystem.Number(row.PrincipalPhaseDegrees));
                fields.Add(InstrumentationComplexSystem.Number(row.UnwrappedPhaseDegrees));
                fields.Add(row.LocalGroupDelaySeconds.HasValue?InstrumentationComplexSystem.Number(row.LocalGroupDelaySeconds.Value):"");
                fields.AddRange(new[] {row.ActualDifferentialInputMagnitude,row.ActualCommonInputMagnitude,row.DifferentialOutputMagnitude,row.CommonOutputMagnitude,row.MaximumKclResidual}.Select(InstrumentationComplexSystem.Number));
                fields.Add("frozen_local_fixed_rails_not_MAIN_rewiring");
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
