// Expensive, attribution-preserving protocol chrome is assembled only from
// a completed *frozen* decoder pass, never on the 33 ms Live repaint path.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow
    {
        private const int MaxFrozenGuides = 500000;
        private readonly List<LaneBand> _frozenEvidence = new List<LaneBand>();
        private readonly List<string> _frozenFailures = new List<string>();
        private readonly HashSet<string> _frozenGuideCaveats = new HashSet<string>(StringComparer.Ordinal);
        private LogicCapture _frozenEvidenceRecord;
        private string _frozenEvidenceConfig;
        private long _frozenEvidenceThrough;
        private long _frozenEvidenceOmitted;
        private int[] _frozenWordCounts = new int[0];
        private int[] _frozenBitCounts = new int[0];
        private int[] _frozenErrorCounts = new int[0];
        private int _frozenPerInstanceBudget;
        private bool _frozenPassAccepted;

        private void ClearFrozenDecoderEvidence()
        {
            _frozenEvidence.Clear();
            _frozenFailures.Clear();
            _frozenGuideCaveats.Clear();
            _frozenEvidenceRecord = null;
            _frozenEvidenceConfig = null;
            _frozenEvidenceThrough = _frozenEvidenceOmitted = 0;
            _frozenWordCounts = _frozenBitCounts = _frozenErrorCounts = new int[0];
            _frozenPerInstanceBudget = 0;
            _frozenPassAccepted = false;
            FrozenDecoderStatusText.Text = "";
        }

        private static string FrozenConfigSignature(DecodePass pass)
        {
            var signature = new StringBuilder();
            foreach (DecodePassJob job in pass.Jobs)
            {
                signature.Append(job.BandTrack).Append(':').Append(job.Decoder == null ? "-" : job.Decoder.Name)
                    .Append(':').Append(job.PinsOff).Append('|');
                if (job.Config == null) continue;
                foreach (KeyValuePair<string, int> pin in job.Config.PinMap.OrderBy(p => p.Key, StringComparer.Ordinal))
                    signature.Append(pin.Key).Append('=').Append(pin.Value).Append(';');
                foreach (KeyValuePair<string, string> option in job.Config.Options.OrderBy(p => p.Key, StringComparer.Ordinal))
                    signature.Append(option.Key).Append('=').Append(option.Value).Append(';');
                signature.Append('|');
            }
            return signature.ToString();
        }

        private void BeginFrozenDecoderPass(DecodePass pass)
        {
            _frozenPassAccepted = false;
            if (pass.LiveSnapshot) return;
            string signature = FrozenConfigSignature(pass);
            if (!object.ReferenceEquals(_frozenEvidenceRecord, pass.Capture)
                || _frozenEvidenceConfig != signature)
            {
                _frozenEvidence.Clear();
                _frozenFailures.Clear();
                _frozenGuideCaveats.Clear();
                _frozenEvidenceOmitted = 0;
                _frozenEvidenceThrough = 0;
                _frozenWordCounts = new int[pass.Jobs.Count];
                _frozenBitCounts = new int[pass.Jobs.Count];
                _frozenErrorCounts = new int[pass.Jobs.Count];
                _frozenPerInstanceBudget = MaxFrozenGuides / Math.Max(1, pass.Jobs.Count);
                _frozenEvidenceRecord = pass.Capture;
                _frozenEvidenceConfig = signature;
                LaneChart.ClearDecoderBands();
            }
            long start = pass.Plan == null ? 0 : pass.Plan.CoveredStartSample;
            if (_frozenEvidenceThrough == pass.Capture.SampleCount)
                return; // complete already; repeat pass must not duplicate guides
            if (start != _frozenEvidenceThrough)
            {
                // Never assemble a falsely complete atlas out of disjoint
                // sweeps or a decoder config changed mid-sweep.
                _decodeSweepCursor = 0;
                _decodeRefreshRequested = true;
                FrozenDecoderStatusText.Text = "Post-stop guide scan restarting from sample 0 (configuration/coverage changed).";
                return;
            }
            _frozenPassAccepted = true;
        }

        private void OfferFrozenEvidence(LaneBand band)
        {
            int owner = band.DecoderInstance;
            if (owner < 0 || owner >= _frozenWordCounts.Length) { _frozenEvidenceOmitted++; return; }
            // Fixed shares keep an early, busy decoder from consuming the
            // entire record's overlay. Reserve error markers *before* words
            // and bits are collected so an error after 500k bit cells is not
            // silently erased. The cap remains explicitly reported.
            int[] counts = band.IsError ? _frozenErrorCounts
                : band.IsBitCell ? _frozenBitCounts : _frozenWordCounts;
            int limit = band.IsError ? Math.Max(1, _frozenPerInstanceBudget / 10)
                : band.IsBitCell ? _frozenPerInstanceBudget * 6 / 10
                : _frozenPerInstanceBudget * 3 / 10;
            if (counts[owner] >= limit || _frozenEvidence.Count >= MaxFrozenGuides)
            { _frozenEvidenceOmitted++; return; }
            counts[owner]++;
            _frozenEvidence.Add(band);
        }

        private static bool HasExplicitDecodeError(DecoderRow row)
        {
            if (row == null || row.Diagnostic == DecoderRowDiagnostic.Incomplete
                || row.Diagnostic == DecoderRowDiagnostic.Resynchronised) return false;
            if (row.Diagnostic == DecoderRowDiagnostic.Fault) return true;
            if (string.Equals(row.Kind, "error", StringComparison.OrdinalIgnoreCase)
                || row.Kind.EndsWith("-error", StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Kind, "ps2-desync", StringComparison.OrdinalIgnoreCase)) return true;
            string text = (row.Text ?? "").ToLowerInvariant();
            if (text.Length == 0 || text.Contains("no error") || text.Contains("0 error")
                || text.Contains("error-free")) return false;
            return text.Contains("error") || text.Contains("invalid")
                || text.Contains("failed") || text.Contains("crc mismatch")
                || text.Contains("checksum mismatch") || text.Contains("bad crc")
                || text.Contains("bad pec") || text.Contains("pec bad")
                || text.Contains("checksum bad") || text.Contains("crc bad")
                || text.Contains("bad parity") || text.Contains("no ack")
                || text.Contains("parity!") || text.Contains("stop!")
                || text.StartsWith("err ", StringComparison.Ordinal);
        }

        private void RecordFrozenDecoderFailure(DecodePassJob job, string reason)
        {
            if (!_frozenPassAccepted) return;
            _frozenFailures.Add(job.Decoder.Name + " #" + (job.BandTrack + 1).ToString(CultureInfo.InvariantCulture)
                + ": " + reason + " (no trustworthy event time; not plotted)");
        }

        private sealed class ObservedCsFragment
        {
            public double Start, End;
            public int Lane, Words;
        }

        private void AddFrozenDecoderEvidence(DecodePassJob job, DecoderResult result,
            LogicCapture capture, Color color)
        {
            if (!_frozenPassAccepted || result == null) return;
            string owner = job.Decoder.Name + " #" + (job.BandTrack + 1).ToString(CultureInfo.InvariantCulture);
            if (result.Error != null)
            {
                _frozenFailures.Add(owner + ": " + result.Error + " (no event time; not plotted)");
                return;
            }
            foreach (string warning in result.Warnings)
            {
                if (warning == null) continue;
                string lower = warning.ToLowerInvariant();
                if ((lower.Contains("capped") || lower.Contains("omitted") || lower.Contains("limited"))
                    && (lower.Contains("guide") || lower.Contains("annotation") || lower.Contains("bit")))
                    _frozenGuideCaveats.Add(owner + ": " + warning);
            }
            // A legacy ERR annotation at the same point as an explicitly
            // incomplete row must not paint that capture boundary red.
            var incompletePoints = new HashSet<Tuple<int, double>>();
            foreach (DecoderRow row in result.Rows)
                if (row != null && row.Diagnostic == DecoderRowDiagnostic.Incomplete)
                    incompletePoints.Add(Tuple.Create(row.Lane, row.StartSeconds));
            foreach (DecoderAnnotation a in result.Annotations)
            {
                if (a == null || double.IsNaN(a.StartSeconds) || double.IsInfinity(a.StartSeconds)) continue;
                bool error = string.Equals(a.Label, "ERR", StringComparison.OrdinalIgnoreCase);
                if (error && incompletePoints.Contains(Tuple.Create(a.Lane, a.StartSeconds))) continue;
                if (a.Lane < 0 || a.Lane >= capture.LaneCount) continue;
                if (!error && (double.IsNaN(a.EndSeconds) || double.IsInfinity(a.EndSeconds)
                    || a.EndSeconds < a.StartSeconds)) continue;
                OfferFrozenEvidence(new LaneBand(a.Lane, a.StartSeconds,
                    error ? a.StartSeconds : a.EndSeconds, a.Label, error ? BandErrorColor : color,
                    error, job.BandTrack, owner, false, job.BandTrack, error));
            }
            foreach (DecoderAnnotation a in result.BitAnnotations)
            {
                if (a == null || a.Lane < 0 || a.Lane >= capture.LaneCount
                    || double.IsNaN(a.StartSeconds) || double.IsInfinity(a.StartSeconds)
                    || double.IsNaN(a.EndSeconds) || double.IsInfinity(a.EndSeconds)
                    || a.EndSeconds < a.StartSeconds) continue;
                OfferFrozenEvidence(new LaneBand(a.Lane, a.StartSeconds, a.EndSeconds,
                    a.Label, color, false, job.BandTrack, owner, true, job.BandTrack));
            }
            // Command/fence analogue of the encoder's banner. Only rows
            // carrying an OBSERVED CS assertion qualify; a temporal gap or
            // the mere presence of decoded words is never a made-up frame.
            var cs = new Dictionary<Tuple<int, double>, ObservedCsFragment>();
            foreach (DecoderRow row in result.Rows)
            {
                if (row == null) continue;
                if (row.TransactionStartSeconds.HasValue && row.Lane >= 0 && row.Lane < capture.LaneCount
                    && !double.IsNaN(row.TransactionStartSeconds.Value)
                    && !double.IsInfinity(row.TransactionStartSeconds.Value)
                    && !double.IsNaN(row.EndSeconds) && !double.IsInfinity(row.EndSeconds)
                    && row.EndSeconds > row.StartSeconds
                    && row.StartSeconds >= row.TransactionStartSeconds.Value)
                {
                    var key = Tuple.Create(row.Lane, row.TransactionStartSeconds.Value);
                    ObservedCsFragment fragment;
                    if (!cs.TryGetValue(key, out fragment))
                    {
                        fragment = new ObservedCsFragment { Lane = row.Lane,
                            Start = row.TransactionStartSeconds.Value, End = row.EndSeconds };
                        cs.Add(key, fragment);
                    }
                    fragment.End = Math.Max(fragment.End, row.EndSeconds);
                    fragment.Words++;
                }
                bool incomplete = row.Diagnostic == DecoderRowDiagnostic.Incomplete;
                if (!incomplete && !HasExplicitDecodeError(row)) continue;
                if (double.IsNaN(row.StartSeconds) || double.IsInfinity(row.StartSeconds)) continue;
                int lane = row.Lane >= 0 && row.Lane < capture.LaneCount ? row.Lane : -1;
                // Incomplete observation is advisory, not a verified protocol
                // fault. Its amber point never uses the renderer's red ERR brush.
                OfferFrozenEvidence(new LaneBand(lane, row.StartSeconds, row.StartSeconds,
                    row.Text, incomplete ? Color.FromRgb(0xD9, 0xA3, 0x32) : BandErrorColor,
                    !incomplete, job.BandTrack, owner, false, job.BandTrack, !incomplete));
            }
            foreach (ObservedCsFragment fragment in cs.Values)
            {
                if (fragment.End <= fragment.Start) continue;
                OfferFrozenEvidence(new LaneBand(fragment.Lane, fragment.Start, fragment.End,
                    "CS · " + fragment.Words.ToString(CultureInfo.InvariantCulture) + " decoded word(s)",
                    color, false, job.BandTrack, owner, false, job.BandTrack, false, true));
            }
        }

        private void FinishFrozenDecoderPass(DecodePass pass)
        {
            if (pass.LiveSnapshot || !_frozenPassAccepted) return;
            _frozenEvidenceThrough = pass.Plan == null ? pass.Capture.SampleCount
                : pass.Plan.CoveredEndSample;
            // Publish the sorted interval atlas once, at the completed
            // sweep. Re-sorting 500k cumulative marks on every bounded
            // intermediate pass would make post-Stop progressively slower.
            if (_frozenEvidenceThrough == pass.Capture.SampleCount)
                LaneChart.SetFrozenDecoderBands(_frozenEvidence);
            double fraction = pass.Capture.SampleCount == 0 ? 0
                : 100.0 * _frozenEvidenceThrough / pass.Capture.SampleCount;
            string status = "Post-stop guides " + fraction.ToString("0.#", CultureInfo.InvariantCulture)
                + "% of frozen record · " + _frozenEvidence.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " explicit CS/word/bit/error marks";
            if (_frozenEvidenceOmitted > 0)
                status += " · WARNING " + _frozenEvidenceOmitted.ToString("N0", CultureInfo.InvariantCulture)
                    + " guides omitted by per-decoder/type quotas within the "
                    + MaxFrozenGuides.ToString("N0", CultureInfo.InvariantCulture)
                    + "-item overlay budget (not shown; zoom alone cannot recover them)";
            if (_frozenFailures.Count > 0)
                status += " · " + _frozenFailures.Count.ToString(CultureInfo.InvariantCulture)
                    + " decoder failure(s) — see tooltip";
            if (_frozenGuideCaveats.Count > 0)
                status += " · WARNING decoder-produced guides capped before overlay (see tooltip; zoom cannot recover them)";
            FrozenDecoderStatusText.Text = status;
            FrozenDecoderStatusText.ToolTip = status + "\n" + string.Join("\n", _frozenFailures.ToArray())
                + "\n" + string.Join("\n", _frozenGuideCaveats.ToArray());
            // A pass budget may cover only a prefix. Finish the frozen record
            // in subsequent duty-gated passes; never do this in Live.
            if (pass.Plan != null && _frozenEvidenceThrough > pass.Plan.CoveredStartSample
                && _frozenEvidenceThrough < pass.Capture.SampleCount)
                _decodeRefreshRequested = true;
        }

        private void OnFrozenDecoderClicked(int lane, int instance, double start, string source)
        {
            if (instance >= 0 && instance < _instances.Count) SelectDecoderPage(instance, false);
            var ownedRows = instance >= 0 && instance < _instances.Count
                && _instances[instance].LastResult != null
                ? new HashSet<DecoderRow>(_instances[instance].LastResult.Rows)
                : null;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (instance < 0 || instance >= _instances.Count
                    || ownedRows == null
                    || !ownedRows.Contains(_visibleRows[i])
                    || (Math.Abs(_visibleRows[i].StartSeconds - start) > 1e-9
                        && (!_visibleRows[i].TransactionStartSeconds.HasValue
                            || Math.Abs(_visibleRows[i].TransactionStartSeconds.Value - start) > 1e-9))
                    || (lane >= 0 && _visibleRows[i].Lane >= 0 && _visibleRows[i].Lane != lane))
                    continue;
                DecodeList.SelectedIndex = i;
                if (i < DecodeList.Items.Count) DecodeList.ScrollIntoView(DecodeList.Items[i]);
                return;
            }
            HintText.Text = source + " · D" + (lane < 0 ? "? (unassigned)" : lane.ToString(CultureInfo.InvariantCulture))
                + " @ " + start.ToString("0.########", CultureInfo.InvariantCulture)
                + " s. No matching row in the current table (it may show another decode pass).";
        }
    }
}
