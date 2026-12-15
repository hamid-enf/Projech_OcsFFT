using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PiezoelectricQuantity
    {
        TerminalVolts,Position,Velocity,AbsorptionVolts,Kelvin,TerminalCharge,FieldJoules,KineticJoules,SpringJoules,
        TerminalAmps,MotionAmps,ClampedAmps,AbsorptionAmps,HeatWatts,LoadForce,LoadWatts,ClosureJoules
    }
    public sealed class PiezoelectricTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal PiezoelectricTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained piezoelectric trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class PiezoelectricTrace
    {
        public string Component { get; }
        public PiezoelectricQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<PiezoelectricTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public PiezoelectricTrace(PhysicalAssemblyRun run,string component,PiezoelectricQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual named piezoelectric trace and retained window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Piezoelectric??throw new ArgumentException("Independent reciprocal transducer required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)PiezoelectricQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected interval receipt cannot be shown as an initial current.");
            Unit=quantity switch {
                PiezoelectricQuantity.TerminalVolts or PiezoelectricQuantity.AbsorptionVolts=>"V",PiezoelectricQuantity.Position=>"m",PiezoelectricQuantity.Velocity=>"m/s",
                PiezoelectricQuantity.Kelvin=>"K",PiezoelectricQuantity.TerminalCharge=>"C",PiezoelectricQuantity.LoadForce=>"N",
                PiezoelectricQuantity.FieldJoules or PiezoelectricQuantity.KineticJoules or PiezoelectricQuantity.SpringJoules or PiezoelectricQuantity.ClosureJoules=>"J",
                PiezoelectricQuantity.HeatWatts or PiezoelectricQuantity.LoadWatts=>"W",_=>"A"
            };
            var rows=new List<PiezoelectricTracePoint>();
            double weighted=0,duration=0;
            for(int i=start;i<=end;i++)
            {
                var p=run.Samples[i];
                double S(string key) => p.State(run.Layout,part,key);
                double O(string key) => p.Observations[component+".piezoelectric."+key].Value;
                double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],x=S(PiezoelectricModel.Position),u=S(PiezoelectricModel.Velocity),a=S(PiezoelectricModel.Absorption);
                double value=quantity switch {
                    PiezoelectricQuantity.TerminalVolts=>v,PiezoelectricQuantity.Position=>x,PiezoelectricQuantity.Velocity=>u,PiezoelectricQuantity.AbsorptionVolts=>a,
                    PiezoelectricQuantity.Kelvin=>S(PiezoelectricModel.Temperature),PiezoelectricQuantity.TerminalCharge=>m.Charge(v,x),
                    PiezoelectricQuantity.FieldJoules=>m.FieldEnergy(v,a),PiezoelectricQuantity.KineticJoules=>m.KineticEnergy(u),PiezoelectricQuantity.SpringJoules=>m.SpringEnergy(x),
                    PiezoelectricQuantity.TerminalAmps=>p.TerminalCurrents[component+":P"],PiezoelectricQuantity.MotionAmps=>O("motion-amps"),PiezoelectricQuantity.ClampedAmps=>O("clamped-amps"),
                    PiezoelectricQuantity.AbsorptionAmps=>O("absorption-amps"),PiezoelectricQuantity.HeatWatts=>O("heat"),PiezoelectricQuantity.LoadForce=>O("load-force"),
                    PiezoelectricQuantity.LoadWatts=>O("load-force")*u,PiezoelectricQuantity.ClosureJoules=>O("closure"),_=>throw new ArgumentException("Unknown actual piezo quantity.")
                };
                rows.Add(new PiezoelectricTracePoint(i,p.Seconds,value));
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+"; includes initial inventory: "+IncludesInitialization+"\nMin / max / time-weighted endpoint mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nMechanical displacement is the actual solved coordinate, never amplitude-normalized animation. Motion-induced charge and finite external electrical loading are reciprocal. Initial fields are not current receipts. Straight plot segments are display only, not interpolation evidence, acoustic waveform or calibrated microscopic motion.";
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
