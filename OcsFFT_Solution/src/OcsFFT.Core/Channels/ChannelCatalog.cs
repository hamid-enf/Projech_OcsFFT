// =====================================================================
// ENF OcsFFT — Core / Channels / ChannelCatalog.cs
// ---------------------------------------------------------------------------
// The instrument channel architecture, fixed by ENF decision (2026-09-16):
//
//   * 4 analog inputs   — the analog oscilloscope front-end (CH1..CH4)
//   * 16 digital inputs — logic-style capture (an SPI bus needs 4 lines;
//                         protocol decoding arrives later, logic-analyzer
//                         style, exactly like the commercial LA tools)
//   * 16 digital outputs — 0/1 generation with per-line PWM frequency and
//                         duty, or pattern playback (bitmask bus states)
//
// The constants live in Core (not in UI) so every layer — capture pipeline,
// licence limits, workbench UI, future transport framing — agrees on ONE
// set of numbers. The physical wiring/source side is deliberately NOT
// designed yet (Phase 7, protocol last) — this catalogue describes the
// workbench's channel model, not the hardware pinout.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Channels
{
    public static class ChannelCatalog
    {
        /// <summary>Analog input channels of the analog oscilloscope.</summary>
        public const int AnalogInputCount = 4;

        /// <summary>Digital input lines (logic capture / decoding) — 16, the bench standard.</summary>
        public const int DigitalInputCount = 16;

        /// <summary>Digital output lines (PWM / pattern generation) — 16, the bench standard.</summary>
        public const int DigitalOutputCount = 16;

        /// <summary>Valid bitmask for the 16 digital input lines (0xFFFF).</summary>
        public const uint DigitalInputMask = (1 << DigitalInputCount) - 1;

        /// <summary>Valid bitmask for the 16 digital output lines (0xFFFF).</summary>
        public const uint DigitalOutputMask = (1 << DigitalOutputCount) - 1;

        /// <summary>CH1..CH4</summary>
        public static string AnalogInputName(int index)
        {
            CheckIndex(index, AnalogInputCount, "analog input");
            return "CH" + (index + 1);
        }

        /// <summary>D0..D9</summary>
        public static string DigitalInputName(int index)
        {
            CheckIndex(index, DigitalInputCount, "digital input");
            return "D" + index;
        }

        /// <summary>OUT0..OUT9</summary>
        public static string DigitalOutputName(int index)
        {
            CheckIndex(index, DigitalOutputCount, "digital output");
            return "OUT" + index;
        }

        public static bool IsValidAnalogInput(int index)
        {
            return index >= 0 && index < AnalogInputCount;
        }

        public static bool IsValidDigitalInput(int index)
        {
            return index >= 0 && index < DigitalInputCount;
        }

        public static bool IsValidDigitalOutput(int index)
        {
            return index >= 0 && index < DigitalOutputCount;
        }

        /// <summary>One-line description of the whole channel model.</summary>
        public static string Describe()
        {
            return AnalogInputCount + " analog in (CH1..CH" + AnalogInputCount + ") · " +
                   DigitalInputCount + " digital in (D0..D" + (DigitalInputCount - 1) + ") · " +
                   DigitalOutputCount + " digital out (OUT0..OUT" + (DigitalOutputCount - 1) + ")";
        }

        private static void CheckIndex(int index, int count, string what)
        {
            if (index < 0 || index >= count)
            {
                throw new ArgumentOutOfRangeException("index",
                    what + " index must be 0.." + (count - 1) + ", got " + index);
            }
        }
    }
}
