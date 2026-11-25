// Product UART plan metadata mapped into immutable, bounded Lab guides.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static void EncoderPreviewTests()
    {
        Check(typeof(NativeProtocolGuide).GetProperty("LaneProvenance") != null,
            "protocol guides expose whether lane placement is supplied or an adapter convention");
        CompiledProtocolPlan plan = ChartLabProtocol.UartFixture(false);
        LabProtocolSnapshot view = ChartLabProtocol.EncoderSnapshot(plan);
        Check(plan.Protocol == EncoderProtocolKind.Uart && plan.PreviewWords.Length == 32 && plan.Clock.Fout == 9600
            && plan.CommandSpans.Count == 1 && plan.CycleSpans.Count == 2 && plan.BitCells.Count == 20,
            "synthetic UART fixture comes from the product compiler with explicit metadata");
        Check(view.Document.Count == 1 && view.Guides.Count == 23 && view.Guides.Suppressed == 0
            && view.Document.SeriesAt(0).Trace.Count == plan.PreviewWords.Length + 1,
            "encoder preview contains one complete bounded pass and all explicit guides");
        var trace = view.Document.SeriesAt(0).Trace; bool words = true;
        for (int i = 0; i < plan.PreviewWords.Length; i++)
            if (trace.XAt(i) != i / plan.Clock.Fout || trace.YAt(i) != (plan.PreviewWords[i] & 1u)) words = false;
        Check(words && trace.XAt(plan.PreviewWords.Length) == plan.PreviewWords.Length / plan.Clock.Fout
            && trace.YAt(plan.PreviewWords.Length) == trace.YAt(plan.PreviewWords.Length - 1),
            "digital steps retain every preview word and explicit carrier tick endpoint");
        NativeProtocolGuide command = view.Guides.At(0); bool cycles = true, bits = true;
        for (int i = 0; i < plan.CycleSpans.Count; i++)
        {
            ProtocolCycleSpan original = plan.CycleSpans[i]; NativeProtocolGuide g = view.Guides.At(1 + i);
            if (g.Shape != NativeProtocolShape.Cycle || g.Start != original.StartTick / plan.Clock.Fout
                || g.End != original.EndTick / plan.Clock.Fout || g.Label != original.Label || g.GroupId != original.CommandIndex + 1) cycles = false;
        }
        for (int i = 0; i < plan.BitCells.Count; i++)
        {
            ProtocolBitCell original = plan.BitCells[i]; NativeProtocolGuide g = view.Guides.At(1 + plan.CycleSpans.Count + i);
            if (g.Shape != NativeProtocolShape.Bit || g.Start != original.StartTick / plan.Clock.Fout
                || g.End != original.EndTick / plan.Clock.Fout || g.Label != original.Tag || g.GroupId != 0) bits = false;
        }
        Check(command.Shape == NativeProtocolShape.Frame && command.GroupId == 1
            && command.Start == plan.CommandSpans[0].StartTick / plan.Clock.Fout
            && command.End == plan.CommandSpans[0].EndTick / plan.Clock.Fout, "command group boundaries are explicit plan ticks");
        Check(cycles && bits, "cycle labels and bit boundaries come directly from plan; bit groups remain unspecified");
        bool uartLaneOrigins = true;
        for (int i = 0; i < view.Guides.Count; i++)
        {
            NativeProtocolGuide g = view.Guides.At(i);
            uartLaneOrigins &= g.Lane == 0 && g.LaneProvenance == (g.Shape == NativeProtocolShape.Bit
                ? NativeProtocolLaneProvenance.SourceRole : NativeProtocolLaneProvenance.DisplayConvention);
        }
        Check(uartLaneOrigins, "UART commands/cycles have a convention lane while bit cells map an explicit source role");
        Check(view.Guides.At(1).Label.Contains("0x45") && view.Guides.At(2).Label.Contains("0xA5"),
            "two original byte labels are preserved rather than reconstructed");
        double firstY = trace.YAt(0); string firstLabel = view.Guides.At(1).Label;
        plan.PreviewWords[0] ^= 1; plan.CycleSpans[0].Label = "changed"; plan.BitCells[0].StartTick++;
        Check(trace.YAt(0) == firstY && view.Guides.At(1).Label == firstLabel && view.Guides.At(3).Start != plan.BitCells[0].StartTick / plan.Clock.Fout,
            "snapshot retains copied words, labels and bit coordinates after source changes");
        plan = ChartLabProtocol.UartFixture(true); view = ChartLabProtocol.EncoderSnapshot(plan);
        bool parityOne = false, parityZero = false;
        for (int i = 0; i < view.Guides.Count; i++) { parityOne |= view.Guides.At(i).Label == "P=1"; parityZero |= view.Guides.At(i).Label == "P=0"; }
        Check(plan.BitCells.Count == 22 && view.Guides.Count == 25 && parityOne && parityZero,
            "even-parity option shows both parity values from supplied bit metadata");
        plan = ChartLabProtocol.UartFixture(false); plan.BitCells[0].EndTick += 1;
        view = ChartLabProtocol.EncoderSnapshot(plan);
        Check(view.Guides.At(3).End == plan.BitCells[0].EndTick / plan.Clock.Fout,
            "nonuniform explicit bit duration is used directly, never divided from a frame");
        plan.CommandSpans[0].CommandIndex = 7; foreach (ProtocolCycleSpan span in plan.CycleSpans) span.CommandIndex = 7;
        view = ChartLabProtocol.EncoderSnapshot(plan);
        Check(view.Guides.At(0).GroupId == 8 && view.Guides.At(1).GroupId == 8 && view.Guides.At(3).GroupId == 0,
            "only explicit command identity determines group membership");
        plan = ChartLabProtocol.UartFixture(false); plan.BitCells[0].DataRoleIndex = 1;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "wrong data role is refused");
        plan = ChartLabProtocol.UartFixture(false); plan.BitCells[0].EndTick = plan.BitCells[0].StartTick;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "zero-width bit metadata is refused");
        plan = ChartLabProtocol.UartFixture(false); plan.PreviewWords[0] |= 2u;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "unrepresented preview role is not silently dropped");
        plan = ChartLabProtocol.UartFixture(false); plan.CycleSpans[0].CommandIndex = 22;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "unknown command group is refused");
        plan = ChartLabProtocol.UartFixture(false); plan.Clock.Fout = double.NaN;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "invalid preview clock is refused");
        plan = ChartLabProtocol.UartFixture(false);
        while (plan.BitCells.Count < 128) plan.BitCells.Add(plan.BitCells[0]);
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(plan); }), "guide budget fails closed without truncation");

        // Compile a two-wire, in-memory I2C plan using the product encoder;
        // no physical bus, receiver acknowledgement or output is involved.
        Func<CompiledProtocolPlan> makeI2c = delegate {
            return ProtocolEncoderEngine.Compile(EncoderProtocolKind.I2c,
                new[] { new ProtocolQueueCommand { Address = 0x50, Payload = "hex:45", PostGapTicks = 8 } },
                100000, 0, 0, 0, EncoderRepeatMode.SingleShot, 1,
                new[] { 0, 1 }, new[] { 1, 16 }, new[] { true, true });
        };
        CompiledProtocolPlan twoWire = makeI2c(); LabProtocolSnapshot i2c = null;
        try { i2c = ChartLabProtocol.EncoderSnapshot(twoWire); } catch (ArgumentException) { }
        Check(i2c != null, "product I2C preview can be copied into an explicitly two-wire synthetic chart");
        if (i2c == null) return;
        Check(twoWire.Roles.Length == 2 && twoWire.Roles[0] == "SCL" && twoWire.Roles[1] == "SDA"
            && i2c.Document.Count == 2 && i2c.Document.SeriesAt(0).Name == "I2C SCL"
            && i2c.Document.SeriesAt(1).Name == "I2C SDA" && i2c.Guides.Suppressed == 0
            && i2c.Guides.Count == twoWire.CommandSpans.Count + twoWire.CycleSpans.Count + twoWire.BitCells.Count,
            "I2C lanes and guide count preserve the compiler's role and metadata identities");
        bool exactI2c = true;
        for (int role = 0; role < 2; role++)
        {
            var line = i2c.Document.SeriesAt(role).Trace;
            exactI2c &= line.Count == twoWire.PreviewWords.Length + 1;
            for (int tick = 0; tick < twoWire.PreviewWords.Length; tick++)
                exactI2c &= line.XAt(tick) == tick / twoWire.Clock.Fout
                    && line.YAt(tick) == ((twoWire.PreviewWords[tick] >> role) & 1u);
            exactI2c &= line.XAt(twoWire.PreviewWords.Length) == twoWire.PreviewWords.Length / twoWire.Clock.Fout
                && line.YAt(twoWire.PreviewWords.Length) == line.YAt(twoWire.PreviewWords.Length - 1);
        }
        Check(exactI2c, "both copied I2C traces retain every role bit and tick without inferred samples");
        bool explicitI2c = i2c.Guides.At(0).Shape == NativeProtocolShape.Frame && i2c.Guides.At(0).Lane == 1;
        int bitOffset = twoWire.CommandSpans.Count + twoWire.CycleSpans.Count;
        for (int k = 0; k < twoWire.CycleSpans.Count; k++)
        {
            var original = twoWire.CycleSpans[k]; var guide = i2c.Guides.At(twoWire.CommandSpans.Count + k);
            explicitI2c &= guide.Lane == 1 && guide.Shape == NativeProtocolShape.Cycle
                && guide.Start == original.StartTick / twoWire.Clock.Fout && guide.End == original.EndTick / twoWire.Clock.Fout
                && guide.Label == original.Label && guide.GroupId == original.CommandIndex + 1;
        }
        bool sawAck = false;
        for (int k = 0; k < twoWire.BitCells.Count; k++)
        {
            var original = twoWire.BitCells[k]; var guide = i2c.Guides.At(bitOffset + k);
            string expected = original.Tag;
            if (original.BitValue >= 0 && expected != "0" && expected != "1") expected += "=" + original.BitValue;
            explicitI2c &= original.DataRoleIndex == 1 && guide.Lane == 1 && guide.Shape == NativeProtocolShape.Bit
                && guide.Start == original.StartTick / twoWire.Clock.Fout && guide.End == original.EndTick / twoWire.Clock.Fout
                && guide.Label == expected && guide.GroupId == 0;
            sawAck |= guide.Label == "ACK=0";
        }
        Check(explicitI2c && sawAck, "I2C cycle times and explicit SDA bit-cell metadata retain framing and ACK labels");
        bool i2cLaneOrigins = true;
        for (int i = 0; i < i2c.Guides.Count; i++)
        {
            var g = i2c.Guides.At(i);
            i2cLaneOrigins &= g.Lane == 1 && g.LaneProvenance == (g.Shape == NativeProtocolShape.Bit
                ? NativeProtocolLaneProvenance.SourceRole : NativeProtocolLaneProvenance.DisplayConvention);
        }
        Check(i2cLaneOrigins, "I2C command and cycle lane is a display convention; each bit carries its supplied SDA role");
        double savedSda = i2c.Document.SeriesAt(1).Trace.YAt(0); string savedCycle = i2c.Guides.At(1).Label;
        twoWire.PreviewWords[0] ^= 2u; twoWire.CycleSpans[0].Label = "changed";
        Check(i2c.Document.SeriesAt(1).Trace.YAt(0) == savedSda && i2c.Guides.At(1).Label == savedCycle,
            "I2C role words and supplied labels are snapshot-owned");
        twoWire = makeI2c(); twoWire.Roles[0] = "SDA";
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(twoWire); }), "I2C role identity or ordering cannot be silently exchanged");
        twoWire = makeI2c(); twoWire.BitCells[0].DataRoleIndex = 0;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(twoWire); }), "I2C bit metadata cannot be reassigned to SCL");
        twoWire = makeI2c(); twoWire.PreviewWords[0] |= 4u;
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(twoWire); }), "unrepresented third I2C role is refused");
        twoWire = makeI2c(); while (twoWire.BitCells.Count < 128) twoWire.BitCells.Add(twoWire.BitCells[0]);
        Check(Throws(delegate { ChartLabProtocol.EncoderSnapshot(twoWire); }), "I2C metadata above the guide budget is refused, never truncated");

    }
}
