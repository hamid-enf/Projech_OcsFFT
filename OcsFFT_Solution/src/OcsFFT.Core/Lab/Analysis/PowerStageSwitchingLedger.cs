using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerTransferWitness
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double Voltage { get; }
        public double ConductionAmps { get; }
        public double IntoPositivePinAmps { get; }
        public double IntoNegativePinAmps { get; }
        public double HeatWatts { get; }
        public double Kelvin { get; }
        public bool Conducting { get; }
        public bool NextRequested { get; }
        public bool NextDriven { get; }
        public bool Pending { get; }
        public double? Due { get; }
        public double? ActualGateVolts { get; }
        public double IndependentCurrentResidual { get; }
        public double IndependentHeatResidual { get; }
        internal PowerTransferWitness(PhysicalAssemblyRun run,string component,int index)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.GeneralIc;
            var receipt=new GeneralIcInterval(run,component,index);
            bool diode=model.Function==GeneralIcFunction.PiecewisePowerRectifier;
            string p=diode?"A":"P",n=diode?"K":"N";
            var branch=receipt.Branches.Single(b=>b.Name==(diode?"rectifier.A-K":"power.P-N"));
            Component=component;
            Function=model.Function;
            Start=receipt.Start;
            End=receipt.End;
            Voltage=receipt.PinVoltages[p]-receipt.PinVoltages[n];
            ConductionAmps=branch.Amps;
            IntoPositivePinAmps=receipt.ActualPinCurrents[p];
            IntoNegativePinAmps=receipt.ActualPinCurrents[n];
            HeatWatts=branch.Watts;
            Kelvin=receipt.Kelvin;
            Conducting=diode?Voltage>PowerTransferDefinition.Knee(model,Kelvin):receipt.IntervalEnabled&&(receipt.DrivenWord&1)!=0;
            NextRequested=((int)run.Samples[index].NextMemory.Get(GeneralIcHybrid.Key(component,"requested"))&1)!=0;
            NextDriven=(receipt.CommittedWord&1)!=0;
            Pending=receipt.CommittedPending;
            Due=receipt.CommittedDue;
            ActualGateVolts=diode?null:receipt.PinVoltages["EN"];
            double expected;
            if(diode)
            {
                double knee=Math.Max(0,model.V("rectifierKneeVolts")+model.V("rectifierKneeAlpha")*(Kelvin-model.V("referenceKelvin")));
                double slope=model.V("rectifierSlopeOhms")*(1+model.V("switchAlpha")*(Kelvin-model.V("referenceKelvin")));
                expected=Voltage/model.V("offOhms")+(Voltage>knee?(Voltage-knee)/slope:0);
            }
            else
            {
                double r=Conducting?model.V("powerOnOhms")*(1+model.V("switchAlpha")*(Kelvin-model.V("referenceKelvin"))):model.V("offOhms");
                expected=Voltage/r;
            }
            IndependentCurrentResidual=ConductionAmps-expected;
            IndependentHeatResidual=HeatWatts-Voltage*expected;
        }
    }
    public sealed class PowerStageSwitchingLedger
    {
        public IReadOnlyList<PowerTransferWitness> Intervals { get; }
        public double MaximumCurrentResidual { get; }
        public double MaximumHeatResidual { get; }
        public PowerStageSwitchingLedger(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual run and explicit interval window required.");
            var records=new List<PowerTransferWitness>();
            var parts=run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null&&PowerTransferDefinition.IsTransfer(p.Analog.GeneralIc.Function)).ToArray();
            if(parts.Length==0) throw new ArgumentException("No actual power-transfer component exists; a topology label is not executable physics.");
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            for(int index=1;index<run.Samples.Count;index++)
            {
                if(run.Samples[index-1].Seconds<ports.WindowStart-tolerance||run.Samples[index].Seconds>ports.WindowEnd+tolerance) continue;
                foreach(var part in parts) records.Add(new PowerTransferWitness(run,part.Id,index));
            }
            if(records.Count==0) throw new ArgumentException("Actual selected window has no complete power-transfer intervals.");
            Intervals=records.AsReadOnly();
            MaximumCurrentResidual=records.Max(p=>Math.Abs(p.IndependentCurrentResidual));
            MaximumHeatResidual=records.Max(p=>Math.Abs(p.IndependentHeatResidual));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual power-switch / rectifier conduction ledger\n");
            text.AppendLine("Independent current / heat residual = "+N(MaximumCurrentResidual)+" A / "+N(MaximumHeatResidual)+" W");
            foreach(var group in Intervals.GroupBy(p=>p.Component,StringComparer.Ordinal))
            {
                double duration=group.Sum(p=>p.Step),active=group.Where(p=>p.Conducting).Sum(p=>p.Step);
                text.AppendLine(group.Key+" / "+group.First().Function+": represented conducting duration="+N(active)+" / "+N(duration)+" s; path heat="+N(group.Sum(p=>p.Step*p.HeatWatts))+" J");
                text.AppendLine("  actual path |V| / |conduction I| peaks="+N(group.Max(p=>Math.Abs(p.Voltage)))+" V / "+N(group.Max(p=>Math.Abs(p.ConductionAmps)))+" A; maximum junction="+N(group.Max(p=>p.Kelvin))+" K");
            }
            text.AppendLine("Conduction current differs from complete terminal current because input leakage, power-pin C and VSS return are explicit. A switch is bilateral; a rectifier is one-sided above its knee with finite reverse leakage. Neither is a manufacturer MOSFET/IGBT/diode or a hidden avalanche/current-limit model.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,function,start_s,end_s,path_V,path_A,positive_pin_A,negative_pin_A,path_heat_W,junction_K,conducting,next_requested,next_driven,pending,due_s,gate_V,current_residual_A,heat_residual_W\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),p.Function,N(p.Start),N(p.End),N(p.Voltage),N(p.ConductionAmps),N(p.IntoPositivePinAmps),N(p.IntoNegativePinAmps),N(p.HeatWatts),N(p.Kelvin),p.Conducting?"true":"false",p.NextRequested?"true":"false",p.NextDriven?"true":"false",p.Pending?"true":"false",p.Due.HasValue?N(p.Due.Value):"",p.ActualGateVolts.HasValue?N(p.ActualGateVolts.Value):"",N(p.IndependentCurrentResidual),N(p.IndependentHeatResidual)));
            return text.ToString();
        }
    }
}
