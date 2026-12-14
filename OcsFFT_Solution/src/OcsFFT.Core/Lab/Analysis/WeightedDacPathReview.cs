using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacPathRow
    {
        public int Bit { get; }
        public double SourceSiemens { get; }
        public double SinkSiemens { get; }
        public double SourceAmps { get; }
        public double SinkAmps { get; }
        public double Heat { get; }
        public double Weight { get; }
        public double EnableWeight { get; }
        internal WeightedDacPathRow(WeightedDacModel m,int bit,double gate,double enable,double kelvin,double reference,double output)
        {
            Bit=bit;
            Weight=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
            EnableWeight=Math.Clamp((enable-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
            double resistance=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
            double scale=EnableWeight*EnableWeight*(1<<bit)/resistance;
            SourceSiemens=1/m.V("offOhms")+scale*Weight*Weight;
            SinkSiemens=1/m.V("offOhms")+scale*(1-Weight)*(1-Weight);
            SourceAmps=(reference-output)*SourceSiemens;
            SinkAmps=output*SinkSiemens;
            Heat=(reference-output)*SourceAmps+output*SinkAmps;
        }
    }
    public sealed class WeightedDacPathReview
    {
        public IReadOnlyList<WeightedDacPathRow> Bits { get; }
        public double Reference { get; }
        public double Output { get; }
        public double ActualReferenceAmps { get; }
        public double ActualOutputAmps { get; }
        public double ReferenceDisplacement { get; }
        public double OutputDisplacement { get; }
        public double ReferenceResidual { get; }
        public double OutputResidual { get; }
        public double ConditionalOpenCircuitVolts { get; }
        public double FrozenOhms { get; }
        public WeightedDacPathReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual accepted weighted DAC interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Independent weighted DAC required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            Reference=V("VREF");
            Output=V("OUT");
            double kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature),enable=point.State(run.Layout,part,WeightedDacModel.Gate(4));
            Bits=Array.AsReadOnly(Enumerable.Range(0,4).Select(bit=>new WeightedDacPathRow(m,bit,point.State(run.Layout,part,WeightedDacModel.Gate(bit)),enable,kelvin,Reference,Output)).ToArray());
            double referenceDisplacement=m.V("pinFarads")*(Reference-Old("VREF"))/dt;
            double outputDisplacement=m.V("pinFarads")*(Output-Old("OUT"))/dt;
            for(int gate=0;gate<5;gate++)
            {
                double currentGate=point.State(run.Layout,part,WeightedDacModel.Gate(gate)),oldGate=previous.State(run.Layout,part,WeightedDacModel.Gate(gate));
                referenceDisplacement+=m.V("feedthroughFarads")*((Reference-currentGate)-(Old("VREF")-oldGate))/dt;
                outputDisplacement+=m.V("feedthroughFarads")*((Output-currentGate)-(Old("OUT")-oldGate))/dt;
            }
            ReferenceDisplacement=referenceDisplacement;
            OutputDisplacement=outputDisplacement;
            ActualReferenceAmps=point.TerminalCurrents[component+":VREF"];
            ActualOutputAmps=point.TerminalCurrents[component+":OUT"];
            ReferenceResidual=ActualReferenceAmps-Bits.Sum(p=>p.SourceAmps)-ReferenceDisplacement-Reference/m.V("signalLeakOhms");
            OutputResidual=ActualOutputAmps+Bits.Sum(p=>p.SourceAmps-p.SinkAmps)-OutputDisplacement-Output/m.V("signalLeakOhms");
            double high=Bits.Sum(p=>p.SourceSiemens),low=Bits.Sum(p=>p.SinkSiemens)+1/m.V("signalLeakOhms");
            FrozenOhms=1/(high+low);
            ConditionalOpenCircuitVolts=Reference*high/(high+low);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual binary-weighted resistor paths and reference/output KCL\n");
            foreach(var b in Bits) text.AppendLine("Bit "+b.Bit+" | gate/enable weights "+N(b.Weight)+" / "+N(b.EnableWeight)+" | source/sink "+N(b.SourceSiemens)+" / "+N(b.SinkSiemens)+" S | VREF-to-OUT / OUT-to-VSS "+N(b.SourceAmps)+" / "+N(b.SinkAmps)+" A | heat "+N(b.Heat)+" W");
            text.AppendLine("Actual VREF/OUT "+N(Reference)+" / "+N(Output)+" V; reference/output current reconstruction residual "+N(ReferenceResidual)+" / "+N(OutputResidual)+" A");
            text.AppendLine("Conditional frozen-gate no-external-load DC OUT "+N(ConditionalOpenCircuitVolts)+" V; conditional output Thevenin R "+N(FrozenOhms)+" ohm");
            text.AppendLine("Every resistor coefficient is reconstructed independently from gate/enable/temperature. Pin C and all five gate feedthrough currents remain in both port balances; actual reference terminal current is not just ladder DC current. Conditional open-circuit voltage holds ACTUAL VREF fixed and removes only external OUT loading/storage: it is not a forced output or whole-network DC solve. During transitions total conductance changes with squared weights; it is not an ideal selector. No code value or nominal reference EMF is substituted into actual KCL.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("bit,gate_weight,enable_weight,source_S,sink_S,source_A,sink_A,heat_W\n");
            foreach(var b in Bits) text.AppendLine(string.Join(",",b.Bit,N(b.Weight),N(b.EnableWeight),N(b.SourceSiemens),N(b.SinkSiemens),N(b.SourceAmps),N(b.SinkAmps),N(b.Heat)));
            return text.ToString();
        }
    }
}
