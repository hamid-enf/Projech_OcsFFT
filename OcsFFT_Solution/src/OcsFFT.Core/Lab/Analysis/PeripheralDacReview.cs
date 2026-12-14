using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DacNetworkWitness
    {
        public double Seconds { get; }
        public int IntervalCode { get; }
        public int NextCode { get; }
        public bool Enabled { get; }
        public double Reference { get; }
        public double Output { get; }
        public double ReferenceBranchAmps { get; }
        public double OutputBranchAmps { get; }
        public double BranchHeat { get; }
        public double IndependentHeat { get; }
        public double IndependentOutputAmps { get; }
        public double IndependentReferenceAmps { get; }
        public double UnloadedOutput { get; }
        public double OutputOhms { get; }
        public double NetworkOutputResidual => OutputBranchAmps-IndependentOutputAmps;
        public double NetworkReferenceResidual => ReferenceBranchAmps-IndependentReferenceAmps;
        public double HeatResidual => BranchHeat-IndependentHeat;
        public double ActualLoadingDroop => UnloadedOutput-Output;
        internal DacNetworkWitness(GeneralIcModel model,GeneralIcInterval receipt)
        {
            Seconds=receipt.End;
            IntervalCode=receipt.DrivenWord&255;
            NextCode=receipt.CommittedWord&255;
            Enabled=receipt.IntervalEnabled&&(receipt.DrivenWord&256)!=0;
            Reference=receipt.PinVoltages["VREF"];
            Output=receipt.PinVoltages["OUT"];
            var branches=receipt.Branches.Where(p=>p.Name.StartsWith("dac.bit.",StringComparison.Ordinal)).ToArray();
            if(branches.Length!=8) throw new ArgumentException("Exactly eight actual weighted DAC branch receipts required.");
            double output=0,reference=0,heat=0;
            foreach(var branch in branches)
            {
                if(branch.From=="OUT") output+=branch.Amps;
                if(branch.To=="OUT") output-=branch.Amps;
                if(branch.From=="VREF") reference+=branch.Amps;
                if(branch.To=="VREF") reference-=branch.Amps;
                heat+=branch.Watts;
            }
            OutputBranchAmps=output;
            ReferenceBranchAmps=reference;
            BranchHeat=heat;
            double expectedOutput=0,expectedReference=0,expectedHeat=0,totalG=0,highG=0;
            for(int bit=0;bit<8;bit++)
            {
                double conductance=Enabled?(1<<bit)/model.V("dacBaseOhms"):1/model.V("offOhms");
                bool high=(IntervalCode&(1<<bit))!=0;
                double voltage=Output-(high?Reference:0);
                expectedOutput+=conductance*voltage;
                if(high) expectedReference-=conductance*voltage;
                expectedHeat+=conductance*voltage*voltage;
                totalG+=conductance;
                if(high) highG+=conductance;
            }
            IndependentOutputAmps=expectedOutput;
            IndependentReferenceAmps=expectedReference;
            IndependentHeat=expectedHeat;
            OutputOhms=1/totalG;
            UnloadedOutput=Reference*highG/totalG;
        }
    }
    public sealed class PeripheralDacReview
    {
        public string Component { get; }
        public IReadOnlyList<DacNetworkWitness> Points { get; }
        public double MaximumOutputResidual { get; }
        public double MaximumReferenceResidual { get; }
        public double MaximumHeatResidual { get; }
        public PeripheralDacReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted DAC trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual DAC construction required.");
            if(model.Function!=GeneralIcFunction.ParallelDac8) throw new ArgumentException("Weighted-resistor DAC review required.");
            var points=new List<DacNetworkWitness>();
            for(int index=1;index<run.Samples.Count;index++) points.Add(new DacNetworkWitness(model,new GeneralIcInterval(run,component,index)));
            Component=component;
            Points=points.AsReadOnly();
            MaximumOutputResidual=points.Max(p=>Math.Abs(p.NetworkOutputResidual));
            MaximumReferenceResidual=points.Max(p=>Math.Abs(p.NetworkReferenceResidual));
            MaximumHeatResidual=points.Max(p=>Math.Abs(p.HeatResidual));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual weighted DAC network / "+Component+"\n");
            text.AppendLine("Accepted intervals = "+Points.Count+"; max independent OUT / VREF branch-current residual = "+N(MaximumOutputResidual)+" / "+N(MaximumReferenceResidual)+" A");
            text.AppendLine("Maximum independent resistor heat residual = "+N(MaximumHeatResidual)+" W");
            foreach(var p in Points.Where((p,i)=>i==0||p.IntervalCode!=Points[i-1].IntervalCode||p.Enabled!=Points[i-1].Enabled).Take(200))
            {
                text.AppendLine("At "+N(p.Seconds)+" s: enabled = "+p.Enabled+"; interval / next codes = "+p.IntervalCode+" / "+p.NextCode);
                text.AppendLine("Actual reference / OUT = "+N(p.Reference)+" / "+N(p.Output)+" V; frozen unloaded output = "+N(p.UnloadedOutput)+" V");
                text.AppendLine("Frozen network resistance = "+N(p.OutputOhms)+" ohm; actual difference from unloaded = "+N(p.ActualLoadingDroop)+" V");
            }
            text.AppendLine("Unloaded is an algebraic diagnostic at the actual instantaneous reference, not a replacement trajectory. Actual loading droop includes external current and transient capacitor response. Electrical pin leakage/reference bias and capacitance remain separately included in complete interval energy/KCL receipts.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,seconds,enabled,interval_code,next_code,reference_V,output_V,unloaded_V,output_ohms,output_branch_A,reference_branch_A,branch_heat_W,output_residual_A,reference_residual_A,heat_residual_W\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(p.Seconds),p.Enabled?"true":"false",p.IntervalCode,p.NextCode,N(p.Reference),N(p.Output),N(p.UnloadedOutput),N(p.OutputOhms),N(p.OutputBranchAmps),N(p.ReferenceBranchAmps),N(p.BranchHeat),N(p.NetworkOutputResidual),N(p.NetworkReferenceResidual),N(p.HeatResidual)));
            return text.ToString();
        }
    }
}
