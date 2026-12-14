using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldThermalRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Driver { get; }
        public double Sampling { get; }
        public double Absorption { get; }
        public double Buffer { get; }
        public double Leakage { get; }
        public double Bias { get; }
        public double Heat => Driver+Sampling+Absorption+Buffer+Leakage+Bias;
        public double HeatWork { get; }
        public double ThermalIncrement { get; }
        public double AmbientExport { get; }
        public double RetainedHeatDifference { get; }
        public double Closure => ThermalIncrement+AmbientExport-HeatWork;
        internal TrackHoldThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.TrackHold;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            int command=TrackHoldHybrid.Command(previous.NextMemory,component);
            double gate=point.State(run.Layout,part,TrackHoldModel.Gate),da=point.State(run.Layout,part,TrackHoldModel.Absorption),kelvin=point.State(run.Layout,part,TrackHoldModel.Temperature);
            Driver=(V("VDD")-gate)*(V("VDD")-gate)/m.V(command==1?"gateOnOhms":"gateOffOhms")+gate*gate/m.V(command==1?"gateOffOhms":"gateOnOhms");
            double w=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
            double r=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
            Sampling=(V("IN")-V("H"))*(V("IN")-V("H"))*(1/m.V("offOhms")+w*w/r);
            Absorption=(V("H")-da)*(V("H")-da)/m.V("absorptionOhms");
            double fraction=V("VDD")>0?Math.Clamp(V("H")/V("VDD"),0,1):0,scale=command>=0?1/m.V("outputOhms"):0;
            Buffer=(V("VDD")-V("OUT"))*(V("VDD")-V("OUT"))*(1/m.V("outputOffOhms")+scale*fraction)+V("OUT")*V("OUT")*(1/m.V("outputOffOhms")+scale*(1-fraction));
            double leak=V("VDD")*V("VDD")/m.V("supplyLeakOhms");
            foreach(string pin in TrackHoldModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) leak+=V(pin)*V(pin)/m.V(pin=="TRACK"?"logicLeakOhms":"signalLeakOhms");
            Leakage=leak;
            Bias=command>=0?V("VDD")*m.V("biasAmps"):0;
            HeatWork=dt*Heat;
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-previous.State(run.Layout,part,TrackHoldModel.Temperature));
            AmbientExport=dt*m.V("ambientConductance")*(kelvin-part.Environment.At((point.Seconds+previous.Seconds)*.5));
            RetainedHeatDifference=Heat-point.Observation(component,"track-hold.heat");
        }
    }
    public sealed class TrackHoldThermalReview
    {
        public IReadOnlyList<TrackHoldThermalRow> Rows { get; }
        public TrackHoldThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty track/hold thermal window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Independent actual resistor/bias heat and die balance\nMaximum reconstructed minus retained heat "+N(Rows.Max(p=>Math.Abs(p.RetainedHeatDifference)))+" W; total physical heat "+N(Rows.Sum(p=>p.HeatWork))+" J\nDie increment "+N(Rows.Sum(p=>p.ThermalIncrement))+" J; ambient export "+N(Rows.Sum(p=>p.AmbientExport))+" J; thermal closure "+N(Rows.Sum(p=>p.Closure))+" J\nEvery resistor uses actual V^2/R independently of the constitutive evaluator. Buffer cross-rail dissipation is included; absorption resistor heat is not confused with absorption field increment. Capacitor BE defect is excluded. Negative chamber export imports heat. This lumped balance is not spatial die/package FEA or manufacturer thermal qualification.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,driver_W,sample_W,absorption_W,buffer_W,leak_W,bias_W,thermal_increment_J,ambient_export_J,closure_J,heat_difference_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.Driver),N(p.Sampling),N(p.Absorption),N(p.Buffer),N(p.Leakage),N(p.Bias),N(p.ThermalIncrement),N(p.AmbientExport),N(p.Closure),N(p.RetainedHeatDifference)));
            return text.ToString();
        }
    }
}
