#!/usr/bin/env python3
"""Source-level wiring controls only; executed methods are tested separately."""
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs'
CHART=ROOT/'OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs'


def contracts(app, chart):
    return [
        ('math scale list uses generic units', 'vdivCombo.Items.Add(FormatMathScale(AnalogVdivSteps[k]));' in app),
        ('custom initial math scale is generic', 'vdivCombo.Text = FormatMathScale(cardState.VoltsPerDiv);' in app),
        ('custom entered math scale is parsed', 'TryParseMathScale(vdivCombo.Text, out customVpd)' in app),
        ('nudged custom math scale is generic', 'card.VdivCombo.Text = FormatMathScale(card.VoltsPerDiv);' in app),
        ('midline uses unit-aware helper', 'string tagText = FormatMidlineTag(slot, cfg.Label, midVolts);' in chart),
        ('calculator labels run in enum order', 'for (int k = 0; k < MathOpLabels.Length; k++) cbOp.Items.Add(MathOpLabels[k]);' in app
         and 'cardState.Op = (MsoMathOp)idx;' in app),
        ('math results reach display', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;' in app
         and 'MsoChart.SetMathSlotData(card.MathIndex, job.Output, fs, badge);' in app),
        ('cursor refreshes after math evaluation', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;\n            }\n            SyncCursorReferenceScale();' in app),
    ]


def main():
    app=APP.read_text(encoding='utf-8-sig'); chart=CHART.read_text(encoding='utf-8-sig')
    ok=contracts(app,chart)
    for name, result in ok:
        if not result: raise AssertionError('positive wiring: '+name)
    negatives=[
        ('math scale list uses generic units', 'app', 'vdivCombo.Items.Add(FormatMathScale(AnalogVdivSteps[k]));', 'vdivCombo.Items.Add(AnalogVdivLabels[k]);'),
        ('custom initial math scale is generic', 'app', 'vdivCombo.Text = FormatMathScale(cardState.VoltsPerDiv);', 'vdivCombo.Text = FormatScaleVolts(cardState.VoltsPerDiv);'),
        ('custom entered math scale is parsed', 'app', 'TryParseMathScale(vdivCombo.Text, out customVpd)', 'false'),
        ('nudged custom math scale is generic', 'app', 'card.VdivCombo.Text = FormatMathScale(card.VoltsPerDiv);', 'card.VdivCombo.Text = FormatScaleVolts(card.VoltsPerDiv);'),
        ('midline uses unit-aware helper', 'chart', 'string tagText = FormatMidlineTag(slot, cfg.Label, midVolts);', 'string tagText = cfg.Label;'),
        ('calculator labels run in enum order', 'app', 'cardState.Op = (MsoMathOp)idx;', 'cardState.Op = (MsoMathOp)0;'),
        ('math results reach display', 'app', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = "";'),
        ('cursor refreshes after math evaluation', 'app', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;\n            }\n            SyncCursorReferenceScale();', 'if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;\n            }\n            /* no cursor refresh */'),
    ]
    for expected, where, old, new in negatives:
        text=app if where=='app' else chart
        if text.count(old)!=1: raise AssertionError('missing/ambiguous anchor '+expected)
        mutated=text.replace(old,new,1)
        results=contracts(mutated,chart) if where=='app' else contracts(app,mutated)
        if dict(results)[expected]: raise AssertionError('negative survived '+expected)
    print('MSO WIRING: %d positive / %d negative controls; source only, no WPF' % (len(ok),len(negatives)))


if __name__=='__main__': main()
