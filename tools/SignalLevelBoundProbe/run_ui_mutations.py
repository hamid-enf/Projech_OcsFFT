#!/usr/bin/env python3
"""Mutate extracted UI handler; compile and require the named fake-UI failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
CASES=[
 ('carrier-as-bound','!SignalLevelBound.TryPanelBound(recipe, out bound)','(bound = Math.Abs(recipe.CarrierAmplitude)) < 0.0','AM displays conservative effective envelope bound'),
 ('hide-measurement-status','edited panel bound, rounded, not measured','edited panel bound, rounded','AM displays conservative effective envelope bound'),
 ('hide-rounding','Vpp bound ≈ ','Vpp exact = ','Vpp bound is labelled rounded rather than measured'),
 ('hide-exclusions','excludes layers, channel B, routing and calibration','all outputs and calibration included','panel bound explicitly excludes layers and routing'),
 ('fabricate-power','RMS/dBm unknown','0 dBm measured','unknown panels keep the honest RMS/dBm unknown'),
 ('claim-measured-rms','(computed from the recipe, not measured)','(measured)','computed RMS is labelled computed, not measured'),
 ('rms-from-the-bound','SignalLevelBound.TryEffectiveRms(recipe, out rms)','SignalLevelBound.TryPanelBound(recipe, out rms)','computed RMS is labelled computed, not measured'),
 ('hide-declared-load','dBm into the declared load (computed, not measured)','dBm into the declared load','declared-load power comes from computed RMS, never the peak bound'),
 ('claim-clipping','output may exceed this reference; actual clipping depends on samples and DAC rail.','output will clip regardless of DAC rail.','above range is possible not certain clipping'),
 ('accept-infinite-load',' || double.IsInfinity(custom)','', 'infinite custom load is refused'),
 ('round-small-load','EngineeringFormat.Format(custom, "Ω")','custom.ToString("0.##", CultureInfo.InvariantCulture) + " Ω"','small custom load is not displayed as zero'),
 ('skip-recipe-validation','if (error == null && recipe != null) error = recipe.Validate();','if (error == null && recipe == null) error = "missing";','invalid carrier is diagnosed before a bound'),
 ('unknown-is-known','unknown for this panel','known for this panel','noise is reported unknown'),
]
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not (core/'Enf.OcsFFT.Core.dll').is_file():p.error('current Core is required')
    text=UI.read_text(encoding='utf-8-sig');out.mkdir(parents=True)
    def run(case):
        name,old,new,witness=case
        if text.count(old)!=1:raise RuntimeError(name+': missing or ambiguous mutation anchor')
        sub=out/name;sub.mkdir();src=sub/UI.name;src.write_text(text.replace(old,new,1),encoding='utf-8-sig')
        test=subprocess.run([sys.executable,str(HERE/'run_ui.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
            '--runtime-dir',str(a.runtime_dir),'--core-dir',str(core),'--ui-source',str(src),'--out',str(sub/'test')],
            cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'result.log').write_text(test.stdout+test.stderr)
        if test.returncode!=1 or '[FAIL] '+witness not in test.stdout:
            raise RuntimeError(name+': expected named behavioral failure missing; compile failures do not count\n'+test.stdout+test.stderr)
        print('CAUGHT '+name,flush=True);return name
    with ThreadPoolExecutor(max_workers=2) as pool: found=list(pool.map(run,CASES))
    print('SIGNAL LEVEL UI MUTANTS: %d/%d compiled and caught; fake UI only'%(len(found),len(CASES)))
if __name__=='__main__':main()
