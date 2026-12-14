using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PeripheralMemoryDifference
    {
        public double Seconds { get; }
        public string Key { get; }
        public double Coarse { get; }
        public double Fine { get; }
        public bool Discrete { get; }
        public string Unit { get; }
        public double AbsoluteDifference => Math.Abs(Fine-Coarse);
        internal PeripheralMemoryDifference(double seconds,string key,double coarse,double fine,bool discrete,string unit)
        {
            Seconds=seconds;
            Key=key;
            Coarse=coarse;
            Fine=fine;
            Discrete=discrete;
            Unit=unit;
        }
    }
    public sealed class PeripheralMemoryRefinement
    {
        public string Component { get; }
        public int MatchedEndpoints { get; }
        public int UnmatchedCoarseEndpoints { get; }
        public IReadOnlyList<PeripheralMemoryDifference> Differences { get; }
        public int DiscreteMismatchCount { get; }
        public double MaximumHeldVoltageDifference { get; }
        public double MaximumDeadlineDifference { get; }
        public PeripheralMemoryRefinement(PhysicalAssemblyRun coarse,PhysicalAssemblyRun fine,string component)
        {
            if(coarse==null||fine==null||fine.MaximumStep>=coarse.MaximumStep)
                throw new ArgumentException("Retained smaller-step pair required; no solve is started here.");
            if(PhysicalAssemblyJson.Write(coarse.Document)!=PhysicalAssemblyJson.Write(fine.Document))
                throw new ArgumentException("Full source/topology/initialization/coefficient evidence must match before comparing memory.");
            var part=coarse.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual peripheral required.");
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) throw new ArgumentException("Explicit peripheral memory comparison required.");
            if(coarse.Samples.Count==0||fine.Samples.Count==0) throw new ArgumentException("Retained endpoints required.");
            double tolerance=Math.Max(1e-15,Math.Max(coarse.Samples.Last().Seconds,fine.Samples.Last().Seconds)*1e-12);
            if(Math.Abs(coarse.Samples.Last().Seconds-fine.Samples.Last().Seconds)>tolerance)
                throw new ArgumentException("Memory comparisons require matching actual coverage ends, including partial-run coverage.");
            var differences=new List<PeripheralMemoryDifference>();
            int cursor=0,matched=0;
            foreach(var c in coarse.Samples)
            {
                while(cursor<fine.Samples.Count-1&&fine.Samples[cursor].Seconds<c.Seconds-tolerance) cursor++;
                var f=fine.Samples[cursor];
                if(Math.Abs(c.Seconds-f.Seconds)>tolerance) continue;
                matched++;
                double C(string key) => c.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double F(string key) => f.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                void Compare(string key,bool discrete,string unit)
                {
                    double cv=C(key),fv=F(key);
                    if(cv!=fv) differences.Add(new PeripheralMemoryDifference(c.Seconds,key,cv,fv,discrete,unit));
                }
                foreach(string key in new[] {"driven","requested","latch","powered","shutdown","pending","pending-word","peripheral.fault"}) Compare(key,true,"integer");
                foreach(string pin in model.DigitalInputs) Compare("input."+pin,true,"integer");
                if(model.Function==GeneralIcFunction.ParallelAdc8)
                {
                    foreach(string key in new[] {"peripheral.adc-busy","peripheral.sampled-code","peripheral.apertures","peripheral.completions"}) Compare(key,true,"integer");
                    if(C("peripheral.apertures")>0||F("peripheral.apertures")>0)
                    {
                        Compare("peripheral.sampled-input",false,"V");
                        Compare("peripheral.sampled-reference",false,"V");
                    }
                    if(C("peripheral.adc-busy")!=0&&F("peripheral.adc-busy")!=0) Compare("peripheral.adc-due",false,"s");
                }
                if(model.Function==GeneralIcFunction.ParallelDac8) Compare("peripheral.dac-input-word",true,"integer");
                if(model.Function==GeneralIcFunction.SpiSram256)
                {
                    foreach(string key in new[] {"spi.selected","spi.write-enable","spi.phase","spi.command","spi.rx-count","spi.rx-word","spi.tx-word","spi.tx-bit","spi.address","spi.write-count","spi.miso","spi.miso-enable"}) Compare(key,true,"integer");
                    for(int address=0;address<256;address++) Compare(SpiSramHybrid.Cell(address),true,"integer");
                    int staged=(int)Math.Max(C("spi.write-count"),F("spi.write-count"));
                    if(staged<0||staged>256) throw new ArgumentException("Retained staged-memory count is outside explicit support.");
                    for(int slot=0;slot<staged;slot++) Compare(SpiSramHybrid.PendingCell(slot),true,"integer");
                }
                if(model.Function==GeneralIcFunction.HBridgeDriver)
                {
                    foreach(string key in new[] {"peripheral.bridge-target","peripheral.bridge-word","peripheral.bridge-wait"}) Compare(key,true,"integer");
                    if(C("peripheral.bridge-wait")!=0&&F("peripheral.bridge-wait")!=0) Compare("peripheral.bridge-due",false,"s");
                }
                if(C("pending")!=0&&F("pending")!=0) Compare("due",false,"s");
            }
            Component=component;
            MatchedEndpoints=matched;
            UnmatchedCoarseEndpoints=coarse.Samples.Count-matched;
            Differences=differences.AsReadOnly();
            DiscreteMismatchCount=differences.Count(p=>p.Discrete);
            MaximumHeldVoltageDifference=differences.Where(p=>p.Unit=="V").Select(p=>p.AbsoluteDifference).DefaultIfEmpty(0).Max();
            MaximumDeadlineDifference=differences.Where(p=>p.Unit=="s").Select(p=>p.AbsoluteDifference).DefaultIfEmpty(0).Max();
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual same-document peripheral memory refinement / "+Component+"\n");
            text.AppendLine("Matched endpoints = "+MatchedEndpoints+"; unmatched coarse endpoints = "+UnmatchedCoarseEndpoints+"; exact discrete disagreements = "+DiscreteMismatchCount);
            text.AppendLine("Maximum paired held-voltage / deadline disagreement = "+MaximumHeldVoltageDifference.ToString("G17",CultureInfo.InvariantCulture)+" V / "+MaximumDeadlineDifference.ToString("G17",CultureInfo.InvariantCulture)+" s");
            text.AppendLine("Only shared actual endpoints are compared, without interpolation. Integer words/cells are exact, not divided by arbitrary scales. Zero disagreement does not establish actual time-grid reduction or manufacturer fidelity; inspect the existing full-run refinement report separately. Inactive historical deadlines and unused staged slots are deliberately not compared.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,seconds,key,unit,discrete,coarse,fine,absolute_difference\n");
            foreach(var p in Differences)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(p.Seconds),p.Key,p.Unit,p.Discrete?"true":"false",N(p.Coarse),N(p.Fine),N(p.AbsoluteDifference)));
            return text.ToString();
        }
    }
}
