using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageSupportReview
    {
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public double MaximumAcceptedStep { get; }
        public int SwitchGrayEndpoints { get; }
        public PowerStageSupportReview(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual retained power-stage window required.");
            var rows=new List<DielectricDomainWitness>();
            double step=0;
            int gray=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                if(sample.Seconds<ports.WindowStart||sample.Seconds>ports.WindowEnd) continue;
                void Add(string key,string unit,double actual,double low,double high,double tolerance)
                    => rows.Add(new DielectricDomainWitness(key,unit,sample.Seconds,sample.HasIntervalReceipt,actual,low,high,tolerance));
                if(index>0)
                {
                    double dt=sample.Seconds-run.Samples[index-1].Seconds;
                    step=Math.Max(step,dt);
                    Add("accepted-maximum-step","s",dt,0,run.MaximumStep,1e-14);
                }
                foreach(var part in run.Document.Components)
                {
                    if(part.Primitive==AssemblyPrimitive.VoltageDriver)
                    {
                        double value=part.Drive.At(sample.Seconds);
                        Add(part.Id+".source-envelope","V",value,-part.Value.Typ,part.Value.Typ,1e-10);
                    }
                    if(part.Analog?.GeneralIc!=null)
                    {
                        var model=part.Analog.GeneralIc;
                        double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                        double supply=V("VDD"),kelvin=sample.State(run.Layout,part,GeneralIcModel.Junction);
                        Add(part.Id+".supply","V",supply,0,model.V("maximumSupply"),1e-8);
                        Add(part.Id+".junction","K",kelvin,model.V("minimumKelvin"),model.V("maximumKelvin"),1e-7);
                        foreach(string pin in model.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                        {
                            bool power=PowerTransferDefinition.IsPowerTerminal(model.Function,pin);
                            double bound=power?model.V("powerTerminalVolts"):Math.Max(0,supply);
                            Add(part.Id+".pin."+pin,"V",V(pin),power?-bound:0,bound,1e-8);

                        }
                        if(index>0)
                        {
                            foreach(string pin in model.Pins)
                                Add(part.Id+".pin-current."+pin,"A",sample.TerminalCurrents[part.Id+":"+pin],-model.V("maximumPinAmps"),model.V("maximumPinAmps"),1e-10);
                            Add(part.Id+".sample-step","s",sample.Seconds-run.Samples[index-1].Seconds,0,model.V("maximumStep"),1e-14);
                            if(sample.Observation(part.Id,"general-ic.input-gray-count")>0) gray++;
                            double heat=sample.Observation(part.Id,"general-ic.heat");
                            Add(part.Id+".passive-heat-sign","W",heat,0,Math.Max(1e-12,Math.Abs(heat)),1e-15);
                        }
                    }
                    if(part.Analog?.Transformer!=null)
                    {
                        var model=part.Analog.Transformer;
                        var current=Enumerable.Range(0,model.WindingCount).Select(w=>sample.State(run.Layout,part,"winding-"+w)).ToArray();
                        double flux=model.CoreFluxDensity(model.Primary().Typ,current);
                        Add(part.Id+".linear-core-flux","T",flux,-model.Value("maximumAbsFluxDensity"),model.Value("maximumAbsFluxDensity"),1e-10);
                    }
                }
            }
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
            MaximumAcceptedStep=step;
            SwitchGrayEndpoints=gray;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual discrete-stage dimensional support witnesses\n");
            text.AppendLine("Witnesses = "+Witnesses.Count+"; outside = "+OutsideCount+"; maximum actual interval = "+N(MaximumAcceptedStep)+" s; IC gray endpoint instances = "+SwitchGrayEndpoints);
            foreach(var group in Witnesses.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var closest=group.OrderBy(p=>p.NearestMargin).First();
                text.AppendLine(closest.Quantity+": tightest actual="+N(closest.Actual)+" "+closest.Unit+"; margin="+N(closest.NearestMargin)+"; explicit comparison tolerance="+N(closest.Tolerance));
            }
            text.AppendLine("These are retained educational constitutive/support limits, not commercial absolute maximums, core saturation dynamics, current limiting, safe operating area, insulation/clearance or fault survival. Numerical/thermal support does not certify converter design safety. Source current is finite-Thevenin, not a laboratory supply current-limit law.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,seconds,has_interval,actual,minimum,maximum,margin,tolerance,outside\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Quantity),p.Unit,N(p.Seconds),p.HasInterval?"true":"false",N(p.Actual),N(p.Minimum),N(p.Maximum),N(p.NearestMargin),N(p.Tolerance),p.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
