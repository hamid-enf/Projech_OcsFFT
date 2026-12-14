using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double Volts { get; }
        public double? Amps { get; }
        internal OpticalCouplerPinSnapshot(string pin,string node,double volts,double? amps)
        {
            Pin=pin;
            Node=node;
            Volts=volts;
            Amps=amps;
        }
    }
    public sealed class OpticalCouplerSnapshot
    {
        public string Component { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double LedKelvin { get; }
        public double DetectorKelvin { get; }
        public double OpticalJoules { get; }
        public bool HasInterval { get; }
        public IReadOnlyList<OpticalCouplerPinSnapshot> Pins { get; }
        public OpticalCouplerSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained optical endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.OpticalCoupler==null) throw new ArgumentException("Actual independent optical coupling required.");
            var point=run.Samples[index];
            Component=component;
            Index=index;
            Seconds=point.Seconds;
            HasInterval=point.HasIntervalReceipt;
            LedKelvin=point.State(run.Layout,part,OpticalCouplerModel.LedKelvin);
            DetectorKelvin=point.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin);
            OpticalJoules=point.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            Pins=Array.AsReadOnly(OpticalCouplerModel.Pins.Select(pin=>new OpticalCouplerPinSnapshot(pin,part.Node(pin),point.NodeVolts[part.Node(pin)],
                point.HasIntervalReceipt?point.TerminalCurrents[component+":"+pin]:(double?)null)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" retained actual optical endpoint #"+Index+"\n");
            text.AppendLine("Time "+N(Seconds)+" s; actual preceding interval receipt "+HasInterval+"; LED/detector temperatures "+N(LedKelvin)+" / "+N(DetectorKelvin)+" K; optical inventory "+N(OpticalJoules)+" J");
            foreach(var p in Pins)
                text.AppendLine(p.Pin+" -> "+p.Node+" | absolute "+N(p.Volts)+" V | signed current into enclosure "+(p.Amps.HasValue?N(p.Amps.Value)+" A":"NotAvailable: initialization"));
            text.AppendLine("K and E are independent actual circuit nodes, not automatically shorted returns. All four absolute-gauge terminal works are needed for enclosure balance when cross-barrier leakage/displacement exists. At index zero field/optical/temperature values are explicit initial assumptions, not a solved powered operating point. Die colors and optical dots are explanatory display mappings, not measured radiation or CAD.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("endpoint,seconds,pin,node,absolute_V,current_into_A,has_interval_receipt\n");
            foreach(var p in Pins)
                text.AppendLine(string.Join(",",Index,N(Seconds),Q(p.Pin),Q(p.Node),N(p.Volts),p.Amps.HasValue?N(p.Amps.Value):"",HasInterval?"1":"0"));
            return text.ToString();
        }
    }
}
