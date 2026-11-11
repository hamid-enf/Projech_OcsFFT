// =====================================================================
// ENF OcsFFT - Core / Signals / LogicRateOffer.cs
// ---------------------------------------------------------------------
// R668 (A-PC-11, and the same mechanism B19 asks for): THE ADVICE THAT
// NEVER LEFT THE ROOM IT WAS WRITTEN IN.
//
// SpiLoopbackAdvice.Describe() has computed the right number since
// R499: an SPI plan whose DMA word rate is 1 MS/s needs the Logic
// Analyzer at 8 MS/s, preferably 10. It returns a STRING, that string
// is appended to a TextBlock in the Digital Output window, and that is
// the end of it. The Logic Analyzer -- the window that owns the rate
// the advice is about -- never hears the number. The transfer medium
// is the operator: read it in one window, remember it, type it in
// another. Mistype it and the capture runs at a rate that cannot
// resolve the clock, and nothing anywhere compares the two.
//
// The row asks for an automatic exchange. This is the data half of it:
// one immutable offer, published by whoever planned the output, read
// by whoever owns the capture rate. The consumer compares the offer
// with the rate it is ACTUALLY using and says which side is wrong --
// which is the comparison that could not be made before, because only
// one of the two numbers existed in any one place.
//
// What it deliberately is NOT: a command. Nothing here changes a rate.
// The LA may be deliberately undersampling, the board may not support
// the target, and a generator's plan is not an instrument's
// measurement. The offer carries its own provenance sentence so the
// consumer can say where the number came from, and the consumer
// decides.
// =====================================================================

