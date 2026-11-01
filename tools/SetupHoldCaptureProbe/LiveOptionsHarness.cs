// Real App trigger-option parser and numeric helpers are inserted verbatim.
// The controls and sources are stand-ins; this is not a WPF test.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Channels;
internal sealed class Control { public int SelectedIndex = 0; public string Text = "0"; }
internal sealed class Source : ISampleSource
{
    public double SampleRateHz { get { return 1000; } } public long SamplesEmitted { get { return 0; } }
    public double[] Generate(int count) { return new double[0]; } public void Reset() { }
}
internal sealed class OptionsHarness
{
    public readonly object _triggerOptionsGate = new object();
    public ISampleSource[] _sources = { new Source(), new Source() };
    public int _trigChannel = 0, _trigType = 0, _trigStable = 2, _shDataChannel = 1, _nthEdgeCount = 2, _cmbEvents = 2;
    public double _trigLevel = .4, _trigBand = .05, _shSetup = .001, _shHold = .001, _shDataLevel = .7;
    public double _pulseMin = 9, _pulseMax = 10, _trigLower = .1, _trigUpper = .7, _glitchMax = .001;
    public double _timeoutSeconds = .001, _rfMin = 0, _rfMax = .001, _cmbLevelA = .5, _cmbLevelB = .5;
    public double _cmbWindowSeconds = double.PositiveInfinity, _holdoffSeconds = 0;
    public bool _cmbRisingA = true, _cmbRisingB = false;
    public TriggerEdge _trigEdge = TriggerEdge.Rising; public TriggerCoupling _trigCoupling = TriggerCoupling.DC;
    public PulseCondition _pulseCondition = PulseCondition.LessThan; public WindowEvent _windowEvent = WindowEvent.Enter;
    public RuntDirection _runtDirection = RuntDirection.Positive; public WaveformPolarity _glitchPolarity = WaveformPolarity.Positive;
    public Control TrigChannelCombo = new Control(), TrigTypeCombo = new Control(), TrigLevelBox = new Control { Text = ".4" },
        TrigEdgeCombo = new Control(), TrigCouplingCombo = new Control(), TrigRejectBox = new Control { Text = ".05" },
        PulseMinBox = new Control { Text = ".0001" }, PulseMaxBox = new Control { Text = ".001" }, PulseCondCombo = new Control(),
        TrigLowerBox = new Control { Text = ".1" }, TrigUpperBox = new Control { Text = ".7" }, WindowEventCombo = new Control(),
        RuntDirCombo = new Control(), GlitchMaxBox = new Control { Text = ".001" }, GlitchPolarityCombo = new Control(),
        TimeoutBox = new Control { Text = ".001" }, NthCountBox = new Control { Text = "2" },
        RfMinBox = new Control { Text = "0" }, RfMaxBox = new Control { Text = ".001" },
        ShSetupBox = new Control { Text = ".003" }, ShHoldBox = new Control { Text = ".002" }, ShDataLevelBox = new Control { Text = ".7" },
        ShDataChannelCombo = new Control { SelectedIndex = 1 }, CmbLevelABox = new Control { Text = ".5" }, CmbLevelBBox = new Control { Text = ".5" },
        CmbEdgeACombo = new Control(), CmbEdgeBCombo = new Control(), CmbWindowBox = new Control { Text = "inf" },
        CmbEventsBox = new Control { Text = "2" }, TrigHoldoffBox = new Control { Text = "0" };
    private void UpdateCouplingUnit() { }
    // BEGIN_METHODS_INSERTED_HERE
    // END_METHODS_INSERTED_HERE
    public bool Read(out string error) { return TryReadTriggerOptions(out error); }
    public WaveformRule CurrentNth() { return NthEdgeRule(_trigLevel, _trigEdge, _nthEdgeCount); }
    public WaveformRule CurrentGlitch() { return GlitchRule(_trigLevel, _glitchPolarity, _glitchMax); }
    public int RestoredGlitch(Dictionary<string, object> config) { return RestoreGlitchPolarityIndex(config); }
    public string EmptyWhy(double[] view) { return SearchEmptyWhy(1000, view, 0); }
    public string Snapshot()
    {
        return string.Join("|", new object[] { _trigChannel, _trigType, _trigLevel, _trigEdge, _trigCoupling, _trigBand,
            _trigStable, _pulseMin, _pulseMax, _pulseCondition, _trigLower, _trigUpper, _windowEvent, _runtDirection,
            _glitchMax, _glitchPolarity, _timeoutSeconds, _nthEdgeCount, _rfMin, _rfMax, _shSetup, _shHold,
            _shDataLevel, _shDataChannel, _cmbLevelA, _cmbLevelB, _cmbRisingA, _cmbRisingB, _cmbWindowSeconds,
            _cmbEvents, _holdoffSeconds });
    }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static void RefusesUnchanged(string name, OptionsHarness h)
    { string before = h.Snapshot(), error; bool ok = h.Read(out error); Check(name, !ok && error != null && h.Snapshot() == before, "error=" + error); }
    private static bool ApplyPair(OptionsHarness h, bool first)
    {
        h.TrigTypeCombo.SelectedIndex = 11; h.TrigChannelCombo.SelectedIndex = first ? 0 : 1;
        h.ShDataChannelCombo.SelectedIndex = first ? 1 : 0; h.TrigLevelBox.Text = first ? ".4" : ".9";
        h.ShSetupBox.Text = first ? ".003" : ".009"; h.ShHoldBox.Text = first ? ".002" : ".008";
        h.TrigEdgeCombo.SelectedIndex = first ? 0 : 1; string error; return h.Read(out error);
    }
    public static int Main()
    {
        var same = new OptionsHarness(); same.TrigChannelCombo.SelectedIndex = 1; same.TrigTypeCombo.SelectedIndex = 11;
        RefusesUnchanged("invalid setup/hold pair preserves every prior field", same);
        var invalid = new OptionsHarness(); invalid.TrigChannelCombo.SelectedIndex = 1; invalid.TrigLevelBox.Text = "NaN";
        RefusesUnchanged("non-finite level and changed channel preserve prior settings", invalid);
        var pulse = new OptionsHarness(); pulse.TrigChannelCombo.SelectedIndex = 1; pulse.TrigTypeCombo.SelectedIndex = 1; pulse.PulseMinBox.Text = "-1";
        RefusesUnchanged("out-of-range pulse preserves prior settings", pulse);
        var band = new OptionsHarness(); band.TrigChannelCombo.SelectedIndex = 1; band.TrigCouplingCombo.SelectedIndex = 2; band.TrigRejectBox.Text = "0";
        RefusesUnchanged("invalid noise band preserves prior settings", band);
        var bounds = new OptionsHarness(); bounds.TrigTypeCombo.SelectedIndex = 2; bounds.TrigLowerBox.Text = "2"; bounds.TrigUpperBox.Text = "1";
        RefusesUnchanged("invalid window bounds preserve prior settings", bounds);
        var disabled = new OptionsHarness(); disabled._sources[1] = null; disabled.TrigChannelCombo.SelectedIndex = 1;
        RefusesUnchanged("disabled clock channel preserves prior settings", disabled);
        var good = new OptionsHarness(); good.TrigTypeCombo.SelectedIndex = 11; good.TrigEdgeCombo.SelectedIndex = 1; string err;
        bool accepted = good.Read(out err);
        Check("valid setup/hold publishes new settings but retains hidden family values", accepted && err == null
            && good._trigType == 11 && good._trigChannel == 0 && good._shDataChannel == 1
            && good._shSetup == .003 && good._shHold == .002 && good._shDataLevel == .7
            && good._trigEdge == TriggerEdge.Falling && good._pulseMin == 9 && good._pulseMax == 10, "error=" + err);
        good.TrigTypeCombo.SelectedIndex = 0; good.TrigChannelCombo.SelectedIndex = 1; good.TrigLevelBox.Text = ".8";
        accepted = good.Read(out err);
        Check("valid edge edit commits channel and level", accepted && err == null && good._trigType == 0
            && good._trigChannel == 1 && good._trigLevel == .8, "error=" + err);
        var nth = new OptionsHarness(); nth.TrigTypeCombo.SelectedIndex = 6; nth.TrigEdgeCombo.SelectedIndex = 2;
        nth.TrigLevelBox.Text = ".5"; nth.NthCountBox.Text = "3";
        bool nthAccepted = nth.Read(out err); var rule = nth.CurrentNth();
        var input = new double[70]; for (int i = 10; i < 20; i++) input[i] = 1;
        for (int i = 30; i < 40; i++) input[i] = 1; for (int i = 50; i < 60; i++) input[i] = 1;
        var stream = new WaveformRuleStream(rule, 1000, 0); var fires = new System.Collections.Generic.List<long>();
        for (int i = 0; i < input.Length; i++) { long fire = stream.Feed(i, input[i]); if (fire >= 0) fires.Add(fire); }
        var search = WaveformRules.FindAll(input, 1000, rule, 0, input.Length - 1);
        Check("Nth Both accepted and counts rising/falling for stream and search", nthAccepted && err == null
            && rule.BothEdges && fires.Count == 2 && fires[0] == 30 && fires[1] == 60
            && search.Count == 1 && search[0].SampleIndex == 30,
            "accepted=" + nthAccepted + " error=" + err + " fires=" + string.Join(",", fires));
        var nthInvalid = new OptionsHarness(); nthInvalid.TrigTypeCombo.SelectedIndex = 6; nthInvalid.TrigEdgeCombo.SelectedIndex = 2;
        nthInvalid.NthCountBox.Text = "0"; RefusesUnchanged("Nth count zero remains refused without publishing settings", nthInvalid);
        var nthWhy = new OptionsHarness(); nthWhy.TrigTypeCombo.SelectedIndex = 6; nthWhy.TrigEdgeCombo.SelectedIndex = 2;
        nthWhy.TrigLevelBox.Text = ".5"; nthWhy.NthCountBox.Text = "3";
        string diagnostic = nthWhy.EmptyWhy(new double[] { 0, 0, 1, 1, 0, 0 });
        Check("Nth Both zero-fire diagnostic counts and names both directions", diagnostic.Contains("2 rising/falling crossing(s)"), diagnostic);
        bool polarityWired = true;
        foreach (int index in new[] { 0, 1, 2 })
        {
            var g = new OptionsHarness(); g.TrigTypeCombo.SelectedIndex = 4; g.GlitchPolarityCombo.SelectedIndex = index;
            bool ok = g.Read(out err); var gr = g.CurrentGlitch();
            polarityWired &= ok && gr.GlitchPolarityEnabled && gr.Polarity == (WaveformPolarity)index;
        }
        Check("Glitch Positive/Negative/Either options reach the actual rule factory", polarityWired);
        var migration = new OptionsHarness();
        var oldPreset = new Dictionary<string, object> { { "trig.glitchdir", 0 } };
        var newPreset = new Dictionary<string, object> { { "trig.glitchdir", 1 }, { "trig.glitchdir.active", 1 } };
        Check("old ignored Glitch setting migrates to Either; new setting is restored", migration.RestoredGlitch(oldPreset) == 2
            && migration.RestoredGlitch(newPreset) == 1 && migration.RestoredGlitch(null) == 2);
        newPreset["trig.glitchdir"] = double.NaN;
        Check("invalid stored Glitch selection falls back to Either", migration.RestoredGlitch(newPreset) == 2);
        var concurrent = new OptionsHarness(); bool seeded = ApplyPair(concurrent, true); string a = concurrent.Snapshot();
        seeded &= ApplyPair(concurrent, false); string b = concurrent.Snapshot(); seeded &= ApplyPair(concurrent, true);
        int done = 0, torn = 0, reads = 0, writeFault = 0;
        var start = new ManualResetEvent(false);
        var reader = new Thread(delegate()
        {
            start.WaitOne();
            while (Volatile.Read(ref done) == 0)
            {
                string snapshot; lock (concurrent._triggerOptionsGate) snapshot = concurrent.Snapshot();
                if (snapshot != a && snapshot != b) Interlocked.Increment(ref torn);
                Interlocked.Increment(ref reads);
            }
        });
        var writer = new Thread(delegate()
        {
            start.WaitOne();
            try { for (int i = 0; i < 2000; i++) if (!ApplyPair(concurrent, (i & 1) == 0)) Interlocked.Increment(ref writeFault); }
            finally { Volatile.Write(ref done, 1); }
        });
        reader.Start(); writer.Start(); start.Set(); writer.Join(); reader.Join(); start.Dispose();
        Check("concurrent reader observes whole accepted trigger settings only", seeded && writeFault == 0 && reads > 0 && torn == 0,
            "reads=" + reads + "; torn=" + torn + "; writeFault=" + writeFault);
        Console.WriteLine("ACTUAL LIVE OPTIONS: " + pass + " passed / " + fail + " failed (stub controls; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
