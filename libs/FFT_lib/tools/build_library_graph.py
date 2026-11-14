#!/usr/bin/env python3
"""Build the machine-readable map of FFT_lib: modules, functions, types,
include dependencies, caller-owned memory, and the structural laws.

Run from anywhere:
    python3 libs/FFT_lib/tools/build_library_graph.py

Writes libs/FFT_lib/docs/library_graph.json and prints a summary.

WHY THIS IS A SCRIPT AND NOT A HAND-WRITTEN DOCUMENT. A hand-written map
goes stale on the first commit after it is written, and the next agent
cannot tell which half is still true. This reads the headers, so it is
either correct or it crashes. Re-run it after any change to include/.
"""
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
INC = os.path.join(ROOT, "include")
SRC = os.path.join(ROOT, "src")
DOCS = os.path.join(ROOT, "docs")

# A function declaration in a public header: return type, name, args, on
# one or more lines, ending in ');'
FUNC = re.compile(
    r"^(?!\s*[/*#])"           # not a comment or preprocessor line
    r"([A-Za-z_][A-Za-z0-9_ *]*?)\s+"   # return type
    r"((?:FFTA|STFT)_[A-Za-z0-9_]+)\s*\("  # FFTA_ or STFT_ name
    r"([^;]*?)\)\s*;",                  # args up to );
    re.M | re.S,
)
TYPEDEF_STRUCT = re.compile(r"^\}\s*((?:FFTA|STFT)_[A-Za-z0-9_]+)\s*;", re.M)
TYPEDEF_ENUM_V = re.compile(r"^\s*(FFTA_[A-Z][A-Z0-9_]*)\s*(?:=|,|$)", re.M)
INCLUDE = re.compile(r'^\s*#\s*include\s+"([^"]+)"', re.M)
DEFINE = re.compile(r"^\s*#\s*define\s+((?:FFTA|STFT)_[A-Za-z0-9_]+)", re.M)

# Modules whose state the CALLER owns, and the buffer that sizes it.
# Kept here rather than in prose because the memory doc is generated.
SCRATCH = {
    "ffta_cwt": "FFTA_CwtWorkFloats(n, octaves, voices)",
    "ffta_easy": "FFTA_EasyArenaBytes(maxLength)",
    "ffta_psd": "segments * fftSize complex + window",
    "ffta_tone": "FFTA_ZoomWorkComplex(length, points) complex",
    "ffta_xspectrum": "bins floats x2 + bins complex; corr 2*fftSize complex",
    "ffta_fft2": "FFTA_Fft2Bytes(w, h) + max(w,h) complex scratch",
    "ffta_detect": "none - CFAR allocates nothing",
    "ffta_octave": "none beyond the caller's band array",
    "ffta_features": "none beyond the caller's output arrays",
    "ffta_stft": "frame + window + fftSize complex",
    "ffta_iir": "FFTA_BiquadCascade (248 B), caller-owned",
    "ffta_fir": "caller-owned taps + delay line",
}

# One line per module: what it is FOR. The only hand-written field here,
# because intent cannot be parsed out of C.
PURPOSE = {
    "ffta_types": "shared scalar and complex types; no code",
    "ffta_status": "the 8 FFTA_Status values every call returns",
    "ffta_config": "FFTA_Config defaults and validation",
    "ffta_math": "PI, Bessel I0, power-of-two, bin<->Hz helpers",
    "ffta_fft": "forward transforms, real and complex",
    "ffta_ifft": "inverse transforms; real reconstruction",
    "ffta_fft_fixed": "Q15/Q31 fixed-point transform path",
    "ffta_fixed_point": "fixed-point scalar helpers",
    "ffta_window": "44 window functions, ENBW, coherent gain",
    "ffta_psd": "Welch PSD, averaging, one-sided scaling",
    "ffta_power": "amplitude/power/dB conversion and normalisation",
    "ffta_easy": "one-call spectrum for callers who want no setup",
    "ffta_iir": "Butterworth/Chebyshev I-II/Bessel IIR design + biquads",
    "ffta_fir": "FIR design by windowing, tap estimation",
    "ffta_stft": "framing, hop, overlap; FFTA_STFT_FRAME_READY",
    "ffta_cwt": "continuous wavelet transform, Morlet scalogram",
    "ffta_emc": "CISPR quasi-peak/average detectors, limit lines",
    "ffta_distortion": "THD, THD+N, two-tone IMD, SINAD",
    "ffta_machine": "bearing/gear/cepstrum rotating-machine diagnosis",
    "ffta_grid": "IEC 61000-4-7 grouping, IEEE 1459, symmetrical comps",
    "ffta_drive": "MCSA, rectifier ripple, DC-link, converter faults",
    "ffta_xspectrum": "two-channel: cross-spectrum, FRF, coherence, delay",
    "ffta_tone": "Goertzel, DTMF, chirp-Z zoom",
    "ffta_octave": "IEC 61260-1 fractional octaves, A/C weighting",
    "ffta_features": "spectral descriptors, mel bank, DCT-II, MFCC",
    "ffta_detect": "CA/OS-CFAR detection, FMCW radar geometry",
    "ffta_fft2": "2-D transforms, shift, radial profile",
    "ffta_backend": "function-pointer backend struct",
    "ffta_version": "version string and numeric triple",
    "fft_analyzer": "the full pipeline object: config -> window -> FFT -> "
                    "peaks -> metrics in one call chain",
    "ffta_spectrum": "magnitude, phase, power from a complex spectrum",
    "ffta_mask": "per-bin gain masks; the mechanism behind spectral filtering",
    "ffta_filter": "low/high/band pass and notch applied IN the spectrum",
    "ffta_spectrum_edit": "delete, zero or replace bin ranges",
    "ffta_peak": "peak detection, sorting, prominence",
    "ffta_interpolation": "sub-bin peak refinement (parabolic, Gaussian)",
    "ffta_harmonic": "harmonic series location, aliasing/fold-back frequency",
    "ffta_metrics": "crest factor, RMS, peak-to-peak over time samples",
    "ffta_noise": "noise floor estimation (mean, median, percentile)",
    "ffta_average": "spectrum averaging: linear, exponential, peak-hold",
    "ffta_preprocess": "copy, detrend, DC removal, scaling before transform",
    "ffta_export": "CSV/text emission through a caller write-callback",
    "ffta_memory": "work-buffer layout helper for the analyzer pipeline",
    "ffta_profiler": "per-stage timing of the pipeline",
    "ffta_opt": "compile-time switches for STM32/CMSIS builds (no code)",
    "ffta_backend_cmsis": "CMSIS backend declarations; the .c is an "
                          "unimplemented template - see UNFINISHED U-4",
}


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    text = re.sub(r"//[^\n]*", " ", text)
    return text


