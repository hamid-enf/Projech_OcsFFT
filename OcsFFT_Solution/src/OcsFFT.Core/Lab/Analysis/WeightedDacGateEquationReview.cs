using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacGateEquationRow
    {
        public int Channel { get; }
        public int Endpoint { get; }
        public double Seconds { get; }
        public double ActualVolts { get; }
        public double ConditionalSolvedVolts { get; }
        public double VoltageResidual => ActualVolts-ConditionalSolvedVolts;
        public double KclAmps { get; }
        public double RailCharge { get; }
        public double ReturnCharge { get; }
        public double BaseChargeIncrement { get; }
        public double CommonChargeIncrement { get; }
        public double SignalChargeIncrement { get; }
        public double ChargeResidual => BaseChargeIncrement+CommonChargeIncrement+SignalChargeIncrement-RailCharge+ReturnCharge;
        internal WeightedDacGateEquationRow(PhysicalAssemblyRun run,string component,int endpoint,int channel)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.WeightedDac;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            Channel=channel;
            Endpoint=endpoint;
            Seconds=point.Seconds;
            ActualVolts=point.State(run.Layout,part,WeightedDacModel.Gate(channel));
            double oldGate=previous.State(run.Layout,part,WeightedDacModel.Gate(channel));
            bool active=WeightedDacHybrid.Word(previous.NextMemory,component)>=0&&(WeightedDacHybrid.Word(previous.NextMemory,component)&(1<<channel))!=0;
            double high=1/m.V(active?"gateOnOhms":"gateOffOhms");
            double low=1/m.V(active?"gateOffOhms":"gateOnOhms");
            double c=m.V("gateFarads"),f=m.V("feedthroughFarads");
            double diagonal=high+low+(c+2*f)/dt;
            double rhs=high*V("VDD")+(c+2*f)*oldGate/dt+f*((V("OUT")-Old("OUT"))+(V("VREF")-Old("VREF")))/dt;
            ConditionalSolvedVolts=rhs/diagonal;
            KclAmps=diagonal*ActualVolts-rhs;
            RailCharge=dt*high*(V("VDD")-ActualVolts);
            ReturnCharge=dt*low*ActualVolts;
            BaseChargeIncrement=c*(ActualVolts-oldGate);
            CommonChargeIncrement=f*((ActualVolts-V("OUT"))-(oldGate-Old("OUT")));
            SignalChargeIncrement=f*((ActualVolts-V("VREF"))-(oldGate-Old("VREF")));
        }
    }
    public sealed class WeightedDacGateEquationReview
    {
        public IReadOnlyList<WeightedDacGateEquationRow> Rows { get; }
        public WeightedDacGateEquationReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty weighted-dac conditional-gate window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.WeightedDac==null) throw new ArgumentException("Independent weighted-dac required.");
            var rows=new List<WeightedDacGateEquationRow>();
            for(int endpoint=first+1;endpoint<=end;endpoint++)
                for(int channel=0;channel<5;channel++) rows.Add(new WeightedDacGateEquationRow(run,component,endpoint,channel));
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent scalar gate equation and rail charge review\n");
            text.AppendLine("Maximum actual minus conditional analytic gate voltage "+N(Rows.Max(p=>Math.Abs(p.VoltageResidual)))+" V; gate KCL "+N(Rows.Max(p=>Math.Abs(p.KclAmps)))+" A; charge residual "+N(Rows.Max(p=>Math.Abs(p.ChargeResidual)))+" C");
            foreach(int channel in Enumerable.Range(0,5))
            {
                var rows=Rows.Where(p=>p.Channel==channel).ToArray();
                text.AppendLine("Channel "+channel+" | rail-in / return-out charge "+N(rows.Sum(p=>p.RailCharge))+" / "+N(rows.Sum(p=>p.ReturnCharge))+" C | base/OUT/VREF plate increments "+N(rows.Sum(p=>p.BaseChargeIncrement))+" / "+N(rows.Sum(p=>p.CommonChargeIncrement))+" / "+N(rows.Sum(p=>p.SignalChargeIncrement))+" C");
            }
            text.AppendLine("The positive scalar diagonal is Gh+Gl+(Cg+2Cf)/dt. The conditional solve holds actual external endpoint voltages fixed and includes their actual step differences in feedthrough RHS; it does not rerun or decouple the network solver. This independent algebraic reconstruction does not call the stamping evaluator. Charge residual and KCL are dimensionally related by dt; the two forms are not independent experimental measurements. Gates are not clamped to rails and signed gate excursions can occur through actual feedthrough.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,channel,actual_V,conditional_V,voltage_residual_V,KCL_A,rail_in_C,return_out_C,base_increment_C,common_increment_C,signal_increment_C,charge_residual_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),p.Channel,N(p.ActualVolts),N(p.ConditionalSolvedVolts),N(p.VoltageResidual),N(p.KclAmps),N(p.RailCharge),N(p.ReturnCharge),N(p.BaseChargeIncrement),N(p.CommonChargeIncrement),N(p.SignalChargeIncrement),N(p.ChargeResidual)));
            return text.ToString();
        }
    }
}
