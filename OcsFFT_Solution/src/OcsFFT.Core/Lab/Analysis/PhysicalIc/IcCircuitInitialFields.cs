using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitInitialField
    {
        public string Pin { get; }
        public string Node { get; }
        public double Volts { get; }
        public double Farads { get; }
        public double PlateCharge => Farads*Volts;
        public double Joules => .5*Farads*Volts*Volts;
        internal IcCircuitInitialField(string pin,string node,double volts,double c)
        {
            Pin=pin;
            Node=node;
            Volts=volts;
            Farads=c;
        }
    }
    public sealed class IcCircuitInitialFields
    {
        public IReadOnlyList<IcCircuitInitialField> Fields { get; }
        public double Kelvin { get; }
        public double SensibleReferenceJoules { get; }
        public IcCircuitInitialFields(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual general IC required.");
            double reference=document.Nodes.Single(n=>n.Id==part.Node("VSS")).InitialVolts;
            Fields=Array.AsReadOnly(model.Pins.Where(p=>p!="VDD"&&p!="VSS").Select(p=>new IcCircuitInitialField(p,part.Node(p),document.Nodes.Single(n=>n.Id==part.Node(p)).InitialVolts-reference,model.V("pinCapacitance"))).ToArray());
            Kelvin=model.V("initialKelvin");
            SensibleReferenceJoules=model.V("thermalCapacity")*(Kelvin-model.V("referenceKelvin"));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Pre-solve declared IC initial pin fields\n");
            foreach(var p in Fields) text.AppendLine(p.Pin+" -> "+p.Node+" | "+N(p.Volts)+" V | "+N(p.PlateCharge)+" C | "+N(p.Joules)+" J");
            text.AppendLine("Total explicit electrical field "+N(Fields.Sum(p=>p.Joules))+" J; die "+N(Kelvin)+" K; sensible reference energy "+N(SensibleReferenceJoules)+" J");
            text.AppendLine("This reads retained initialization only and creates no synthetic solver endpoint. Fields are not steady-state solutions or source-delivered work. Logical latch/shift/SRAM state has no physical internal storage energy in this macro, so that energy is not silently guessed. VDD has no declared macro capacitance; external supply reservoir fields belong to separate graph components. Initial sensible reference can be negative without implying negative absolute thermal energy.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("pin,node,initial_V,farads,initial_plate_C,initial_field_J\n");
            foreach(var p in Fields) text.AppendLine(string.Join(",",p.Pin,Q(p.Node),N(p.Volts),N(p.Farads),N(p.PlateCharge),N(p.Joules)));
            return text.ToString();
        }
    }
}
