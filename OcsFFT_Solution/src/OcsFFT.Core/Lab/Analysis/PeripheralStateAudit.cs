using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PeripheralStateWitness
    {
        public double Seconds { get; }
        public string Quantity { get; }
        public string Unit { get; }
        public double Actual { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Tolerance { get; }
        public bool Integral { get; }
        public bool Outside => !double.IsFinite(Actual)||Actual<Minimum-Tolerance||Actual>Maximum+Tolerance||Integral&&Actual!=Math.Truncate(Actual);
        internal PeripheralStateWitness(double seconds,string quantity,string unit,double actual,double minimum,double maximum,double tolerance,bool integral)
        {
            Seconds=seconds;
            Quantity=quantity;
            Unit=unit;
            Actual=actual;
            Minimum=minimum;
            Maximum=maximum;
            Tolerance=tolerance;
            Integral=integral;
        }
    }
    public sealed class PeripheralStateAudit
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public IReadOnlyList<PeripheralStateWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public PeripheralStateAudit(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<1) throw new ArgumentException("Retained actual peripheral sequence required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual peripheral construction required.");
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) throw new ArgumentException("Explicit peripheral function required.");
            var rows=new List<PeripheralStateWitness>();
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double Read(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                void Add(string key,string unit,double actual,double low,double high,double tolerance=0,bool integral=false)
                    => rows.Add(new PeripheralStateWitness(sample.Seconds,key,unit,actual,low,high,tolerance,integral));
                void Word(string key,int maximum) => Add(key,"integer",Read(key),0,maximum,0,true);
                int maximum=model.Function==GeneralIcFunction.ParallelAdc8?1023:model.Function==GeneralIcFunction.ParallelDac8?511:model.Function==GeneralIcFunction.HBridgeDriver?15:3;
                Word("driven",maximum);
                Word("requested",maximum);
                Word("pending-word",maximum);
                Word("powered",1);
                Word("shutdown",1);
                Word("pending",1);
                Word("peripheral.was-enabled",1);
                Word("peripheral.fault",1);
                if(model.Function==GeneralIcFunction.ParallelAdc8)
                {
                    Word("latch",255);
                    Word("peripheral.sampled-code",255);
                    Word("peripheral.adc-busy",1);
                    double apertures=Read("peripheral.apertures"),completions=Read("peripheral.completions");
                    Add("completion-count","count",completions,0,apertures,0,true);
                    if(Read("peripheral.adc-busy")!=0)
                    {
                        Add("scheduled-conversion-remaining","s",Read("peripheral.adc-due")-sample.Seconds,0,model.V("conversionSeconds"),1e-14);
                        Add("sampled-reference-support","V",Read("peripheral.sampled-reference"),model.V("referenceMinimum"),model.V("maximumSupply"),1e-12);
                        Add("sampled-signal-support","V",Read("peripheral.sampled-input"),0,model.V("maximumSupply"),1e-12);
                    }
                }
                if(model.Function==GeneralIcFunction.ParallelDac8)
                {
                    Word("latch",255);
                    Word("peripheral.dac-input-word",255);
                }
                if(model.Function==GeneralIcFunction.SpiSram256)
                {
                    Word("spi.selected",1);
                    Word("spi.write-enable",1);
                    Word("spi.rx-count",7);
                    Word("spi.rx-word",255);
                    Word("spi.tx-word",255);
                    Word("spi.address",255);
                    Word("spi.start-address",255);
                    Word("spi.phase",2);
                    Word("spi.write-count",256);
                    Word("spi.miso",1);
                    Word("spi.miso-enable",1);
                    Add("spi.tx-bit","integer",Read("spi.tx-bit"),-1,7,0,true);
                    for(int address=0;address<256;address++) Word(SpiSramHybrid.Cell(address),255);
                    if(Read("spi.selected")==0)
                        Add("deselected-miso-enabled","1",Read("spi.miso-enable"),0,0,0,true);
                }
                if(model.Function==GeneralIcFunction.HBridgeDriver)
                {
                    Word("peripheral.bridge-target",4);
                    Word("peripheral.bridge-word",4);
                    Word("peripheral.bridge-wait",1);
                    if(Read("peripheral.bridge-wait")!=0)
                    {
                        Add("bridge-wait-remaining","s",Read("peripheral.bridge-due")-sample.Seconds,0,model.V("bridgeDeadSeconds"),1e-14);
                        Add("bridge-wait-coast","1",((int)Read("driven")&4)!=0?1:0,1,1,0,true);
                    }
                }
                if(index==0) continue;
                var receipt=new GeneralIcInterval(run,component,index);
                if(model.Function==GeneralIcFunction.HBridgeDriver)
                {
                    foreach(string pin in new[] {"OUT1","OUT2"})
                    {
                        var source=receipt.Branches.Single(p=>p.Name=="output."+pin+".source");
                        var sink=receipt.Branches.Single(p=>p.Name=="output."+pin+".sink");
                        bool active=receipt.IntervalEnabled&&(receipt.DrivenWord&4)==0;
                        bool high=(receipt.DrivenWord&(pin=="OUT1"?1:2))!=0;
                        double expectedSource=active&&high?model.V("outputHighOhms"):model.V("offOhms");
                        double expectedSink=active&&!high?model.V("outputLowOhms"):model.V("offOhms");
                        Add("leg-source-resistance-residual."+pin,"ohm",source.Ohms-expectedSource,0,0,1e-6);
                        Add("leg-sink-resistance-residual."+pin,"ohm",sink.Ohms-expectedSink,0,0,1e-6);
                        if(!receipt.IntervalEnabled||(receipt.DrivenWord&4)!=0)
                            Add("coast-path-resistance."+pin,"ohm",Math.Min(source.Ohms,sink.Ohms),model.V("offOhms"),model.V("offOhms"),1e-6);
                    }
                }
                if(model.Function==GeneralIcFunction.ParallelDac8)
                {
                    int count=receipt.Branches.Count(p=>p.Name.StartsWith("dac.bit.",StringComparison.Ordinal));
                    Add("independent-dac-branch-count","count",count,8,8,0,true);
                }
            }
            Component=component;
            Function=model.Function;
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual peripheral state/domain audit / "+Component+" / "+Function+"\n");
            text.AppendLine("Witnesses = "+Witnesses.Count+"; outside explicit support = "+OutsideCount);
            foreach(var p in Witnesses.Where(w=>w.Outside).Take(200))
                text.AppendLine(p.Quantity+" = "+p.Actual.ToString("G17",CultureInfo.InvariantCulture)+" "+p.Unit+" at "+p.Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s");
            text.AppendLine("Integer/mask, deadline, branch-count and coast checks concern actual retained accepted states. They do not validate original manufacturer behavior or analog timing accuracy. Full all-pin electrical and energy receipts remain separately available.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,seconds,quantity,unit,actual,minimum,maximum,tolerance,integral,outside\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(p.Seconds),p.Quantity,p.Unit,N(p.Actual),N(p.Minimum),N(p.Maximum),N(p.Tolerance),p.Integral?"true":"false",p.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
