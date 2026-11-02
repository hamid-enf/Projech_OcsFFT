"""Same-snapshot inputs for ADC packing controls and mutation probes."""
import hashlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
FILES = {
    'firmware/enf/enf.h': ROOT/'firmware/enf/enf.h',
    'firmware/enf/enf_internal.h': ROOT/'firmware/enf/enf_internal.h',
    'firmware/enf/enf_pack.c': ROOT/'firmware/enf/enf_pack.c',
    'OcsFFT.Transport/EnfPackedAdc.cs': ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfPackedAdc.cs',
}
for name in ('adc_pack.h', 'adc_pack.c', 'test_c.c', 'PackedDecoder.cs', 'Program.cs',
             'ProductAdapter.cs', 'ProductAssemblyAdapter.cs', 'run.py',
             'run_mutations.py', 'source_manifest.py'):
    FILES['tools/AdcPackingProbe/' + name] = HERE/name


def source_hashes():
    return {name: hashlib.sha256(path.read_bytes()).hexdigest() for name, path in FILES.items()}
