using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpSupportReview
    {
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public double MaximumStepPerPeriod { get; }
        public double MaximumStepPerGap { get; }
        public double MaximumThermalStepRatio { get; }
        public ChargePumpSupportReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained pump trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual autonomous pump construction required.");
            var rows=new List<DielectricDomainWitness>();
            double periodRatio=0,gapRatio=0,thermalRatio=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                void Add(string key,string unit,double actual,double low,double high,double tolerance=1e-8)
                    => rows.Add(new DielectricDomainWitness(component+"."+key,unit,point.Seconds,point.HasIntervalReceipt,actual,low,high,tolerance));
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double kelvin=point.State(run.Layout,part,ChargePumpModel.Temperature);
                Add("supply","V",V("VDD"),0,model.V("maximumSupply"));
                Add("temperature","K",kelvin,model.V("minimumKelvin"),model.V("maximumKelvin"));
                foreach(string pin in ChargePumpModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                    Add("pin."+pin,"V",V(pin),-model.V("terminalMagnitude"),model.V("terminalMagnitude"));
                foreach(var path in model.Paths)
                    Add("path."+path.Id,"V",V(path.From)-V(path.To),-model.V("maximumPathVolts"),model.V("maximumPathVolts"));
                if(index==0) continue;
                double dt=point.Seconds-run.Samples[index-1].Seconds;
                Add("accepted-step","s",dt,0,model.V("maximumStep"),1e-14);
                foreach(string pin in ChargePumpModel.Pins)
                    Add("current."+pin,"A",point.TerminalCurrents[component+":"+pin],-model.V("maximumPinAmps"),model.V("maximumPinAmps"));
                double midpoint=(point.Seconds+run.Samples[index-1].Seconds)*.5;
                Add("ambient","K",part.Environment.At(midpoint),model.V("minimumKelvin"),model.V("maximumKelvin"));
                periodRatio=Math.Max(periodRatio,dt/model.Period);
                gapRatio=Math.Max(gapRatio,dt/model.V("gapSeconds"));
                thermalRatio=Math.Max(thermalRatio,dt*model.V("ambientConductance")/model.V("thermalCapacity"));
            }
            Witnesses=rows.AsReadOnly();
            OutsideCount=rows.Count(p=>p.Outside);
            MaximumStepPerPeriod=periodRatio;
            MaximumStepPerGap=gapRatio;
            MaximumThermalStepRatio=thermalRatio;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual autonomous pump supported-domain witnesses\n");
            text.AppendLine(Witnesses.Count+" witnesses; outside support "+OutsideCount);
            text.AppendLine("Maximum dt/oscillator period "+N(MaximumStepPerPeriod)+"; dt/gap "+N(MaximumStepPerGap)+"; dt/(Cthermal/Gambient) "+N(MaximumThermalStepRatio));
            foreach(var p in Witnesses.Where(p=>p.Outside))
                text.AppendLine(p.Quantity+" at "+N(p.Seconds)+" s = "+N(p.Actual)+" "+p.Unit+" outside ["+N(p.Minimum)+", "+N(p.Maximum)+"]");
            text.AppendLine("Support limits are educational law boundaries, NOT manufacturer continuous/peak/absolute ratings or safety margins. Current support never silently becomes a limiter. Time ratios do not bound all flying-capacitor/ESR/source/leakage or coupled thermal dynamics. Startup/UVLO/EN/thermal crossings are endpoint sampled; no exact analog crossing or unrepresented glitch immunity is claimed. Initial voltage/thermal states are explicit assumptions and do not have current receipts.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,seconds,has_receipt,actual,minimum,maximum,outside\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Quantity),InstrumentationComplexSystem.Quote(p.Unit),N(p.Seconds),p.HasInterval?"true":"false",N(p.Actual),N(p.Minimum),N(p.Maximum),p.Outside?"true":"false"));
            return text.ToString();
        }
    }
}
