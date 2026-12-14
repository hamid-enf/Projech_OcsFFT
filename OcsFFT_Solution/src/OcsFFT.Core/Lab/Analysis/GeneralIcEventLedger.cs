using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcEvent
    {
        public string Kind { get; }
        public string Key { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double Before { get; }
        public double After { get; }
        public double? ScheduledDue { get; }
        internal GeneralIcEvent(string kind,string key,double lower,double upper,double before,double after,double? due)
        {
            Kind=kind;
            Key=key;
            Lower=lower;
            Upper=upper;
            Before=before;
            After=after;
            ScheduledDue=due;
        }
    }
    public sealed class GeneralIcEventLedger
    {
        public string Component { get; }
        public IReadOnlyList<GeneralIcEvent> Events { get; }
        public int SampledInputChanges { get; }
        public int DrivenChanges { get; }
        public int InertialCancellations { get; }
        public int ScheduledRequests { get; }
        public double MaximumDrivenEventLateness { get; }
        public GeneralIcEventLedger(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted general IC trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Retained general IC hybrid model required.");
            var events=new List<GeneralIcEvent>();
            int inputChanges=0,drivenChanges=0,cancellations=0,scheduled=0;
            double lateness=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var sample=run.Samples[index];
                double A(string key) => previous.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double B(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double? due=A("pending")!=0?A("due"):null;
                foreach(string pin in model.DigitalInputs)
                    if(A("input."+pin)!=B("input."+pin))
                    {
                        inputChanges++;
                        events.Add(new GeneralIcEvent("sampled-input-change",pin,previous.Seconds,sample.Seconds,A("input."+pin),B("input."+pin),null));
                    }
                if(A("requested")!=B("requested"))
                {
                    scheduled++;
                    events.Add(new GeneralIcEvent("accepted-decision","requested-word",previous.Seconds,sample.Seconds,A("requested"),B("requested"),B("pending")!=0?B("due"):null));
                }
                bool driveChanged=A("driven")!=B("driven");
                if(driveChanged)
                {
                    drivenChanges++;
                    if(due.HasValue&&sample.Seconds>=due.Value) lateness=Math.Max(lateness,sample.Seconds-due.Value);
                    events.Add(new GeneralIcEvent("committed-driven-change","driven-word",previous.Seconds,sample.Seconds,A("driven"),B("driven"),due));
                }
                if(A("pending")!=0&&B("pending")==0&&!driveChanged&&sample.Seconds<A("due"))
                {
                    cancellations++;
                    events.Add(new GeneralIcEvent("inertial-cancel-or-power-reset","pending-word",previous.Seconds,sample.Seconds,A("pending-word"),B("driven"),due));
                }
                foreach(string key in new[] {"powered","shutdown","latch","shift"})
                    if(A(key)!=B(key)) events.Add(new GeneralIcEvent("committed-state-change",key,previous.Seconds,sample.Seconds,A(key),B(key),null));
            }
            Component=component;
            Events=events.AsReadOnly();
            SampledInputChanges=inputChanges;
            DrivenChanges=drivenChanges;
            InertialCancellations=cancellations;
            ScheduledRequests=scheduled;
            MaximumDrivenEventLateness=lateness;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted general IC hybrid event ledger / "+Component+"\n");
            text.AppendLine("Sampled input changes = "+SampledInputChanges+"; changed requested words = "+ScheduledRequests+"; driven changes = "+DrivenChanges+"; early pending cancellation/power resets = "+InertialCancellations);
            text.AppendLine("Largest represented driven commit lateness relative to previously scheduled due = "+N(MaximumDrivenEventLateness)+" s");
            foreach(var p in Events)
            {
                text.AppendLine(p.Kind+" / "+p.Key+" within ("+N(p.Lower)+", "+N(p.Upper)+"] s: "+N(p.Before)+" → "+N(p.After));
                if(p.ScheduledDue.HasValue) text.AppendLine("  explicit previously/newly scheduled due = "+N(p.ScheduledDue.Value)+" s; no earlier exact input crossing time is inferred");
            }
            text.AppendLine("Input decisions belong to accepted endpoints. Scheduled deadlines are included in the global time grid; output conductances use the prior interval state until the commit. A same-endpoint reset, power transition or inertial cancellation can alter pending state without delivering a pulse.");
            text.AppendLine("This report is not a manufacturer propagation-delay measurement: it includes the model's endpoint sampling quantization. Hidden pulses/crossings, metastability, setup/hold violations between endpoints and internal clock skew remain unsupported.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,kind,key,lower_s,upper_s,before,after,scheduled_due_s\n");
            foreach(var p in Events) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),p.Kind,p.Key,N(p.Lower),N(p.Upper),N(p.Before),N(p.After),p.ScheduledDue.HasValue?N(p.ScheduledDue.Value):""}));
            return text.ToString();
        }
    }
}
