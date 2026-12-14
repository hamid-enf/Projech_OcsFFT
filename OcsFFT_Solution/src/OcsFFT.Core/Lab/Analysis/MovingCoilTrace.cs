using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum MovingCoilQuantity
    {
        TerminalVolts,BranchAmps,Position,Velocity,Kelvin,Factor,BackEmf,VolumeVelocity,Pressure,
        TerminalAmps,Force,SpringForce,JouleWatts,SuspensionWatts,AcousticWatts,FieldJoules,KineticJoules,PotentialJoules,ClosureJoules
    }
    public sealed class MovingCoilTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal MovingCoilTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class MovingCoilTrace
    {
        public string Component { get; }
        public MovingCoilQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<MovingCoilTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public MovingCoilTrace(PhysicalAssemblyRun run,string component,MovingCoilQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual trace and retained window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)MovingCoilQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected quantity needs a noninitial receipt.");
            Unit=quantity switch {
                MovingCoilQuantity.TerminalVolts or MovingCoilQuantity.BackEmf=>"V",
                MovingCoilQuantity.TerminalAmps or MovingCoilQuantity.BranchAmps=>"A",
                MovingCoilQuantity.Position=>"m",MovingCoilQuantity.Velocity=>"m/s",MovingCoilQuantity.Kelvin=>"K",
                MovingCoilQuantity.Pressure=>"Pa",MovingCoilQuantity.Factor=>"N/A",MovingCoilQuantity.VolumeVelocity=>"m3/s",
                MovingCoilQuantity.Force or MovingCoilQuantity.SpringForce=>"N",
                MovingCoilQuantity.FieldJoules or MovingCoilQuantity.KineticJoules or MovingCoilQuantity.PotentialJoules or MovingCoilQuantity.ClosureJoules=>"J",
                _=>"W"
            };
            var rows=new List<MovingCoilTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var point=run.Samples[index];
                double x=point.State(run.Layout,part,MovingCoilModel.Position),u=point.State(run.Layout,part,MovingCoilModel.Velocity);
                double O(string name) => point.Observations[component+".moving-coil."+name].Value;
                double value=quantity switch {
                    MovingCoilQuantity.TerminalVolts=>point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")],
                    MovingCoilQuantity.BranchAmps=>point.State(run.Layout,part,MovingCoilModel.Current),
                    MovingCoilQuantity.Pressure=>point.State(run.Layout,part,MovingCoilModel.Pressure),
                    MovingCoilQuantity.Position=>x,MovingCoilQuantity.Velocity=>u,
                    MovingCoilQuantity.Kelvin=>point.State(run.Layout,part,MovingCoilModel.Temperature),
                    MovingCoilQuantity.Factor=>m.Factor(x),MovingCoilQuantity.BackEmf=>m.Factor(x)*u,
                    MovingCoilQuantity.VolumeVelocity=>m.V("pistonArea")*u,
                    MovingCoilQuantity.TerminalAmps=>point.TerminalCurrents[component+":P"],
                    MovingCoilQuantity.Force=>O("force"),MovingCoilQuantity.SpringForce=>O("spring-force"),
                    MovingCoilQuantity.JouleWatts=>O("joule-heat"),MovingCoilQuantity.SuspensionWatts=>O("suspension-heat"),
                    MovingCoilQuantity.AcousticWatts=>O("acoustic-power"),MovingCoilQuantity.FieldJoules=>O("field-energy"),
                    MovingCoilQuantity.KineticJoules=>O("kinetic-energy"),MovingCoilQuantity.PotentialJoules=>O("potential-energy"),
                    MovingCoilQuantity.ClosureJoules=>O("closure"),_=>throw new ArgumentException("Unknown trace quantity.")
                };
                rows.Add(new MovingCoilTracePoint(index,point.Seconds,value));
                if(index>first)
                {
                    double dt=point.Seconds-run.Samples[index-1].Seconds;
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+", includes initialization "+IncludesInitialization+"\nMinimum / maximum / endpoint-quadrature mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nNo interpolation or filtered extrema are invented. Initial state coordinates are inventory and have no current/work receipt. Volume velocity is declared piston area times actual cone velocity, not measured pressure or calibrated SPL.";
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
