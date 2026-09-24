// =====================================================================
// ENF OcsFFT — Core / Signals / TriggerProof.cs
// ---------------------------------------------------------------------------
// R172 (E4.7): THE TRIGGER PROOF PACK - the comparison data ENF asked
// for. On a free-running demo signal the trigger reactions cannot be
// EVALUATED (no reference, no verdict); this file is the designed,
// deterministic REFERENCE WAVEFORM plus the GOLDEN fire table for the
// whole R171 family catalog. The goldens were computed by an
// independent Python mirror (tools discipline: mirror-first, run
// BEFORE this file) and are pinned here as CONSTANTS - the self-test
// verifies ENGINE == PINNED, which is non-circular (the mirror, not
// the engine, authored the pins). The Oscilloscope's TRIGGER tab
// exposes the same pack ("Load signal" + "Run check") so the verdict
// is one click away without any hardware.
//
// The waveform (fs = 1000 Hz, 300 samples, every value an exact double:
// 0 / 0.5-step ramps / 5 / 6 / 10 - no float ambiguity anywhere):
//     0..10    0.0          the quiet start
//     11       5.0          fast rise, 1st half (0 -> 5)
//     12..41   10.0         the normal high pulse (31 ms)
//     42       5.0          fast fall, 1st half (10 -> 5)
//     43..59   0.0          the low gap
//     60       10.0         the GLITCH: a 1-sample full-height blip
//     61..79   0.0
//     80..99   (i-79)*0.5   the SLOW RISE (crosses 3 at 85, 5 at 89,
//                           7 at 93 - each EXACTLY on-sample: the
//                           at-level conventions are pinned, not avoided)
//     100..129 10.0         the long high
//     130..149 (150-i)*0.5  the SLOW FALL (crosses 7 at 136, 5 at 140,
//                           3 at 144 - again exactly on-sample)
//     150..169 0.0
//     170..175 6.0          the RUNT: rises above 3 (to 6), never
//                           above 7 - and AWAY from the 5-level
//                           machines (a plateau sitting exactly ON a
//                           level makes the hysteresis-0 machines
//                           oscillate: the mirror's first run caught
//                           exactly that in the original 5.0 draft)
//     176..199 0.0          quiet after the runt (24 ms)
//     200..279 the pulse train: high 10 ms / low 10 ms, except the
//              last high is 20 ms (260..279) - the inclusive
//              [20,80] ms pulse-width boundary pin
//     280..299 0.0          the tail
//
// The pinned goldens (mirror_r172.py, 15/15):
//   edge rising @5 V            [11,60,89,170,200,220,240,260]
//   pulse width 20..80 ms       [42,140,280]
//   window enter [3..7]         [11,42,85,136,170]
//   window exit [3..7]          [12,43,94,145,176]
//   runt positive 3<7           [176]
//   glitch any pulse <=10 ms    [61,176,210,220,230,240,250,260]
//   timeout >=20 ms @5 V        [31,81,109,160,196]
//   nth every 2nd rising @5     [60,170,220,260]
//   rise time 3->7 in 0..5 ms   [12,60,200,220,240,260]
//   fall time 7->3 in 0..5 ms   [43,61,210,230,250,280]
//   A->B rise@5,fall@5,<=30 ms  [61,176,210,230,250,280]
//   A->B no window, hold 50 ms  [42,176,250]
//   A->2xB fall@5,2nd fall@9    [132]
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One proof case: a family config plus its pinned fires.</summary>
    public sealed class TriggerProofCase
    {
        /// <summary>The human-readable family description.</summary>
        public string Name;
        /// <summary>Builds the trigger (fresh state every call).</summary>
        public Func<IStreamTrigger> Build;
        /// <summary>The pinned fire indices (mirror-authored constants).</summary>
        public int[] ExpectedFires;
    }

    /// <summary>
    /// The designed reference waveform + the golden fire table for the
    /// whole R171 trigger catalog. Pure data + builders - no engine
    /// logic lives here (the engines are judged, never trusted).
    /// </summary>
    public static class TriggerProof
    {
        /// <summary>The reference sample rate (1 sample = 1 ms).</summary>
        public const double SampleRateHz = 1000.0;

        /// <summary>The reference length in samples.</summary>
        public const int WaveformLength = 300;

        /// <summary>Build the reference waveform (deterministic, exact doubles).</summary>
        public static double[] BuildWaveform()
        {
            var x = new double[WaveformLength];
            for (int i = 12; i <= 41; i++) x[i] = 10.0;      // the normal high pulse
            x[11] = 5.0;                                     // fast rise 1st half
            x[42] = 5.0;                                     // fast fall 1st half
            x[60] = 10.0;                                    // the 1-sample glitch
            for (int i = 80; i <= 99; i++) x[i] = (i - 79) * 0.5;   // the slow rise
            for (int i = 100; i <= 129; i++) x[i] = 10.0;    // the long high
            for (int i = 130; i <= 149; i++) x[i] = (150 - i) * 0.5; // the slow fall
            for (int i = 170; i <= 175; i++) x[i] = 6.0;     // the runt plateau
            for (int i = 200; i <= 209; i++) x[i] = 10.0;    // the pulse train
            for (int i = 220; i <= 229; i++) x[i] = 10.0;
            for (int i = 240; i <= 249; i++) x[i] = 10.0;
            for (int i = 260; i <= 279; i++) x[i] = 10.0;    // the 20 ms tail pulse
            return x;   // every other sample stays 0.0
        }

        /// <summary>The one-line spec for the UI status line.</summary>
        public const string Spec =
            "quiet start | 31 ms pulse | 1 ms glitch | 20 ms slow rise/fall (crosses 3/5/7 on-sample)"
            + " | 6 ms runt at 6 V | 24 ms quiet | 10/10/10/20 ms pulse train";

        /// <summary>
        /// The 13 representative cases - one per R171 family (plus the
        /// holdoff variant), built from the SAME engines the live scope
        /// uses. Every ExpectedFires is a pinned constant, authored by
        /// the independent mirror.
        /// </summary>
        public static List<TriggerProofCase> BuildCases()
        {
            var cases = new List<TriggerProofCase>();
            cases.Add(new TriggerProofCase
            {
                Name = "edge rising @5 V",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new EdgeStreamTrigger(5.0, TriggerEdge.Rising);
                }),
                ExpectedFires = new int[] { 11, 60, 89, 170, 200, 220, 240, 260 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "pulse width high 20..80 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.Width,
                        Level = 5.0,
                        Polarity = WaveformPolarity.Positive,
                        Mode = WaveformWidthMode.Inside,
                        MinSeconds = 0.02,
                        MaxSeconds = 0.08
                    }, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 42, 140, 280 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "window enter [3..7]",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WindowTrigger(3.0, 7.0, WindowEvent.Enter);
                }),
                ExpectedFires = new int[] { 11, 42, 85, 136, 170 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "window exit [3..7]",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WindowTrigger(3.0, 7.0, WindowEvent.Exit);
                }),
                ExpectedFires = new int[] { 12, 43, 94, 145, 176 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "runt positive 3<7",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.Runt,
                        LowLevel = 3.0,
                        HighLevel = 7.0,
                        Polarity = WaveformPolarity.Positive
                    }, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 176 }
            });
            cases.Add(new TriggerProofCase
            {
                // The R152 engine documents glitch as 'a pulse (EITHER
                // polarity)' - the 10 ms LOW half-pulses of the train
                // qualify exactly like the high ones.
                Name = "glitch any pulse <=10 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.Glitch,
                        Level = 5.0,
                        Polarity = WaveformPolarity.Positive,
                        MaxSeconds = 0.01
                    }, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 61, 176, 210, 220, 230, 240, 250, 260 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "timeout >=20 ms @5 V",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.Timeout,
                        Level = 5.0,
                        MinSeconds = 0.02
                    }, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 31, 81, 109, 160, 196 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "nth edge every 2nd rising @5 V",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.NthEdge,
                        Level = 5.0,
                        Rising = true,
                        NthEdge = 2
                    }, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 60, 170, 220, 260 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "rise time 3->7 in 0..5 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(RiseFallRule(true), SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 12, 60, 200, 220, 240, 260 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "fall time 7->3 in 0..5 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new WaveformRuleStream(RiseFallRule(false), SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 43, 61, 210, 230, 250, 280 }
            });
            cases.Add(new TriggerProofCase
            {
                Name = "A->B rise@5 then fall@5 within 30 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new SequenceTrigger(EdgeChild(5.0, true), EdgeChild(5.0, false),
                        0.03, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 61, 176, 210, 230, 250, 280 }
            });
            cases.Add(new TriggerProofCase
            {
                // After the fire at 42 the holdoff window ALSO swallows
                // the arms at 60/89 (the children stay fed; the
                // sequencer never sees them) - the next arm outside the
                // window is 170 -> 176 -> 240 -> 250.
                Name = "A->B no window, holdoff 50 ms",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new SequenceTrigger(EdgeChild(5.0, true), EdgeChild(5.0, false),
                        double.PositiveInfinity, SampleRateHz, 0.05);
                }),
                ExpectedFires = new int[] { 42, 176, 250 }
            });
            cases.Add(new TriggerProofCase
            {
                // A = falling@5, B = falling@9: the only pair of B
                // events with no re-arming A between them sits in the
                // slow fall (the arms at 43/61 are same-sample A+B
                // pairs - count 1, then the A at 61 resets; from 140 on
                // every B is re-armed first) - only the 61 -> 132 pair
                // reaches 2.
                Name = "A->2xB fall@5 arms, 2nd fall@9",
                Build = new Func<IStreamTrigger>(delegate
                {
                    return new EventCountTrigger(EdgeChild(5.0, false), EdgeChild(9.0, false),
                        2, SampleRateHz, 0.0);
                }),
                ExpectedFires = new int[] { 132 }
            });
            return cases;
        }

        private static WaveformRule RiseFallRule(bool rise)
        {
            return new WaveformRule
            {
                Kind = rise ? WaveformRuleKind.RiseTime : WaveformRuleKind.FallTime,
                LowLevel = 3.0,
                HighLevel = 7.0,
                MinSeconds = 0.0,
                MaxSeconds = 0.005,
                Mode = WaveformWidthMode.Inside
            };
        }

        /// <summary>An edge-rule stream child (the R171 A/B factory's
        /// building block).</summary>
        private static WaveformRuleStream EdgeChild(double level, bool rising)
        {
            return new WaveformRuleStream(new WaveformRule
            {
                Kind = WaveformRuleKind.Edge,
                Level = level,
                Rising = rising
            }, SampleRateHz, 0.0);
        }
    }
}
