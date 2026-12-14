using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PeripheralTimingWitness
    {
        public double Seconds { get; }
        public string Event { get; }
        public string Pin { get; }
        public double Separation { get; }
        public double Required { get; }
        public bool Gray { get; }
        public double Margin => Separation-Required;
        public bool Outside => Margin< -1e-14;
        internal PeripheralTimingWitness(double seconds,string eventName,string pin,double separation,double required,bool gray)
        {
            Seconds=seconds;
            Event=eventName;
            Pin=pin;
            Separation=separation;
            Required=required;
            Gray=gray;
        }
    }
    public sealed class PeripheralTimingReview
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public IReadOnlyList<PeripheralTimingWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public int GrayCount { get; }
        public PeripheralTimingReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted peripheral sequence required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual peripheral construction required.");
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) throw new ArgumentException("Explicit peripheral timing contract required.");
            var rows=new List<PeripheralTimingWitness>();
            double lastData=0,lastSelect=0,lastSpiEdge=-1,lastDeselect=-1,lastAperture=-1;
            double? dacCapture=null,lastSpiRise=null;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var sample=run.Samples[index];
                double Old(string key) => before.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double Now(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double supply=sample.NodeVolts[part.Node("VDD")]-sample.NodeVolts[part.Node("VSS")];
                var inputs=new Dictionary<string,bool>(StringComparer.Ordinal);
                var gray=new Dictionary<string,bool>(StringComparer.Ordinal);
                foreach(string pin in model.DigitalInputs)
                {
                    double v=sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                    bool previous=Old("input."+pin)!=0;
                    bool ambiguous=v>supply*model.V("inputLowFraction")&&v<supply*model.V("inputHighFraction");
                    inputs[pin]=v<=supply*model.V("inputLowFraction")?false:v>=supply*model.V("inputHighFraction")?true:previous;
                    gray[pin]=ambiguous;
                }
                bool Changed(string pin) => inputs[pin]!=(Old("input."+pin)!=0);
                bool Rising(string pin) => inputs[pin]&&Changed(pin);
                bool Falling(string pin) => !inputs[pin]&&Changed(pin);
                bool enabled=Now("powered")!=0&&Now("shutdown")==0;
                void Add(string name,string pin,double separation,double required,bool ambiguous)
                    => rows.Add(new PeripheralTimingWitness(sample.Seconds,name,pin,separation,required,ambiguous));
                if(!enabled)
                {
                    dacCapture=null;
                    lastSpiRise=null;
                    lastSpiEdge=-1;
                    lastAperture=-1;
                    continue;
                }
                if(model.Function==GeneralIcFunction.ParallelAdc8)
                {
                    if(!inputs["RESETN"]) continue;
                    if(Rising("START"))
                    {
                        if(lastAperture>=0) Add("aperture-spacing","START",sample.Seconds-lastAperture,model.V("acquisitionSeconds"),gray["START"]);
                        lastAperture=sample.Seconds;
                    }
                    if(Now("peripheral.completions")>Old("peripheral.completions"))
                        Add("conversion-not-early","START",sample.Seconds-Old("peripheral.last-aperture"),model.V("conversionSeconds"),false);
                }
                if(model.Function==GeneralIcFunction.ParallelDac8)
                {
                    bool changed=false,ambiguous=false;
                    for(int bit=0;bit<8;bit++)
                    {
                        changed|=Changed("D"+bit);
                        ambiguous|=gray["D"+bit];
                    }
                    if(!inputs["RESETN"])
                    {
                        if(changed) lastData=sample.Seconds;
                        dacCapture=null;
                        continue;
                    }
                    if(changed)
                    {
                        if(dacCapture.HasValue) Add("data-hold","D0..D7",sample.Seconds-dacCapture.Value,model.V("holdTime"),ambiguous);
                        lastData=sample.Seconds;
                        dacCapture=null;
                    }
                    if(Falling("LOADN"))
                    {
                        Add("data-setup","LOADN",sample.Seconds-lastData,model.V("setupTime"),ambiguous||gray["LOADN"]);
                        dacCapture=sample.Seconds;
                    }
                }
                if(model.Function==GeneralIcFunction.SpiSram256)
                {
                    if(!inputs["RESETN"])
                    {
                        lastSpiRise=null;
                        lastSpiEdge=-1;
                        continue;
                    }
                    if(Changed("MOSI")||Changed("CSN"))
                    {
                        if(lastSpiRise.HasValue) Add("spi-hold",Changed("MOSI")?"MOSI":"CSN",sample.Seconds-lastSpiRise.Value,model.V("spiHoldSeconds"),gray["MOSI"]||gray["CSN"]);
                        lastSpiRise=null;
                    }
                    if(Changed("MOSI")) lastData=sample.Seconds;
                    if(Changed("CSN")) lastSelect=sample.Seconds;
                    if(Rising("CSN"))
                    {
                        lastDeselect=sample.Seconds;
                        lastSpiEdge=-1;
                    }
                    if(Falling("CSN"))
                    {
                        if(lastDeselect>=0) Add("spi-select-recovery","CSN",sample.Seconds-lastDeselect,model.V("spiSelectRecoverySeconds"),gray["CSN"]);
                        lastData=sample.Seconds;
                        lastSpiEdge=-1;
                    }
                    if(!inputs["CSN"]&&Changed("SCLK"))
                    {
                        if(lastSpiEdge>=0) Add("spi-half-period","SCLK",sample.Seconds-lastSpiEdge,model.V("spiHalfPeriodSeconds"),gray["SCLK"]);
                        lastSpiEdge=sample.Seconds;
                        if(Rising("SCLK"))
                        {
                            Add("spi-data-setup","MOSI",sample.Seconds-lastData,model.V("spiSetupSeconds"),gray["MOSI"]||gray["SCLK"]);
                            Add("spi-select-setup","CSN",sample.Seconds-lastSelect,model.V("spiSetupSeconds"),gray["CSN"]||gray["SCLK"]);
                            lastSpiRise=sample.Seconds;
                        }
                    }
                }
                if(model.Function==GeneralIcFunction.HBridgeDriver)
                {
                    bool wasWaiting=Old("peripheral.bridge-wait")!=0;
                    bool stillWaiting=Now("peripheral.bridge-wait")!=0;
                    if(wasWaiting&&!stillWaiting&&Now("peripheral.bridge-target")!=4)
                    {
                        double started=Old("peripheral.bridge-due")-model.V("bridgeDeadSeconds");
                        Add("bridge-break-before-make","OUT1/OUT2",sample.Seconds-started,model.V("bridgeDeadSeconds"),false);
                    }
                }
            }
            Component=component;
            Function=model.Function;
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
            GrayCount=rows.Count(p=>p.Gray);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent represented peripheral timing / "+Component+" / "+Function+"\n");
            text.AppendLine("Witnesses = "+Witnesses.Count+"; outside retained timing comparison = "+OutsideCount+"; gray-associated witnesses = "+GrayCount);
            foreach(var group in Witnesses.GroupBy(p=>p.Event,StringComparer.Ordinal))
            {
                var p=group.OrderBy(w=>w.Margin).First();
                text.AppendLine(p.Event+" / "+p.Pin+": tightest separation = "+N(p.Separation)+" s; required = "+N(p.Required)+" s; margin = "+N(p.Margin)+" s at "+N(p.Seconds)+" s");
            }
            text.AppendLine("These are accepted endpoint separations, not exact analog crossing times or manufacturer setup/hold qualification. A missing witness means no represented applicable event, not proof of unlimited margin. Comparison tolerance is explicitly 1e-14 s; no arbitrary accuracy percentage is assigned.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,event,pin,seconds,separation_s,required_s,margin_s,gray,outside\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.Event,p.Pin,N(p.Seconds),N(p.Separation),N(p.Required),N(p.Margin),p.Gray?"true":"false",p.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
