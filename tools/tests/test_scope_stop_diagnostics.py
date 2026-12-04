#!/usr/bin/env python3
"""STOP/EOS provenance wiring checks. Structural only, not a WPF runtime test."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
DEV = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'


def check(ui, dev):
    try:
        keyboard = ui.split('private void OnWindowPreviewKeyDown(', 1)[1].split('else if (e.Key == Key.S)', 1)[0]
        stop = ui.split('private void Stop(string reason)', 1)[1].split('private void UpdatePlanarEligibilityUi()', 1)[0]
        parse = dev.split('private void OnDatagramCore(', 1)[1].split('private static void ProbeRawWirePrefix(', 1)[0]
        eos = dev.split('private void ProcessFrameOutputBatch(', 1)[1].split('private void OnDatagram(', 1)[0]
        return all((
            keyboard.index('spaceEntryTicks = System.Diagnostics.Stopwatch.GetTimestamp()')
                < keyboard.index('OnRunStop(RunButton, new RoutedEventArgs())')
                < keyboard.index('Scope RunStop shortcut: source=keyboard_space'),
            stop.index('stopOriginTicks = System.Diagnostics.Stopwatch.GetTimestamp()')
                < stop.index('StopRunDevice()') < stop.index('Scope stop requested: trace_id='),
            'host_stop_entry_ticks=' in stop and 'host_tick_hz=' in stop,
            parse.index('lock (_gate)') < parse.index('eosParsedTicks = System.Diagnostics.Stopwatch.GetTimestamp()')
                < parse.index('eosDuringHostStop = _stopping')
                < parse.index('EndOfSessionStopAtParse = eosDuringHostStop'),
            'EndOfSessionParsedTicks = eosParsedTicks' in parse,
            'EndOfSessionTraceId = eosTraceId' in parse,
            eos.index('_publishedEndOfSession = eos') < eos.index('ENF EOS observation: trace_id='),
            'host_stop_in_progress_at_parse=' in eos and 'host_parse_ticks=' in eos,
            'board_capacity_stop=' in eos and 'live_sid_at_parse=' in eos,
        ))
    except (IndexError, ValueError):
        return False


def main():
    ui, dev = UI.read_text(encoding='utf-8-sig'), DEV.read_text(encoding='utf-8-sig')
    assert check(ui, dev)
    mutations = [
        (ui.replace('host_stop_entry_ticks=', 'removed=', 1), dev),
        (ui.replace('source=keyboard_space', 'source=unknown', 1), dev),
        (ui, dev.replace('EndOfSessionStopAtParse = eosDuringHostStop', 'EndOfSessionStopAtParse = false', 1)),
        (ui, dev.replace('host_parse_ticks=', 'removed=', 1)),
        (ui, dev.replace('board_capacity_stop=', 'removed=', 1)),
    ]
    for u, d in mutations:
        assert not check(u, d)
    print('PASS STOP/EOS diagnostic wiring and 5 mutations (structural only)')


if __name__ == '__main__':
    main()
