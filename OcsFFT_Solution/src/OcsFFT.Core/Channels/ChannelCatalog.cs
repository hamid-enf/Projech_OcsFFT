// =====================================================================
// ENF OcsFFT — Core / Channels / ChannelCatalog.cs
// ---------------------------------------------------------------------------
// The instrument channel architecture, fixed by ENF decision (2026-09-16),
// AMENDED by ENF decision (2026-10-01, the R253 two-channel law):
//
//   * 2 analog inputs   — the analog oscilloscope front-end (CH1..CH2).
//                         The board round evidence: at 2 channels the machine
//                         holds fps 38-46 with drop=0 and zero wire gaps,
//                         while the third channel costs the whole margin
//                         (the 2.0M sender ceiling splits 3 ways). The
//                         commercial two-channel logic analyzers set the
//                         precedent; CH3/CH4 are retired everywhere.
//   * 16 digital inputs — logic-style capture (an SPI bus needs 4 lines;
//                         protocol decoding arrives later, logic-analyzer
//                         style, exactly like the commercial LA tools)
//   * 2 analog outputs  — the TWO INDEPENDENT DAC channels of ENF's
//                         output architecture decision (R212/SL-1): each
//                         channel generates any signal shape on its own;
//                         the R165 coherent pair drives them when the
//                         channels are coupled (one shared phase origin)
//   * 16 digital outputs — the output latch: every line independently a
//                         held LATCH level or a PWM train (frequency +
//                         duty), plus pattern playback (bitmask bus
//                         states) — see Signals/OutputRack.cs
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
        /// <summary>Analog input channels of the analog oscilloscope —
        /// 2, the R253 law (ENF decision 2026-10-01): the two-channel
        /// front end holds the fps target with margin; CH3/CH4 are gone
        /// from the UI, the run config and the math preset together.</summary>
        public const int AnalogInputCount = 2;

        /// <summary>The two independent DAC output channels (AO1, AO2) —
        /// ENF's output architecture decision (R212/SL-1).</summary>
        public const int AnalogOutputCount = 2;

        /// <summary>Digital input lines (logic capture / decoding) — 16, the bench standard.</summary>
        public const int DigitalInputCount = 16;

        /// <summary>Digital output lines (PWM / pattern generation) — 16, the bench standard.</summary>
        public const int DigitalOutputCount = 16;

        /// <summary>Valid bitmask for the 16 digital input lines (0xFFFF).</summary>
        public const uint DigitalInputMask = (1 << DigitalInputCount) - 1;

        /// <summary>Valid bitmask for the 16 digital output lines (0xFFFF).</summary>
        public const uint DigitalOutputMask = (1 << DigitalOutputCount) - 1;

        /// <summary>CH1..CH2</summary>
        public static string AnalogInputName(int index)
        {
            CheckIndex(index, AnalogInputCount, "analog input");
            return "CH" + (index + 1);
        }

        /// <summary>AO1..AO2 — the independent DAC outputs.</summary>
        public static string AnalogOutputName(int index)
        {
            CheckIndex(index, AnalogOutputCount, "analog output");
            return "AO" + (index + 1);
        }

        /// <summary>D0..D15</summary>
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

        public static bool IsValidAnalogOutput(int index)
        {
            return index >= 0 && index < AnalogOutputCount;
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
                   AnalogOutputCount + " analog out (AO1..AO" + AnalogOutputCount + ") · " +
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
