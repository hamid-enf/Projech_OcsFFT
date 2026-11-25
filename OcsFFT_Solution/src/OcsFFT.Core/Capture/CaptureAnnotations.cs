// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureAnnotations.cs
// ---------------------------------------------------------------------------
// Stage 3.8: capture annotations — user marks on a RECORDED/LOADED
// capture: points ("something happens at t") and regions ("interesting
// interval [t0, t1]"). Stored in the .enfcap header under the optional
// "annotations" key (v1 files without it load as null — backward and
// forward compatible; older builds simply ignore the extra key).
//
// Persistence shape (Json round-trip via the app's own stack):
//   { "points":  [ { "t": 0.5, "label": "click" }, ... ],
//     "regions": [ { "start": 0.1, "end": 0.2, "label": "burst" }, ... ] }
//
// Malformed ENTRIES are skipped defensively (annotations are metadata —
// a corrupt line must never brick the waveform; the samples still load),
// mirroring the corrupt-button-entry precedent in Profile.FromDict.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>A point annotation at a time position.</summary>
    public sealed class CaptureAnnotation
    {
        public double TimeSeconds;
        public string Label;

        public CaptureAnnotation() { }

        public CaptureAnnotation(double timeSeconds, string label)
        {
            TimeSeconds = timeSeconds;
            Label = label;
        }
    }

    /// <summary>A region annotation over [start, end].</summary>
    public sealed class CaptureRegion
    {
        public double StartSeconds;
        public double EndSeconds;
        public string Label;

        public CaptureRegion() { }

        public CaptureRegion(double startSeconds, double endSeconds, string label)
        {
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Label = label;
        }
    }

    /// <summary>The annotation set of one capture.</summary>
    public sealed class CaptureAnnotations
    {
        public List<CaptureAnnotation> Points = new List<CaptureAnnotation>();
        public List<CaptureRegion> Regions = new List<CaptureRegion>();

        public int Count
        {
            get { return Points.Count + Regions.Count; }
        }

        public void AddPoint(double timeSeconds, string label)
        {
            Points.Add(new CaptureAnnotation(timeSeconds, label));
        }

        public void AddRegion(double startSeconds, double endSeconds, string label)
        {
            Regions.Add(new CaptureRegion(startSeconds, endSeconds, label));
        }

        /// <summary>
        /// Validate against the capture duration: times inside [0, duration],
        /// regions ordered, labels non-blank. Returns the first error, or
        /// null when the whole set is sound.
        /// </summary>
        public string Validate(double durationSeconds)
        {
            if (durationSeconds <= 0) return "Capture duration must be positive.";
            // R94 (S17a4-03, his catch): the old shape asked `t < 0 ||
            // t > duration` — BOTH false for NaN, so a NaN time passed
            // validation and entered EventDatabase (invalidating
            // LowerBound/UpperBound, the S17a3-06 chain). THE LAW: the
            // NEGATED CONJUNCTION — a time is valid only if `t >= 0 AND
            // t <= duration`; NaN fails every comparison (the conjunction
            // is false, the entry is rejected) and +/-Inf fail a bound
            // each. The boundary stays inclusive (0 and duration are
            // honest times).
            foreach (CaptureAnnotation p in Points)
            {
                if (!(p.TimeSeconds >= 0 && p.TimeSeconds <= durationSeconds))
                {
                    return "Point annotation time " + p.TimeSeconds.ToString("0.###")
                        + " s is outside the capture (0.." + durationSeconds.ToString("0.###") + " s).";
                }
                if (string.IsNullOrWhiteSpace(p.Label)) return "Point annotation needs a label.";
            }
            foreach (CaptureRegion r in Regions)
            {
                if (!(r.StartSeconds >= 0 && r.EndSeconds <= durationSeconds))
                {
                    return "Region " + r.StartSeconds.ToString("0.###") + ".." + r.EndSeconds.ToString("0.###")
                        + " s is outside the capture (0.." + durationSeconds.ToString("0.###") + " s).";
                }
                if (!(r.StartSeconds <= r.EndSeconds))
                {
                    return "Region start " + r.StartSeconds.ToString("0.###")
                        + " s is after its end " + r.EndSeconds.ToString("0.###") + " s.";
                }
                if (string.IsNullOrWhiteSpace(r.Label)) return "Region annotation needs a label.";
            }
            return null;
        }

        // ------------------------------------------------------------------
        // JSON round-trip (header "annotations" key)
        // ------------------------------------------------------------------
        /// <summary>
        /// Entry containers arrive as object[] from the Json stack
        /// (JavaScriptSerializer) but as List&lt;object&gt; from our own
        /// <see cref="ToDict"/> — both are accepted (R37: the asymmetry
        /// made direct ToDict->FromDict round-trips read nothing).
        /// </summary>
        private static IEnumerable<object> AsEntries(object raw)
        {
            var array = raw as object[];
            if (array != null) return array;
            var list = raw as List<object>;
            if (list != null) return list;
            return null;
        }

        public Dictionary<string, object> ToDict()
        {
            var points = new List<object>();
            foreach (CaptureAnnotation p in Points)
            {
                points.Add(new Dictionary<string, object>
                {
                    { "t", p.TimeSeconds },
                    { "label", p.Label ?? "" }
                });
            }
            var regions = new List<object>();
            foreach (CaptureRegion r in Regions)
            {
                regions.Add(new Dictionary<string, object>
                {
                    { "start", r.StartSeconds },
                    { "end", r.EndSeconds },
                    { "label", r.Label ?? "" }
                });
            }
            return new Dictionary<string, object>
            {
                { "points", points },
                { "regions", regions }
            };
        }

        /// <summary>
        /// Parse from the header value. Null-safe; malformed ENTRIES are
        /// skipped (never throw — metadata must not brick the waveform).
        /// </summary>
        public static CaptureAnnotations FromDict(object raw)
        {
            var dict = raw as Dictionary<string, object>;
            if (dict == null) return null;

            var result = new CaptureAnnotations();

            object rawPoints;
            if (dict.TryGetValue("points", out rawPoints))
            {
                IEnumerable<object> points = AsEntries(rawPoints);
                if (points != null)
                {
                    foreach (object entry in points)
                    {
                        var p = entry as Dictionary<string, object>;
                        if (p == null) continue;
                        double t = Dicts.AsDouble(p, "t", -1);
                        string label = Dicts.AsString(p, "label", null);
                        // R94 (S17a4-03): reject every NON-FINITE and
                        // negative time at BIRTH — the old `t < 0` passed
                        // NaN (every comparison with NaN is false) and the
                        // +Inf point; a hand-edited or foreign file could
                        // smuggle them into the event database.
                        if (double.IsNaN(t) || double.IsInfinity(t) || t < 0
                            || string.IsNullOrWhiteSpace(label)) continue;
                        result.Points.Add(new CaptureAnnotation(t, label));
                    }
                }
            }

            object rawRegions;
            if (dict.TryGetValue("regions", out rawRegions))
            {
                IEnumerable<object> regions = AsEntries(rawRegions);
                if (regions != null)
                {
                    foreach (object entry in regions)
                    {
                        var r = entry as Dictionary<string, object>;
                        if (r == null) continue;
                        double start = Dicts.AsDouble(r, "start", -1);
                        double end = Dicts.AsDouble(r, "end", -1);
                        string label = Dicts.AsString(r, "label", null);
                        // R94 (S17a4-03): the region's own birth filter —
                        // the old `start < 0 || end < start` passed (NaN,
                        // NaN) and (0, +Inf); every non-finite side is
                        // rejected before the entry exists.
                        if (double.IsNaN(start) || double.IsInfinity(start)
                            || double.IsNaN(end) || double.IsInfinity(end)
                            || start < 0 || end < start
                            || string.IsNullOrWhiteSpace(label)) continue;
                        result.Regions.Add(new CaptureRegion(start, end, label));
                    }
                }
            }
            return result;
        }
    }
}
