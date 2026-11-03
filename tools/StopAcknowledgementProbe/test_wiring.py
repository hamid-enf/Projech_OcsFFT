#!/usr/bin/env python3
"""Check STOP verdict wiring with deliberate source mutations; not WPF."""
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
DEV=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
def check(dev,ui):
    try:
        stop=dev.split('public sealed partial class EnfDevice :',1)[1].split('public void Stop()',1)[1].split('public void Close()',1)[0]
        freeze=ui.split('private string StopRunDevice()',1)[1].split('private static long AddIndexAccounting',1)[0]
        block=ui.split('private void TeardownDevice(',1)[1].split('_teardownChain = chain;',1)[0]
        helper=ui.split('private bool CanApplyTeardownHint(',1)[1].split('private void FaultTeardown(',1)[0]
        guard='if (!CanApplyTeardownHint(teardownGeneration)) return;'
        def protected(marker):
            # Verify each distinct dispatcher callback, not a brittle count:
            # an accounting callback was added after the original two.
            end=block.index(marker)
            begin=block.rfind('Dispatcher.BeginInvoke(new Action(delegate', 0, end)
            return begin >= 0 and block[begin:end].count(guard) == 1
        return (stop.index('LastFinals = default(EnfSessionFinals); // before STOP command')<stop.index('SendCommand(EnfProtocol.CmdStop')
            <stop.index('RequireOk(response, "STOP");')<stop.index('catch (Exception)')
            and 'int teardownGeneration = Volatile.Read(ref _boardFaultGeneration);' in freeze
            and 'drainExit, teardownGeneration);' in freeze
            and 'try { device.Stop(); }' in block and 'catch (Exception ex)' in block
            and 'stopFailure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;' in block
            and 'Device STOP unconfirmed; the host session is retired but the board may still run.' in block
            and 'stopFailure != null || !enfUnaccountedKnown' in block
            and 'STOP unconfirmed; the board may still run:' in block and 'Device STOP unconfirmed:' in block
            and protected('ConfigHint.Text = CombineStopAccountingHint(')
            and protected('ConfigHint.Text = "ENF wire (run just closed): "')
            and protected('ConfigHint.Text = "Device STOP unconfirmed: "')
            and 'generation == Volatile.Read(ref _boardFaultGeneration) && !_running' in helper)
    except (IndexError,ValueError):return False

dev=DEV.read_text(encoding='utf-8-sig');ui=UI.read_text(encoding='utf-8-sig');assert check(dev,ui),'STOP verdict wiring missing'
def remove_guard_for_marker(text, marker):
    end=text.index(marker)
    begin=text.rfind('Dispatcher.BeginInvoke(new Action(delegate',0,end)
    guard='if (!CanApplyTeardownHint(teardownGeneration)) return;'
    assert begin >= 0 and text[begin:end].count(guard) == 1
    return text[:begin] + text[begin:end].replace(guard,'if (false) return;',1) + text[end:]
controls=[
 (dev.replace('RequireOk(response, "STOP");','',1),ui),
 (dev.replace('LastFinals = default(EnfSessionFinals); // before STOP command','',1),ui),
 (dev,ui.replace('int teardownGeneration = Volatile.Read(ref _boardFaultGeneration);','int teardownGeneration = 0;',1)),
 (dev,ui.replace('catch (Exception ex)\n                        {\n                            stopFailure', 'catch (Exception ex)\n                        {\n                            string ignored',1)),
 (dev,ui.replace('Device STOP unconfirmed; the host session is retired but the board may still run.','STOP succeeded.',1)),
 (dev,ui.replace('stopFailure != null || !enfUnaccountedKnown','!enfUnaccountedKnown',1)),
 (dev,ui.replace('STOP unconfirmed; the board may still run:','STOP confirmed:',1)),
 (dev,ui.replace('Device STOP unconfirmed:','Device STOP confirmed:',1)),
 (dev,remove_guard_for_marker(ui,'ConfigHint.Text = CombineStopAccountingHint(')),
 (dev,remove_guard_for_marker(ui,'ConfigHint.Text = "ENF wire (run just closed): "')),
 (dev,remove_guard_for_marker(ui,'ConfigHint.Text = "Device STOP unconfirmed: "')),
 (dev,ui.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running','!_running',1)),
 (dev,ui.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running','generation == Volatile.Read(ref _boardFaultGeneration)',1)),
]
for i,(d,u) in enumerate(controls,1):
 assert (d,u)!=(dev,ui),'inert control '+str(i)
 assert not check(d,u),'survived control '+str(i)
print('STOP ACK/UI WIRING: 1/1 and 13/13 negative controls (source only; not WPF)')
