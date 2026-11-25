// =====================================================================
// ENF OcsFFT — Core / Signals / ArbEditorSession.cs
// ---------------------------------------------------------------------------
// R224 (the editor completion): the DUAL-CHANNEL SESSION — save/recall
// the whole editor (both tables + both channels' arithmetic + the
// authored sources) on the proven UnifiedCapture rails (the same
// container the deep captures use: Analog channels carry the tables,
// SourceParams carries the settings). The FILE I/O stays CaptureFile's
// (SaveUnified/LoadUnified, already engine-tested); this class is the
// pure to/from mapping — mirror-pinned by round-trip goldens.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One channel's editor state (the table + the authored
    /// sources + the channel arithmetic).</summary>
    public sealed class ArbEditorChannelData
    {
        public double[] Table;
        public double SampleRateHz;
        public string ScaleText = "1";
        public string OffsetText = "0";
        public bool Invert;
        public string PointsText = "";
        public string ExpressionText = "";
        public string LengthText = "1024";
        public string SourceNote = "";
        // R719 (F-46): the output-range law was written into SourceParams by
        // the window and never read back, so a recalled session said "the
        // settings came back too" while the range fit had quietly reverted.
        public bool RangeFit;
        public string RangeMinText = "";
        public string RangeMaxText = "";
    }

    /// <summary>The dual-channel arb-editor session, on the UnifiedCapture
    /// rails (SourceType "arbeditor/session").</summary>
    public static class ArbEditorSession
    {
        public const string SessionType = "arbeditor/session";

        /// <summary>Build the capture: Analog[0] = A's table, Analog[1] =
        /// B's; SourceParams carries the per-channel settings.</summary>
        public static UnifiedCapture ToCapture(ArbEditorChannelData a, ArbEditorChannelData b)
        {
            if (a == null) throw new ArgumentNullException("a");
            if (b == null) throw new ArgumentNullException("b");
            if (a.Table == null || a.Table.Length == 0)
                throw new ArgumentException("Channel A has no table - build it before saving the session.");
            if (b.Table == null || b.Table.Length == 0)
                throw new ArgumentException("Channel B has no table - build it before saving the session.");
            if (double.IsNaN(a.SampleRateHz) || double.IsInfinity(a.SampleRateHz) || a.SampleRateHz <= 0
                || double.IsNaN(b.SampleRateHz) || double.IsInfinity(b.SampleRateHz) || b.SampleRateHz <= 0)   // GPT-F10: NaN passed '<= 0'
                throw new ArgumentException("Both channels need a positive sample rate.");

            var capture = new UnifiedCapture();
            capture.CreatedUtc = DateTime.UtcNow;
            capture.SourceType = SessionType;
            capture.Analog.Add(new AnalogChannel
            {
                Name = "A",
                Samples = (double[])a.Table.Clone(),
                SampleRateHz = a.SampleRateHz
            });
            capture.Analog.Add(new AnalogChannel
            {
                Name = "B",
                Samples = (double[])b.Table.Clone(),
                SampleRateHz = b.SampleRateHz
            });
            capture.SourceParams = new Dictionary<string, object>
            {
                { "a_scale", a.ScaleText ?? "" },
                { "a_offset", a.OffsetText ?? "" },
                { "a_invert", a.Invert },
                { "a_points", a.PointsText ?? "" },
                { "a_expression", a.ExpressionText ?? "" },
                { "a_length", a.LengthText ?? "" },
                { "a_source", a.SourceNote ?? "" },
                { "a_range_fit", a.RangeFit },
                { "a_range_min", a.RangeMinText ?? "" },
                { "a_range_max", a.RangeMaxText ?? "" },
                { "b_scale", b.ScaleText ?? "" },
                { "b_offset", b.OffsetText ?? "" },
                { "b_invert", b.Invert },
                { "b_points", b.PointsText ?? "" },
                { "b_expression", b.ExpressionText ?? "" },
                { "b_length", b.LengthText ?? "" },
                { "b_source", b.SourceNote ?? "" },
                { "b_range_fit", b.RangeFit },
                { "b_range_min", b.RangeMinText ?? "" },
                { "b_range_max", b.RangeMaxText ?? "" },
            };
            return capture;
        }

        /// <summary>Read a session capture back. Refuses anything that is
        /// not a dual-channel editor session — loudly, never a guess.</summary>
        public static void FromCapture(UnifiedCapture capture,
            out ArbEditorChannelData a, out ArbEditorChannelData b)
        {
            a = null;
            b = null;
            if (capture == null) throw new ArgumentNullException("capture");
            if (!string.Equals(capture.SourceType, SessionType, StringComparison.Ordinal))
                throw new ArgumentException("This capture is not an editor session (source type '"
                    + (capture.SourceType ?? "?") + "', expected '" + SessionType + "').");
            if (capture.Analog == null || capture.Analog.Count < 2)
                throw new ArgumentException("The editor session needs two analog channels (A and B).");
            AnalogChannel chA = capture.Analog[0];
            AnalogChannel chB = capture.Analog[1];
            if (chA == null || chB == null || chA.Samples == null || chB.Samples == null
                || chA.Samples.Length == 0 || chB.Samples.Length == 0)
                throw new ArgumentException("The session's channels carry no samples.");
            if (double.IsNaN(chA.SampleRateHz) || double.IsInfinity(chA.SampleRateHz) || chA.SampleRateHz <= 0
                || double.IsNaN(chB.SampleRateHz) || double.IsInfinity(chB.SampleRateHz) || chB.SampleRateHz <= 0)   // GPT-F10: NaN passed '<= 0'
                throw new ArgumentException("The session's channels carry no sample rate.");

            var p = capture.SourceParams;
            a = new ArbEditorChannelData
            {
                Table = (double[])chA.Samples.Clone(),
                SampleRateHz = chA.SampleRateHz,
                ScaleText = Dicts.AsString(p, "a_scale", "1"),
                OffsetText = Dicts.AsString(p, "a_offset", "0"),
                Invert = Dicts.AsBool(p, "a_invert", false),
                PointsText = Dicts.AsString(p, "a_points", ""),
                ExpressionText = Dicts.AsString(p, "a_expression", ""),
                LengthText = Dicts.AsString(p, "a_length", chA.Samples.Length.ToString()),
                SourceNote = Dicts.AsString(p, "a_source", ""),
                RangeFit = Dicts.AsBool(p, "a_range_fit", false),
                RangeMinText = Dicts.AsString(p, "a_range_min", ""),
                RangeMaxText = Dicts.AsString(p, "a_range_max", "")
            };
            b = new ArbEditorChannelData
            {
                Table = (double[])chB.Samples.Clone(),
                SampleRateHz = chB.SampleRateHz,
                ScaleText = Dicts.AsString(p, "b_scale", "1"),
                OffsetText = Dicts.AsString(p, "b_offset", "0"),
                Invert = Dicts.AsBool(p, "b_invert", false),
                PointsText = Dicts.AsString(p, "b_points", ""),
                ExpressionText = Dicts.AsString(p, "b_expression", ""),
                LengthText = Dicts.AsString(p, "b_length", chB.Samples.Length.ToString()),
                SourceNote = Dicts.AsString(p, "b_source", ""),
                RangeFit = Dicts.AsBool(p, "b_range_fit", false),
                RangeMinText = Dicts.AsString(p, "b_range_min", ""),
                RangeMaxText = Dicts.AsString(p, "b_range_max", "")
            };
        }
    }
}
