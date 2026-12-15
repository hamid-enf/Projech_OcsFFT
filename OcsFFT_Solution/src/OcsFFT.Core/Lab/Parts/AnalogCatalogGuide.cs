using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Short task-oriented guidance for existing component models. These notes
    /// explain the existing wiring/runtime path; they are not a new simulator,
    /// an automatic circuit designer, or substitute manufacturer specifications.
    /// </summary>
    public sealed class AnalogCatalogGuide
    {
        public string Purpose { get; }
        public string FirstConnection { get; }
        public string DefaultMeaning { get; }
        public string Caution { get; }

        private AnalogCatalogGuide(string purpose, string connection, string defaults, string caution)
        {
            Purpose = purpose;
            FirstConnection = connection;
            DefaultMeaning = defaults;
            Caution = caution;
        }

        public static AnalogCatalogGuide For(AnalogCatalogEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));
            string family = entry.Family;
            string group = entry.Subgroup;
            if (family == "Transistors")
                return Transistor(group);
            if (family == "Regulators and power")
                return Power(group);
            if (family == "Amplifiers")
                return Amplifier(group);
            if (family == "Sensors")
                return Sensor(group);
            if (family == "Resistors")
            {
                if (group == "Variable resistors and potentiometers")
                    return Note(
                        "An adjustable resistance track with an actual wiper terminal.",
                        "Wire both track ends and the wiper by their displayed pin names.",
                        "The saved position, track law and package are used immediately.",
                        "A manual potentiometer is not an SPI digital potentiometer.");
                return Note(
                    "Limits current or divides voltage in the circuit you wire.",
                    "Place across two separate breadboard strips; wire the strips into the circuit.",
                    "The saved resistance and existing parasitic/temperature model are used.",
                    "A visual overlap does not create a connection. Use holes or named terminals.");
            }
            if (family == "Capacitors")
                return Note(
                    "Stores charge according to the selected existing material model.",
                    "Connect the package terminals to the intended two nodes. Observe polarity when marked.",
                    "The saved capacitance, losses and construction-specific laws are retained.",
                    "Low-frequency storage models are not automatically valid for a switching converter. Inspect the declared band in Advanced.");
            if (family == "Inductors and magnetics")
            {
                if (group == "Transformers" || group == "Coupled windings")
                    return Note(
                        "Couples independent windings through the existing magnetic model.",
                        "Wire every winding using its own displayed pin names and dot convention.",
                        "Turns, winding resistance and retained geometry come from the selected construction.",
                        "A secondary winding is not grounded automatically. Floating islands require an intentional circuit topology.");
                return Note(
                    "Stores magnetic energy and opposes current changes.",
                    "Connect the two winding terminals into the intended current path.",
                    "The saved inductance, copper loss and material model remain unchanged.",
                    "Use a model within its declared frequency/current domain; a nominal value alone is not a switching-frequency qualification.");
            }
            if (family == "Diodes")
                return Diode(group);
            if (family == "LEDs")
                return Note(
                    "An electrical light-emitting junction; RGB entries keep their independent color branches.",
                    "Use the displayed anode/cathode or color/common pin names and an external current-limiting circuit.",
                    "Junction parameters and package polarity load automatically.",
                    "The package preview is not an optical brightness calibration or a safe current rating.");
            if (family == "Switches and relays")
                return Note(
                    group == "Relays" ? "An electrically driven relay with retained contact behavior." : "A contact switch with existing actuator and contact laws.",
                    "Wire the coil/control and contact terminals separately where present.",
                    "Initial contact/actuator state comes from the saved construction.",
                    "Contact position does not create an unmodelled ideal short. Use the existing operation controls for supported actuation.");
            if (family == "Timers and comparators")
                return Note(
                    group == "Analog timers" ? "A finite-pin analog timer construction." : "A finite comparator with explicit supply and output behavior.",
                    "Connect supply/return, input pins and the required external timing or output-load network.",
                    "The educational finite-pin model loads with its complete saved coefficient set.",
                    "An open-drain output needs an external pull-up. These educational models are not asserted to be named commercial ICs.");
            if (family == "Analog signal control")
                return Note(
                    "Routes or retains an analog signal using the existing finite construction.",
                    "Connect supply, analog path and control terminals by the displayed names.",
                    "Finite on/off paths, charge or dielectric states remain part of the selected model.",
                    "Control pins are not automatically driven. Track/hold is analog; ADC/DAC conversion remains deferred.");
            if (family == "Optical isolation")
                return Note(
                    "Transfers control through the existing optical and detector construction.",
                    "Wire the input junction with current limiting and wire the output load/supply independently.",
                    "Optical, electrical and thermal inputs use the retained default record.",
                    "The displayed barrier is not a certified isolation voltage or manufacturer safety rating.");
            if (family == "Thyristors and protection")
                return Note(
                    "A retained switching/protection law, not a decorative board object.",
                    "Use the displayed current-path and gate terminals where present.",
                    "Triggering, holding or fuse-state assumptions are those of the existing model.",
                    "Unsupported arc, clearing or fault domains are refused rather than replaced with an invented safe result.");
            if (family == "Connectors")
                return Note(
                    "Connects distinct contact paths with retained contact behavior.",
                    "Wire both sides of each intended path. Pin names identify the actual separate terminals.",
                    "The saved mating depth and contact geometry are used.",
                    "A connector body is not a single node. Use the existing operation editor for supported mating changes.");
            if (family == "Cells and energy")
                return Note(
                    "Supplies or exchanges energy through an existing physical cell model.",
                    "Wire positive/negative terminals into a load with an intentional return path.",
                    "The saved charge, illumination or electrochemical assumptions are retained.",
                    "These are educational constructions, not a battery safety, capacity or solar-panel datasheet guarantee.");
            return Note(
                "An existing retained analog construction.",
                "Wire the displayed named terminals into the main circuit, then press Play.",
                "The complete saved model is used; advanced editing is optional.",
                "The initial preview does not demonstrate an accepted operating point.");
        }

        private static AnalogCatalogGuide Transistor(string group)
        {
            if (group.StartsWith("Bipolar", StringComparison.Ordinal))
                return Note(
                    "A charge-based bipolar transistor for the analog circuit you build.",
                    "Wire the displayed collector/base/emitter terminals; include the intended bias and current-limiting paths.",
                    "The selected NPN/PNP model, transport coefficients and physical package are retained.",
                    "A generic bipolar model is not a manufacturer-specific transistor merely because its package looks similar.");
            if (group.StartsWith("MOSFET", StringComparison.Ordinal))
                return Note(
                    "An existing MOSFET model for externally wired switching or analog operation.",
                    "Wire drain, gate and source using the actual pin names. Provide a gate reference and a load current path.",
                    "The selected channel polarity, charge law and package load automatically.",
                    "Gate voltage is relative to source. An undriven gate or missing return is not repaired automatically.");
            if (group == "IGBT")
                return Note(
                    "An existing finite IGBT with retained carrier state.",
                    "Connect the displayed collector/gate/emitter terminals to the external circuit.",
                    "Carrier transport and any explicitly configured diode option are retained.",
                    "Do not assume an antiparallel diode unless the selected model explicitly includes it.");
            return Note(
                "An existing finite power-switch construction.",
                "Wire its control and power terminals using the displayed names.",
                "Finite conduction and state assumptions load from the saved model.",
                "The model is not a universal ideal switch or a manufacturer driver implementation.");
        }

        private static AnalogCatalogGuide Power(string group)
        {
            if (group == "Switching regulators")
                return Note(
                    "The existing synchronous-buck switching construction, now selectable from the main library.",
                    "Wire VIN to the supply, GND to return and VOUT to the load. This existing buck macro requires EN connected to VIN.",
                    "Existing finite switching/control/state coefficients are loaded; no wizard is required.",
                    "A macro construction is not a substitute for wiring discrete MOSFET, diode, inductor and feedback parts when studying an external power stage.");
            if (group == "Charge pumps")
                return Note(
                    "The existing autonomous charge-pump model.",
                    "Wire supply/return and the displayed external charge-transfer and output terminals.",
                    "Its retained autonomous clock and finite transfer paths are used.",
                    "External capacitors and loads remain real circuit components; no hidden ideal source is added.");
            if (group == "Shunt references")
                return Note(
                    "An existing avalanche/shunt reference construction.",
                    "Provide an external bias/current-limiting path and wire its reference terminals.",
                    "The saved reference and thermal assumptions are retained.",
                    "A shunt reference cannot source an arbitrary load current like an ideal voltage supply.");
            return Note(
                "An existing finite linear regulator, including signed adjustable variants.",
                "Wire input, output and return. Adjustable variants also need the external feedback divider on ADJ.",
                "Startup, dropout, current and thermal behavior use the selected saved construction.",
                "Leave enough input headroom and wire an intentional return. Manufacturer-numbered behavior is not inferred from a generic model.");
        }

        private static AnalogCatalogGuide Amplifier(string group)
        {
            return Note(
                group == "Instrumentation amplifiers" ? "An existing differential/instrumentation amplifier construction." : "An existing finite amplifier for externally wired analog feedback.",
                "Wire all supply/return and input/output terminals. Add the intended external feedback and load.",
                "Gain, finite rails and dynamic/thermal assumptions are those of the selected retained model.",
                "The library does not silently connect feedback or power rails. An open-loop amplifier may saturate; that is not a placement failure.");
        }

        private static AnalogCatalogGuide Sensor(string group)
        {
            return Note(
                "An existing " + group.ToLowerInvariant() + " model with its retained physical stimulus assumptions.",
                "Wire the sensor terminals and any required supply or load shown by the model.",
                "The saved temperature, field or illumination inputs are used initially.",
                "Use the existing parameter/operation editor to change stimulus. A sensor preview is not a calibrated laboratory measurement.");
        }

        private static AnalogCatalogGuide Diode(string group)
        {
            return Note(
                group == "Variable capacitance" ? "An existing reverse-biased depletion/varactor junction." : "An existing junction model for the selected diode technology.",
                "Connect the displayed anode and cathode with the intended external bias and current limiting.",
                "The configured forward/reverse/storage law loads immediately; numeric preview is optional.",
                "Choose a junction within its declared domain. A switching-converter rectifier cannot be qualified from its symbol or nominal forward voltage alone.");
        }

        private static AnalogCatalogGuide Note(string purpose, string connection, string defaults, string caution)
        {
            return new AnalogCatalogGuide(purpose, connection, defaults, caution);
        }
    }
}
