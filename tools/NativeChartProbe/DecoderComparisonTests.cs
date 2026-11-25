// Product UART decoder runs on a known oversampled synthetic preview.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static partial class Program
{
    private static void DecoderComparisonTests()
    {
        var unassignedRow = new DecoderRow(0, 1, "condition", "START");
        var matchingRow = new DecoderRow(0, 1, "condition", "START", 1);
        var conflictingRow = new DecoderRow(0, 1, "condition", "START", 0);
        Check(ChartLabProtocol.RowLaneProvenance(unassignedRow, 1) == NativeProtocolLaneProvenance.DisplayConvention
            && ChartLabProtocol.RowLaneProvenance(matchingRow, 1) == NativeProtocolLaneProvenance.SourceRole
            && Throws(delegate { ChartLabProtocol.RowLaneProvenance(conflictingRow, 1); })
            && Throws(delegate { ChartLabProtocol.RowLaneProvenance(unassignedRow, -1); })
            && Throws(delegate { ChartLabProtocol.RowLaneProvenance(null, 1); }),
            "unassigned row lane is a convention; conflicting supplied source roles fail closed");
        Check(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Marker, 0, 0, 0, "x").LaneProvenance
                == NativeProtocolLaneProvenance.Unspecified
            && Throws(delegate { new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Marker, 0, 0, 0,
                "x", 0, (NativeProtocolLaneProvenance)99); }),
            "unspecified lane provenance is not silently treated as source-supplied and invalid values refuse");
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
            if (g.Source != NativeProtocolSource.Decoder || g.Shape != NativeProtocolShape.Frame || g.Lane != 1
                || g.Start != a.StartSeconds || g.End != a.EndSeconds || g.Label != a.Label || g.GroupId != 0
                || g.LaneProvenance != NativeProtocolLaneProvenance.SourceRole) annotations = false;
        }
        offset += result.Annotations.Count;
        for (int i = 0; i < result.BitAnnotations.Count; i++)
        {
            DecoderAnnotation a = result.BitAnnotations[i]; NativeProtocolGuide g = view.Guides.At(offset + i);
            if (g.Source != NativeProtocolSource.Decoder || g.Shape != NativeProtocolShape.Bit || g.Lane != 1
                || g.Start != a.StartSeconds || g.End != a.EndSeconds || g.Label != a.Label || g.GroupId != 0
                || g.LaneProvenance != NativeProtocolLaneProvenance.SourceRole) annotations = false;
        }
        Check(annotations && result.Annotations.Count == 2 && result.BitAnnotations.Count == 22,
            "decoder annotations retain their own boundaries, labels, track and unassigned group");
        int frame0, frame1;
        Check(view.Guides.KnownFrameCount(2, 1 << 1) == 2
            && view.Guides.TryFrameIndex(2, 1 << 1, 0, out frame0)
            && view.Guides.TryFrameIndex(2, 1 << 1, 1, out frame1)
            && view.Guides.At(frame0).Label == result.Annotations[0].Label
            && view.Guides.At(frame1).Label == result.Annotations[1].Label
            && view.Guides.At(frame0).Start == result.Annotations[0].StartSeconds
            && view.Guides.At(frame0).End == result.Annotations[0].EndSeconds
            && view.Guides.At(frame0).GroupId == 0 && view.Guides.At(frame1).GroupId == 0,
            "UART decoder frame navigation exposes only exact word annotation spans and never invents groups");
        var invalid = new List<NativeProtocolGuide>();
        Check(Throws(delegate { ChartLabProtocol.AddDecoderGuide(invalid, null, NativeProtocolShape.Frame, 0); })
            && Throws(delegate { ChartLabProtocol.AddDecoderGuide(invalid, new DecoderAnnotation(0, 1, 1, "bad", 0), NativeProtocolShape.Frame, 0); })
            && Throws(delegate { ChartLabProtocol.AddDecoderGuide(invalid, new DecoderAnnotation(0, 1, 0, "bad", 1), NativeProtocolShape.Frame, 0); })
            && invalid.Count == 0, "UART decoder word bands reject missing, wrong-lane or wrong-track annotations atomically");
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
            && marker.Label == "PARITY ERR" && marker.Start == error.Result.Rows[0].StartSeconds && marker.End == marker.Start
            && error.Result.Rows[0].Lane == -1 && marker.LaneProvenance == NativeProtocolLaneProvenance.DisplayConvention,
            "parity marker is derived at the error row's actual start, not an inferred bit boundary");
        int badFrame;
        Check(error.Snapshot.Guides.KnownFrameCount(2, 1 << 1) == 2
            && error.Snapshot.Guides.TryFrameIndex(2, 1 << 1, 0, out badFrame)
            && error.Snapshot.Guides.At(badFrame).Label == error.Result.Annotations[0].Label
            && error.DecoderSummary.Contains("parity error") && marker.Label == "PARITY ERR",
            "word annotation and parity-error row/marker remain distinct without a fabricated validity verdict");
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
        Check(gap.Snapshot.Guides.KnownFrameCount(2, 1 << 1) == 0,
            "UART seam produces no guessed decoder frame when decoder supplies no word annotations");
        var crossing = new NativeProtocolGuides(gap.Snapshot.Document, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 1, rx.XAt(seam - 1), rx.XAt(seam + 1), "cross"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Marker, 1, rx.XAt(seam), rx.XAt(seam), "seam"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 1, rx.XAt(seam - 3), rx.XAt(seam - 2), "left") });
        Check(!crossing.KnownAt(0) && !crossing.KnownAt(1) && crossing.KnownAt(2),
            "explicit guides and markers crossing this simulated seam are suppressed");
        Check(typeof(ChartLabProtocol).GetMethod("I2cComparison", new[] { typeof(bool) }) != null,
            "product I2C decoder comparison is available for clean and seam simulations");
        I2cComparisonTests();
    }

    private static void I2cComparisonTests()
    {
        var clean = ChartLabProtocol.I2cComparison(false); var result = clean.Result;
        var view = clean.Snapshot; var cap = clean.SimulatedCapture; var plan = ChartLabProtocol.I2cFixture();
        Check(result.Error == null && result.Warnings.Count == 0 && result.Rows.Count == 4
            && result.Rows[0].Kind == "i2c-start" && result.Rows[0].Text == "START"
            && result.Rows[1].Text == "0x50 W · ACK" && result.Rows[2].Text == "0x45 'E' · ACK"
            && result.Rows[3].Kind == "i2c-stop" && result.Rows[3].Text == "STOP"
            && clean.DecoderSummary.Contains("0x50 W · ACK") && clean.DecoderSummary.Contains("0x45 'E' · ACK"),
            "product I2C decoder reports synthetic START, address, payload, ACK and STOP");
        Check(view.Document.Count == 4 && view.Document.SeriesAt(0).Name == "ENC SCL"
            && view.Document.SeriesAt(1).Name == "ENC SDA" && view.Document.SeriesAt(2).Name == "SIM SCL"
            && view.Document.SeriesAt(3).Name == "SIM SDA" && view.Guides.Count == 49 && view.Guides.Suppressed == 0,
            "two preview and two simulated capture roles remain distinct within the guide budget");
        bool exact = cap.LaneCount == 2 && cap.SampleRateHz == plan.Clock.Fout * 8
            && cap.SampleCount == plan.PreviewWords.Length * 8;
        for (int role = 0; role < 2; role++)
        {
            var line = view.Document.SeriesAt(role + 2).Trace;
            exact &= line.Count == cap.SampleCount + 1;
            for (int i = 0; i < cap.SampleCount; i++)
                exact &= cap.Words[i] == plan.PreviewWords[i / 8] && line.XAt(i) == i / cap.SampleRateHz
                    && line.YAt(i) == ((cap.Words[i] >> role) & 1u) && !line.BreakBefore(i);
            exact &= line.XAt(cap.SampleCount) == cap.SampleCount / cap.SampleRateHz
                && line.YAt(cap.SampleCount) == line.YAt(cap.SampleCount - 1);
        }
        Check(exact, "both simulated I2C lanes retain the exact repeated preview words, rate and endpoint");
        var original = ChartLabProtocol.EncoderSnapshot(plan); bool sameGuides = true;
        for (int i = 0; i < original.Guides.Count; i++)
        {
            var a = original.Guides.At(i); var b = view.Guides.At(i);
            sameGuides &= a.Source == b.Source && a.Shape == b.Shape && a.Lane == b.Lane
                && a.Start == b.Start && a.End == b.End && a.Label == b.Label && a.GroupId == b.GroupId
                && a.LaneProvenance == b.LaneProvenance;
        }
        Check(sameGuides, "encoder SDA guide identity is preserved in the four-lane comparison");
        bool annotations = result.Annotations.Count == 4 && result.BitAnnotations.Count == 18;
        int offset = original.Guides.Count;
        foreach (DecoderAnnotation a in result.Annotations)
        {
            var g = view.Guides.At(offset++);
            annotations &= a.Lane == 1 && a.Track == 0 && g.Source == NativeProtocolSource.Decoder
                && g.Shape == (result.Rows[offset - original.Guides.Count - 1].Kind == "i2c-addr"
                    || result.Rows[offset - original.Guides.Count - 1].Kind == "i2c-data" ? NativeProtocolShape.Frame : NativeProtocolShape.Cycle)
                && g.Lane == 3 && g.Start == a.StartSeconds
                && g.End == a.EndSeconds && g.Label == a.Label && g.GroupId == 0 && view.Guides.KnownAt(offset - 1)
                && g.LaneProvenance == NativeProtocolLaneProvenance.SourceRole;
        }
        foreach (DecoderAnnotation a in result.BitAnnotations)
        {
            var g = view.Guides.At(offset++);
            annotations &= a.Lane == 1 && a.Track == 1 && g.Source == NativeProtocolSource.Decoder
                && g.Shape == NativeProtocolShape.Bit && g.Lane == 3 && g.Start == a.StartSeconds
                && g.End == a.EndSeconds && g.Label == a.Label && g.GroupId == 0 && view.Guides.KnownAt(offset - 1)
                && g.LaneProvenance == NativeProtocolLaneProvenance.SourceRole;
        }
        Check(annotations, "I2C decoder bounds and labels map only supplied SDA lanes and tracks to SIM SDA");
        int addr, data;
        Check(view.Guides.KnownFrameCount(2, 1 << 3) == 2
            && view.Guides.TryFrameIndex(2, 1 << 3, 0, out addr) && view.Guides.TryFrameIndex(2, 1 << 3, 1, out data)
            && view.Guides.At(addr).Label == result.Annotations[1].Label && view.Guides.At(data).Label == result.Annotations[2].Label
            && view.Guides.At(addr).Start == result.Rows[1].StartSeconds && view.Guides.At(addr).End == result.Rows[1].EndSeconds
            && view.Guides.At(data).Start == result.Rows[2].StartSeconds && view.Guides.At(data).End == result.Rows[2].EndSeconds
            && view.Guides.At(addr).GroupId == 0 && view.Guides.At(data).GroupId == 0,
            "I2C frame navigation contains only exact decoder address/data row spans with unassigned groups");
        Check(view.Guides.At(original.Guides.Count).Shape == NativeProtocolShape.Cycle
            && view.Guides.At(original.Guides.Count + 3).Shape == NativeProtocolShape.Cycle,
            "I2C START and STOP annotations remain condition bands, never byte frames");
        I2cDecoderBandContractTests();
        bool markers = true; int markerCount = 0;
        foreach (DecoderRow row in result.Rows)
            if (row.Kind == "i2c-start" || row.Kind == "i2c-restart" || row.Kind == "i2c-stop")
            {
                var g = view.Guides.At(offset++); markerCount++;
                markers &= g.Source == NativeProtocolSource.Decoder && g.Shape == NativeProtocolShape.Marker
                    && g.Lane == 3 && g.Start == row.StartSeconds && g.End == row.StartSeconds
                    && g.Label == row.Text && g.GroupId == 0 && view.Guides.KnownAt(offset - 1) && row.Lane == -1
                    && g.LaneProvenance == NativeProtocolLaneProvenance.DisplayConvention;
            }
        Check(markers && markerCount == 2 && offset == view.Guides.Count,
            "START/STOP markers come from condition row starts, not fabricated bit boundaries");
        double saved = view.Document.SeriesAt(3).Trace.YAt(0); string label = view.Guides.At(original.Guides.Count).Label;
        cap.Words[0] ^= 2u; result.Annotations.Clear();
        Check(view.Document.SeriesAt(3).Trace.YAt(0) == saved && view.Guides.At(original.Guides.Count).Label == label,
            "I2C comparison snapshots own copied levels and annotations");
        var gap = ChartLabProtocol.I2cComparison(true); var gapCap = gap.SimulatedCapture;
        Check(gapCap.SegmentStarts != null && gapCap.SegmentStarts.Length == 1
            && gapCap.SegmentStarts[0] == plan.BitCells[5].StartTick * 8 + 4,
            "I2C seam is an explicit discontinuity inside a supplied address cell");
        if (gapCap.SegmentStarts == null || gapCap.SegmentStarts.Length != 1) return;
        int seam = gapCap.SegmentStarts[0]; bool noBridges = true;
        for (int role = 0; role < 2; role++)
        {
            var line = gap.Snapshot.Document.SeriesAt(role + 2).Trace;
            noBridges &= line.BreakBefore(seam) && !line.BreakBefore(seam - 1)
                && !gap.Snapshot.Document.SeriesAt(role).Trace.BreakBefore(seam / 8);
            var seamGuides = new NativeProtocolGuides(gap.Snapshot.Document, new[] {
                new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, role + 2,
                    line.XAt(seam - 1), line.XAt(seam + 1), "cross"),
                new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Marker, role + 2,
                    line.XAt(seam), line.XAt(seam), "seam") });
            noBridges &= !seamGuides.KnownAt(0) && !seamGuides.KnownAt(1);
        }
        Check(noBridges, "both simulated lanes mark the seam and suppress crossing bands and event markers");
        Check(gap.Result.Rows.Count == 2 && gap.Result.Rows[0].Kind == "i2c-start" && gap.Result.Rows[1].Kind == "i2c-stop"
            && gap.Result.BitAnnotations.Count == 0 && gap.Result.Warnings.Count == 1
            && gap.DecoderSummary.Contains("discontinuities") && !gap.DecoderSummary.Contains("0x50 W")
            && !gap.DecoderSummary.Contains("0x45 'E'") && gap.Snapshot.Guides.Count == 29,
            "decoder warning and omitted partial bytes survive the discontinuity without invented output");
        Check(gap.Snapshot.Guides.KnownFrameCount(2, 1 << 3) == 0 && gap.Snapshot.Guides.KnownMarkerCount(2, 1 << 3) == 2,
            "I2C seam preserves explicit START/STOP events but fabricates no address/data frame");
    }
    private static DecoderResult I2cBandFixture()
    {
        var d = new DecoderResult();
        d.Rows.Add(new DecoderRow(0.0, 0.1, "i2c-start", "START"));
        d.Annotations.Add(new DecoderAnnotation(0.0, 0.1, 1, "START", 0));
        d.Rows.Add(new DecoderRow(0.2, 0.3, "i2c-addr", "0x50 W · NACK"));
        d.Annotations.Add(new DecoderAnnotation(0.2, 0.3, 1, "0x50 W", 0));
        return d;
    }
    private static bool I2cBandsRejectWithoutPartialChange(DecoderResult d)
    {
        var sentinel = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, 0, 0, 1, "sentinel");
        var output = new List<NativeProtocolGuide> { sentinel };
        return Throws(delegate { ChartLabProtocol.AddI2cDecoderBands(output, d); })
            && output.Count == 1 && object.ReferenceEquals(output[0], sentinel);
    }
    private static void I2cDecoderBandContractTests()
    {
        var valid = I2cBandFixture(); var output = new List<NativeProtocolGuide>();
        ChartLabProtocol.AddI2cDecoderBands(output, valid);
        Check(output.Count == 2 && output[0].Shape == NativeProtocolShape.Cycle && output[0].Label == "START"
            && output[1].Shape == NativeProtocolShape.Frame && output[1].Label == "0x50 W"
            && output[1].Start == 0.2 && output[1].End == 0.3 && output[1].GroupId == 0,
            "NACK row stays a byte annotation without claiming ACK or group membership");
        var extra = I2cBandFixture(); extra.Annotations.Add(new DecoderAnnotation(.4, .5, 1, "extra"));
        var wrongStart = I2cBandFixture(); wrongStart.Annotations[1] = new DecoderAnnotation(.21, .3, 1, "0x50 W");
        var wrongEnd = I2cBandFixture(); wrongEnd.Annotations[1] = new DecoderAnnotation(.2, .31, 1, "0x50 W");
        var wrongText = I2cBandFixture(); wrongText.Rows[1] = new DecoderRow(.2, .3, "i2c-addr", "0x51 W · ACK");
        var wrongKind = I2cBandFixture(); wrongKind.Rows[1] = new DecoderRow(.2, .3, "other", "0x50 W · NACK");
        var wrongCondition = I2cBandFixture(); wrongCondition.Rows[0] = new DecoderRow(0, .1, "i2c-start", "STOP");
        var wrongLane = I2cBandFixture(); wrongLane.Annotations[1] = new DecoderAnnotation(.2, .3, 0, "0x50 W");
        var wrongTrack = I2cBandFixture(); wrongTrack.Annotations[1] = new DecoderAnnotation(.2, .3, 1, "0x50 W", 1);
        var conflictingRowLane = I2cBandFixture(); conflictingRowLane.Rows[1] = new DecoderRow(.2, .3, "i2c-addr", "0x50 W · NACK", 0);
        var missing = I2cBandFixture(); missing.Annotations[1] = null;
        Check(I2cBandsRejectWithoutPartialChange(extra) && I2cBandsRejectWithoutPartialChange(wrongStart)
            && I2cBandsRejectWithoutPartialChange(wrongEnd) && I2cBandsRejectWithoutPartialChange(wrongText)
            && I2cBandsRejectWithoutPartialChange(wrongKind) && I2cBandsRejectWithoutPartialChange(wrongCondition)
            && I2cBandsRejectWithoutPartialChange(wrongLane) && I2cBandsRejectWithoutPartialChange(wrongTrack)
            && I2cBandsRejectWithoutPartialChange(conflictingRowLane) && I2cBandsRejectWithoutPartialChange(missing),
            "mismatched I2C row/annotation metadata is rejected before any output is appended");
        var full = new List<NativeProtocolGuide>();
        for (int i = 0; i < NativeProtocolGuides.MaxGuides; i++) full.Add(output[0]);
        Check(Throws(delegate { ChartLabProtocol.AddI2cDecoderBands(full, valid); }) && full.Count == NativeProtocolGuides.MaxGuides,
            "I2C decoder band budget is checked before appending any bands");
        var restart = new DecoderResult(); restart.Rows.Add(new DecoderRow(.4, .5, "i2c-restart", "RESTART"));
        restart.Annotations.Add(new DecoderAnnotation(.4, .5, 1, "RESTART"));
        var restartGuides = new List<NativeProtocolGuide>(); ChartLabProtocol.AddI2cDecoderBands(restartGuides, restart);
        Check(restartGuides.Count == 1 && restartGuides[0].Shape == NativeProtocolShape.Cycle && restartGuides[0].Label == "RESTART",
            "RESTART is classified as an explicit condition and not a byte");
    }

}
