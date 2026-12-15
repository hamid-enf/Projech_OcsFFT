using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ElectrostaticQuantity
    {
        TerminalVolts,Position,Velocity,AbsorptionVolts,Kelvin,TerminalCharge,FieldJoules,KineticJoules,SpringJoules,GapMetres,CapacitanceFarads,EffectiveStiffness,
        TerminalAmps,MotionAmps,ClampedAmps,AbsorptionAmps,HeatWatts,LoadForce,LoadWatts,ClosureJoules
    }
    public sealed class ElectrostaticTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal ElectrostaticTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained electrostatic trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class ElectrostaticTrace
    {
        public string Component { get; }
        public ElectrostaticQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<ElectrostaticTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public ElectrostaticTrace(PhysicalAssemblyRun run,string component,ElectrostaticQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual named electrostatic trace and retained window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal transducer required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)ElectrostaticQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected interval receipt cannot be shown as an initial current.");
            Unit=quantity switch {
                ElectrostaticQuantity.TerminalVolts or ElectrostaticQuantity.AbsorptionVolts=>"V",ElectrostaticQuantity.Position=>"m",ElectrostaticQuantity.Velocity=>"m/s",
                ElectrostaticQuantity.GapMetres=>"m",ElectrostaticQuantity.CapacitanceFarads=>"F",ElectrostaticQuantity.EffectiveStiffness=>"N/m",
                ElectrostaticQuantity.Kelvin=>"K",ElectrostaticQuantity.TerminalCharge=>"C",ElectrostaticQuantity.LoadForce=>"N",
                ElectrostaticQuantity.FieldJoules or ElectrostaticQuantity.KineticJoules or ElectrostaticQuantity.SpringJoules or ElectrostaticQuantity.ClosureJoules=>"J",
                ElectrostaticQuantity.HeatWatts or ElectrostaticQuantity.LoadWatts=>"W",_=>"A"
            };
            var rows=new List<ElectrostaticTracePoint>();
            double weighted=0,duration=0;
            for(int i=start;i<=end;i++)
            {
                var p=run.Samples[i];
                double S(string key) => p.State(run.Layout,part,key);
                double O(string key) => p.Observations[component+".electrostatic."+key].Value;
                double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],x=S(ElectrostaticModel.Position),u=S(ElectrostaticModel.Velocity),a=S(ElectrostaticModel.Absorption);
                double value=quantity switch {
                    ElectrostaticQuantity.TerminalVolts=>v,ElectrostaticQuantity.Position=>x,ElectrostaticQuantity.Velocity=>u,ElectrostaticQuantity.AbsorptionVolts=>a,
                    ElectrostaticQuantity.Kelvin=>S(ElectrostaticModel.Temperature),ElectrostaticQuantity.TerminalCharge=>m.Charge(v,x),
                    ElectrostaticQuantity.FieldJoules=>m.FieldEnergy(v,a,x),ElectrostaticQuantity.KineticJoules=>m.KineticEnergy(u),ElectrostaticQuantity.SpringJoules=>m.SpringEnergy(x),
                    ElectrostaticQuantity.GapMetres=>m.Gap(x),ElectrostaticQuantity.CapacitanceFarads=>m.Capacitance(x),ElectrostaticQuantity.EffectiveStiffness=>m.EffectiveStiffness(v,x),
                    ElectrostaticQuantity.TerminalAmps=>p.TerminalCurrents[component+":P"],ElectrostaticQuantity.MotionAmps=>O("motion-amps"),ElectrostaticQuantity.ClampedAmps=>O("clamped-amps"),
                    ElectrostaticQuantity.AbsorptionAmps=>O("absorption-amps"),ElectrostaticQuantity.HeatWatts=>O("heat"),ElectrostaticQuantity.LoadForce=>O("load-force"),
                    ElectrostaticQuantity.LoadWatts=>O("load-force")*u,ElectrostaticQuantity.ClosureJoules=>O("closure"),_=>throw new ArgumentException("Unknown actual electrostatic quantity.")
                };
                rows.Add(new ElectrostaticTracePoint(i,p.Seconds,value));
                if(i>first)
                {
                    double dt=p.Seconds-run.Samples[i-1].Seconds;
                    weighted+=dt*value;
                    duration+=dt;
                }
            }
            Points=rows.AsReadOnly();
            IncludesInitialization=start==0;
            TimeMean=duration>0?weighted/duration:rows[0].Value;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+"; includes initial inventory: "+IncludesInitialization+"\nMin / max / time-weighted endpoint mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nMechanical displacement is the actual solved coordinate, never amplitude-normalized animation. Gap-dependent charge and force follow the same declared capacitor energy; at zero bias linear motion sensing vanishes. Initial fields are not current receipts. Straight plot segments are display only, not interpolation evidence, acoustic waveform or calibrated microscopic motion.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,value,unit\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",p.Index,N(p.Seconds),N(p.Value),Unit));
            return text.ToString();
        }
    }
}
