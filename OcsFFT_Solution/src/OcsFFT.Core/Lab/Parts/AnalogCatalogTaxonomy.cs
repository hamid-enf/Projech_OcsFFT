using System;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class AnalogCatalogCategory
    {
        public string Family { get; }
        public string Subgroup { get; }
        public string ReferencePrefix { get; }

        internal AnalogCatalogCategory(string family, string subgroup, string prefix)
        {
            Family = family;
            Subgroup = subgroup;
            ReferencePrefix = prefix;
        }
    }

    /// <summary>
    /// UI taxonomy over existing constructions. No circuit law, pin name or
    /// default coefficient is selected by a search keyword or display category.
    /// </summary>
    public static class AnalogCatalogTaxonomy
    {
        private static AnalogCatalogCategory Group(string family, string subgroup, string prefix)
        {
            return new AnalogCatalogCategory(family, subgroup, prefix);
        }

        public static AnalogCatalogCategory Classify(AssemblyComponent part)
        {
            if (part == null)
                throw new ArgumentNullException(nameof(part));
            if (part.Analog != null)
                return Analog(part.Analog);
            if (part.Instrumented != null)
                return Instrumented(part.Instrumented.Family);
            if (part.Coupled != null)
                return Coupled(part.Coupled.Family);
            switch (part.Primitive)
            {
                case AssemblyPrimitive.Resistor:
                    return Group("Resistors", "Explicit lumped resistors", "R");
                case AssemblyPrimitive.Capacitor:
                    return Group("Capacitors", "Explicit lumped capacitors", "C");
                case AssemblyPrimitive.Inductor:
                    return Group("Inductors and magnetics", "Explicit lumped inductors", "L");
                default:
                    throw new ArgumentException("Bench sources are not ordinary component-library entries.");
            }
        }

        private static AnalogCatalogCategory Analog(AssemblyAnalogConstruction part)
        {
            switch (part.Family)
            {
                case AssemblyAnalogFamily.Npn:
                    return Group("Transistors", "Bipolar / NPN", "Q");
                case AssemblyAnalogFamily.Pnp:
                    return Group("Transistors", "Bipolar / PNP", "Q");
                case AssemblyAnalogFamily.NMos:
                    return Group("Transistors", "MOSFET / N-channel", "Q");
                case AssemblyAnalogFamily.PMos:
                    return Group("Transistors", "MOSFET / P-channel", "Q");
                case AssemblyAnalogFamily.Igbt:
                    return Group("Transistors", "IGBT", "Q");
                case AssemblyAnalogFamily.ContactSwitch:
                    return Group("Switches and relays", "Mechanical switches", "SW");
                case AssemblyAnalogFamily.Transformer:
                    return Group("Inductors and magnetics", "Transformers", "T");
                case AssemblyAnalogFamily.ManualPotentiometer:
                    return Group("Resistors", "Variable resistors and potentiometers", "RV");
                case AssemblyAnalogFamily.IncandescentLamp:
                    return Group("Lamps and transducers", "Incandescent lamps", "LA");
                case AssemblyAnalogFamily.OperationalAmplifier:
                    return Group("Amplifiers", "Operational amplifiers", "U");
                case AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier:
                    return Group("Amplifiers", "Instrumentation amplifiers", "U");
                case AssemblyAnalogFamily.LinearPassRegulator:
                    return Group("Regulators and power", "Linear regulators", "U");
                case AssemblyAnalogFamily.GeneralPurposeIc:
                    return GeneralIc(part.GeneralIc.Function);
                case AssemblyAnalogFamily.BrushMotor:
                    return Group("Lamps and transducers", "DC motors", "M");
                case AssemblyAnalogFamily.AutonomousChargePump:
                    return Group("Regulators and power", "Charge pumps", "U");
                case AssemblyAnalogFamily.OpticalCoupler:
                    return Group("Optical isolation", "Optical couplers", "U");
                case AssemblyAnalogFamily.AnalogMultiplexer:
                    return Group("Analog signal control", "Multiplexers", "U");
                case AssemblyAnalogFamily.TrackAndHold:
                    return Group("Analog signal control", "Track and hold", "U");
                case AssemblyAnalogFamily.ThermoelectricModule:
                    return Group("Lamps and transducers", "Thermoelectric modules", "TEC");
                case AssemblyAnalogFamily.MovingCoilTransducer:
                    return Group("Lamps and transducers", "Moving-coil speakers", "LS");
                case AssemblyAnalogFamily.AvalancheShuntReference:
                    return Group("Regulators and power", "Shunt references", "U");
                case AssemblyAnalogFamily.PhotovoltaicJunction:
                    return Group("Cells and energy", "Photovoltaic cells", "PV");
                case AssemblyAnalogFamily.ElectrochemicalCell:
                    return Group("Cells and energy", "Electrochemical cells", "BT");
                case AssemblyAnalogFamily.PiezoelectricTransducer:
                    return Group("Lamps and transducers", "Piezoelectric transducers", "PZ");
                case AssemblyAnalogFamily.ElectrostaticTransducer:
                    return Group("Lamps and transducers", "Electrostatic transducers", "ES");
                default:
                    throw new ArgumentException("Deferred digital construction cannot enter the analog catalog.");
            }
        }

        private static AnalogCatalogCategory GeneralIc(GeneralIcFunction function)
        {
            switch (function)
            {
                case GeneralIcFunction.TimerLatch:
                    return Group("Timers and comparators", "Analog timers", "U");
                case GeneralIcFunction.OpenDrainComparator:
                    return Group("Timers and comparators", "Comparators", "U");
                case GeneralIcFunction.BilateralSwitch:
                    return Group("Analog signal control", "Bilateral switches", "U");
                case GeneralIcFunction.AnalogMux4:
                    return Group("Analog signal control", "Multiplexers", "U");
                case GeneralIcFunction.ExternalRampPwm:
                    return Group("Regulators and power", "External-ramp PWM controllers", "U");
                case GeneralIcFunction.HBridgeDriver:
                    return Group("Regulators and power", "H-bridge drivers", "U");
                case GeneralIcFunction.FloatingPowerSwitch:
                    return Group("Transistors", "Finite power switches", "Q");
                case GeneralIcFunction.PiecewisePowerRectifier:
                    return Group("Diodes", "Power rectifiers", "D");
                default:
                    throw new ArgumentException(CircuitLabScope.DeferredReason);
            }
        }

        private static AnalogCatalogCategory Instrumented(InstrumentedFamily family)
        {
            switch (family)
            {
                case InstrumentedFamily.NtcThermistor:
                    return Group("Sensors", "Thermistors", "RT");
                case InstrumentedFamily.PlatinumRtd:
                    return Group("Sensors", "Resistance temperature sensors", "RT");
                case InstrumentedFamily.Photodiode:
                    return Group("Sensors", "Photodiodes", "PD");
                case InstrumentedFamily.HallVoltageSensor:
                    return Group("Sensors", "Hall sensors", "U");
                case InstrumentedFamily.MatedConnector:
                    return Group("Connectors", "Mated contacts", "J");
                case InstrumentedFamily.LinearRegulator:
                    return Group("Regulators and power", "Linear regulators", "U");
                case InstrumentedFamily.SynchronousBuck:
                    return Group("Regulators and power", "Switching regulators", "U");
                case InstrumentedFamily.InstrumentationAmplifier:
                    return Group("Amplifiers", "Instrumentation amplifiers", "U");
                case InstrumentedFamily.HighSpeedAmplifier:
                    return Group("Amplifiers", "High-speed amplifiers", "U");
                default:
                    throw new ArgumentOutOfRangeException(nameof(family));
            }
        }

        private static AnalogCatalogCategory Coupled(CoupledDeviceFamily family)
        {
            switch (family)
            {
                case CoupledDeviceFamily.Relay:
                    return Group("Switches and relays", "Relays", "K");
                case CoupledDeviceFamily.Scr:
                    return Group("Thyristors and protection", "SCR", "TH");
                case CoupledDeviceFamily.Triac:
                    return Group("Thyristors and protection", "TRIAC", "TH");
                case CoupledDeviceFamily.Diac:
                    return Group("Thyristors and protection", "DIAC", "TH");
                case CoupledDeviceFamily.PhototransistorOptocoupler:
                    return Group("Optical isolation", "Phototransistor couplers", "U");
                case CoupledDeviceFamily.Fuse:
                    return Group("Thyristors and protection", "Fuses", "F");
                default:
                    throw new ArgumentOutOfRangeException(nameof(family));
            }
        }

        public static string Package(AssemblyComponent part)
        {
            if (part.Analog != null)
                return part.Analog.Package.Id;
            if (part.Instrumented != null)
                return part.Instrumented.Package.Id;
            if (part.Coupled != null)
                return part.Coupled.Package.Id;
            return "Declared lumped body";
        }

        public static string DisplayName(ProjectPhysicalCatalogEntry descriptor, AssemblyComponent part)
        {
            if (part.Analog?.LinearPass != null)
            {
                var regulator = part.Analog.LinearPass;
                return (regulator.Sign > 0 ? "Positive" : "Negative")
                    + (regulator.Adjustable ? " adjustable linear regulator" : " fixed linear regulator")
                    + " · " + descriptor.Name;
            }
            if (part.Analog != null)
            {
                string friendly = AnalogName(part.Analog.Family);
                if (descriptor.Name == part.Analog.Family.ToString())
                    return friendly;
                if (part.Analog.Semiconductor != null)
                    return friendly + " · " + descriptor.Name;
            }
            return descriptor.Name;
        }

        private static string AnalogName(AssemblyAnalogFamily family)
        {
            switch (family)
            {
                case AssemblyAnalogFamily.Npn:
                    return "NPN bipolar transistor";
                case AssemblyAnalogFamily.Pnp:
                    return "PNP bipolar transistor";
                case AssemblyAnalogFamily.NMos:
                    return "N-channel MOSFET";
                case AssemblyAnalogFamily.PMos:
                    return "P-channel MOSFET";
                case AssemblyAnalogFamily.Igbt:
                    return "IGBT power transistor";
                case AssemblyAnalogFamily.ContactSwitch:
                    return "Mechanical contact switch";
                case AssemblyAnalogFamily.Transformer:
                    return "Coupled-winding transformer";
                case AssemblyAnalogFamily.ManualPotentiometer:
                    return "Manual potentiometer";
                case AssemblyAnalogFamily.IncandescentLamp:
                    return "Incandescent filament lamp";
                case AssemblyAnalogFamily.OperationalAmplifier:
                    return "Operational amplifier";
                case AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier:
                    return "Three-stage instrumentation amplifier";
                case AssemblyAnalogFamily.GeneralPurposeIc:
                    return "Finite-pin analog IC";
                case AssemblyAnalogFamily.BrushMotor:
                    return "Brushed DC motor";
                case AssemblyAnalogFamily.AutonomousChargePump:
                    return "Autonomous charge pump";
                case AssemblyAnalogFamily.OpticalCoupler:
                    return "Optical coupler";
                case AssemblyAnalogFamily.AnalogMultiplexer:
                    return "Analog signal multiplexer";
                case AssemblyAnalogFamily.TrackAndHold:
                    return "Analog track and hold";
                case AssemblyAnalogFamily.ThermoelectricModule:
                    return "Thermoelectric module";
                case AssemblyAnalogFamily.MovingCoilTransducer:
                    return "Moving-coil speaker";
                case AssemblyAnalogFamily.AvalancheShuntReference:
                    return "Avalanche shunt reference";
                case AssemblyAnalogFamily.PhotovoltaicJunction:
                    return "Photovoltaic cell";
                case AssemblyAnalogFamily.ElectrochemicalCell:
                    return "Electrochemical cell";
                case AssemblyAnalogFamily.PiezoelectricTransducer:
                    return "Piezoelectric transducer";
                case AssemblyAnalogFamily.ElectrostaticTransducer:
                    return "Electrostatic transducer";
                default:
                    return family.ToString();
            }
        }

        public static string DefaultSummary(AssemblyComponent part)
        {
            if (part.Analog?.Semiconductor != null)
                return part.Analog.Semiconductor.Model.Family + " · " + part.Analog.Semiconductor.Model.Polarity;
            if (part.Analog?.GeneralIc != null)
                return part.Analog.GeneralIc.Function.ToString();
            if (part.Analog?.LinearPass != null)
                return part.Analog.LinearPass.Adjustable ? "Adjustable · external divider" : "Fixed output · external load";
            if (part.Instrumented?.Buck != null)
                return "Existing finite switching model · external circuit terminals";
            if (part.Primitive.HasValue)
                return part.Value.Typ.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) + " " + part.Value.Unit;
            return "Saved educational defaults · edit after placement";
        }

        public static string Aliases(string family, string subgroup)
        {
            string key = family + " " + subgroup;
            if (key.Contains("Transistor", StringComparison.Ordinal))
                return "transistor semiconductor ترانزیستور نیمه هادی";
            if (key.Contains("Regulator", StringComparison.Ordinal))
                return "regulator power buck step-down dc dc switching supply رگولاتور تغذیه سوئیچینگ باک";
            if (key.Contains("Amplifier", StringComparison.Ordinal))
                return "opamp op-amp operational instrumentation amplifier تقویت کننده آپ امپ";
            if (key.Contains("Resistor", StringComparison.Ordinal))
                return "resistance ohm potentiometer variable trimmer مقاومت پتانسیومتر";
            if (key.Contains("Capacitor", StringComparison.Ordinal))
                return "capacitance ceramic electrolytic film multilayer خازن سرامیک الکترولیت";
            if (key.Contains("magnetics", StringComparison.Ordinal))
                return "inductor coil transformer winding choke سلف ترانس سیم پیچ";
            if (key.Contains("Diode", StringComparison.Ordinal))
                return "rectifier zener schottky junction دیود یکسوساز زنر";
            if (key.Contains("LED", StringComparison.Ordinal))
                return "light emitting diode RGB ال ای دی نور";
            if (key.Contains("Sensor", StringComparison.Ordinal))
                return "sensor temperature hall light photodiode حسگر سنسور دما";
            if (key.Contains("relay", StringComparison.OrdinalIgnoreCase))
                return "relay contact switch رله کلید کنتاکت";
            if (key.Contains("Thyristor", StringComparison.Ordinal))
                return "SCR TRIAC DIAC fuse thyristor تریستور ترایاک دیاک فیوز";
            if (key.Contains("Optical", StringComparison.Ordinal))
                return "optocoupler isolator optical اپتوکوپلر ایزولاتور";
            if (key.Contains("Timer", StringComparison.Ordinal))
                return "timer comparator oscillator تایمر مقایسه گر نوسان ساز";
            if (key.Contains("Cells", StringComparison.Ordinal))
                return "battery cell solar photovoltaic باتری سلول خورشیدی";
            if (key.Contains("Connector", StringComparison.Ordinal))
                return "connector plug socket کانکتور سوکت";
            return "analog component قطعه آنالوگ";
        }
    }
}
