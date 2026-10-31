// Product UART decoder runs on a known oversampled synthetic preview.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static partial class Program
{
    private static void DecoderComparisonTests()
    {
        LabUartComparison clean = ChartLabProtocol.UartComparison(false, false);
        DecoderResult result = clean.Result; LabProtocolSnapshot view = clean.Snapshot;
        Check(result.Error == null && result.Warnings.Count == 0 && result.Rows.Count == 2
            && result.Rows[0].Text == "0x45 'E'" && result.Rows[1].Text == "0xA5"
            && clean.DecoderSummary.Contains("0x45 'E'") && clean.DecoderSummary.Contains("0xA5"),
            "real UART decoder returns both synthetic bytes without warnings");
        Check(view.Document.Count == 2 && view.Document.SeriesAt(0).Name == "ENC preview"
            && view.Document.SeriesAt(1).Name == "RX sim" && view.Guides.Count == 49 && view.Guides.Suppressed == 0,
            "encoder preview and simulated RX occupy distinct lanes with all metadata");
        var trace = view.Document.SeriesAt(1).Trace; LogicCapture cap = clean.SimulatedCapture;
        bool samples = trace.Count == cap.SampleCount + 1;
        for (int i = 0; i < cap.SampleCount; i++)
            if (trace.XAt(i) != i / cap.SampleRateHz || trace.YAt(i) != (cap.Words[i] & 1u) || trace.BreakBefore(i)) samples = false;
        Check(samples && cap.SampleRateHz == 76800 && cap.SampleCount == 34 * 8
            && trace.XAt(cap.SampleCount) == cap.SampleCount / cap.SampleRateHz,
            "RX trace retains each eight-times-simulated sample and last endpoint");
        CompiledProtocolPlan originalPlan = ChartLabProtocol.UartFixture(true); bool exactPreview = true;
        for (int i = 0; i < cap.SampleCount; i++)
            if (cap.Words[i] != originalPlan.PreviewWords[i / 8]) exactPreview = false;
        Check(exactPreview, "clean decoder input repeats each exact encoder preview word eight times");
        bool annotations = true; int offset = 25;
        for (int i = 0; i < result.Annotations.Count; i++)
        {
            DecoderAnnotation a = result.Annotations[i]; NativeProtocolGuide g = view.Guides.At(offset + i);
            if (g.Source != NativeProtocolSource.Decoder || g.Shape != NativeProtocolShape.Cycle || g.Lane != 1
                || g.Start != a.StartSeconds || g.End != a.EndSeconds || g.Label != a.Label || g.GroupId != 0) annotations = false;
        }
        offset += result.Annotations.Count;
        for (int i = 0; i < result.BitAnnotations.Count; i++)
        {
            DecoderAnnotation a = result.BitAnnotations[i]; NativeProtocolGuide g = view.Guides.At(offset + i);
            if (g.Source != NativeProtocolSource.Decoder || g.Shape != NativeProtocolShape.Bit || g.Lane != 1
                || g.Start != a.StartSeconds || g.End != a.EndSeconds || g.Label != a.Label || g.GroupId != 0) annotations = false;
        }
        Check(annotations && result.Annotations.Count == 2 && result.BitAnnotations.Count == 22,
            "decoder annotations retain their own boundaries, labels, track and unassigned group");
        double original = trace.YAt(0); string label = view.Guides.At(25).Label;
        cap.Words[0] ^= 1u; result.Annotations.Clear();
        Check(trace.YAt(0) == original && view.Guides.At(25).Label == label,
            "display remains a copy after simulated capture and decoder result change");
        LabUartComparison error = ChartLabProtocol.UartComparison(true, false);
        Check(error.Result.Rows.Count == 2 && error.Result.Rows[0].Text.Contains("parity error")
            && error.DecoderSummary.Contains(error.Result.Rows[0].Text), "decoder parity error is surfaced verbatim, not masked by the word label");
        NativeProtocolGuide marker = error.Snapshot.Guides.At(error.Snapshot.Guides.Count - 1);
        Check(error.Snapshot.Guides.Count == 50 && marker.Shape == NativeProtocolShape.Marker
            && marker.Source == NativeProtocolSource.Decoder && marker.Lane == 1 && marker.GroupId == 0
            && marker.Label == "PARITY ERR" && marker.Start == error.Result.Rows[0].StartSeconds && marker.End == marker.Start,
            "parity marker is derived at the error row's actual start, not an inferred bit boundary");
        CompiledProtocolPlan plan = ChartLabProtocol.UartFixture(true); ProtocolBitCell parity = plan.BitCells.Find(b => b.Tag == "P");
        var changed = error.Snapshot.Document.SeriesAt(1).Trace;
        Check(changed.YAt(parity.StartTick * 8) != error.Snapshot.Document.SeriesAt(0).Trace.YAt(parity.StartTick)
            && changed.YAt((parity.EndTick - 1) * 8 + 7) != error.Snapshot.Document.SeriesAt(0).Trace.YAt(parity.EndTick - 1),
            "only simulated RX has the deliberate parity-bit corruption");
        bool exactCorruption = true;
        for (int i = 0; i < error.SimulatedCapture.SampleCount; i++)
        {
            uint expected = plan.PreviewWords[i / 8];
            if (i >= parity.StartTick * 8 && i < parity.EndTick * 8) expected ^= 1u;
            if (error.SimulatedCapture.Words[i] != expected) exactCorruption = false;
        }
        Check(exactCorruption, "parity corruption is limited to the explicit metadata cell");
        LabUartComparison gap = ChartLabProtocol.UartComparison(false, true);
        Check(gap.SimulatedCapture.SegmentStarts != null && gap.SimulatedCapture.SegmentStarts.Length == 1,
            "synthetic seam is attached to the decoder input");
        if (gap.SimulatedCapture.SegmentStarts == null || gap.SimulatedCapture.SegmentStarts.Length != 1) return;
        int seam = gap.SimulatedCapture.SegmentStarts[0]; var rx = gap.Snapshot.Document.SeriesAt(1).Trace;
        Check(gap.Result.Rows.Count == 0 && gap.Result.BitAnnotations.Count == 0 && gap.Result.Warnings.Count == 1
            && gap.DecoderSummary.Contains("No decoded rows.") && gap.DecoderSummary.Contains("discontinuities")
            && rx.BreakBefore(seam) && !rx.BreakBefore(seam - 1),
            "seam reaches both decoder and RX trace; missing rows and product warning remain visible");
        var crossing = new NativeProtocolGuides(gap.Snapshot.Document, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 1, rx.XAt(seam - 1), rx.XAt(seam + 1), "cross"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Marker, 1, rx.XAt(seam), rx.XAt(seam), "seam"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 1, rx.XAt(seam - 3), rx.XAt(seam - 2), "left") });
        Check(!crossing.KnownAt(0) && !crossing.KnownAt(1) && crossing.KnownAt(2),
            "explicit guides and markers crossing this simulated seam are suppressed");
    }
}
