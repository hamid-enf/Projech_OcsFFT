#!/usr/bin/env python3
"""Check real UI/decoder wiring and reject in-memory wiring regressions."""
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
app=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs').read_text(encoding='utf-8-sig')
start=app.index('private void RefreshEncoderLivePreview('); end=app.index('private ',start+12)
method=app[start:end]

def good(text):
 return ('CompiledProtocolPlan plan = BuildCurrentEncoderPlan(' in text
         and 'SpiLoopbackAdvice.Describe(plan)' in text
         and '_encVerdictText.Text += "\\n" + spiSamplingAdvice;' in text)
assert good(method), 'actual preview must show guidance from its own planned SPI output'
for old,new in [('SpiLoopbackAdvice.Describe(plan)','string.Empty'),
                ('_encVerdictText.Text += "\\n" + spiSamplingAdvice;','/* drop advice */')]:
 assert method.count(old)==1 and not good(method.replace(old,new,1)), 'wiring mutation was not rejected'
print('SPI ADVICE UI WIRING: 1/1 and 2/2 negative controls (source only, not WPF)')
