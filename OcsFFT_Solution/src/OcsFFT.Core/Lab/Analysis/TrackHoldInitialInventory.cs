using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldInitialInventory
    {
        public IReadOnlyList<TrackHoldFieldRow> Fields { get; }
        public double FieldJoules => Fields.Sum(p=>p.Joules);
        public double DieKelvin { get; }
        public double SensibleReferenceJoules { get; }
        public TrackHoldInitialInventory(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.TrackHold??throw new ArgumentException("Independent track/hold initialization required.");
            double V(string pin) => document.Nodes.Single(n=>n.Id==part.Node(pin)).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("VSS")).InitialVolts;
            double gate=m.V("initialGateVolts");
            DieKelvin=m.V("initialKelvin");
            SensibleReferenceJoules=m.V("thermalCapacity")*(DieKelvin-m.V("referenceKelvin"));
            var fields=new List<TrackHoldFieldRow> {
                new TrackHoldFieldRow("gate.base",m.V("gateFarads"),gate),
                new TrackHoldFieldRow("gate.hold",m.V("feedthroughFarads"),gate-V("H")),
                new TrackHoldFieldRow("gate.input",m.V("feedthroughFarads"),gate-V("IN")),
                new TrackHoldFieldRow("hold",m.V("holdFarads"),V("H")),
                new TrackHoldFieldRow("absorption",m.V("absorptionFarads"),m.V("initialAbsorptionVolts"))
            };
            foreach(string pin in TrackHoldModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) fields.Add(new TrackHoldFieldRow("pin."+pin,m.V("pinFarads"),V(pin)));
            Fields=fields.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Pre-solve independent track/hold field inventory\n");
            foreach(var f in Fields) text.AppendLine(f.Field+" | initial "+N(f.Volts)+" V | signed "+N(f.Charge)+" C | stored "+N(f.Joules)+" J");
            text.AppendLine("Total electrical field "+N(FieldJoules)+" J; die "+N(DieKelvin)+" K; sensible above reference "+N(SensibleReferenceJoules)+" J");
            text.AppendLine("No synthetic endpoint or solver is constructed. Initial H and DA are independent retained assumptions and can drive a later physical relaxation. Initial TRACK source voltage is not an already-charged gate or accepted tracking command. External load/supply storage belongs to its own circuit components. Initial energy is accounted only through subsequent increments, never booked as delivered EMF work.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("field,farads,initial_V,initial_plate_C,initial_J\n");
            foreach(var f in Fields) text.AppendLine(string.Join(",",f.Field,N(f.Farads),N(f.Volts),N(f.Charge),N(f.Joules)));
            return text.ToString();
        }
    }
}
