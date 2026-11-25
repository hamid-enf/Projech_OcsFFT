// Verbatim Scope handlers; controls and event loop are stubs, not WPF or a board.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

internal sealed class RoutedEventArgs : EventArgs { }
internal sealed class ComboBox { public int SelectedIndex = 0; public object SelectedItem; }
internal sealed class ComboBoxItem { public object Content; }
internal sealed class CheckBox { public bool? IsChecked; }
internal sealed class TextBox { public string Text; }
internal sealed class Hint { public string Text; }
internal sealed class Chart { public void SetLineSkew(int channel, double skew) { } }

internal sealed class ScopeUi
{
    public ScopeChannel[] _chanCfg = { new ScopeChannel(), new ScopeChannel() };
    public readonly object _triggerOptionsGate = new object();
    public readonly ComboBox Ch1Coupling = new ComboBox(), Ch1Probe = new ComboBox(),
        Ch2Coupling = new ComboBox(), Ch2Probe = new ComboBox(), TrigTypeCombo = new ComboBox();
    public readonly CheckBox Ch1Invert = new CheckBox(), Ch1Bw = new CheckBox(),
        Ch2Invert = new CheckBox(), Ch2Bw = new CheckBox();
    public readonly TextBox Ch1Skew = new TextBox(), Ch2Skew = new TextBox(),
        Ch1ExtScale = new TextBox { Text = "1" }, Ch2ExtScale = new TextBox { Text = "1" },
        Ch1ExtOffset = new TextBox { Text = "0" }, Ch2ExtOffset = new TextBox { Text = "0" };
    public readonly Hint DisplayHint = new Hint(), ConfigHint = new Hint();
    public readonly Chart ScopeChart = new Chart();
    public double[] _chanSkew = new double[2];
    public bool _running, _triggerMode, _segmented, AcceptOptions = true;
    public int _trigChannel = 0;
    public double _trigLevel = 1.2;
    public TriggerEdge _trigEdge = TriggerEdge.Rising;
    private bool TryReadTriggerOptions(out string error)
    { error = AcceptOptions ? null : "fixture rejected"; return AcceptOptions; }
    // INSERT_METHODS
    public void EditFrontEnd() { OnChannelConfigChanged(Ch1Invert, new RoutedEventArgs()); }
    public void EditSecondFrontEnd() { OnChannelConfigChanged(Ch2Invert, new RoutedEventArgs()); }
    public void EditTrigger() { ApplyTriggerOptionsLive(); }
}

internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool good, string detail)
    { Console.WriteLine("[" + (good ? "PASS" : "FAIL") + "] " + name + " " + detail); if (good) pass++; else fail++; }
    private static bool Contains(string text, string needle)
    { return text != null && text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0; }
    public static int Main()
    {
        var active = new ScopeUi { _running = true, _triggerMode = true };
        active.Ch1Invert.IsChecked = true;
        active.EditFrontEnd();
        Check("normal front-end warns the current armed capture retains old trigger settings",
            active._chanCfg[0].Invert && Contains(active.DisplayHint.Text, "armed capture")
            && Contains(active.DisplayHint.Text, "keeps") && Contains(active.DisplayHint.Text, "re-arm"), active.DisplayHint.Text);
        var second = new ScopeUi { _running = true, _triggerMode = true };
        second.Ch2Invert.IsChecked = true; second.EditSecondFrontEnd();
        Check("second-channel front-end also warns while preserving independent settings",
            second._chanCfg[1].Invert && !second._chanCfg[0].Invert && Contains(second.DisplayHint.Text, "CH2")
            && Contains(second.DisplayHint.Text, "armed capture"), second.DisplayHint.Text);
        var filtered = new ScopeUi { _running = true, _triggerMode = true };
        filtered.Ch1Coupling.SelectedIndex = 1; filtered.Ch1Bw.IsChecked = true; filtered.EditFrontEnd();
        Check("AC/BW and armed-snapshot notices remain visible together",
            Contains(filtered.DisplayHint.Text, "AC/BW is stateful") && Contains(filtered.DisplayHint.Text, "armed capture"), filtered.DisplayHint.Text);
        var segmented = new ScopeUi { _running = true, _triggerMode = true, _segmented = true };
        segmented.EditFrontEnd();
        Check("segmented front-end warns the collector keeps its armed trigger settings",
            Contains(segmented.DisplayHint.Text, "segmented") && Contains(segmented.DisplayHint.Text, "armed")
            && Contains(segmented.DisplayHint.Text, "re-arm"), segmented.DisplayHint.Text);
        var rolling = new ScopeUi { _running = true, _triggerMode = false };
        rolling.EditFrontEnd();
        Check("rolling front-end avoids a spurious trigger-arm warning", !Contains(rolling.DisplayHint.Text, "armed"), rolling.DisplayHint.Text);
        var stopped = new ScopeUi { _running = false, _triggerMode = true };
        stopped.EditFrontEnd();
        Check("stopped front-end avoids a spurious trigger-arm warning", !Contains(stopped.DisplayHint.Text, "armed"), stopped.DisplayHint.Text);
        active.TrigTypeCombo.SelectedItem = new ComboBoxItem { Content = "Edge" };
        active.EditTrigger();
        Check("normal trigger options warn the current armed capture can use previous settings",
            Contains(active.ConfigHint.Text, "armed capture") && Contains(active.ConfigHint.Text, "previous")
            && Contains(active.ConfigHint.Text, "next arm") && Contains(active.ConfigHint.Text, "re-arm"), active.ConfigHint.Text);
        segmented.TrigTypeCombo.SelectedItem = new ComboBoxItem { Content = "Edge" };
        segmented.EditTrigger();
        Check("segmented trigger options remain staged until the next run",
            Contains(segmented.ConfigHint.Text, "next segmented run") && Contains(segmented.ConfigHint.Text, "keeps its armed"), segmented.ConfigHint.Text);
        active.AcceptOptions = false; active.EditTrigger();
        Check("invalid live trigger options keep their rejection warning",
            Contains(active.ConfigHint.Text, "not updated") && Contains(active.ConfigHint.Text, "fixture rejected"), active.ConfigHint.Text);
        Console.WriteLine("SCOPE LIVE NOTICES: " + pass + " passed / " + fail + " failed (actual handlers, fake UI; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