def parse_header(path):
    raw = open(path, encoding="utf-8", errors="replace").read()
    body = strip_comments(raw)
    funcs = []
    for m in FUNC.finditer(body):
        ret, name, args = m.group(1).strip(), m.group(2), m.group(3)
        if ret.endswith("typedef") or "typedef" in ret:
            continue
        args = " ".join(args.split())
        funcs.append({"name": name, "returns": ret, "args": args})
    return {
        "includes": sorted(set(INCLUDE.findall(raw))),
        "functions": funcs,
        "structs": sorted(set(TYPEDEF_STRUCT.findall(body))),
        "defines": sorted(set(DEFINE.findall(body))),
    }


def main():
    if not os.path.isdir(INC):
        sys.exit("include/ not found - run from the repo")

    headers = sorted(f for f in os.listdir(INC) if f.endswith(".h"))
    sources = sorted(f for f in os.listdir(SRC) if f.endswith(".c"))
    examples_dir = os.path.join(ROOT, "examples")
    examples = sorted(f for f in os.listdir(examples_dir)
                      if f.endswith(".c")) if os.path.isdir(examples_dir) else []

    modules = {}
    all_funcs = {}
    for h in headers:
        stem = h[:-2]
        info = parse_header(os.path.join(INC, h))
        # A header is implemented by every source that defines one of its
        # functions - NOT by the file with the matching name. ffta_fft.h is
        # implemented by ffta_fft_ref_f32.c and ffta_fft_complex.c, and an
        # agent who greps for src/ffta_fft.c finds nothing and concludes the
        # module is header-only. It is not.
        impls = []
        for cand in sources:
            body = strip_comments(open(os.path.join(SRC, cand),
                                       encoding="utf-8",
                                       errors="replace").read())
            for f in info["functions"]:
                if re.search(r"\b%s\s*\(" % re.escape(f["name"]), body) and \
                   re.search(r"\b%s\s*\([^;]*\)\s*\{" % re.escape(f["name"]),
                             body):
                    impls.append("src/" + cand)
                    break
        modules[stem] = {
            "header": "include/" + h,
            "sources": impls,
            "source": impls[0] if impls else None,
            "purpose": PURPOSE.get(stem, ""),
            "caller_owned_memory": SCRATCH.get(stem, ""),
            "includes": [i for i in info["includes"] if i.startswith("ffta")],
            "function_count": len(info["functions"]),
            "functions": info["functions"],
            "structs": info["structs"],
            "defines": info["defines"],
        }
        for f in info["functions"]:
            all_funcs[f["name"]] = stem

    # ---- a TRUE function-level call graph -------------------------------
    # Attributing every call in a .c file to every module that file
    # touches produces false edges: ffta_fft_complex.c implements
    # functions from both ffta_fft.h and ffta_math.h, so a naive reading
    # reports "ffta_math calls ffta_fft", which is not true and would
    # tell the next agent the layering has a cycle in it.
    #
    # So: split each source into top-level function BODIES by brace
    # depth, and attribute the calls inside a body to the function that
    # owns it. Then lift function edges to module edges.
    # Match ANY top-level definition, not just the public ones: a public
    # entry point routinely reaches the FFT through a file-static helper
    # (FFTA_CrossCorrelateF32 -> correlate_core -> FFTA_FftComplexF32).
    # A graph that stops at direct calls reports that the correlation
    # routine performs no transform, which is the opposite of true.
    DEFN = re.compile(
        r"^(?!\s)(?:[A-Za-z_][A-Za-z0-9_ *]*?)\s+"
        r"([A-Za-z_][A-Za-z0-9_]*)\s*\([^;{]*?\)\s*\{", re.M | re.S)

    raw_calls = {}      # every function, public or static -> direct callees
    defined_in = {}
    for cand in sources:
        body = strip_comments(open(os.path.join(SRC, cand),
                                   encoding="utf-8",
                                   errors="replace").read())
        for m in DEFN.finditer(body):
            fname = m.group(1)
            if fname in ("if", "for", "while", "switch", "return", "sizeof"):
                continue
            i = body.index("{", m.end() - 1)
            depth, j = 0, i
            while j < len(body):
                if body[j] == "{":
                    depth += 1
                elif body[j] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                j += 1
            inner = body[i:j]
            callees = {c for c in re.findall(
                r"\b([A-Za-z_][A-Za-z0-9_]*)\s*\(", inner) if c != fname}
            raw_calls.setdefault(fname, set()).update(callees)
            defined_in[fname] = "src/" + cand

    def reachable_public(start):
        """Public FFTA_/STFT_ functions reachable from `start`, walking
        THROUGH file-static helpers."""
        seen, out, stack = {start}, set(), [start]
        while stack:
            for callee in raw_calls.get(stack.pop(), ()):
                if callee in seen:
                    continue
                seen.add(callee)
                if callee in all_funcs:
                    out.add(callee)          # public: record, do not recurse
                elif callee in raw_calls:
                    stack.append(callee)     # static helper: walk through it
        return sorted(out)

    call_graph = {}
    for fname in all_funcs:
        if fname not in raw_calls:
            continue
        call_graph[fname] = {
            "module": all_funcs[fname],
            "defined_in": defined_in.get(fname, ""),
            "calls": reachable_public(fname),
        }

    for stem, mod in modules.items():
        calls = set()
        for fn in mod["functions"]:
            entry = call_graph.get(fn["name"])
            if not entry:
                continue
            for callee in entry["calls"]:
                owner = all_funcs.get(callee)
                if owner and owner != stem:
                    calls.add(owner)
        mod["calls_modules"] = sorted(calls)

    graph = {
        "schema": 1,
        "library": "FFT_lib (FFTA)",
        "generated_by": "libs/FFT_lib/tools/build_library_graph.py",
        "counts": {
            "headers": len(headers),
            "sources": len(sources),
            "examples": len(examples),
            "public_functions": len(all_funcs),
            "public_structs": sum(len(m["structs"]) for m in modules.values()),
        },
        "laws": [
            "No heap in the library. No malloc/calloc/realloc/free in src/.",
            "No mutable globals. All state is caller-owned.",
            "Every public header includes ffta_status.h itself.",
            "ffta_types.h does not pull in <stddef.h>; include it yourself.",
            "FFTA_Status has exactly 8 values.",
            "Library sources build clean under -std=c99 -Wall -Wextra -Werror.",
            "Examples and /tmp harnesses use -std=gnu99 (they want M_PI).",
            "Every new .c must be added to BOTH source lists in "
            "firmware/enf/tests/run.sh (around lines 73 and 111).",
            "FFTA_DefaultConfig does not memset; assign every new field.",
        ],
        "known_inconsistencies": [
            "ffta_stft exports the STFT_ prefix (STFT_Init, STFT_Config, "
            "STFT_Engine), not FFTA_. Every other module uses FFTA_. A "
            "grep for FFTA_ misses the whole STFT surface.",
            "STFT signals a ready frame with (FFTA_Status)100, a value "
            "outside the 8-value enum. Deliberate, but it means a "
            "switch over FFTA_Status is not exhaustive for STFT calls.",
            "backends/cmsis/ffta_backend_cmsis_cfft_f32.template.c is an "
            "unimplemented template, not a backend.",
        ],
        "modules": modules,
        "call_graph": dict(sorted(call_graph.items())),
        "function_index": dict(sorted(all_funcs.items())),
        "examples": examples,
    }

    os.makedirs(DOCS, exist_ok=True)
    out = os.path.join(DOCS, "library_graph.json")
    with open(out, "w", encoding="utf-8") as fh:
        json.dump(graph, fh, indent=1, ensure_ascii=False, sort_keys=False)
        fh.write("\n")

    c = graph["counts"]
    print(f"headers {c['headers']}  sources {c['sources']}  "
          f"examples {c['examples']}")
    print(f"public functions {c['public_functions']}  "
          f"structs {c['public_structs']}")
    headeronly = [s for s, m in modules.items() if not m["sources"]]
    print("header-only (no implementation anywhere): " +
          (", ".join(headeronly) if headeronly else "none"))
    unbuilt = sorted(set(sources) -
                     {os.path.basename(r) for m in modules.values()
                      for r in m["sources"]})
    print("sources implementing no public header: " +
          (", ".join(unbuilt) if unbuilt else "none"))
    print("wrote " + os.path.relpath(out, os.getcwd()))
    return 0


if __name__ == "__main__":
    sys.exit(main())
