using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class GeneralIcLogicContract
    {
        public static string Describe(GeneralIcModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent educational IC pin/logic contract / "+model.Function+"\n");
            text.AppendLine(model.Describe());
            text.AppendLine("All terminals: "+string.Join(", ",model.Pins));
            text.AppendLine("Sampled digital inputs: "+string.Join(", ",model.DigitalInputs));
            text.AppendLine("Physical output terminals: "+string.Join(", ",model.OutputPins));
            text.AppendLine("Analog/control terminals: "+string.Join(", ",model.AnalogPins));
            text.AppendLine("Relative input thresholds: low <= "+N(model.V("inputLowFraction"))+" * actual supply; high >= "+N(model.V("inputHighFraction"))+" * actual supply");
            text.AppendLine("Declared rising/falling inertial delays = "+N(model.V("delayRise"))+" / "+N(model.V("delayFall"))+" s from an accepted decision, not from an unresolved physical input crossing.");
            text.AppendLine("A vector word change is bundled at the maximum applicable rising/falling delay, with no fabricated per-bit skew. Narrow requests may cancel pending output changes. Endpoint word ordering and event receipts are inspectable.");
            if(PeripheralIcDefinition.IsPeripheral(model.Function))
            {
                text.AppendLine(PeripheralIcContract.Describe(model));
                return text.ToString();
            }
            switch(model.Function)
            {
                case GeneralIcFunction.TimerLatch:
                    text.AppendLine("RESET low dominates. Otherwise THRESH >= actual CTRL resets; otherwise TRIG < actual CTRL/2 sets; otherwise latch holds. Reset dominates the simultaneous comparator condition. CTRL is physically loaded by actual VDD-to-CTRL and CTRL-to-VSS divider branches; discharge is a finite resistor controlled by delayed output.");
                    text.AppendLine("Astable/monostable/PWM behavior must emerge from actual external RC/trigger/control/reset wiring. No fixed oscillator frequency, hidden timing capacitor or ideal discharge switch is inserted.");
                    break;
                case GeneralIcFunction.OpenDrainComparator:
                    text.AppendLine("INP-INN-offset above +hysteresis/2 requests an open collector/drain output. Below -hysteresis/2 requests finite sink conduction; inside the band the latch holds. There is no output source transistor. An external actual pull-up determines high voltage, loading and rise behavior.");
                    break;
                case GeneralIcFunction.DFlipFlop:
                    text.AppendLine("Active-low RESETN/SETN are asynchronous sampled controls and dominate the sampled rising CLK edge. Simultaneous active SET/RESET is refused. Q and QN are complementary finite output rail paths after the declared bundled delay. Data setup/hold and active clock separation are checked at represented endpoints only.");
                    break;
                case GeneralIcFunction.ShiftRegister8:
                    text.AppendLine("Rising SCLK shifts SER into bit 0 and moves prior bits toward bit 7. Active-low CLEARN clears only the shift bank; the storage/output bank is independent. Rising RCLK transfers shift contents to storage. Coincident sampled shift/storage edges are refused because their physical ordering is unresolved. OEN high tri-states Q0..Q7 but not serial out; all disabled paths retain finite declared leakage.");
                    text.AppendLine("The driven word uses bits 0..7 for parallel storage outputs, bit 8 for delayed serial out and bit 9 for output-disable control. This is an educational single-bank contract, not a manufacturer HC595 startup/timing/package profile.");
                    break;
                case GeneralIcFunction.BilateralSwitch:
                    text.AppendLine("Sampled EN high requests an actual finite bilateral A-to-B resistor. EN low requests finite off leakage. Signal currents can flow in either direction within actual rails; actual input leakage, pin C and R(T) remain independent. No ideal voltage follower, charge injection or unretained channel bandwidth is fabricated.");
                    break;
                case GeneralIcFunction.AnalogMux4:
                    text.AppendLine("Sampled EN high enables the selected channel index A0+2*A1. COM connects through finite R(T) to that X pin; every other branch has explicit finite off resistance. EN low leaves all branches in off leakage. Address/enable changes are a bundled delayed control word, not a calibrated break-before-make sequence or glitch model.");
                    break;
                default:
                    text.AppendLine("Combinational stable-input truth table (not analog edge timing):");
                    text.AppendLine("A | B | requested OUT");
                    foreach(bool a in new[] {false,true})
                        foreach(bool b in model.Function==GeneralIcFunction.SchmittInverter?new[] {false}:new[] {false,true})
                            text.AppendLine((a?"1":"0")+" | "+(model.Function==GeneralIcFunction.SchmittInverter?"unused":b?"1":"0")+" | "+(model.Gate(a,b)?"1":"0"));
                    text.AppendLine("Output truth does not impose a fixed rail voltage. Actual finite source/sink resistances, external loading and pin capacitance determine real output voltages/currents.");
                    break;
            }
            text.AppendLine("Power-off or thermal disable resets volatile memory explicitly and cancels pending output decisions. Leakage/divider/input resistor branches still physically exist; disabled does not mean certified zero current or reverse-current protection.");
            text.AppendLine("No commercial part number is bound to this contract. Multi-gate commercial packages require explicit independent channels and original package pin functions; a one-gate macro is not an entire HC00 or CD4011 chip.");
            return text.ToString();
        }
    }
}
