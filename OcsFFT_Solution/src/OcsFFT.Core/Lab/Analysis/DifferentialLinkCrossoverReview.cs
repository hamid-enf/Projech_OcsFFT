using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkRailSplit
    {
        public string BusPin { get; }
        public double HighSiemens { get; }
        public double LowSiemens { get; }
        public double TheveninVolts { get; }
        public double ActualBusVolts { get; }
        public double CirculatingHeat { get; }
        public double DisplacementFromTheveninHeat { get; }
        public double ActualRailHeat { get; }
        public double Closure => ActualRailHeat-CirculatingHeat-DisplacementFromTheveninHeat;
        internal DifferentialLinkRailSplit(string pin,double supply,double high,double low,double bus)
        {
            if(!double.IsFinite(supply)||!double.IsFinite(high)||!double.IsFinite(low)||!double.IsFinite(bus)||high<=0||low<=0) throw new ArgumentException("Finite positive rail conductances required.");
            BusPin=pin;
            HighSiemens=high;
            LowSiemens=low;
            ActualBusVolts=bus;
            double total=high+low;
            TheveninVolts=supply*high/total;
            CirculatingHeat=supply*supply*high*low/total;
            DisplacementFromTheveninHeat=total*(bus-TheveninVolts)*(bus-TheveninVolts);
            ActualRailHeat=high*(supply-bus)*(supply-bus)+low*bus*bus;
        }
    }
    public sealed class DifferentialLinkCrossoverInterval
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public bool DriverEnabled { get; }
        public double Weight { get; }
        public IReadOnlyList<DifferentialLinkRailSplit> Rails { get; }
        public double CirculatingWork => Step*Rails.Sum(p=>p.CirculatingHeat);
        public double BusDisplacementWork => Step*Rails.Sum(p=>p.DisplacementFromTheveninHeat);
        public double ActualRailWork => Step*Rails.Sum(p=>p.ActualRailHeat);
        public DifferentialLinkCrossoverInterval(PhysicalAssemblyRun run,string component,int index)
        {
            var receipt=new DifferentialLinkInterval(run,component,index);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var sample=run.Samples[index];
            double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
            DifferentialLinkPathReceipt Path(string name) => receipt.Paths.Single(p=>p.Name==name);
            Start=receipt.Start;
            End=receipt.End;
            DriverEnabled=receipt.DriverEnabled;
            Weight=receipt.Weight;
            Rails=Array.AsReadOnly(new[] {
                new DifferentialLinkRailSplit("A",V("VDD"),Path("driver.a-high").Siemens,Path("driver.a-low").Siemens,V("A")),
                new DifferentialLinkRailSplit("B",V("VDD"),Path("driver.b-high").Siemens,Path("driver.b-low").Siemens,V("B"))
            });
        }
    }
    public sealed class DifferentialLinkCrossoverReview
    {
        public IReadOnlyList<DifferentialLinkCrossoverInterval> Intervals { get; }
        public double CirculatingWork => Intervals.Sum(p=>p.CirculatingWork);
        public double BusDisplacementWork => Intervals.Sum(p=>p.BusDisplacementWork);
        public double ActualRailWork => Intervals.Sum(p=>p.ActualRailWork);
        public double Closure => ActualRailWork-CirculatingWork-BusDisplacementWork;
        public DifferentialLinkCrossoverReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty driver rail-path work window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new DifferentialLinkCrossoverInterval(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite complementary driver rail heat: exact algebraic split\n");
            text.AppendLine("Actual A/B four-rail-path heat work "+N(ActualRailWork)+" J = rail-divider circulating term "+N(CirculatingWork)+" J + squared bus displacement from Thevenin term "+N(BusDisplacementWork)+" J");
            text.AppendLine("Integrated split closure "+N(Closure)+" J; maximum pointwise split residual "+N(Intervals.Max(p=>p.Rails.Max(r=>Math.Abs(r.Closure))))+" W");
            text.AppendLine("Identity per bus pin: gh*(VDD-v)^2 + gl*v^2 = VDD^2*gh*gl/(gh+gl) + (gh+gl)*(v-VDD*gh/(gh+gl))^2. Both positive terms include actual off leakage; no zero-ohm limit or ideal bus target is inserted.");
            text.AppendLine("The divider term rises during conduction-weight crossover. The displacement term can arise from normal termination, cable charging, bias or another driver. It is NOT identified as collision-only heat or a causal loss decomposition. The Thevenin voltage is an algebraic reference of the current rail conductances, never a forced bus voltage. Receiver, leakage, bias and pin-field work outside the four driver paths are deliberately excluded.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,driver_enabled,weight,bus_pin,high_S,low_S,thevenin_V,actual_bus_V,circulating_W,bus_displacement_W,actual_rail_W,split_closure_W\n");
            foreach(var p in Intervals)
                foreach(var rail in p.Rails)
                    text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.DriverEnabled?"1":"0",N(p.Weight),rail.BusPin,N(rail.HighSiemens),N(rail.LowSiemens),N(rail.TheveninVolts),N(rail.ActualBusVolts),N(rail.CirculatingHeat),N(rail.DisplacementFromTheveninHeat),N(rail.ActualRailHeat),N(rail.Closure)));
            return text.ToString();
        }
    }
}
