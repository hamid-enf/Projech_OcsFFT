#!/usr/bin/env python3
"""Test real Core session Save/Load + App OnOpenSession's channel mapping.

Uses fake WPF dialog/status controls and replays only the App's extracted
channel-to-window assignment. No WPF, board or real filesystem dialog.
"""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
MODEL = ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'runtime-dir', 'core'):
        p.add_argument('--' + key, type=Path, required=True)
    a = p.parse_args()
    text = APP.read_text(encoding='utf-8-sig')
    signature = 'private void OnOpenSession(object sender, RoutedEventArgs e)'
    handler = signature + text.split(signature, 1)[1].split(
        '/// <summary>The whole workbench state, ready for SessionFile.Save.', 1)[0]
    if 'private int[] MapSessionChannels(' in text:
        start = 'private int[] MapSessionChannels(SessionCapture capture)'
        helper = start + text.split(start, 1)[1].split('private void OnOpenSession(', 1)[0]
    else:
        helper = ''
    program = r'''
using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core;
class RoutedEventArgs : EventArgs { }
namespace Microsoft.Win32
{
    public class OpenFileDialog
    {
        public string Title, Filter, FileName;
        public bool? ShowDialog(object owner) { FileName = Program.CurrentFile; return true; }
    }
}
class Label { public string Text; }
class Pane
{
    private bool _running;
    private readonly HistoryStore _history = new HistoryStore(100);
    private readonly Dictionary<int, int> _historyTriggerOffsets = new Dictionary<int, int>();
    private readonly Dictionary<int, int[]> _historyChannelMap = new Dictionary<int, int[]>();
    private readonly Dictionary<int, double> _historyGroupCenters = new Dictionary<int, double>();
    private string _historyListSignature, _lastTriggerStatus;
    private readonly object[] _sources = new object[2];
    public Label ConfigHint = new Label();
    public int Applied;
    public double[][] Visible;
    private double _displayGroupCenterSeconds;
    public double ReplayCentre { get { return _displayGroupCenterSeconds; } }
    public int Retained { get { return _history.Count; } }
    private void ApplySessionConfig(Dictionary<string, object> config) { Applied++; }
    private void RefreshHistoryList() { }
    private void UpdateStatus() { }
    private void LoadHistoryEntry(HistoryEntry entry)
    {
        // The actual replay mapping, extracted from LoadHistoryEntry.
        /* REPLAY */
        Visible = windows;
        /* CENTRE LOAD */
    }
    public void Open() { OnOpenSession(null, null); }
    /* HELPER */
    /* HANDLER */
}
class Program
{
    public static string CurrentFile;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    private static void Save(string path, string[] names, double[][] channels, double groupCentre = 0)
    {
        var d = new SessionDocument();
        d.Captures.Add(new SessionCapture { SampleRateHz = 1000,
            ChannelNames = names, Channels = channels, GroupCenterSeconds = groupCentre });
        SessionFile.Save(path, d);
        Check(SessionFile.Load(path).Captures[0].Channels.Length == channels.Length,
            "Core accepts structurally valid " + channels.Length + "-channel session");
    }
    public static void Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "session-map-" + Guid.NewGuid().ToString("N") + ".enfsession");
        try
        {
            var pane = new Pane();
            Save(path, new[] { "CH2", "CH1" }, new[] { new double[] { 2 }, new double[] { 1 } }, 0.00025);
            CurrentFile = path; pane.Open();
            Check(pane.Visible != null && pane.Visible[0][0] == 1 && pane.Visible[1][0] == 2,
                "valid out-of-order named channels replay on their matching traces");
            Check(pane.ReplayCentre == 0.00025,
                "session metadata passes through the real import handler to the replay time owner");
            int count = pane.Retained, applied = pane.Applied;
            Save(path, new[] { "CH1", "CH1" }, new[] { new double[] { 1 }, new double[] { 9 } });
            pane.Open();
            Check(pane.Retained == count && pane.Applied == applied
                && pane.ConfigHint.Text.Contains("Session open failed"),
                "duplicate CH1 names are refused BEFORE clearing prior session or changing config");
            Save(path, new[] { "CH1", "CH2", "CH3" },
                new[] { new double[] { 1 }, new double[] { 2 }, new double[] { 3 } });
            pane.Open();
            Check(pane.Retained == count && pane.Applied == applied
                && pane.ConfigHint.Text.Contains("Session open failed"),
                "unsupported third channel is refused instead of silently dropped on replay");
            Save(path, new[] { "CH3" }, new[] { new double[] { 3 } });
            pane.Open();
            Check(pane.Retained == count && pane.Applied == applied,
                "even a lone explicit CH3 is not falsely drawn as CH1");
            Save(path, new[] { "Voltage", "Current" },
                new[] { new double[] { 4 }, new double[] { 5 } });
            pane.Open();
            Check(pane.Visible[0][0] == 4 && pane.Visible[1][0] == 5,
                "legacy non-CH labels still use the identity mapping");
            count = pane.Retained; applied = pane.Applied;
            var mixed = new SessionDocument();
            mixed.Captures.Add(new SessionCapture { SampleRateHz = 1000,
                ChannelNames = new[] { "CH1" }, Channels = new[] { new double[] { 7 } } });
            mixed.Captures.Add(new SessionCapture { SampleRateHz = 1000,
                ChannelNames = new[] { "CH2", "CH2" },
                Channels = new[] { new double[] { 8 }, new double[] { 9 } } });
            SessionFile.Save(path, mixed);
            pane.Open();
            Check(pane.Retained == count && pane.Applied == applied,
                "invalid later capture refuses the whole import before any state changes");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
'''
    replay_start = 'var windows = new double[_sources.Length][];'
    replay = replay_start + text.split(replay_start, 1)[1].split('ShowHistoryChannels(windows)', 1)[0]
    assert 'windows[ch] = entry.Channels[i]' in replay, 'actual replay assignment changed'
    centre_start = 'double savedCentre;'
    centre_load = centre_start + text.split('private void LoadHistoryEntry(', 1)[1].split(
        centre_start, 1)[1].split('_activeSampleRate = entry.SampleRateHz;', 1)[0]
    assert '_historyGroupCenters.TryGetValue(entry.Id, out savedCentre)' in centre_load
    program = program.replace('/* HANDLER */', handler).replace('/* HELPER */', helper).replace(
        '/* REPLAY */', replay).replace('/* CENTRE LOAD */', centre_load)
    with tempfile.TemporaryDirectory(prefix='scope-session-map-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        core = a.core.resolve()
        shutil.copyfile(core, out / core.name)
        runtime = a.runtime_dir.resolve()
        refs = ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
            '-target:library', '-out:' + str(out / 'System.Web.Extensions.dll')]
            + refs + [str(MODEL)], cwd=out, check=True)
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
            '-target:exe', '-out:' + str(out / 'Probe.dll'), '-r:' + str(core)]
            + refs + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
