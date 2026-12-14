using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitPinRow
    {
        public string Pin { get; }
        public double Volts { get; }
        public double ActualAmps { get; }
        public double ResistorAmps { get; }
        public double DisplacementAmps { get; }
        public double BiasAmps { get; }
        public double ReconstructedAmps => ResistorAmps+DisplacementAmps+BiasAmps;
        public double Residual => ActualAmps-ReconstructedAmps;
        public double ActualWatts => Volts*ActualAmps;
        internal IcCircuitPinRow(IcCircuitGraph graph,string pin)
        {
            Pin=pin;
            Volts=graph.Volts[pin];
            ActualAmps=graph.ActualAmps[pin];
            double r=0,c=0,b=0;
            foreach(var e in graph.Elements.Where(p=>p.From==pin||p.To==pin))
            {
                double current=e.From==pin?e.Amps:-e.Amps;
                switch(e.Kind)
                {
                    case IcCircuitElementKind.Resistor:r+=current;break;
                    case IcCircuitElementKind.Capacitor:c+=current;break;
                    case IcCircuitElementKind.BiasCurrent:b+=current;break;
                    default:throw new ArgumentException("Unknown explicit current partition.");
                }
            }
            ResistorAmps=r;
            DisplacementAmps=c;
            BiasAmps=b;
        }
    }
    public sealed class IcCircuitPinBalance
    {
        public IReadOnlyList<IcCircuitPinRow> Pins { get; }
        public double CurrentSum => Pins.Sum(p=>p.ActualAmps);
        public double ResistorSum => Pins.Sum(p=>p.ResistorAmps);
        public double DisplacementSum => Pins.Sum(p=>p.DisplacementAmps);
        public double BiasSum => Pins.Sum(p=>p.BiasAmps);
        public double RelativePower => Pins.Sum(p=>p.ActualWatts);
        public IcCircuitPinBalance(IcCircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            Pins=Array.AsReadOnly(graph.Pins.Select(p=>new IcCircuitPinRow(graph,p)).ToArray());
        }
        public double ShiftedPower(double gaugeVolts)
        {
            if(!double.IsFinite(gaugeVolts)) throw new ArgumentException("Finite explicit common-mode gauge shift required.");
            return Pins.Sum(p=>(p.Volts+gaugeVolts)*p.ActualAmps);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual all-pin current partitions and gauge work\n");
            foreach(var p in Pins) text.AppendLine(p.Pin+" | actual "+N(p.ActualAmps)+" A | resistor/displacement/bias "+N(p.ResistorAmps)+" / "+N(p.DisplacementAmps)+" / "+N(p.BiasAmps)+" A | residual "+N(p.Residual)+" A | relative terminal power "+N(p.ActualWatts)+" W");
            text.AppendLine("Actual/resistor/displacement/bias current sums "+N(CurrentSum)+" / "+N(ResistorSum)+" / "+N(DisplacementSum)+" / "+N(BiasSum)+" A");
            text.AppendLine("Own-return total power "+N(RelativePower)+" W; same currents under illustrative +1 V gauge "+N(ShiftedPower(1))+" W");
            text.AppendLine("Each physical branch contributes equal/opposite terminal currents. Terminal powers can individually be negative as signal/reference sources exchange energy. Only the all-terminal sum is gauge invariant when KCL closes; supply-only power is not complete IC input. The +1 V example changes the reporting reference only, never the actual source voltages, common-mode operation or support conditions. Displacement current is not resistor loss and can dominate logic/signal terminal receipts near represented edges.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,relative_V,actual_into_A,resistor_into_A,displacement_into_A,bias_into_A,residual_A,relative_terminal_W\n");
            foreach(var p in Pins) text.AppendLine(string.Join(",",p.Pin,N(p.Volts),N(p.ActualAmps),N(p.ResistorAmps),N(p.DisplacementAmps),N(p.BiasAmps),N(p.Residual),N(p.ActualWatts)));
            return text.ToString();
        }
    }
}
