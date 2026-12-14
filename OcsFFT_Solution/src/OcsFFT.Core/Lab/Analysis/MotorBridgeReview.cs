using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorBridgeWitness
    {
        public double Start { get; }
        public double End { get; }
        public bool UpperLeft { get; }
        public bool LowerLeft { get; }
        public bool UpperRight { get; }
        public bool LowerRight { get; }
        public bool LeftBothOn => UpperLeft&&LowerLeft;
        public bool RightBothOn => UpperRight&&LowerRight;
        public bool AllOff => !UpperLeft&&!LowerLeft&&!UpperRight&&!LowerRight;
        public double IntoBusSource { get; }
        public double BusVolts { get; }
        public double MotorAmps { get; }
        public double RecirculationAmps { get; }
        internal MotorBridgeWitness(PhysicalAssemblyRun run,int index,AssemblyComponent motor,AssemblyComponent bus,
            AssemblyComponent ul,AssemblyComponent ll,AssemblyComponent ur,AssemblyComponent lr,IReadOnlyList<AssemblyComponent> rectifiers)
        {
            var sample=run.Samples[index];
            var prior=run.Samples[index-1];
            bool On(AssemblyComponent part)
            {
                var m=part.Analog.GeneralIc;
                double supply=sample.NodeVolts[part.Node("VDD")]-sample.NodeVolts[part.Node("VSS")];
                return GeneralIcHybrid.Enabled(prior.NextMemory,part.Id)&&supply>=m.V("minimumSupply")&&(GeneralIcHybrid.DrivenWord(prior.NextMemory,part.Id)&1)!=0;
            }
            Start=prior.Seconds;
            End=sample.Seconds;
            UpperLeft=On(ul);
            LowerLeft=On(ll);
            UpperRight=On(ur);
            LowerRight=On(lr);
            IntoBusSource=sample.TerminalCurrents[bus.Id+":P"];
            BusVolts=sample.NodeVolts[bus.Node("P")]-sample.NodeVolts[bus.Node("N")];
            MotorAmps=sample.TerminalCurrents[motor.Id+":M+"];
            RecirculationAmps=rectifiers.Sum(p=>Math.Max(0,sample.TerminalCurrents[p.Id+":A"]));
        }
    }
    public sealed class MotorBridgeReview
    {
        public IReadOnlyList<MotorBridgeWitness> Points { get; }
        public double LeftBothOnSeconds { get; }
        public double RightBothOnSeconds { get; }
        public double AllOffSeconds { get; }
        public double BusAbsorptionSeconds { get; }
        public double MaximumRecirculationAmps { get; }
        public MotorBridgeReview(PhysicalAssemblyRun run,string motorId,string sourceId,string upperLeft,string lowerLeft,string upperRight,string lowerRight)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained four-path motor bridge required.");
            AssemblyComponent Part(string id) => run.Document.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Actual bridge identity required: "+id);
            var motor=Part(motorId);
            var source=Part(sourceId);
            if(motor.Analog?.Motor==null||source.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Actual motor and finite bus driver required.");
            var ul=Part(upperLeft);
            var ll=Part(lowerLeft);
            var ur=Part(upperRight);
            var lr=Part(lowerRight);
            var switches=new[] {ul,ll,ur,lr};
            if(switches.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=4||switches.Any(p=>p.Analog?.GeneralIc?.Function!=GeneralIcFunction.FloatingPowerSwitch))
                throw new ArgumentException("Four distinct actual bilateral power switches required.");
            string positive=source.Node("P"),negative=source.Node("N"),left=motor.Node("M+"),right=motor.Node("M-");
            if(ul.Node("P")!=positive||ul.Node("N")!=left||ll.Node("P")!=left||ll.Node("N")!=negative||
                ur.Node("P")!=positive||ur.Node("N")!=right||lr.Node("P")!=right||lr.Node("N")!=negative)
                throw new ArgumentException("Selected paths do not span the actual bus/motor four-leg bridge; no shoot-through topology is guessed from names.");
            var rectifiers=run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.PiecewisePowerRectifier&&
                ((p.Node("A")==left||p.Node("A")==right)&&p.Node("K")==positive||p.Node("A")==negative&&(p.Node("K")==left||p.Node("K")==right))).ToArray();
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new MotorBridgeWitness(run,i,motor,source,ul,ll,ur,lr,rectifiers)).ToArray();
            Points=Array.AsReadOnly(rows);
            LeftBothOnSeconds=rows.Where(p=>p.LeftBothOn).Sum(p=>p.End-p.Start);
            RightBothOnSeconds=rows.Where(p=>p.RightBothOn).Sum(p=>p.End-p.Start);
            AllOffSeconds=rows.Where(p=>p.AllOff).Sum(p=>p.End-p.Start);
            BusAbsorptionSeconds=rows.Where(p=>p.BusVolts*p.IntoBusSource>0).Sum(p=>p.End-p.Start);
            MaximumRecirculationAmps=rows.Max(p=>p.RecirculationAmps);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual selected four-path motor bridge\nLeft/right same-leg active path overlap = "+N(LeftBothOnSeconds)+" / "+N(RightBothOnSeconds)+
                " s; all four active paths off = "+N(AllOffSeconds)+" s; actual bus-source terminal absorption = "+N(BusAbsorptionSeconds)+
                " s; maximum summed positive actual selected recirculation-rectifier current = "+N(MaximumRecirculationAmps)+
                " A. Interval-used memory and actual supply determine active states; next committed bits are not substituted. Same-leg overlap identifies a direct finite bridge path, not certified destructive current or hardware shoot-through safety. Off paths retain leakage; recirculation depends on actual terminal voltage and separate rectifiers. Gate command dead time alone is not measured switch dead time, and zero accepted overlap does not exclude hidden switching physics. Source absorption is a mathematical finite-source receipt, not a bench hardware sink guarantee.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,upper_left,lower_left,upper_right,lower_right,left_both_on,right_both_on,all_off,bus_V,into_bus_source_A,motor_A,sum_positive_recirculation_A\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.UpperLeft?1:0,p.LowerLeft?1:0,p.UpperRight?1:0,p.LowerRight?1:0,p.LeftBothOn?1:0,p.RightBothOn?1:0,p.AllOff?1:0,N(p.BusVolts),N(p.IntoBusSource),N(p.MotorAmps),N(p.RecirculationAmps)));
            return text.ToString();
        }
    }
}
