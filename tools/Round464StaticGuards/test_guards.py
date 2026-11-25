#!/usr/bin/env python3
"""Negative controls for the new lexical wiring guards; no WPF or hardware."""
import sys
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT))
from tools import static_checks as g

def read(rel): return (ROOT/rel).read_text(encoding='utf-8-sig')

class Controls(unittest.TestCase):
    def test_stft_copy_and_owned_validation(self):
        a=read('OcsFFT_Solution/src/OcsFFT.Core/Fft/StftAnalyzer.cs')
        b=read('OcsFFT_Solution/src/OcsFFT.Core/Fft/StftStreamer.cs')
        self.assertEqual([],g.r464_stft_snapshot_problems(a,b))
        for side,old,new in (
            (0,'if (customWindow.Length < n)','if (customWindow.Length == 0)'),
            (0,'Array.Copy(customWindow, w, n);','Array.Clear(w, 0, n);'),
            (0,'cg = WindowFunctions.ValidateCustomWindow(w, n);','cg = WindowFunctions.ValidateCustomWindow(customWindow, n);'),
            (1,'if (customWindow.Length < fftSize)','if (customWindow.Length == 0)'),
            (1,'Array.Copy(customWindow, custom, fftSize);','Array.Clear(custom, 0, fftSize);'),
            (1,'WindowFunctions.ValidateCustomWindow(custom, fftSize)','WindowFunctions.ValidateCustomWindow(customWindow, fftSize)'),
        ):
            source=[a,b];self.assertEqual(source[side].count(old),1)
            source[side]=source[side].replace(old,new,1)+'\n// '+old+'\n' # commented decoy
            self.assertTrue(g.r464_stft_snapshot_problems(*source),old)

    def test_mso_full_rate_lock(self):
        s=read('OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs')
        self.assertEqual([],g.r476_mso_full_rate_lock_problems(s))
        for old,new in (
            ('for (int i = 0; i < n; i++) xFullWin[i] = x[i] - mean;',
             'for (int i = 0; i < n; i++) xFullWin[i] = x[i / 2] - mean;'),
            ('double[] spectrum = ComputeHannWelchSpectrum(xFullWin, true, out fftLen, out segLen);',
             'double[] spectrum = ComputeHannWelchSpectrum(new double[n], true, out fftLen, out segLen);'),
            ('WindowedPowerAt(xFullWin, fs, f)', 'WindowedPowerAt(xFullWin, fs / 2, f)'),
            ('st = hop < maxStart - st ? st + hop : maxStart;', 'st = maxStart;'),
        ):
            self.assertEqual(s.count(old),1)
            self.assertTrue(g.r476_mso_full_rate_lock_problems(s.replace(old,new,1)+'\n// '+old+'\n'),old)
        start=s.index('private static double LockToneFrequencyHz(')
        mutant=s[:start]+s[start:].replace('int n = x.Length;', 'int n = x.Length; int maxAliasFreeStride = 2;',1)
        self.assertTrue(g.r476_mso_full_rate_lock_problems(mutant))

    def test_scope_orientation(self):
        s=read('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
        self.assertEqual([],g.r464_scope_orientation_problems(s))
        tokens=('OrientedLevel(_trigLower)','OrientedLevel(_trigUpper)',
                'OrientedLevel(_cmbLevelA)','OrientedLevel(_cmbLevelB)',
                '_chanCfg[dataChannel].TriggerLevelFromVolts(_shDataLevel)',
                'ScopeTriggerInput.Orient(trigger, _chanCfg[ch].Invert, dataInvert)',
                '_chanCfg[_setupHoldDataChannel].Invert',
                'IPairedStreamTrigger segmentPair = trigger as IPairedStreamTrigger;',
                'OrientTrigger(BuildEdgeStream(_sources[triggerChannel].SampleRateHz,')
        for token in tokens:
            self.assertIn(token,s)
            mutant=s.replace(token,'REMOVED',-1)+'\n// '+token+'\n'
            self.assertTrue(g.r464_scope_orientation_problems(mutant),token)

if __name__=='__main__': unittest.main(verbosity=2)
