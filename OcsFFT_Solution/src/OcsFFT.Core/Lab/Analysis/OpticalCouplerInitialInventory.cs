using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerInitialInventory
    {
        public string Component { get; }
        public double LedFieldJoules { get; }
        public double OutputFieldJoules { get; }
        public double BarrierFieldJoules { get; }
        public double OpticalJoules { get; }
        public double LedSensibleRelativeToAmbient { get; }
        public double DetectorSensibleRelativeToAmbient { get; }
        public double AmbientKelvin { get; }
        public double ElectricalFieldJoules => LedFieldJoules+OutputFieldJoules+BarrierFieldJoules;
        public OpticalCouplerInitialInventory(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.OpticalCoupler??throw new ArgumentException("Actual independent optical construction required.");
            double V(string a,string b) => document.Nodes.Single(n=>n.Id==part.Node(a)).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node(b)).InitialVolts;
            m.RequireVoltages(V);
            Component=component;
            AmbientKelvin=part.Environment.At(0);
            m.RequireKelvin(AmbientKelvin);
            LedFieldJoules=.5*m.V("ledFarads")*V("A","K")*V("A","K");
            OutputFieldJoules=.5*m.V("outputFarads")*V("C","E")*V("C","E");
            double barrier=0;
            foreach(string a in new[] {"A","K"})
                foreach(string b in new[] {"C","E"}) barrier+=.5*m.V("isolationFarads")*V(a,b)*V(a,b);
            BarrierFieldJoules=barrier;
            OpticalJoules=m.V("initialOpticalJoules");
            LedSensibleRelativeToAmbient=m.V("ledThermalCapacity")*(m.V("initialLedKelvin")-AmbientKelvin);
            DetectorSensibleRelativeToAmbient=m.V("detectorThermalCapacity")*(m.V("initialDetectorKelvin")-AmbientKelvin);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" explicit initial inventory, NOT a solved power receipt\n");
            text.AppendLine("Internal LED/output/barrier electrical field "+N(LedFieldJoules)+" / "+N(OutputFieldJoules)+" / "+N(BarrierFieldJoules)+" J; total electrical field "+N(ElectricalFieldJoules)+" J");
            text.AppendLine("Declared optical reservoir "+N(OpticalJoules)+" J; initial chamber "+N(AmbientKelvin)+" K");
            text.AppendLine("Signed LED/detector sensible energy RELATIVE TO INITIAL AMBIENT "+N(LedSensibleRelativeToAmbient)+" / "+N(DetectorSensibleRelativeToAmbient)+" J");
            text.AppendLine("These inventories follow actual initial node voltages and independent model initial states. Thermal reference-relative values may be negative and are not absolute heat content, thermal availability or negative heat capacity. Algebraic initial-current guess has no L*I^2 energy and is not a conduction receipt. No source, emitted-light or absorbed-light work is credited at time zero. External reservoir/load fields remain separate graph components, and a later ambient program changes exchange rather than retrospectively changing these initial inventories. Use accepted interval differences for conservation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "quantity,unit,value\nLED_field,J,"+N(LedFieldJoules)+"\noutput_field,J,"+N(OutputFieldJoules)+"\nbarrier_field,J,"+N(BarrierFieldJoules)+
                "\noptical_inventory,J,"+N(OpticalJoules)+"\nLED_sensible_relative_to_initial_ambient,J,"+N(LedSensibleRelativeToAmbient)+
                "\ndetector_sensible_relative_to_initial_ambient,J,"+N(DetectorSensibleRelativeToAmbient)+"\ninitial_ambient,K,"+N(AmbientKelvin)+"\n";
        }
    }
}
