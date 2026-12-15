using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PhotovoltaicQuantity
    {
        TerminalVolts,JunctionVolts,Kelvin,KneeVolts,JunctionCharge,CarrierCharge,CarrierEnergy,
        TerminalAmps,LeadAmps,JunctionAmps,AvalancheAmps,ForwardAmps,ChargeAmps,HeatWatts,FieldJoules,ClosureJoules,Irradiance,AbsorbedWatts,CollectedAmps,RecombinedAmps,RadiationWatts
    }
    public sealed class PhotovoltaicTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal PhotovoltaicTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained photovoltaic trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class PhotovoltaicTrace
    {
        public string Component { get; }
        public PhotovoltaicQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<PhotovoltaicTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public PhotovoltaicTrace(PhysicalAssemblyRun run,string component,PhotovoltaicQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual photovoltaic trace and retained window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent finite-carrier illuminated junction required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)PhotovoltaicQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected receipt quantity needs noninitial accepted interval.");
            Unit=quantity switch {
                PhotovoltaicQuantity.TerminalVolts or PhotovoltaicQuantity.JunctionVolts or PhotovoltaicQuantity.KneeVolts=>"V",
                PhotovoltaicQuantity.Kelvin=>"K",PhotovoltaicQuantity.JunctionCharge or PhotovoltaicQuantity.CarrierCharge=>"C",
                PhotovoltaicQuantity.CarrierEnergy=>"J",PhotovoltaicQuantity.Irradiance=>"W/m2",
                PhotovoltaicQuantity.HeatWatts or PhotovoltaicQuantity.AbsorbedWatts or PhotovoltaicQuantity.RadiationWatts=>"W",PhotovoltaicQuantity.FieldJoules or PhotovoltaicQuantity.ClosureJoules=>"J",_=>"A"
            };
            var rows=new List<PhotovoltaicTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var p=run.Samples[index];
                double j=p.State(run.Layout,part,PhotovoltaicModel.Junction),t=p.State(run.Layout,part,PhotovoltaicModel.Temperature);
                double O(string name) => p.Observations[component+".photovoltaic."+name].Value;
                double value=quantity switch {
                    PhotovoltaicQuantity.TerminalVolts=>p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],
                    PhotovoltaicQuantity.JunctionVolts=>j,PhotovoltaicQuantity.Kelvin=>t,
                    PhotovoltaicQuantity.KneeVolts=>m.Knee(t),PhotovoltaicQuantity.JunctionCharge=>m.Charge(j),
                    PhotovoltaicQuantity.CarrierCharge=>p.State(run.Layout,part,PhotovoltaicModel.Carrier),
                    PhotovoltaicQuantity.CarrierEnergy=>m.CarrierEnergy(p.State(run.Layout,part,PhotovoltaicModel.Carrier)),
                    PhotovoltaicQuantity.Irradiance=>O("irradiance"),PhotovoltaicQuantity.AbsorbedWatts=>O("absorbed"),
                    PhotovoltaicQuantity.CollectedAmps=>O("collected-amps"),PhotovoltaicQuantity.RecombinedAmps=>O("recombined-amps"),
                    PhotovoltaicQuantity.RadiationWatts=>O("radiation"),
                    PhotovoltaicQuantity.TerminalAmps=>p.TerminalCurrents[component+":P"],
                    PhotovoltaicQuantity.LeadAmps=>O("lead-amps"),PhotovoltaicQuantity.JunctionAmps=>O("junction-amps"),
                    PhotovoltaicQuantity.AvalancheAmps=>O("avalanche-amps"),PhotovoltaicQuantity.ForwardAmps=>O("forward-amps"),
                    PhotovoltaicQuantity.ChargeAmps=>O("charge-amps"),PhotovoltaicQuantity.HeatWatts=>O("heat"),
                    PhotovoltaicQuantity.FieldJoules=>O("field-energy"),PhotovoltaicQuantity.ClosureJoules=>O("closure"),
                    _=>throw new ArgumentException("Unknown actual photovoltaic trace.")
                };
                rows.Add(new PhotovoltaicTracePoint(index,p.Seconds,value));
                if(index>first)
                {
                    double dt=p.Seconds-run.Samples[index-1].Seconds;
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+", includes initialization "+IncludesInitialization+"\nMinimum / maximum / endpoint time mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nInitial junction and excess-carrier charge are distinct declared inventories and are not a current receipt. The actual terminal, junction and thermal knee voltages remain distinct. No interpolation, ideal clipping, filtered extrema or nominal reference substitution is performed.";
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
