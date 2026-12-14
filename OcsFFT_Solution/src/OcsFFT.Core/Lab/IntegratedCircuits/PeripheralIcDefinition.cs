using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public static class PeripheralIcDefinition
    {
        public const int ByteMask=255;
        public const int AdcBusyBit=256;
        public const int BridgeCoastBit=4;
        public static bool IsPeripheral(GeneralIcFunction function)
        {
            return function==GeneralIcFunction.ParallelAdc8
                ||function==GeneralIcFunction.ParallelDac8
                ||function==GeneralIcFunction.SpiSram256
                ||function==GeneralIcFunction.ExternalRampPwm
                ||function==GeneralIcFunction.HBridgeDriver
                ||PowerTransferDefinition.IsTransfer(function);
        }
        public static IReadOnlyList<InstrumentedRule> Rules(GeneralIcFunction function)
        {
            var values=new List<InstrumentedRule>();
            if(PowerTransferDefinition.IsTransfer(function)) values.AddRange(PowerTransferDefinition.Rules(function));
            if(function==GeneralIcFunction.ParallelAdc8)
            {
                values.Add(Rule("conversionSeconds","s",1e-9,1,12e-6,"Accepted start-to-conversion completion latency; no continuous SAR switching waveform is claimed"));
                values.Add(Rule("referenceMinimum","V",1e-6,100,.1,"Minimum actual positive VREF at an ADC aperture"));
                values.Add(Rule("acquisitionSeconds","s",0,1,1e-6,"Minimum represented time between ADC apertures, not an analog settling certificate"));
            }
            if(function==GeneralIcFunction.ParallelDac8)
            {
                values.Add(Rule("dacBaseOhms","ohm",1,1e12,128000,"Bit zero branch resistance; bit k uses this resistance / 2^k"));
                values.Add(Rule("referenceLoadOhms","ohm",1,1e15,1e8,"Independent VREF-to-VSS reference bias resistance"));
            }
            if(function==GeneralIcFunction.SpiSram256)
            {
                values.Add(Rule("initialMemoryByte","1",0,255,0,"Explicit repeated volatile SRAM initialization byte; no EEPROM retention is claimed"));
                values.Add(Rule("spiSetupSeconds","s",0,1,2e-7,"Represented MOSI and CS setup before sampled rising SCLK"));
                values.Add(Rule("spiHoldSeconds","s",0,1,2e-7,"Represented MOSI and CS hold after sampled rising SCLK"));
                values.Add(Rule("spiHalfPeriodSeconds","s",1e-10,1,2e-6,"Minimum represented separation between alternating SCLK edges"));
                values.Add(Rule("spiSelectRecoverySeconds","s",0,1,2e-6,"Minimum represented deselected interval between transactions"));
            }
            if(function==GeneralIcFunction.ExternalRampPwm)
            {
                values.Add(Rule("pwmOffset","V",-10,10,0,"Independent demand-minus-ramp comparator offset"));
                values.Add(Rule("pwmHysteresis","V",0,10,.01,"Full comparator hysteresis; external actual ramp sets modulation timing"));
                values.Add(Rule("currentSenseLimit","V",1e-6,100,.5,"Actual CS comparator trip voltage; no hidden current source or sense resistor"));
            }
            if(function==GeneralIcFunction.HBridgeDriver)
            {
                values.Add(Rule("bridgeDeadSeconds","s",1e-9,.1,4e-6,"Accepted direction/coast command change starts break-before-make interval"));
                values.Add(Rule("bridgeSenseLimit","V",1e-6,100,.5,"Actual CS trip voltage; fault latches until EN is low"));
            }
            return values.AsReadOnly();
        }
        public static void Pins(GeneralIcFunction function,List<string> inputs,List<string> outputs,List<string> analog)
        {
            switch(function)
            {
                case GeneralIcFunction.FloatingPowerSwitch:
                case GeneralIcFunction.PiecewisePowerRectifier:
                    PowerTransferDefinition.Pins(function,inputs,analog);
                    break;
                case GeneralIcFunction.ParallelAdc8:
                    inputs.AddRange(new[] {"START","OEN","RESETN"});
                    analog.AddRange(new[] {"AIN","VREF"});
                    outputs.AddRange(Enumerable.Range(0,8).Select(i=>"Q"+i));
                    outputs.Add("BUSY");
                    break;
                case GeneralIcFunction.ParallelDac8:
                    inputs.AddRange(Enumerable.Range(0,8).Select(i=>"D"+i));
                    inputs.AddRange(new[] {"LOADN","RESETN","EN"});
                    analog.AddRange(new[] {"VREF","OUT"});
                    break;
                case GeneralIcFunction.SpiSram256:
                    inputs.AddRange(new[] {"CSN","SCLK","MOSI","RESETN"});
                    outputs.Add("MISO");
                    break;
                case GeneralIcFunction.ExternalRampPwm:
                    inputs.AddRange(new[] {"EN","RESETN"});
                    analog.AddRange(new[] {"RAMP","DEMAND","CS"});
                    outputs.AddRange(new[] {"GATE","FAULT"});
                    break;
                case GeneralIcFunction.HBridgeDriver:
                    inputs.AddRange(new[] {"EN","IN1","IN2"});
                    analog.Add("CS");
                    outputs.AddRange(new[] {"OUT1","OUT2","FAULT"});
                    break;
                default:
                    throw new ArgumentException("An explicit peripheral function is required.");
            }
        }
        public static int Quantize(double signal,double reference)
        {
            if(!double.IsFinite(signal)||!double.IsFinite(reference)||reference<=0)
                throw new ArgumentException("Finite actual signal and positive sampled reference required.");
            if(signal<=0) return 0;
            if(signal>=reference) return ByteMask;
            return Math.Min(ByteMask,(int)Math.Floor(256*signal/reference));
        }
        public static double CodeLowerFraction(int code)
        {
            RequireByte(code);
            return code/256.0;
        }
        public static double CodeUpperFraction(int code)
        {
            RequireByte(code);
            return (code+1)/256.0;
        }
        public static double DacUnloadedFraction(int code)
        {
            RequireByte(code);
            return code/255.0;
        }
        public static double DacOutputOhms(GeneralIcModel model)
        {
            if(model.Function!=GeneralIcFunction.ParallelDac8)
                throw new ArgumentException("Actual weighted-resistor DAC required.");
            return model.V("dacBaseOhms")/255;
        }
        public static void RequireByte(int value)
        {
            if(value<0||value>ByteMask) throw new ArgumentException("An explicit eight-bit word is required.");
        }
        public static void Validate(GeneralIcModel model)
        {
            if(!IsPeripheral(model.Function)) return;
            if(model.V("offOhms")<=Math.Max(model.V("outputHighOhms"),model.V("outputLowOhms")))
                throw new ArgumentException("Peripheral disabled paths must have greater resistance than either explicitly active output path.");
            double initial=model.V("initialOutputWord");
            if(model.Function==GeneralIcFunction.FloatingPowerSwitch&&initial>1||model.Function==GeneralIcFunction.PiecewisePowerRectifier&&initial!=0)
                throw new ArgumentException("Explicit transfer-switch initial state is one bit; passive rectifier has no invented output word.");
            if(model.Function==GeneralIcFunction.FloatingPowerSwitch)
                foreach(double kelvin in new[] {model.V("minimumKelvin"),model.V("maximumKelvin")})
                    if(model.V("offOhms")<=PowerTransferDefinition.Resistance(model,kelvin))
                        throw new ArgumentException("Power-switch off resistance must exceed its active R(T) throughout retained thermal support.");
            if(model.Function==GeneralIcFunction.ExternalRampPwm&&initial>1)
                throw new ArgumentException("PWM initial storage is one comparator bit; initial fault is separately reset.");
            if(model.Function==GeneralIcFunction.HBridgeDriver&&initial>3)
                throw new ArgumentException("Initial bridge direction word has exactly two explicit leg bits.");
            if(model.Function==GeneralIcFunction.SpiSram256&&initial!=0)
                throw new ArgumentException("SPI MISO must initialize deselected and disabled, not with an invented active response.");
            if(model.Function==GeneralIcFunction.SpiSram256)
            {
                double fill=model.V("initialMemoryByte");
                if(fill!=Math.Truncate(fill)) throw new ArgumentException("Explicit integral SRAM initialization byte required.");
            }
            if(model.Function==GeneralIcFunction.ParallelAdc8)
            {
                if(model.V("referenceMinimum")>model.V("minimumSupply"))
                    throw new ArgumentException("ADC minimum reference must remain physically reachable at minimum powered supply.");
            }
            if(model.Function==GeneralIcFunction.ParallelDac8)
            {
                double smallest=model.V("dacBaseOhms")/128;
                if(!double.IsFinite(smallest)||smallest<=0)
                    throw new ArgumentException("Every actual weighted DAC branch resistance must remain strictly positive.");
            }
        }
        public static string Role(GeneralIcModel model,string pin)
        {
            if(PowerTransferDefinition.IsPowerTerminal(model.Function,pin)) return "Actual signed through-power terminal, with explicitly retained leakage and capacitance to VSS; not an isolated ideal switch";
            if(pin=="VDD") return "Actual positive operating supply; finite idle current";
            if(pin=="VSS") return "Actual supply and logic reference";
            if(model.Function==GeneralIcFunction.ParallelDac8&&pin=="OUT")
                return "Passive weighted-resistor summing node, not a buffered or forced voltage";
            if(pin=="VREF") return "Actual independently wired analog reference, with retained pin capacitance and leakage";
            if(model.Function==GeneralIcFunction.HBridgeDriver&&pin.StartsWith("OUT",StringComparison.Ordinal))
                return "Finite source/sink half bridge; coast and fault remove both active paths";
            if(model.OutputPins.Contains(pin)) return "Actual finite electrical output path with rail-dependent loading";
            if(model.DigitalInputs.Contains(pin)) return "Accepted sampled logic input; gray band preserves prior state";
            if(model.AnalogPins.Contains(pin)) return "Actual analog input node; no hidden generator";
            throw new ArgumentException("Existing peripheral pin required.");
        }
        public static string Scope(GeneralIcFunction function)
        {
            if(PowerTransferDefinition.IsTransfer(function)) return PowerTransferDefinition.Scope(function);
            return function switch {
                GeneralIcFunction.ParallelAdc8=>"Educational eight-bit parallel unipolar converter. Samples the accepted START aperture; conversion latency and delayed finite digital outputs are explicit. No calibrated acquisition charge, SAR charge redistribution, INL/DNL, noise or commercial pinout.",
                GeneralIcFunction.ParallelDac8=>"Educational latched eight-branch resistor DAC. Actual VREF supplies output power through code-selected finite resistors. Output loading and external filtering are solved, not hidden behind a forced ideal voltage. No buffer or commercial DAC accuracy is implied.",
                GeneralIcFunction.SpiSram256=>"Educational 256-byte volatile mode-zero SPI memory with explicit byte framing, write-enable latch, sequential addressing and accepted-bit timing. Not a 25xx EEPROM, flash or nonvolatile endurance model.",
                GeneralIcFunction.ExternalRampPwm=>"Educational external-ramp PWM comparator/controller. Actual RAMP, DEMAND and current-sense pins drive finite delayed outputs; no hidden oscillator, switch, magnetics or output-voltage feedback loop.",
                GeneralIcFunction.HBridgeDriver=>"Educational finite two-leg bridge with coast/brake/direction, accepted dead time and external current-sense latch. Not a motor mechanical model, body-diode clamp, flyback protection or manufacturer driver profile.",
                _=>throw new ArgumentException("Peripheral scope required.")
            };
        }
    }
}
