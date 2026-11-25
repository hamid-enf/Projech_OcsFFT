// =====================================================================
// ENF OcsFFT — Core / Signals / DecodeViewSet.cs
// ---------------------------------------------------------------------------
// R655 — R-04 and B-6, which are one feature seen from two sides:
//
//   R-04  «نماهای Raw/Decoded/Timing و waveform بازسازی‌شده با provenance
//          و انتقال بدون restart کامل نشده‌اند.»
//   B-6   «نماهای raw و decode فعلی مقداری دارند؛ Timing مستقل، سوئیچ
//          بی‌وقفه و provenance کامل نیست.»
//
// Both rows credit what exists: the Logic Analyzer really does show
// raw lanes and a decoded table. Both name the same three holes —
// a Timing view that is its own thing, a switch that does not
// interrupt the capture, and provenance that reaches every view
// instead of one column of one table.
//
// WHAT WAS ACTUALLY WRONG
// -----------------------
//   1. THE THIRD VIEW WAS A DOCK MODE, NOT A VIEW. The window has
//      three dock buttons (Protocol Decode / Glitch & Pins /
//      Timing & Stats) and four tabs (Decode rows / Measurements /
//      Lanes / Lane stats). "Timing" is a PANEL, next to the chart,
//      sharing the chart's state. A Timing VIEW answers a different
//      question — where are the observed edges and what are the
//      intervals between them — and it has to be able to say that
//      about the same window the other two views are showing.
//   2. PROVENANCE REACHED EXACTLY ONE SURFACE. _decodeSourceActual is
//      appended to the Source column of the decoded table and nowhere
//      else. The raw lanes drawn from a rebuilt clock looked exactly
//      like the raw lanes that were received. A drawing that cannot be
//      told from a measurement is the one thing this project refuses.
//   3. "WITHOUT RESTART" WAS NEVER STATED, SO IT WAS NEVER TESTED.
//      Nothing in the window tore the capture down on a dock-mode
//      change — but nothing said it must not, either, and a law that
//      is only an accident of the current code is not a law. R-04
//      asks for it in writing.
//
// THE CONTRACT
// ------------
//   * DecodeView — Raw, Decoded, Timing. Three, named.
//   * ViewClaims — what each view is ALLOWED to assert under the
//     decode source in force. This is the part that makes provenance
//     structural instead of decorative: under a board source the raw
//     view may not claim measured lane samples, because they were
//     never sent, and under a rebuilt clock the clock lane is marked
//     drawn in every view that shows it.
//   * DecodeViewSwitch.Switch — the restart-free transition, which
//     returns the new state AND the fact that no restart was needed.
//     It carries SessionId and Running through unchanged; a switch
//     that changed either would be a restart by another name.
//   * TimingRun / TimingView.Build — intervals between OBSERVED
//     transitions only. Never a word's duration divided by its bit
//     count: that is B-7's law, and the Timing view is the single
//     most tempting place in the app to break it.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The three views over one capture.</summary>
    public enum DecodeView
    {
        /// <summary>The lane waveforms themselves.</summary>
        Raw = 0,
        /// <summary>The decoder's rows.</summary>
        Decoded = 1,
        /// <summary>Observed transitions and the intervals between
        /// them — its own view, not a panel beside the chart.</summary>
        Timing = 2
    }

    /// <summary>Where one interval's boundaries came from. A Timing
    /// view that cannot say this is a drawing with numbers on it.</summary>
    public enum TimingEvidence
    {
        /// <summary>Both boundaries are transitions seen in the
        /// capture. The only kind that is a measurement.</summary>
        Observed = 0,
        /// <summary>A boundary is laid out from a configured rate
        /// starting at an observed edge (UART's cells, and DMX's).
        /// A guide — B-7's own word.</summary>
        DerivedFromConfig = 1,
        /// <summary>The lane itself is drawn from a configured
        /// frequency and was never received (the rebuilt clock).</summary>
        Drawn = 2
    }

    /// <summary>One interval of one lane, with its evidence.</summary>
    public struct TimingRun
    {
        public int Lane;
        public int Level;
        public long FirstSample;
        public long LastSample;
        public double StartSeconds;
        public double EndSeconds;
        public TimingEvidence Evidence;

        public double DurationSeconds { get { return EndSeconds - StartSeconds; } }
    }

    /// <summary>What a view may assert, given the source in force.</summary>
    public sealed class ViewClaims
    {
        /// <summary>The view this describes.</summary>
        public DecodeView View;

        /// <summary>True when what is on screen is measured data.</summary>
        public bool ShowsMeasuredData;

        /// <summary>True when at least one lane on screen is drawn.</summary>
        public bool ContainsDrawnLane;

        /// <summary>The provenance word for this view: "host",
        /// "board" or "reconstructed" — the same word on all three,
        /// because they are all showing one capture.</summary>
        public string SourceLabel = "host";

        /// <summary>The sentence the view prints about itself. Never
        /// empty for a view that is not showing measured data.</summary>
        public string Note = string.Empty;

        public override string ToString()
        {
            return View + " · " + SourceLabel + (Note.Length == 0 ? "" : " · " + Note);
        }
    }

    /// <summary>A view session: which view, over which capture, while
    /// the instrument runs.</summary>
    public struct DecodeViewState
    {
        public DecodeView View;
        /// <summary>The capture session. A switch must not change it —
        /// that is what "without restart" means in one field.</summary>
        public long SessionId;
        /// <summary>True while the capture is running.</summary>
        public bool Running;
        /// <summary>The source in force, as the arbiter decided it.</summary>
        public DecodeSource Source;
    }

    /// <summary>The switch, and the claims each view is allowed.</summary>
    public static class DecodeViewSwitch
    {
        /// <summary>Change the view. SessionId and Running come through
        /// untouched and <paramref name="restartRequired"/> is always
        /// false: there is no state in a view that the capture owns, so
        /// there is nothing a switch could need to rebuild. Stated here
        /// so it can be tested rather than hoped for.</summary>
        public static DecodeViewState Switch(DecodeViewState from, DecodeView to,
            out bool restartRequired, out string note)
        {
            DecodeViewState next = from;
            next.View = to;
            restartRequired = false;
            note = from.View == to
                ? string.Empty
                : "view: " + from.View + " \u2192 " + to
                    + (from.Running ? " · the capture kept running" : "");
            return next;
        }

        /// <summary>What <paramref name="view"/> may claim under
        /// <paramref name="decision"/>.</summary>
        public static ViewClaims ClaimsFor(DecodeView view, DecodeSourceDecision decision)
        {
            ViewClaims c = new ViewClaims();
            c.View = view;
            if (decision == null)
            {
                c.ShowsMeasuredData = true;
                return c;
            }
            c.SourceLabel = decision.Label;
            bool lanesOnWire = decision.RawLanesOnWire;
            bool clockDrawn = decision.ClockIsDrawn;
            c.ContainsDrawnLane = clockDrawn && view != DecodeView.Decoded;

            if (view == DecodeView.Raw)
            {
                c.ShowsMeasuredData = lanesOnWire;
                c.Note = decision.RawWindowNote;
                return c;
            }
            if (view == DecodeView.Decoded)
            {
                // The rows are real either way — the question is who
                // produced them, and the label already answers it.
                c.ShowsMeasuredData = true;
                c.Note = lanesOnWire
                    ? string.Empty
                    : "rows decoded on the board; the lanes behind them were not sent";
                return c;
            }
            // Timing.
            c.ShowsMeasuredData = lanesOnWire;
            if (!lanesOnWire)
            {
                c.Note = clockDrawn
                    ? "intervals on the clock lane are DRAWN from the configured "
                      + "frequency — they measure the setting, not the wire"
                    : "no lanes were received, so these intervals come from the "
                      + "board's frame boundaries, not from transitions seen here";
            }
            return c;
        }

        /// <summary>The evidence a lane's intervals carry under a
        /// source. One function so the three views cannot disagree.
        ///
        /// <para>R747 (LA logic audit L2): this answers a PER-LANE
        /// question and must be called per lane. The Timing view's bar
        /// summarizes a table of EVERY lane, so it calls
        /// <see cref="EvidenceForView"/> instead — calling this one with
        /// a constant `false` answered "no lane here is drawn" for a
        /// table that contains the drawn lane, which is the reading the
        /// header of this file was written to forbid.</para></summary>
        public static TimingEvidence EvidenceFor(DecodeSourceDecision decision,
            bool isRebuiltClockLane)
        {
            if (decision == null) return TimingEvidence.Observed;
            if (decision.ClockIsDrawn && isRebuiltClockLane) return TimingEvidence.Drawn;
            if (!decision.RawLanesOnWire) return TimingEvidence.DerivedFromConfig;
            return TimingEvidence.Observed;
        }

        /// <summary>R747: the evidence for a whole VIEW whose surface
        /// shows more than one lane. When any lane on it is drawn, the
        /// view CONTAINS a drawing and says so — the weaker per-lane
        /// answer would be technically true per row and false for the
        /// table the user is reading.</summary>
        public static TimingEvidence EvidenceForView(DecodeView view,
            DecodeSourceDecision decision)
        {
            if (decision == null) return TimingEvidence.Observed;
            if (view == DecodeView.Decoded) return TimingEvidence.Observed;
            if (decision.ClockIsDrawn) return TimingEvidence.Drawn;
            if (!decision.RawLanesOnWire) return TimingEvidence.DerivedFromConfig;
            return TimingEvidence.Observed;
        }

        /// <summary>R747: the word the bar shows. The enum's own name is
        /// an internal spelling ("DerivedFromConfig"); a readout that
        /// prints it is the same defect as a drawing that cannot be told
        /// from a measurement.</summary>
        public static string Describe(TimingEvidence evidence)
        {
            if (evidence == TimingEvidence.Observed)
                return "observed transitions only";
            if (evidence == TimingEvidence.Drawn)
                return "the clock lane is DRAWN from the configured frequency, not received";
            return "boundaries derived from the configured rate, not from transitions";
        }
    }

    /// <summary>The Timing view's own arithmetic: runs between
    /// observed transitions, and the statistics over them.</summary>
    public static class TimingView
    {
        /// <summary>Build one lane's runs from the levels actually
        /// present. A run ends where the level CHANGES — no run is ever
        /// produced by cutting a span into equal pieces, and a run that
        /// touches the end of the data is reported with
        /// <see cref="TimingRun.LastSample"/> at that end so a caller
        /// can tell a complete interval from a truncated one.</summary>
        public static List<TimingRun> Build(int lane, IList<int> levels,
            long firstSample, double sampleRateHz, TimingEvidence evidence)
        {
            List<TimingRun> runs = new List<TimingRun>();
            if (levels == null || levels.Count == 0) return runs;
            if (double.IsNaN(sampleRateHz) || sampleRateHz <= 0) return runs;
            // R747 (LA logic audit L2): the two halves of a run must be on
            // ONE axis. `FirstSample` already carried `firstSample`, but the
            // seconds were divided from a bare `start`, so a view built from
            // sample 5000 reported `FirstSample = 5000` beside
            // `StartSeconds = 0` — a record that contradicts itself, and a
            // `DurationSeconds` measured on an axis the user is not looking
            // at. The offset belongs in both fields or in neither; the run
            // struct exists to be read, so it goes in both.
            //
            // `start` stays a local index (it selects `levels[start]`); only
            // the published fields add the origin.
            int start = 0;
            for (int i = 1; i <= levels.Count; i++)
            {
                if (i < levels.Count && levels[i] == levels[start]) continue;
                TimingRun r = new TimingRun();
                r.Lane = lane;
                r.Level = levels[start];
                r.FirstSample = firstSample + start;
                r.LastSample = firstSample + i - 1;
                r.StartSeconds = (firstSample + start) / sampleRateHz;
                r.EndSeconds = (firstSample + i) / sampleRateHz;
                r.Evidence = evidence;
                runs.Add(r);
                start = i;
            }
            return runs;
        }
    }
}
