using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalCircuitSupportReview
    {
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public FunctionalCircuitSupportReview(PhysicalAssemblyRun run,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count)
                throw new ArgumentException("Actual retained endpoint support window required.");
            var rows=new List<DielectricDomainWitness>();
            for(int index=first;index<=last;index++)
            {
                var sample=run.Samples[index];
                void Add(string key,string unit,double value,double low,double high,double tolerance=1e-9)
                    => rows.Add(new DielectricDomainWitness(key,unit,sample.Seconds,sample.HasIntervalReceipt,value,low,high,tolerance));
                foreach(var part in run.Document.Components)
                {
                    if(part.Primitive==AssemblyPrimitive.VoltageDriver)
                    {
                        Add(part.Id+".scheduled-emf","V",part.Drive.At(sample.Seconds),-part.Value.Typ,part.Value.Typ);
                        continue;
                    }
                    var general=part.Analog?.GeneralIc;
                    if(general!=null)
                    {
                        double supply=sample.NodeVolts[part.Node("VDD")]-sample.NodeVolts[part.Node("VSS")];
                        Add(part.Id+".supply","V",supply,0,general.V("maximumSupply"));
                        double kelvin=sample.State(run.Layout,part,GeneralIcModel.Junction);
                        Add(part.Id+".junction","K",kelvin,general.V("minimumKelvin"),general.V("maximumKelvin"));
                        foreach(string pin in general.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                        {
                            double v=sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                            bool power=PowerTransferDefinition.IsPowerTerminal(general.Function,pin);
                            double bound=power?general.V("powerTerminalVolts"):Math.Max(0,supply);
                            Add(part.Id+".pin."+pin,"V",v,power?-bound:0,bound);
                            if(general.Function==GeneralIcFunction.OpenDrainComparator&&(pin=="INP"||pin=="INN")&&supply>=general.V("minimumSupply"))
                                Add(part.Id+".common-mode."+pin,"V",v,general.V("commonModeLow"),supply-general.V("commonModeHigh"));
                        }
                        if(index>0)
                        {
                            double dt=sample.Seconds-run.Samples[index-1].Seconds;
                            Add(part.Id+".accepted-step","s",dt,0,general.V("maximumStep"),1e-14);
                            foreach(string pin in general.Pins)
                                Add(part.Id+".current."+pin,"A",sample.TerminalCurrents[part.Id+":"+pin],-general.V("maximumPinAmps"),general.V("maximumPinAmps"));
                        }
                    }
                    var amp=part.Analog?.Amplifier;
                    if(amp!=null)
                    {
                        double positive=sample.NodeVolts[part.Node("V+")],negative=sample.NodeVolts[part.Node("V-")];
                        Add(part.Id+".supply-span","V",positive-negative,amp.MinimumSupplyVolts,amp.MaximumSupplyVolts);
                        if(positive-negative>=2*amp.InputHeadroomVolts)
                            foreach(string pin in new[] {"IN+","IN-"})
                                Add(part.Id+".common-mode."+pin,"V",sample.NodeVolts[part.Node(pin)],negative+amp.InputHeadroomVolts,positive-amp.InputHeadroomVolts);
                        Add(part.Id+".output-rail-envelope","V",sample.NodeVolts[part.Node("OUT")],negative,positive);
                        if(positive-negative>=2*amp.OutputHeadroomVolts)
                            Add(part.Id+".internal-signal-headroom","V",sample.State(run.Layout,part,"signal"),amp.OutputHeadroomVolts,positive-negative-amp.OutputHeadroomVolts);
                        if(index>0)
                            Add(part.Id+".output-delivery","A",-sample.TerminalCurrents[part.Id+":OUT"],-amp.OutputLimitAmps,amp.OutputLimitAmps);
                    }
                    var pass=part.Analog?.LinearPass;
                    if(pass!=null)
                    {
                        double V(string pin) => pass.Sign*(sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("RETURN")]);
                        Add(part.Id+".signed-input","V",V("IN"),0,pass.V("maximumInput"));
                        Add(part.Id+".signed-output","V",V("OUT"),0,pass.V("maximumOutput"));
                        if(pass.Adjustable) Add(part.Id+".signed-adjust","V",V("ADJ"),-pass.V("reference"),pass.V("maximumOutput"));
                        Add(part.Id+".junction","K",sample.State(run.Layout,part,LinearPassIcModel.TemperatureState),pass.V("minimumKelvin"),pass.V("maximumKelvin"));
                    }
                }
            }
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual represented educational functional support envelopes\n");
            text.AppendLine("Represented scalar witnesses = "+Witnesses.Count+"; outside declared support = "+OutsideCount);
            foreach(var w in Witnesses.Where(p=>p.Outside))
                text.AppendLine(w.Quantity+" at "+w.Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s: "+w.Actual.ToString("G17",CultureInfo.InvariantCulture)+" "+w.Unit+" outside ["+w.Minimum.ToString("G17",CultureInfo.InvariantCulture)+", "+w.Maximum.ToString("G17",CultureInfo.InvariantCulture)+"]");
            text.AppendLine("These bounds belong to the actual installed educational macro coefficients. Zero outside witnesses does not mean a manufacturer rating, successful owner-run regression, accuracy percentage, hidden-crossing exclusion, ESD/backpower/damage protection, stability or thermal safety qualification. The op-amp has no junction thermal state; an inverted common-mode interval under collapsed rails is not fabricated (the supply-span witness remains outside). Initial endpoints carry explicit state assumptions but no current evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,seconds,has_interval,actual,minimum,maximum,tolerance,outside\n");
            foreach(var w in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(w.Quantity),InstrumentationComplexSystem.Quote(w.Unit),N(w.Seconds),w.HasInterval?"true":"false",N(w.Actual),N(w.Minimum),N(w.Maximum),N(w.Tolerance),w.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
