using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxInitialInventory
    {
        public IReadOnlyList<MuxFieldRow> Fields { get; }
        public double FieldJoules => Fields.Sum(p=>p.Joules);
        public double DieKelvin { get; }
        public double SensibleJoulesAboveReference { get; }
        public double InitialSupplyVolts { get; }
        public double AmbientKelvin { get; }
        public MuxInitialInventory(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Multiplexer??throw new ArgumentException("Independent mux initial inventory required.");
            double V(string pin) => document.Nodes.Single(n=>n.Id==part.Node(pin)).InitialVolts-document.Nodes.Single(n=>n.Id==part.Node("VSS")).InitialVolts;
            InitialSupplyVolts=V("VDD");
            DieKelvin=m.V("initialKelvin");
            AmbientKelvin=part.Environment.Before;
            SensibleJoulesAboveReference=m.V("thermalCapacity")*(DieKelvin-m.V("referenceKelvin"));
            double gate=m.V("initialGateVolts");
            var fields=new List<MuxFieldRow>();
            for(int channel=0;channel<4;channel++)
            {
                fields.Add(new MuxFieldRow("gate."+channel+".base",m.V("gateFarads"),gate));
                fields.Add(new MuxFieldRow("gate."+channel+".common",m.V("feedthroughFarads"),gate-V("COM")));
                fields.Add(new MuxFieldRow("gate."+channel+".signal",m.V("feedthroughFarads"),gate-V("X"+channel)));
            }
            foreach(string pin in AnalogMultiplexerModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) fields.Add(new MuxFieldRow("pin."+pin,m.V("pinFarads"),V(pin)));
            Fields=fields.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Pre-solve explicit mux initial inventory\n");
            text.AppendLine("Node-initial VDD-VSS "+N(InitialSupplyVolts)+" V; die "+N(DieKelvin)+" K; prescribed initial chamber "+N(AmbientKelvin)+" K");
            foreach(var row in Fields) text.AppendLine(row.Field+" | "+N(row.Volts)+" V | "+N(row.Charge)+" C | "+N(row.Joules)+" J");
            text.AppendLine("Total explicit electrical field "+N(FieldJoules)+" J; sensible energy above reference "+N(SensibleJoulesAboveReference)+" J");
            text.AppendLine("No solver, synthetic endpoint or current receipt is constructed. Node initialization is not DC equilibrium, source EMF, or sampled selection. Initial command memory is disabled; actual charged fields can nevertheless initially conduct. Equal initial internal gate voltages are an explicit model assumption, not a one-hot selected analog state. External source/load/reservoir initial fields are outside this device-only inventory. Initial temperature need not equal prescribed ambient and the initial sensible reference can be negative.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("field,farads,initial_V,initial_plate_C,initial_J\n");
            foreach(var row in Fields) text.AppendLine(string.Join(",",row.Field,N(row.Farads),N(row.Volts),N(row.Charge),N(row.Joules)));
            return text.ToString();
        }
    }
}
