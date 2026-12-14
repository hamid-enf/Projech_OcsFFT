using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpSelection
    {
        public string Pump { get; }
        public string FlyingCapacitor { get; }
        public string FlyingEsr { get; }
        public string OutputCapacitor { get; }
        public string OutputEsr { get; }
        public string Load { get; }
        public int First { get; }
        public int Last { get; }
        public ChargePumpSelection(PhysicalAssemblyRun run,string pump,string flyingCapacitor,string flyingEsr,string outputCapacitor,string outputEsr,string load,int first=0,int? last=null)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            int end=last??run.Samples.Count-1;
            if(first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Increasing actual endpoint pump review window required.");
            AssemblyComponent Part(string id) => run.Document.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing selected pump-network component required: "+id);
            var actual=Part(pump);
            if(actual.Analog?.ChargePump==null) throw new ArgumentException("Actual independent autonomous pump required.");
            void Series(string capacitor,string resistor,string high,string low)
            {
                var c=Part(capacitor);
                var r=Part(resistor);
                if(c.Primitive!=AssemblyPrimitive.Capacitor||r.Primitive!=AssemblyPrimitive.Resistor)
                    throw new ArgumentException("Separate actual primitive capacitor/ESR required.");
                if(c.Node("N")!=low||r.Node("P")!=high||r.Node("N")!=c.Node("P"))
                    throw new ArgumentException("Selected series branch must run high -> resistor P/N -> capacitor P/N -> low; no polarity inferred from voltage signs.");
                string internalNode=c.Node("P");
                if(internalNode==high||internalNode==low||high==low)
                    throw new ArgumentException("Distinct explicit field/ESR/end nodes required.");
                int incidence=run.Document.Components.Sum(p=>p.PinIds.Count(pin=>p.Node(pin)==internalNode));
                if(incidence!=2) throw new ArgumentException("Selected field/ESR internal node has additional branches; serial charge equality is not valid for that edited topology.");
            }
            Series(flyingCapacitor,flyingEsr,actual.Node("CP"),actual.Node("CN"));
            Series(outputCapacitor,outputEsr,actual.Node("OUT"),actual.Node("VSS"));
            var resistor=Part(load);
            if(resistor.Primitive!=AssemblyPrimitive.Resistor||resistor.Node("P")!=actual.Node("OUT")||resistor.Node("N")!=actual.Node("VSS"))
                throw new ArgumentException("Explicit selected output P-to-return N resistor load required.");
            if(new[] {pump,flyingCapacitor,flyingEsr,outputCapacitor,outputEsr,load}.Distinct(StringComparer.Ordinal).Count()!=6)
                throw new ArgumentException("Independent selected pump/fields/ESR/load identities required.");
            Pump=pump;
            FlyingCapacitor=flyingCapacitor;
            FlyingEsr=flyingEsr;
            OutputCapacitor=outputCapacitor;
            OutputEsr=outputEsr;
            Load=load;
            First=first;
            Last=end;
        }
        public static ChargePumpSelection RecipeDefaults(PhysicalAssemblyRun run)
        {
            return new ChargePumpSelection(run,"pump","flying-capacitor","flying-esr","output-reservoir","output-esr","load");
        }
    }
}