using System;
using System.Globalization;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R668 (A-PC-11): one published sampling-rate requirement
    /// from a planned digital output, with the evidence behind it.
    /// Immutable.</summary>
    public sealed class LogicRateOffer
    {
        /// <summary>The protocol this plan drives, for the sentence.</summary>
        public readonly string Protocol;
        /// <summary>The fastest signal the plan emits, in transitions or
        /// words per second - the quantity the multiplier applies to.</summary>
        public readonly double SignalRateHz;
        /// <summary>The minimum LA rate this plan needs (8x).</summary>
        public readonly double MinimumRateHz;
        /// <summary>The rate it should have (10x).</summary>
        public readonly double PreferredRateHz;
        /// <summary>Where the number came from, in one sentence.</summary>
        public readonly string Evidence;
        /// <summary>When it was published, so a consumer can refuse a
        /// stale offer rather than advising against a plan that was
        /// replaced an hour ago.</summary>
        public readonly DateTime PublishedUtc;

        public LogicRateOffer(string protocol, double signalRateHz,
            double minimumRateHz, double preferredRateHz, string evidence)
        {
            if (!IsUsable(signalRateHz) || !IsUsable(minimumRateHz) || !IsUsable(preferredRateHz))
            {
                throw new ArgumentException(
                    "A rate offer must carry finite, positive rates.");
            }
            Protocol = string.IsNullOrEmpty(protocol) ? "digital output" : protocol;
            SignalRateHz = signalRateHz;
            MinimumRateHz = minimumRateHz;
            PreferredRateHz = preferredRateHz;
            Evidence = string.IsNullOrEmpty(evidence) ? "(no evidence recorded)" : evidence;
            PublishedUtc = DateTime.UtcNow;
        }

        private static bool IsUsable(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0;
        }

        /// <summary>R668 (A-PC-11): the verdict on a capture rate the
        /// Logic Analyzer is ACTUALLY using. This is the comparison the
        /// string in the other window could not make. Returns null when
        /// the rate is at or above the preferred target - silence is the
        /// correct output for a correct setting.</summary>
        public string VerdictFor(double captureRateHz)
        {
            if (!IsUsable(captureRateHz))
            {
                return "DIGITAL OUTPUT is driving " + Protocol + " at "
                    + Format(SignalRateHz) + "; this capture has no usable "
                    + "rate to compare it with.";
            }
            if (captureRateHz >= PreferredRateHz) return null;
            double ratio = captureRateHz / SignalRateHz;
            string head = captureRateHz < MinimumRateHz
                ? "CAPTURE RATE BELOW THE OUTPUT PLAN"
                : "capture rate below the preferred target";
            return head + ": " + Protocol + " is planned at "
                + Format(SignalRateHz) + " and this capture runs at "
                + Format(captureRateHz) + " \u2014 "
                + ratio.ToString("0.##", CultureInfo.InvariantCulture)
                + "x the signal rate, where 8x is the minimum and 10x the target ("
                + Format(MinimumRateHz) + " / " + Format(PreferredRateHz)
                + "). " + Evidence;
        }

        private static string Format(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kS/s";
            return hz.ToString("0.###", CultureInfo.InvariantCulture) + " S/s";
        }
    }

    /// <summary>R668 (A-PC-11 / B19): the exchange itself - one slot,
    /// written by the window that plans an output, read by the window
    /// that owns the capture rate. A static slot rather than an event
    /// because the two windows need not both be open: the Digital
    /// Output window may be closed by the time the Logic Analyzer
    /// captures, and the plan it left behind is still the plan.
    ///
    /// Published through Volatile so the reader always sees a whole
    /// object; the type is immutable, so there is nothing else to
    /// synchronise.</summary>
    public static class LogicRateExchange
    {
        private static LogicRateOffer _current;

        /// <summary>The standing offer, or null when no output has been
        /// planned this session.</summary>
        public static LogicRateOffer Current
        {
            get { return Volatile.Read(ref _current); }
        }

        /// <summary>Publish a plan's requirement. Null withdraws it -
        /// a window that stops driving an output must stop advising
        /// about it, or the advice outlives the thing it describes.</summary>
        public static void Publish(LogicRateOffer offer)
        {
            Volatile.Write(ref _current, offer);
        }

        /// <summary>R668 (A-PC-11): the consumer's one call. Returns the
        /// sentence the capture window should show, or null when there
        /// is nothing to say - no offer, or a rate that already clears
        /// the target.</summary>
        public static string VerdictFor(double captureRateHz)
        {
            LogicRateOffer offer = Current;
            return offer == null ? null : offer.VerdictFor(captureRateHz);
        }

        // -------------------------------------------------------------
        // R669 (B19): THE RETURN CHANNEL.
        //
        // R668 made the plan's number readable in the capture window.
        // That closed half of the row and left the louder half open: the
        // window that PLANS the output still knows nothing about the
        // instrument that will have to watch it. An operator sets up a
        // 250 kHz SPI burst in Digital Output while the Logic Analyzer
        // sits at 1 MS/s; the LA says so, in the LA — in a status line
        // the operator is not looking at, because they are looking at
        // the window they are typing in. The warning exists and arrives
        // in the wrong room.
        //
        // So the capture window publishes the rate it is ACTUALLY
        // running, and the planning window can ask whether what it is
        // about to emit can be resolved. Same slot discipline: one
        // volatile value, null means "unknown", and nothing here
        // commands anything.
        // -------------------------------------------------------------

        private static double _captureRateHz;
        private static bool _captureRateKnown;

        /// <summary>R669 (B19): the capture window reports the rate it is
        /// really using. Passing a non-positive rate withdraws it — a
        /// window that has stopped capturing must stop claiming a rate,
        /// for the same reason a closed generator withdraws its offer.</summary>
        public static void PublishCaptureRate(double captureRateHz)
        {
            if (!(captureRateHz > 0) || double.IsInfinity(captureRateHz))
            {
                Volatile.Write(ref _captureRateKnown, false);
                Volatile.Write(ref _captureRateHz, 0.0);
                return;
            }
            Volatile.Write(ref _captureRateHz, captureRateHz);
            Volatile.Write(ref _captureRateKnown, true);
        }

        /// <summary>The last reported capture rate, or 0 when no capture
        /// window has reported one.</summary>
        public static double CaptureRateHz
        {
            get { return Volatile.Read(ref _captureRateKnown) ? Volatile.Read(ref _captureRateHz) : 0.0; }
        }

        /// <summary>R669 (B19): the PLANNING window's one call — the
        /// mirror image of VerdictFor. Given the requirement this plan
        /// is about to impose, can the instrument that is listening
        /// actually resolve it? Returns null when there is nothing to
        /// say: no capture rate has been reported, or the reported rate
        /// already clears the target. The sentence names both numbers,
        /// because a warning that does not say what to change is a
        /// warning the operator has to go and investigate.</summary>
        public static string CaptureVerdictFor(LogicRateOffer offer)
        {
            if (offer == null) return null;
            if (!Volatile.Read(ref _captureRateKnown)) return null;
            double rate = Volatile.Read(ref _captureRateHz);
            if (!(rate > 0)) return null;
            if (rate >= offer.PreferredRateHz) return null;
            string head = rate < offer.MinimumRateHz
                ? "THE LOGIC ANALYZER CANNOT RESOLVE THIS PLAN"
                : "the logic analyzer is below the preferred rate for this plan";
            return head + ": it is capturing at " + FormatHz(rate)
                + " and this plan needs " + FormatHz(offer.MinimumRateHz)
                + " at minimum, " + FormatHz(offer.PreferredRateHz)
                + " to be comfortable. " + offer.Evidence;
        }

        /// <summary>R669 (B19): the rate the capture window should adopt
        /// to satisfy the standing offer, or 0 when there is no offer.
        /// This is the value behind "use the planned rate" — the link
        /// the row asked for between the two windows' SETTINGS. It is
        /// returned, never applied: the operator performs the change,
        /// so an instrument's rate is never altered by another window
        /// while a capture is running.</summary>
        public static double SuggestedCaptureRateHz
        {
            get
            {
                LogicRateOffer offer = Current;
                return offer == null ? 0.0 : offer.PreferredRateHz;
            }
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kS/s";
            return hz.ToString("0.###", CultureInfo.InvariantCulture) + " S/s";
        }
    }
}
