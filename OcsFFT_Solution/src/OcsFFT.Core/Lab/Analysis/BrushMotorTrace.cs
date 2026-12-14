using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BrushMotorQuantity
    {
        ArmatureVoltage,ArmatureCurrent,ShaftSpeed,UnwrappedAngle,Temperature,BackEmf,ElectromagneticTorque,
        ElectricalPower,ExternalShaftPower,MagneticEnergy,KineticEnergy,SpringEnergy,MotorHeat,LoadFrictionHeat
    }
    public sealed class BrushMotorTracePoint
    {
        public int SampleIndex { get; }
        public double Seconds { get; }
        public double Value { get; }
        public bool HasInterval { get; }
        internal BrushMotorTracePoint(int index,double seconds,double value,bool receipt)
        {
            SampleIndex=index;
            Seconds=seconds;
            Value=value;
            HasInterval=receipt;
        }
    }
    public sealed class BrushMotorTrace
    {
        public string Component { get; }
        public BrushMotorQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<BrushMotorTracePoint> Points { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double Integral { get; }
        public double CoveredSeconds { get; }
        public BrushMotorTrace(PhysicalAssemblyRun run,string component,BrushMotorQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual retained motor quantity/window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual retained motor required.");
            Unit=quantity switch {
                BrushMotorQuantity.ArmatureVoltage or BrushMotorQuantity.BackEmf=>"V",
                BrushMotorQuantity.ArmatureCurrent=>"A",
                BrushMotorQuantity.ShaftSpeed=>"rad/s",
                BrushMotorQuantity.UnwrappedAngle=>"rad",
                BrushMotorQuantity.Temperature=>"K",
                BrushMotorQuantity.ElectromagneticTorque=>"N*m",
                BrushMotorQuantity.MagneticEnergy or BrushMotorQuantity.KineticEnergy or BrushMotorQuantity.SpringEnergy=>"J",
                _=>"W"
            };
            Component=component;
            Quantity=quantity;
            var rows=new List<BrushMotorTracePoint>();
            double integral=0,square=0,seconds=0;
            bool needsReceipt=quantity==BrushMotorQuantity.ElectricalPower||quantity==BrushMotorQuantity.ExternalShaftPower||quantity==BrushMotorQuantity.MotorHeat||quantity==BrushMotorQuantity.LoadFrictionHeat;
            for(int index=first;index<=end;index++)
            {
                var sample=run.Samples[index];
                if(needsReceipt&&!sample.HasIntervalReceipt) continue;
                double current=sample.State(run.Layout,part,BrushMotorModel.Current),speed=sample.State(run.Layout,part,BrushMotorModel.Speed);
                double angle=sample.State(run.Layout,part,BrushMotorModel.Angle),kelvin=sample.State(run.Layout,part,BrushMotorModel.Temperature);
                double voltage=sample.NodeVolts[part.Node("M+")]-sample.NodeVolts[part.Node("M-")];
                double midpoint=index==0?0:(sample.Seconds+run.Samples[index-1].Seconds)*.5;
                double value=quantity switch {
                    BrushMotorQuantity.ArmatureVoltage=>voltage,
                    BrushMotorQuantity.ArmatureCurrent=>current,
                    BrushMotorQuantity.ShaftSpeed=>speed,
                    BrushMotorQuantity.UnwrappedAngle=>angle,
                    BrushMotorQuantity.Temperature=>kelvin,
                    BrushMotorQuantity.BackEmf=>m.V("constant")*speed,
                    BrushMotorQuantity.ElectromagneticTorque=>m.V("constant")*current,
                    BrushMotorQuantity.ElectricalPower=>voltage*sample.TerminalCurrents[component+":M+"],
                    BrushMotorQuantity.ExternalShaftPower=>part.Drive.At(midpoint)*speed,
                    BrushMotorQuantity.MagneticEnergy=>.5*m.V("inductance")*current*current,
                    BrushMotorQuantity.KineticEnergy=>.5*m.Inertia*speed*speed,
                    BrushMotorQuantity.SpringEnergy=>m.Load.Potential(angle),
                    BrushMotorQuantity.MotorHeat=>m.Resistance(kelvin)*current*current+m.BrushVoltage(current)*current+m.MotorDrag(speed)*speed,
                    BrushMotorQuantity.LoadFrictionHeat=>m.Load.Drag(speed)*speed,
                    _=>throw new ArgumentException("No fabricated trace quantity.")
                };
                rows.Add(new BrushMotorTracePoint(index,sample.Seconds,value,sample.HasIntervalReceipt));
                if(index>first)
                {
                    double dt=sample.Seconds-run.Samples[index-1].Seconds;
                    integral+=dt*value;
                    square+=dt*value*value;
                    seconds+=dt;
                }
            }
            if(rows.Count==0||seconds<=0) throw new ArgumentException("Selected motor trace has no represented interval exposure.");
            Points=rows.AsReadOnly();
            Minimum=rows.Min(p=>p.Value);
            Maximum=rows.Max(p=>p.Value);
            Integral=integral;
            CoveredSeconds=seconds;
            Mean=integral/seconds;
            Rms=Math.Sqrt(Math.Max(0,square/seconds));
        }
        public BrushMotorTracePoint Nearest(double seconds)
        {
            if(!double.IsFinite(seconds)) throw new ArgumentException("Finite actual time selection required.");
            int low=0,high=Points.Count-1;
            while(low<high)
            {
                int middle=low+(high-low)/2;
                if(Points[middle].Seconds<seconds) low=middle+1;
                else high=middle;
            }
            if(low>0&&Math.Abs(Points[low-1].Seconds-seconds)<Math.Abs(Points[low].Seconds-seconds)) low--;
            return Points[low];
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" / "+Quantity+": minimum "+N(Minimum)+", maximum "+N(Maximum)+", mean "+N(Mean)+", RMS "+N(Rms)+" "+Unit+
                "; right-held integral "+N(Integral)+" "+Unit+"*s over "+N(CoveredSeconds)+" s. These are actual retained endpoint states or accepted-interval receipts, not interpolation. Initial field/current/position/temperature are explicit assumptions; initial power/heat receipts are omitted. Integrals of a state or energy are not themselves work or available energy. Speed/angle retain sign and unwrapped orientation; no nominal RPM or forced target is substituted.";
        }
        public string Csv()
        {
            var text=new StringBuilder("component,quantity,unit,sample_index,seconds,value,has_interval_receipt\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),Quantity.ToString(),InstrumentationComplexSystem.Quote(Unit),p.SampleIndex,
                    p.Seconds.ToString("G17",CultureInfo.InvariantCulture),p.Value.ToString("G17",CultureInfo.InvariantCulture),p.HasInterval?"true":"false"));
            return text.ToString();
        }
    }
}
