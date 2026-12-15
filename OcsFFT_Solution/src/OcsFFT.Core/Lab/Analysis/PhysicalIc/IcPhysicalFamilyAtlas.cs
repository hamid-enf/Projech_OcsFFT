using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcPhysicalFamilyEntry
    {
        public GeneralIcFunction Function { get; }
        public GeneralIcModel Model { get; }
        public AssemblyAnalogEnvelope Package { get; }
        public IReadOnlyList<string> Pins => Model.Pins;
        public string SourceId { get; }
        public int ExternalComponents { get; }
        public int Nodes { get; }
        public int ExplicitVoltageSources { get; }
        public int ExplicitCapacitors { get; }
        public int ExplicitResistors { get; }
        public double RequestedStep { get; }
        public double Duration { get; }
        public string DynamicMeaning { get; }
        public string MissingPhysics { get; }
        internal IcPhysicalFamilyEntry(GeneralIcFunction function)
        {
            var graph=GeneralIcRecipes.Wired(function);
            var part=graph.Components.Single(p=>p.Analog?.GeneralIc?.Function==function);
            Function=function;
            Model=part.Analog.GeneralIc;
            Package=part.Analog.Package;
            SourceId=graph.Id;
            ExternalComponents=graph.Components.Count-1;
            Nodes=graph.Nodes.Count;
            ExplicitVoltageSources=graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.VoltageDriver);
            ExplicitCapacitors=graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.Capacitor);
            ExplicitResistors=graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.Resistor);
            RequestedStep=graph.Step;
            Duration=graph.Duration;
            DynamicMeaning=Meaning(function);
            MissingPhysics=Missing(function);
        }
        private static string Meaning(GeneralIcFunction f)
        {
            return f switch {
                GeneralIcFunction.TimerLatch=>"Actual loaded CTRL resistor divider; sampled trigger/threshold/reset latch; finite discharge and output rails; external RC stores timing field",
                GeneralIcFunction.OpenDrainComparator=>"Actual differential input and hysteresis latch; finite sink only; real external pull-up determines high state",
                GeneralIcFunction.Nand or GeneralIcFunction.Nor or GeneralIcFunction.And or GeneralIcFunction.Or or GeneralIcFunction.Xor=>"Actual finite input leakage and pin C; sampled Schmitt inputs; bundled inertial word delay; finite loaded output rails",
                GeneralIcFunction.SchmittInverter=>"Actual supply-relative gray-band memory and inverted output; pin storage and finite rail paths",
                GeneralIcFunction.DFlipFlop=>"Sampled rising clock with explicit setup/hold contract; asynchronous sampled set/reset; delayed Q/QN finite rails",
                GeneralIcFunction.ShiftRegister8=>"Separate shift/storage words, serial and latch clocks, output-enable leakage; actual loaded Q pin fields",
                GeneralIcFunction.BilateralSwitch=>"Finite actual A-B resistance under sampled command, thermal slope and off leakage; actual signal nodes",
                GeneralIcFunction.AnalogMux4=>"Legacy finite-pin commanded COM-X resistor macro; independent finite-gate-charge mux is a separate construction",
                GeneralIcFunction.ParallelAdc8=>"Endpoint sample/convert deadline and output word; actual source/reference/loading pins and finite digital output rails",
                GeneralIcFunction.ParallelDac8=>"Eight explicit binary-weighted OUT-to-VREF/VSS resistor branches; actual finite reference source and loaded OUT",
                GeneralIcFunction.SpiSram256=>"Endpoint-decoded explicit serial protocol and retained volatile cells; finite loaded MISO driver and pin C",
                GeneralIcFunction.ExternalRampPwm=>"Actual external ramp/control sampling, delayed finite GATE/SYNC rails; no hidden oscillator waveform",
                GeneralIcFunction.HBridgeDriver=>"Sampled direction/enable/fault and declared dead/coast state; actual source/sink paths and loads",
                GeneralIcFunction.FloatingPowerSwitch=>"Actual independently wired P-N finite path and thermal resistance slope under sampled control",
                GeneralIcFunction.PiecewisePowerRectifier=>"Actual A-K piecewise forward-knee plus finite reverse leakage; current-derived heat and thermal state",
                _=>throw new ArgumentException("Every registered IC function needs an explicit physical contract, not a generic completion claim.")
            };
        }
        private static string Missing(GeneralIcFunction f)
        {
            string common="Manufacturer calibration, transistor layout, ESD/body diode network, breakdown, complete active/noise and switching-charge physics are not established.";
            if(f==GeneralIcFunction.ParallelAdc8) return "No physical sample-switch acquisition C, comparator noise/metastability or calibrated INL/DNL. "+common;
            if(f==GeneralIcFunction.ParallelDac8) return "Ideal command-selected branch routing lacks real gate charge, mismatch, reference buffer dynamics and glitch calibration. "+common;
            if(f==GeneralIcFunction.SpiSram256) return "Cell contents are protocol memory, not transistor storage-node field/retention physics. "+common;
            if(f==GeneralIcFunction.PiecewisePowerRectifier) return "No reverse recovery charge, junction capacitance, avalanche or recombination dynamics. "+common;
            if(f==GeneralIcFunction.HBridgeDriver||f==GeneralIcFunction.FloatingPowerSwitch) return "No power-device gate charge, body-diode commutation, bondwire inductance or switching-loss calibration. "+common;
            return common;
        }
    }
    public sealed class IcPhysicalFamilyAtlas
    {
        public IReadOnlyList<IcPhysicalFamilyEntry> Entries { get; }
        public IcPhysicalFamilyAtlas() : this(Enum.GetValues<GeneralIcFunction>()) { }
        internal IcPhysicalFamilyAtlas(IEnumerable<GeneralIcFunction> functions)
        {
            var selected=functions?.ToArray()??throw new ArgumentNullException(nameof(functions));
            if(selected.Any(function=>!Enum.IsDefined(function))||selected.Distinct().Count()!=selected.Length)
                throw new ArgumentException("Distinct registered general IC functions required for physical coverage.");
            Entries=Array.AsReadOnly(selected.Select(function=>new IcPhysicalFamilyEntry(function)).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder("Source-declared general IC family physical coverage, NOT runtime verification\n");
            foreach(var row in Entries)
            {
                text.AppendLine("\n"+row.Function+" | "+row.Pins.Count+" pins | "+row.ExternalComponents+" external components | "+row.Nodes+" actual graph nodes");
                text.AppendLine(row.DynamicMeaning);
                text.AppendLine("Limits: "+row.MissingPhysics);
            }
            text.AppendLine("Recipe construction is not a solver run, convergence check, rendered screenshot or family completion certificate. This atlas covers the registered GeneralIcFunction set only, not every physical family or all catalog parts. The separate independent mux, optical, motor, regulator and other constructions are not replaced by these macros.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("function,pins,external_components,nodes,voltage_sources,resistors,capacitors,requested_step_s,duration_s,physical_contract,missing_physics\n");
            foreach(var row in Entries) text.AppendLine(string.Join(",",row.Function,row.Pins.Count,row.ExternalComponents,row.Nodes,row.ExplicitVoltageSources,row.ExplicitResistors,row.ExplicitCapacitors,N(row.RequestedStep),N(row.Duration),Q(row.DynamicMeaning),Q(row.MissingPhysics)));
            return text.ToString();
        }
    }
}
