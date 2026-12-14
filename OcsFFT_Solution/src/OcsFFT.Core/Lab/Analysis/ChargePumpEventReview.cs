using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpHybridWitness
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Supply { get; }
        public double Enable { get; }
        public double Kelvin { get; }
        public bool Enabled { get; }
        public bool Shutdown { get; }
        public bool SupplyReady { get; }
        public bool EnableReady { get; }
        public double Origin { get; }
        public bool FlagsMatchIndependentDecision { get; }
        public bool OriginMatchesIndependentDecision { get; }
        public string Change { get; }
        internal PumpHybridWitness(PhysicalAssemblyRun run,string component,int index)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.ChargePump;
            var point=run.Samples[index];
            var prior=run.Samples[index-1].NextMemory;
            var next=point.NextMemory;
            bool B(AssemblyMemory memory,string key) => memory.Get(ChargePumpHybrid.Key(component,key))!=0;
            Index=index;
            Seconds=point.Seconds;
            Supply=point.NodeVolts[part.Node("VDD")]-point.NodeVolts[part.Node("VSS")];
            Enable=point.NodeVolts[part.Node("EN")]-point.NodeVolts[part.Node("VSS")];
            Kelvin=point.State(run.Layout,part,ChargePumpModel.Temperature);
            Enabled=B(next,"enabled");
            Shutdown=B(next,"shutdown");
            SupplyReady=B(next,"supply-ready");
            EnableReady=B(next,"enable-ready");
            Origin=next.Get(ChargePumpHybrid.Key(component,"origin"));
            bool expectedShutdown=B(prior,"shutdown")?Kelvin>model.V("restartKelvin"):Kelvin>=model.V("shutdownKelvin");
            bool expectedSupply=B(prior,"supply-ready")?Supply>model.V("uvloFall"):Supply>=model.V("uvloRise");
            bool expectedEnable=B(prior,"enable-ready")?Enable>model.V("enableFall")*Supply:Enable>=model.V("enableRise")*Supply;
            bool expectedEnabled=expectedSupply&&expectedEnable&&!expectedShutdown;
            FlagsMatchIndependentDecision=Shutdown==expectedShutdown&&SupplyReady==expectedSupply&&EnableReady==expectedEnable&&Enabled==expectedEnabled;
            double expectedOrigin=expectedEnabled&&!B(prior,"enabled")?Seconds+model.V("startupSeconds"):prior.Get(ChargePumpHybrid.Key(component,"origin"));
            OriginMatchesIndependentDecision=Origin==expectedOrigin;
            var changes=new List<string>();
            foreach(string key in new[] {"enabled","shutdown","supply-ready","enable-ready"})
                if(B(prior,key)!=B(next,key)) changes.Add(key+":"+B(prior,key)+"->"+B(next,key));
            if(expectedEnabled&&!B(prior,"enabled")) changes.Add("startup-origin:"+Origin.ToString("G17",CultureInfo.InvariantCulture));
            Change=changes.Count==0?"no hybrid flag transition":string.Join("; ",changes);
        }
    }
    public sealed class ChargePumpEventReview
    {
        public IReadOnlyList<PumpHybridWitness> Points { get; }
        public int FlagMismatchCount { get; }
        public int OriginMismatchCount { get; }
        public int EnabledTransitions { get; }
        public int ThermalTrips { get; }
        public int SupplyTransitions { get; }
        public ChargePumpEventReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2||run.Document.Components.Single(p=>p.Id==component).Analog?.ChargePump==null)
                throw new ArgumentException("Actual retained autonomous pump required for hybrid event reconstruction.");
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(index=>new PumpHybridWitness(run,component,index)).ToArray();
            Points=Array.AsReadOnly(rows);
            FlagMismatchCount=rows.Count(p=>!p.FlagsMatchIndependentDecision);
            OriginMismatchCount=rows.Count(p=>!p.OriginMatchesIndependentDecision);
            EnabledTransitions=rows.Count(p=>p.Change.Contains("enabled:",StringComparison.Ordinal));
            ThermalTrips=rows.Count(p=>p.Change.Contains("shutdown:False->True",StringComparison.Ordinal));
            SupplyTransitions=rows.Count(p=>p.Change.Contains("supply-ready:",StringComparison.Ordinal));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual autonomous pump UVLO/EN/thermal/startup decisions\n");
            text.AppendLine("Flag mismatches "+FlagMismatchCount+"; origin mismatches "+OriginMismatchCount+"; enable transitions "+EnabledTransitions+"; thermal trips "+ThermalTrips+"; supply-ready transitions "+SupplyTransitions);
            foreach(var p in Points.Where(p=>p.Change!="no hybrid flag transition"||!p.FlagsMatchIndependentDecision||!p.OriginMatchesIndependentDecision))
                text.AppendLine("#"+p.Index+" at "+N(p.Seconds)+" s | VDD/EN "+N(p.Supply)+" / "+N(p.Enable)+" V | junction "+N(p.Kelvin)+" K | "+p.Change+" | flag/origin match "+p.FlagsMatchIndependentDecision+" / "+p.OriginMatchesIndependentDecision);
            text.AppendLine("Independent endpoint hysteresis reconstruction uses prior committed flags and actual accepted supply/EN/temperature, not next flags as input. First accepted endpoint may start the oscillator; initialization has no secretly pre-enabled phase. Startup delay is restarted after enable recovery, UVLO recovery or thermal recovery. All-off states retain physical leakage and pin storage. These are accepted sampled transitions, not exact threshold crossings, Schmitt metastability, transistor gate races, analog oscillator jitter, hardware debounce or manufacturer shutdown characterization.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("index,seconds,supply_V,enable_V,kelvin,next_enabled,next_shutdown,next_supply_ready,next_enable_ready,next_origin_s,flags_match,origin_match,change\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",p.Index,N(p.Seconds),N(p.Supply),N(p.Enable),N(p.Kelvin),p.Enabled?"true":"false",p.Shutdown?"true":"false",p.SupplyReady?"true":"false",p.EnableReady?"true":"false",N(p.Origin),p.FlagsMatchIndependentDecision?"true":"false",p.OriginMatchesIndependentDecision?"true":"false",InstrumentationComplexSystem.Quote(p.Change)));
            return text.ToString();
        }
    }
}
