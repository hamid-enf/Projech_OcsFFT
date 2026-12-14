using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PeripheralIcContract
    {
        public static string Describe(GeneralIcModel model)
        {
            if(model==null||!PeripheralIcDefinition.IsPeripheral(model.Function))
                throw new ArgumentException("Actual peripheral construction required.");
            var text=new StringBuilder(PeripheralIcDefinition.Scope(model.Function)+"\n");
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            foreach(string pin in model.Pins) text.AppendLine(pin+": "+PeripheralIcDefinition.Role(model,pin));
            if(PowerTransferDefinition.IsTransfer(model.Function))
            {
                text.AppendLine(PowerTransferDefinition.Scope(model.Function));
                text.AppendLine("Explicit signed power pins, leakage to VSS and pin capacitance participate in full terminal/thermal work. No hidden transformer isolation or forced voltage source exists.");
                return text.ToString();
            }
            switch(model.Function)
            {
                case GeneralIcFunction.ParallelAdc8:
                    text.AppendLine("RESETN low aborts conversion and clears the result latch. START rising while idle samples actual AIN and actual VREF at that accepted endpoint. A START while busy is refused. RESET takes priority over an aperture or completion.");
                    text.AppendLine("Code = clamp(floor(256 * AIN / VREF), 0, 255). AIN above VREF saturates, but must remain inside actual operating rails. VREF must exceed the explicit minimum at the aperture. Full-scale code covers the top bin and overload region, not an exact reconstructed voltage.");
                    text.AppendLine("The numeric aperture has no separately claimed switched-capacitor field energy. Only explicit physical pin capacitances contribute to electrical storage. No hidden source supplies conversion charge.");
                    text.AppendLine("A scheduled completion after "+N(model.V("conversionSeconds"))+" s transfers sampled code to the result latch. The sampled reference is frozen only for this conversion decision; later AIN or VREF changes do not alter it.");
                    text.AppendLine("BUSY and Q0..Q7 use finite delayed output rail paths. OEN high disables Q outputs, not BUSY. Control-word bits 0..7=result, bit 8=busy, bit 9=output disable. Analog decision completion and delayed electrical output response are distinct.");
                    break;
                case GeneralIcFunction.ParallelDac8:
                    text.AppendLine("RESETN low clears the storage latch. Otherwise falling LOADN captures sampled D0..D7 subject to represented setup/hold support. EN controls the resistor network independently of stored code. Data changes alone do not update the latch.");
                    text.AppendLine("For bit k, a real resistor Rbase/2^k connects OUT to VREF for a one and VSS for a zero. Total enabled conductance is 255/Rbase. The unloaded ideal ratio is code/255, not code/256; loaded voltage is solved from actual reference, every resistor and external circuit.");
                    text.AppendLine("Effective enabled output resistance = "+N(PeripheralIcDefinition.DacOutputOhms(model))+" ohm. This is a passive divider, not a buffered DAC or arbitrary ideal voltage source. Actual reference loading must be supplied externally.");
                    text.AppendLine("EN low leaves eight finite off resistors to the selected reference/ground endpoints. Off leakage can remain code dependent. Declared input leakage, VREF bias and pin capacitance remain active.");
                    text.AppendLine("Control word bits 0..7=stored code; bit 8=network enabled. The bundled inertial delay controls resistor selection. External capacitance and finite source/load impedances determine analog settling.");
                    break;
                case GeneralIcFunction.SpiSram256:
                    text.AppendLine("Mode zero only: idle SCLK low, sample MOSI on accepted rising edges, update MISO request on falling edges, MSB first. CSN is active low. CS transitions while clock high, incomplete command/address/byte framing and unsupported opcodes are explicitly refused.");
                    text.AppendLine("0x06 WREN and 0x04 WRDI are command-only transactions committed at CS release. 0x05 reads status repeatedly: bit 1 reflects the write-enable latch, other bits zero. No busy/endurance/EEPROM operation is invented.");
                    text.AppendLine("0x03 plus one address byte reads sequential bytes. 0x02 plus one address byte writes one through 256 staged bytes only after a prior completed WREN. Eight-bit address wraps modulo 256. The complete write publishes atomically at accepted CS release and clears WEL.");
                    text.AppendLine("RESETN low aborts staged data and clears WEL but preserves powered SRAM cells. Actual power/thermal disable restores explicit power-up fill and aborts framing. This is intentionally volatile memory, not a nonvolatile manufacturer profile.");
                    text.AppendLine("MISO is finite tri-state outside read/status data. Idle external pull-up/down is a real separately wired element. Numeric cell changes consume no invented state energy; explicit idle/branch heat remains only an educational power approximation.");
                    text.AppendLine("Represented setup/hold, minimum alternating edge spacing and deselected recovery are checked. These cannot certify hidden pulses, actual bus contention tolerance, SPI mode 1/2/3, commercial timing or transistor-level memory power.");
                    break;
                case GeneralIcFunction.ExternalRampPwm:
                    text.AppendLine("EN and RESETN must both be high for GATE requests. DEMAND-RAMP-offset above half hysteresis sets the comparator; below negative half resets; inside it holds. RAMP is externally wired: there is no internal oscillator or automatic frequency/duty guarantee.");
                    text.AppendLine("CS >= currentSenseLimit latches FAULT. RESETN low clears the fault and gate request; otherwise fault dominates modulation. Current sense is a voltage input, not a hidden load-current measurement. A real external shunt/measurement network is required.");
                    text.AppendLine("GATE and FAULT are actual finite outputs, not commands that magically switch an unconnected power stage. Connect a supported external switching device and its actual load independently. No new converter topology is implied by this controller alone.");
                    break;
                case GeneralIcFunction.HBridgeDriver:
                    text.AppendLine("EN low coasts and clears the sense-fault latch. Otherwise CS >= bridgeSenseLimit latches fault and coasts. Fault remains until EN goes low, independently of input direction.");
                    text.AppendLine("With EN high and no fault: IN1/IN2=10 or 01 requests opposite finite rail connections; 00 brakes toward VSS; 11 brakes toward VDD. Each leg has finite source/sink resistance. Coast removes active paths but preserves declared leakage and pin capacitance.");
                    text.AppendLine("Any changed command immediately commits a coast word for the following interval, cancels pending drive and starts "+N(model.V("bridgeDeadSeconds"))+" s break-before-make. A new command restarts the dead interval. Final turn-on additionally sees the declared output delay.");
                    text.AppendLine("There are no body diodes, flyback clamps, mechanical inertia or motor back-EMF hidden in this macro. An inductive load without real external recirculation may leave the allowed rail envelope and is refused, not silently clamped.");
                    text.AppendLine("Word bits 0/1=leg-high requests; bit 2=coast; bit 3=fault. FAULT has its own finite push-pull path even when bridge legs coast. It is not a commercial open-drain nFAULT guarantee.");
                    break;
            }
            text.AppendLine("All state transitions concern accepted endpoints. No manufacturer PN/lifecycle/pinout, calibrated noise, INL/DNL, output damage, ESD or protection behavior is claimed. The geometry is an independent explanatory macro package.");
            return text.ToString();
        }
    }
}
