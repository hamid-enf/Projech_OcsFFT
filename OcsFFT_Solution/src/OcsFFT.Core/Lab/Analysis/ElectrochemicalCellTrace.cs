using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ElectrochemicalCellQuantity
    {
        TerminalVolts,ChargeFraction,FastVolts,SlowVolts,Kelvin,OpenCircuitVolts,ChemicalJoules,PolarizationJoules,
        TerminalAmps,DeliveredAmps,PinChargeAmps,InsulationAmps,HeatWatts,ClosureJoules,ChemicalDefectJoules
    }
    public sealed class ElectrochemicalCellTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal ElectrochemicalCellTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained cell trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class ElectrochemicalCellTrace
    {
        public string Component { get; }
        public ElectrochemicalCellQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<ElectrochemicalCellTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public ElectrochemicalCellTrace(PhysicalAssemblyRun run,string component,ElectrochemicalCellQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual named cell trace and retained window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)ElectrochemicalCellQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected current/work receipt needs a noninitial interval.");
            Unit=quantity switch {
                ElectrochemicalCellQuantity.TerminalVolts or ElectrochemicalCellQuantity.FastVolts or ElectrochemicalCellQuantity.SlowVolts or ElectrochemicalCellQuantity.OpenCircuitVolts=>"V",
                ElectrochemicalCellQuantity.Kelvin=>"K",ElectrochemicalCellQuantity.ChargeFraction=>"1",
                ElectrochemicalCellQuantity.ChemicalJoules or ElectrochemicalCellQuantity.PolarizationJoules or ElectrochemicalCellQuantity.ClosureJoules or ElectrochemicalCellQuantity.ChemicalDefectJoules=>"J",
                ElectrochemicalCellQuantity.HeatWatts=>"W",_=>"A"
            };
            var rows=new List<ElectrochemicalCellTracePoint>();
            double weighted=0,duration=0;
            for(int i=start;i<=end;i++)
            {
                var p=run.Samples[i];
                double State(string key) => p.State(run.Layout,part,key);
                double O(string key) => p.Observations[component+".electrochemical-cell."+key].Value;
                double fraction=State(ElectrochemicalCellModel.Charge),fast=State(ElectrochemicalCellModel.Fast),slow=State(ElectrochemicalCellModel.Slow);
                double value=quantity switch {
                    ElectrochemicalCellQuantity.TerminalVolts=>p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],
                    ElectrochemicalCellQuantity.ChargeFraction=>fraction,ElectrochemicalCellQuantity.FastVolts=>fast,ElectrochemicalCellQuantity.SlowVolts=>slow,
                    ElectrochemicalCellQuantity.Kelvin=>State(ElectrochemicalCellModel.Temperature),ElectrochemicalCellQuantity.OpenCircuitVolts=>m.OpenCircuitVolts(fraction),
                    ElectrochemicalCellQuantity.ChemicalJoules=>m.ChemicalEnergy(fraction),ElectrochemicalCellQuantity.PolarizationJoules=>m.PolarizationEnergy(fast,slow),
                    ElectrochemicalCellQuantity.TerminalAmps=>p.TerminalCurrents[component+":P"],ElectrochemicalCellQuantity.DeliveredAmps=>O("delivered-amps"),
                    ElectrochemicalCellQuantity.PinChargeAmps=>O("pin-charge-amps"),ElectrochemicalCellQuantity.InsulationAmps=>O("insulation-amps"),
                    ElectrochemicalCellQuantity.HeatWatts=>O("heat"),ElectrochemicalCellQuantity.ClosureJoules=>O("closure"),ElectrochemicalCellQuantity.ChemicalDefectJoules=>O("chemical-defect"),
                    _=>throw new ArgumentException("Unknown actual cell quantity.")
                };
                rows.Add(new ElectrochemicalCellTracePoint(i,p.Seconds,value));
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+"; includes initial inventory: "+IncludesInitialization+"\nMin / max / endpoint time mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nActual terminal voltage is not replaced with reversible OCV. Positive delivered electrochemical current discharges; positive terminal-entering current charges apart from explicit pin storage/leakage. Initial fields are inventory, not accepted current receipts. Straight plot segments are display only; no interpolation or nominal-voltage clipping is performed.";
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
