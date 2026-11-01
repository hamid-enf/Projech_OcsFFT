// Fake-control host for the actual Arb history method bodies extracted by
// run_editor_ui_linux.py. It runs real ArbEditStack, not WPF or the board.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
#if WPF_METADATA
using System.Windows;
using System.Windows.Controls;
#endif

namespace Enf.OcsFFT.App.Views
{
#if !WPF_METADATA
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class TextBox { public string Text; }
    public sealed class TextBlock { public string Text; }
#endif
    public partial class ArbWaveEditorWindow
    {
        private sealed class ChannelState
        {
            public double[] Table;
            public double Fs;
            public string SourceNote = "", PointsText = "", ExpressionText = "", LengthText = "", ScaleText = "1", OffsetText = "0";
            public bool Invert;
        }
        private ChannelState _chA = new ChannelState(), _chB = new ChannelState();
        private readonly ArbEditStack _undoA = new ArbEditStack(4), _undoB = new ArbEditStack(4);
        private bool _editingB;
        private readonly TextBox SampleRateBox = new TextBox(), LengthBox = new TextBox();
        private readonly TextBlock HintText = new TextBlock();
        private ChannelState Active { get { return _editingB ? _chB : _chA; } }
        private ArbEditStack UndoStack { get { return _editingB ? _undoB : _undoA; } }
        private void RenderAll() { }
        private void UpdateOpButtons() { }
        private void SetEditingChannel(bool b) { _editingB = b; }
        public void Edit(bool b) { _editingB = b; }
        public void Set(double[] table, double rate, string note, string scale)
        { Active.Table = table; Active.Fs = rate; Active.SourceNote = note; Active.ScaleText = scale; }
        public void Mark(string label) { PushUndo(label); }
        public void Undo() { OnUndo(null, new RoutedEventArgs()); }
        public void Redo() { OnRedo(null, new RoutedEventArgs()); }
        public void CopyAtoB() { CopyChannel(_chA, _chB, "A→B"); }
        public void Swap() { OnSwapChannels(null, new RoutedEventArgs()); }
        public bool CanUndo { get { return UndoStack.CanUndo; } }
        public bool CanRedo { get { return UndoStack.CanRedo; } }
        public double[] Table { get { return Active.Table; } }
        public double Rate { get { return Active.Fs; } }
        public string Note { get { return Active.SourceNote; } }
        public string Scale { get { return Active.ScaleText; } }
        public string RateText { get { return SampleRateBox.Text; } }
        public string LengthText { get { return LengthBox.Text; } }
        public string Hint { get { return HintText.Text; } }
    }
}

#if !WPF_METADATA
internal static class EditorHistoryUiProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) passed++; else failed++; }
    public static int Main()
    {
        var ui = new Enf.OcsFFT.App.Views.ArbWaveEditorWindow();
        ui.Set(new double[] { 1, 2 }, 48000.125, "authored", "2"); ui.Mark("stereo import");
        ui.Set(new double[] { 8, 9, 10 }, 96000.25, "stereo L", "3"); ui.Undo();
        Check("undo restores exact old table, clock, and source note", ui.Table.Length == 2 && ui.Table[0] == 1
            && ui.Rate == 48000.125 && ui.Note == "authored");
        Check("undo refreshes editable clock and length, without claiming to restore output settings",
            ui.RateText == "48000.125" && ui.LengthText == "2" && ui.Scale == "3" && ui.Hint.Contains("output settings are unchanged"));
        ui.Redo();
        Check("redo restores actual new table, clock, and source note", ui.Table.Length == 3 && ui.Table[0] == 8
            && ui.Rate == 96000.25 && ui.Note == "stereo L" && ui.RateText == "96000.25" && ui.LengthText == "3");
        ui.Undo(); ui.Mark("new edit"); ui.Set(new double[] { 4 }, 48000.125, "new", "3");
        Check("new edit clears redo on active channel", !ui.CanRedo && ui.CanUndo);
        ui.Edit(true); ui.Set(new double[] { 99 }, 24000, "B", "4"); ui.Mark("B edit");
        ui.Set(new double[] { 100 }, 24000, "B edited", "4");
        ui.Edit(false); Check("channel A retains its independent history", ui.CanUndo);
        ui.CopyAtoB(); ui.Edit(true);
        Check("copy invalidates the target history rather than reviving an unrelated table", !ui.CanUndo && !ui.CanRedo
            && ui.Table[0] == 4 && ui.Rate == 48000.125 && ui.Hint.Contains("history cleared"));
        ui.Mark("after copy"); ui.Set(new double[] { 50 }, 12000, "B latest", "1");
        ui.Edit(false); ui.Mark("A latest"); ui.Set(new double[] { 60 }, 6000, "A latest", "1");
        ui.Swap(); bool clearA = !ui.CanUndo && !ui.CanRedo; ui.Edit(true);
        Check("swap invalidates both channel histories", clearA && !ui.CanUndo && !ui.CanRedo
            && ui.Hint.Contains("histories cleared"));
        Console.WriteLine("Arb history fake-UI probe: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
#endif
