// =====================================================================
// ENF OcsFFT — Core / Channels / ChannelCatalog.cs
// ---------------------------------------------------------------------------
// The instrument channel architecture, fixed by ENF decision (2026-09-16),
// AMENDED by ENF decision (2026-10-01, the R253 two-channel law):
//   — SUPERSEDED 2026-11-26 by the THREE-CHANNEL law (3-phase):
//
//   * 3 analog inputs   — the analog oscilloscope front-end (CH1..CH3).
//                         Three-phase power (120 deg) requires CH3.
//                         The board HAS three ADC engines (ADC3/PF7 CH1,
//                         ADC2/PA6 CH2, ADC1/PA3 CH3) sharing TIM6_TRGO
//                         for 0 ns inter-channel skew. Link budget at 3×
//                         3MS/s = 9 MB/s exceeds 6.2 MB/s measured, so the
//                         host caps per-channel rate honestly; the two-
//                         channel margin comment is retained for history.
//                         CH4 remains retired; CH1..CH3 are the live set.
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
        /// 3, the THREE-CHANNEL law (2026-11-26, three-phase): CH1..CH3
        /// live, CH4 retired. The two-channel margin history (R253) is
        /// kept in the file header.</summary>
        public const int AnalogInputCount = 3;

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

        /// <summary>CH1..CH3</summary>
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
