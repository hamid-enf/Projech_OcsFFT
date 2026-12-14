using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpPortWitness
    {
        public string Pin { get; }
        public string Node { get; }
        public double SignedIntoCharge { get; internal set; }
        public double AbsoluteIntoCharge { get; internal set; }
        public double PositiveIntoCharge { get; internal set; }
        public double NegativeIntoChargeMagnitude { get; internal set; }
        public double SignedRelativeInputWork { get; internal set; }
        public double AbsorbedRelativeWork { get; internal set; }
        public double ExportedRelativeWork { get; internal set; }
        public double RmsCurrent { get; internal set; }
        public double MinimumRelativeVolts { get; internal set; }=double.PositiveInfinity;
        public double MaximumRelativeVolts { get; internal set; }=double.NegativeInfinity;
        internal PumpPortWitness(string pin,string node)
        {
            Pin=pin;
            Node=node;
        }
    }
    public sealed class ChargePumpPortReview
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public IReadOnlyList<PumpPortWitness> Pins { get; }
        public double MaximumCurrentSum { get; }
        public double SignedChargeSum { get; }
        public double RelativeWorkSum { get; }
        public double AbsoluteNodeWorkSum { get; }
        public double ReferenceGaugeDifference => RelativeWorkSum-AbsoluteNodeWorkSum;
        public ChargePumpPortReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained pump port work window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.ChargePump==null) throw new ArgumentException("Actual independent pump required.");
            Component=component;
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var rows=ChargePumpModel.Pins.Select(pin=>new PumpPortWitness(pin,part.Node(pin))).ToArray();
            var squares=rows.ToDictionary(p=>p.Pin,p=>0.0,StringComparer.Ordinal);
            double maximumSum=0,absoluteWork=0;
            for(int index=first+1;index<=end;index++)
            {
                var sample=run.Samples[index];
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                double currentSum=0;
                foreach(var row in rows)
                {
                    double amps=sample.TerminalCurrents[component+":"+row.Pin];
                    double absolute=sample.NodeVolts[row.Node];
                    double volts=absolute-sample.NodeVolts[part.Node("VSS")];
                    double charge=dt*amps,work=volts*charge;
                    row.SignedIntoCharge+=charge;
                    row.AbsoluteIntoCharge+=Math.Abs(charge);
                    row.PositiveIntoCharge+=Math.Max(0,charge);
                    row.NegativeIntoChargeMagnitude+=Math.Max(0,-charge);
                    row.SignedRelativeInputWork+=work;
                    row.AbsorbedRelativeWork+=Math.Max(0,work);
                    row.ExportedRelativeWork+=Math.Max(0,-work);
                    row.MinimumRelativeVolts=Math.Min(row.MinimumRelativeVolts,volts);
                    row.MaximumRelativeVolts=Math.Max(row.MaximumRelativeVolts,volts);
                    squares[row.Pin]+=dt*amps*amps;
                    currentSum+=amps;
                    absoluteWork+=absolute*charge;
                }
                maximumSum=Math.Max(maximumSum,Math.Abs(currentSum));
            }
            foreach(var row in rows) row.RmsCurrent=Math.Sqrt(Math.Max(0,squares[row.Pin]/(End-Start)));
            Pins=Array.AsReadOnly(rows);
            MaximumCurrentSum=maximumSum;
            SignedChargeSum=rows.Sum(p=>p.SignedIntoCharge);
            RelativeWorkSum=rows.Sum(p=>p.SignedRelativeInputWork);
            AbsoluteNodeWorkSum=absoluteWork;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual six-terminal charge/work exposure\n");
            text.AppendLine("Actual window ["+N(Start)+", "+N(End)+"] s; maximum pin-current sum "+N(MaximumCurrentSum)+" A; integrated signed charge sum "+N(SignedChargeSum)+" C");
            text.AppendLine("Total relative-to-local-VSS pin work "+N(RelativeWorkSum)+" J; absolute-node-gauge pin work "+N(AbsoluteNodeWorkSum)+" J; gauge difference "+N(ReferenceGaugeDifference)+" J");
            foreach(var p in Pins)
                text.AppendLine(p.Pin+" @ "+p.Node+" | Q signed/absolute "+N(p.SignedIntoCharge)+" / "+N(p.AbsoluteIntoCharge)+" C | signed/absorbed/exported relative work "+N(p.SignedRelativeInputWork)+" / "+N(p.AbsorbedRelativeWork)+" / "+N(p.ExportedRelativeWork)+" J | Irms "+N(p.RmsCurrent)+" A | voltage range "+N(p.MinimumRelativeVolts)+" to "+N(p.MaximumRelativeVolts)+" V");
            text.AppendLine("Every terminal, including VSS, EN, CP and CN, remains explicit. For an exact charge-conserving device, a shift of voltage reference leaves TOTAL terminal work invariant; individual pin work is reference-dependent and must not be called independent routed source/output energy. A floating-return negative cascade is not grounded for this calculation. Signed charge cancellation does not eliminate RMS heating or alternating flying charge. No per-pin finite-window efficiency is fabricated, and source absorption/safe hardware ratings require independent qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,pin,node,start_s,end_s,signed_into_Q_C,absolute_into_Q_C,positive_into_Q_C,negative_into_Q_magnitude_C,signed_relative_input_J,absorbed_relative_J,exported_relative_J,rms_current_A,min_relative_V,max_relative_V\n");
            foreach(var p in Pins)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.Pin,InstrumentationComplexSystem.Quote(p.Node),N(Start),N(End),N(p.SignedIntoCharge),N(p.AbsoluteIntoCharge),N(p.PositiveIntoCharge),N(p.NegativeIntoChargeMagnitude),N(p.SignedRelativeInputWork),N(p.AbsorbedRelativeWork),N(p.ExportedRelativeWork),N(p.RmsCurrent),N(p.MinimumRelativeVolts),N(p.MaximumRelativeVolts)));
            return text.ToString();
        }
    }
}
