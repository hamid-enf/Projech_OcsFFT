using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcSupportAudit
    {
        public string Component { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public int GrayEndpointCount { get; }
        public double LargestActualStep { get; }
        public GeneralIcSupportAudit(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted general IC run required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Retained general IC required.");
            var witnesses=new List<DielectricDomainWitness>();
            int gray=0;
            double largestStep=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                double supply=V("VDD");
                void Add(string name,string unit,double actual,double minimum,double maximum,double tolerance)
                    => witnesses.Add(new DielectricDomainWitness(name,unit,sample.Seconds,sample.HasIntervalReceipt,actual,minimum,maximum,tolerance));
                Add("actual-supply","V",supply,0,model.V("maximumSupply"),1e-8);
                Add("actual-junction","K",sample.State(run.Layout,part,GeneralIcModel.Junction),model.V("minimumKelvin"),model.V("maximumKelvin"),1e-7);
                foreach(string pin in model.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                {
                    bool power=PowerTransferDefinition.IsPowerTerminal(model.Function,pin);
                    Add("pin-envelope."+pin,"V",V(pin),power?-model.V("powerTerminalVolts"):0,power?model.V("powerTerminalVolts"):Math.Max(0,supply),1e-8);
                }
                if(index==0) continue;
                var receipt=new GeneralIcInterval(run,component,index);
                largestStep=Math.Max(largestStep,receipt.Step);
                if(receipt.GrayInputs>0) gray++;
                Add("actual-integration-step","s",receipt.Step,0,model.V("maximumStep"),1e-15);
                Add("actual-prescribed-ambient","K",receipt.Ambient,model.V("minimumKelvin"),model.V("maximumKelvin"),1e-7);
                foreach(var pin in receipt.ActualPinCurrents) Add("actual-pin-current."+pin.Key,"A",pin.Value,-model.V("maximumPinAmps"),model.V("maximumPinAmps"),1e-12);
                foreach(var branch in receipt.Branches)
                {
                    double maximumVoltage=2*(PowerTransferDefinition.IsTransfer(model.Function)?Math.Max(model.V("powerTerminalVolts"),model.V("maximumSupply")):model.V("maximumSupply"));
                    Add("passive-branch-heat."+branch.Name,"W",branch.Watts,0,maximumVoltage*maximumVoltage/branch.Ohms,1e-15);
                }
                double fieldVoltage=PowerTransferDefinition.IsTransfer(model.Function)?Math.Max(model.V("powerTerminalVolts"),model.V("maximumSupply")):model.V("maximumSupply");
                double maxField=model.Pins.Count*.5*model.V("pinCapacitance")*fieldVoltage*fieldVoltage;
                Add("pin-capacitor-method-defect","J",receipt.PinCapacitorDefect,0,4*maxField,1e-24);
                if(receipt.IntervalEnabled&&model.Function==GeneralIcFunction.OpenDrainComparator)
                    foreach(string pin in new[] {"INP","INN"}) Add("comparator-common-mode."+pin,"V",V(pin),model.V("commonModeLow"),supply-model.V("commonModeHigh"),1e-8);
                if(receipt.CommittedDue.HasValue) Add("future-scheduled-delay","s",receipt.CommittedDue.Value-sample.Seconds,0,Math.Max(model.V("delayRise"),model.V("delayFall")),1e-15);
            }
            Component=component;
            CompleteRun=run.IsComplete;
            Witnesses=witnesses.AsReadOnly();
            OutsideCount=witnesses.Count(p=>p.Outside);
            GrayEndpointCount=gray;
            LargestActualStep=largestStep;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual dimensional general IC support witnesses / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; outside explicit comparison tolerances = "+OutsideCount+"; gray-band accepted endpoints = "+GrayEndpointCount);
            text.AppendLine("Largest actual accepted interval = "+N(LargestActualStep)+" s");
            foreach(var group in Witnesses.GroupBy(p=>p.Quantity,StringComparer.Ordinal))
            {
                var tightest=group.OrderBy(p=>p.NearestMargin).First();
                text.AppendLine(group.Key+" ["+tightest.Unit+"]: actual tightest value = "+N(tightest.Actual)+" at "+N(tightest.Seconds)+" s");
                text.AppendLine("  support ["+N(tightest.Minimum)+", "+N(tightest.Maximum)+"]; margin = "+N(tightest.NearestMargin)+"; explicit comparison tolerance = "+N(tightest.Tolerance)+"; outside points = "+group.Count(p=>p.Outside));
            }
            text.AppendLine("Support witnesses compare accepted represented values against the retained educational domain, not manufacturer absolute maximums, logic noise immunity, setup/hold proof or hidden-crossing coverage. Thermal/passive signs do not qualify real IC damage, ESD or switching behavior.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,quantity,unit,seconds,has_interval,actual,minimum,maximum,margin,tolerance,outside\n");
            foreach(var p in Witnesses) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),p.Quantity,p.Unit,N(p.Seconds),p.HasInterval?"true":"false",N(p.Actual),N(p.Minimum),N(p.Maximum),N(p.NearestMargin),N(p.Tolerance),p.Outside?"true":"false"}));
            return text.ToString();
        }
    }
}
