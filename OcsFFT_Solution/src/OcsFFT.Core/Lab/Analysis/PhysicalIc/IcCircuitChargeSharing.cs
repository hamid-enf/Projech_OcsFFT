using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitChargePlate
    {
        public string Pin { get; }
        public double Farads { get; }
        public double InitialVolts { get; }
        public double InitialCharge => Farads*InitialVolts;
        public double InitialEnergy => .5*Farads*InitialVolts*InitialVolts;
        internal IcCircuitChargePlate(string pin,double farads,double volts)
        {
            Pin=pin;
            Farads=farads;
            InitialVolts=volts;
        }
    }
    public sealed class IcCircuitChargeSharing
    {
        public IReadOnlyList<IcCircuitChargePlate> Plates { get; }
        public double CombinedFarads => Plates.Sum(p=>p.Farads);
        public double InitialCharge => Plates.Sum(p=>p.InitialCharge);
        public double SharedVolts => InitialCharge/CombinedFarads;
        public double InitialEnergy => Plates.Sum(p=>p.InitialEnergy);
        public double FinalEnergy => .5*CombinedFarads*SharedVolts*SharedVolts;
        public double RelaxationLoss => InitialEnergy-FinalEnergy;
        public IcCircuitChargeSharing(IcCircuitGraph graph,IEnumerable<string> joinedPins)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            var pins=joinedPins?.ToArray()??throw new ArgumentNullException(nameof(joinedPins));
            if(pins.Length<2||pins.Length>32||pins.Distinct(StringComparer.Ordinal).Count()!=pins.Length||pins.Any(p=>!graph.Pins.Contains(p)||p=="VSS")) throw new ArgumentException("Two or more distinct existing non-VSS capacitor plates required.");
            var rows=new List<IcCircuitChargePlate>();
            foreach(string pin in pins)
            {
                var caps=graph.Elements.Where(p=>p.Kind==IcCircuitElementKind.Capacitor&&(p.From==pin||p.To==pin)).ToArray();
                if(caps.Any(p=>p.From!="VSS"&&p.To!="VSS")) throw new ArgumentException("This explicit isolated-plate projection supports capacitances to common VSS only; mutual C requires a constrained capacitance-matrix solve.");
                double c=caps.Sum(p=>p.Coefficient);
                if(c<=0) throw new ArgumentException("Every selected isolated plate must have positive explicit capacitance.");
                rows.Add(new IcCircuitChargePlate(pin,c,graph.Volts[pin]));
            }
            Plates=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("SEPARATE isolated-capacitor charge-sharing limit\n");
            foreach(var plate in Plates) text.AppendLine(plate.Pin+" | "+N(plate.Farads)+" F | initially "+N(plate.InitialVolts)+" V | charge "+N(plate.InitialCharge)+" C | energy "+N(plate.InitialEnergy)+" J");
            text.AppendLine("Hypothetical joined voltage "+N(SharedVolts)+" V; total conserved plate charge "+N(InitialCharge)+" C; initial/final field "+N(InitialEnergy)+" / "+N(FinalEnergy)+" J; limiting relaxation loss "+N(RelaxationLoss)+" J");
            text.AppendLine("This explicitly imagines isolating the selected plates from ALL sources, leakage, resistors and bias paths, then joining them through a finite dissipative connection and waiting. The actual IC graph is NOT isolated or rewired. The energy difference is the ideal isolated relaxation limit, not measured switching loss, injected charge, BE defect or extra die heating. Real routing inductance/radiation/source work can change the physical transient. Negative plate voltages and signed total charge are allowed; energy remains quadratic. This hypothetical operation never alters an accepted state or energy ledger.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,farads,initial_V,initial_C,initial_J,hypothetical_final_V\n");
            foreach(var p in Plates) text.AppendLine(string.Join(",",p.Pin,N(p.Farads),N(p.InitialVolts),N(p.InitialCharge),N(p.InitialEnergy),N(SharedVolts)));
            return text.ToString();
        }
    }
}
