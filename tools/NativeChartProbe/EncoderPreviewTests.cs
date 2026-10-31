// Product UART plan metadata mapped into immutable, bounded Lab guides.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static void EncoderPreviewTests()
    {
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
    }
}
