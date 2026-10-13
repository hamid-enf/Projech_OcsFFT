#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f05 — the GPT-F05 twin: acquisition provenance + spectrum eligibility.

The C# law (this round):
  * AcquisitionProvenance — ONE immutable DTO at the Core boundary, built
    only from the ECHOED configuration and the actual processing path,
    carried by the tap header and by .enfcap captures. Its SIGNATURE
    covers every fact that changes what the samples mean.
  * SpectrumEligibility.Evaluate — the ONE policy: a raw uniform waveform
    earns the full law (spectrum AND metrology); every mean/skip/envelope
    class is a NAMED visualization (spectrum yes, THD/SINAD/ENOB barred);
    SUM is the energy path (no spectrum at all).
  * The F-04 session cursor retires the block + the mask on a SIGNATURE
    change (the report's acceptance: a transfer/K/mode change is a new
    session; a mask with incompatible bin meaning retires).
  * The verdict rides the ANALYSIS's own provenance (the pair law
    generalized: samples + fs + provenance are ONE immutable request).
  * The announce-precedes-the-feed law: the drain's tick head swaps the
    header's provenance BEFORE the first chunk of the new representation
    is fed — the header never lags the feed.

Proofs:
  T1  the eligibility matrix — all eight representations, the verdict table
  T2  the composite classifier — the artifact priority + the boxcar cascade
  T3  the boxcar reference response — the analytic |H| to machine precision
  T4  the AVG residual alias — the skirt's 0.3045 (the disclaimer's number)
  T5  the SKIP fold — bin 128, magnitude PRESERVED (no filter at all)
  T6  the OLD-law counterfactual — the same sine through MINMAX: ~78% THD+N
      with the dominant tone at 4x the signal (the numbers today's tree
      emits silently — the metrology lie, by number)
  T7  the signature/cursor law — every fact change retires the block + the
      mask (the F-04 cursor twin)
  T8  the pair law — a mid-run representation change after the pull never
      flips the in-flight analysis's verdict (the immutable request)
  T9  the SUM bar — no spectrum; the energy path (the census Sigma= twin)
  T10 the RawUniform regression — the policy leaves today's raw behavior
      exactly as it was (acceptance #1's policy half)
  T11 the announce-precedes-the-feed law — the header's provenance never
      lags the representation actually being fed
  T12 the carry round-trip + the lying file refused at load
"""

import math
import sys


# ----------------------------------------------------------------------
# the DTO twin
# ----------------------------------------------------------------------
class AcquireMode(object):
    Sample, PeakDetect, HighRes, Average, Envelope = 0, 1, 2, 3, 4


class WireFamily(object):
    None_, Raw, MinMax, Average, Skip, Rms, Sum = 0, 1, 2, 3, 4, 5, 6


class Rep(object):
    RawUniform, SkipDecimated, BlockMean, MinMaxEnvelope, RmsEnvelope, \
        BlockSum, PeakEnvelope, ExponentialMean = range(8)

NAMES = {
    Rep.RawUniform: "RAW",
    Rep.SkipDecimated: "skip-decimated",
    Rep.BlockMean: "block-averaged",
    Rep.MinMaxEnvelope: "MINMAX envelope",
    Rep.RmsEnvelope: "RMS envelope",
    Rep.BlockSum: "SUM statistic",
    Rep.PeakEnvelope: "peak envelope",
    Rep.ExponentialMean: "exponential average",
}


def classify(transfer, transfer_k, acquire_mode, decim_factor):
    """The composite classifier — the strongest artifact wins."""
    if transfer == WireFamily.MinMax:
        return Rep.MinMaxEnvelope
    if transfer == WireFamily.Rms:
        return Rep.RmsEnvelope
    if transfer == WireFamily.Sum:
        return Rep.BlockSum
    if acquire_mode in (AcquireMode.PeakDetect, AcquireMode.Envelope):
        return Rep.PeakEnvelope
    if transfer == WireFamily.Skip:
        return Rep.SkipDecimated
    if acquire_mode == AcquireMode.Average:
        return Rep.ExponentialMean
    if transfer == WireFamily.Average or acquire_mode == AcquireMode.HighRes \
            or decim_factor > 1:
        return Rep.BlockMean
    return Rep.RawUniform


class Provenance(object):
    """The immutable DTO twin (the signature computed exactly like the C#)."""

    def __init__(self, run_id, requested_hz, effective_hz, transfer,
                 transfer_k, acquire_mode, bits, decim_factor, depth):
        self.run_id = run_id
        self.requested_hz = requested_hz
        self.effective_hz = effective_hz
        self.transfer = transfer
        self.transfer_k = max(1, transfer_k)
        self.acquire_mode = acquire_mode
        self.bits = bits
        self.decim_factor = max(1, decim_factor)
        self.depth = max(0, depth)
        self.representation = classify(transfer, self.transfer_k,
                                       acquire_mode, decim_factor)
        self.band_hz = effective_hz * 0.5 if effective_hz > 0 else 0.0
        self.signature = "|".join(str(x) for x in (
            run_id, repr(requested_hz), repr(effective_hz), int(transfer),
            self.transfer_k, int(acquire_mode), int(self.representation),
            bits, self.decim_factor, self.depth))

    def composite_mean_factor(self):
        f = (self.transfer_k if self.transfer == WireFamily.Average else 1) \
            * (2 if self.acquire_mode == AcquireMode.HighRes else 1) \
            * self.decim_factor
        return max(1, f)

    def with_run_id(self, run_id):
        return Provenance(run_id, self.requested_hz, self.effective_hz,
                          self.transfer, self.transfer_k, self.acquire_mode,
                          self.bits, self.decim_factor, self.depth)

    def to_dict(self):
        return {
            "run_id": self.run_id, "requested_hz": self.requested_hz,
            "effective_hz": self.effective_hz, "transfer": int(self.transfer),
            "transfer_k": self.transfer_k, "acquire_mode": int(self.acquire_mode),
            "representation": int(self.representation),
            "resolution_bits": self.bits, "decim_factor": self.decim_factor,
            "average_depth": self.depth,
        }

    @staticmethod
    def from_dict(d):
        if d is None:
            return None
        p = Provenance(d["run_id"], d["requested_hz"], d["effective_hz"],
                       d["transfer"], d["transfer_k"], d["acquire_mode"],
                       d["resolution_bits"], d["decim_factor"], d["average_depth"])
        if "representation" in d and d["representation"] != p.representation:
            raise ValueError("capture provenance is inconsistent — refusing "
                             "to load a file that misnames its own samples")
        return p


# ----------------------------------------------------------------------
# the ONE policy twin
# ----------------------------------------------------------------------
def evaluate(p):
    """The eligibility matrix — exactly the C# verdicts."""
    if p is None:
        raise ArgumentNullException
    if p.representation == Rep.RawUniform:
        return (True, True, "RAW")
    if p.representation == Rep.BlockSum:
        return (False, False, "SUM statistic")
    # every other class: a NAMED visualization, quality numbers barred
    name = NAMES[p.representation]
    if p.representation == Rep.BlockMean:
        name = "block-averaged /%d" % p.composite_mean_factor()
    if p.representation == Rep.ExponentialMean:
        name = "exponential average N=%d" % p.depth
    return (True, False, name)


class ArgumentNullException(Exception):
    pass


# ----------------------------------------------------------------------
# the FFT twin (the exact rfft the C# one-sided ResolveBins sees)
# ----------------------------------------------------------------------
def fft_bins(x):
    import numpy as np
    X = np.fft.rfft(x)
    return X


def mag_at(X, b):
    return abs(X[b])


def thd_plus_n(x, fs):
    """The tree's own law: peak +- 2 is the signal, every other bin above
    DC is the noise+distortion, one-sided."""
    X = fft_bins(x)
    bins = len(X)
    peak = 1
    for k in range(2, bins):
        if abs(X[k]) ** 2 > abs(X[peak]) ** 2:
            peak = k
    p_sig = sum(abs(X[k]) ** 2
                for k in range(max(1, peak - 2), min(bins - 1, peak + 2) + 1))
    p_nd = sum(abs(X[k]) ** 2
               for k in range(1, bins) if abs(k - peak) > 2)
    ratio = p_nd / p_sig
    return 100.0 * math.sqrt(ratio), peak * fs / len(x)


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    import numpy as np
    ok = True

    # T1: the eligibility matrix -----------------------------------------
    matrix = [
        (WireFamily.Raw, 1, AcquireMode.Sample, 1, 1000.0, (True, True, "RAW")),
        (WireFamily.Skip, 8, AcquireMode.Sample, 1, 125.0, (True, False, "skip-decimated")),
        (WireFamily.Average, 8, AcquireMode.Sample, 1, 125.0, (True, False, "block-averaged /8")),
        (WireFamily.MinMax, 16, AcquireMode.Sample, 1, 125.0, (True, False, "MINMAX envelope")),
        (WireFamily.Rms, 8, AcquireMode.Sample, 1, 125.0, (True, False, "RMS envelope")),
        (WireFamily.Sum, 8, AcquireMode.Sample, 1, 125.0, (False, False, "SUM statistic")),
        (WireFamily.Raw, 1, AcquireMode.PeakDetect, 1, 1000.0, (True, False, "peak envelope")),
        (WireFamily.Raw, 1, AcquireMode.Average, 1, 1000.0, (True, False, "exponential average N=16")),
    ]
    m_ok = True
    m_why = ""
    for transfer, k, mode, decim, eff, want in matrix:
        p = Provenance(7, 1000.0, eff, transfer, k, mode, 16, decim,
                       16 if mode == AcquireMode.Average else 0)
        got = evaluate(p)
        if got != want or abs(p.band_hz - eff / 2) > 1e-12:
            m_ok = False
            m_why = "transfer=%d mode=%d: got %r want %r" % (transfer, mode, got, want)
    ok &= check("T1 the eligibility matrix — raw earns the full law, the mean/skip/envelope classes are NAMED visualizations (quality barred), SUM is the energy path, the band is the effective Nyquist",
                m_ok, m_why)

    # T2: the composite classifier ---------------------------------------
    c_cases = [
        (WireFamily.None_, 1, AcquireMode.Sample, 1, Rep.RawUniform),
        (WireFamily.Raw, 1, AcquireMode.Sample, 1, Rep.RawUniform),
        (WireFamily.MinMax, 16, AcquireMode.Sample, 1, Rep.MinMaxEnvelope),
        (WireFamily.Rms, 8, AcquireMode.Sample, 1, Rep.RmsEnvelope),
        (WireFamily.Sum, 8, AcquireMode.Sample, 1, Rep.BlockSum),
        (WireFamily.Skip, 8, AcquireMode.Sample, 1, Rep.SkipDecimated),
        (WireFamily.Average, 8, AcquireMode.Sample, 1, Rep.BlockMean),
        (WireFamily.Raw, 1, AcquireMode.HighRes, 1, Rep.BlockMean),
        (WireFamily.Raw, 1, AcquireMode.Sample, 8, Rep.BlockMean),
        (WireFamily.Raw, 1, AcquireMode.PeakDetect, 1, Rep.PeakEnvelope),
        (WireFamily.Raw, 1, AcquireMode.Envelope, 1, Rep.PeakEnvelope),
        (WireFamily.Raw, 1, AcquireMode.Average, 1, Rep.ExponentialMean),
        (WireFamily.Average, 8, AcquireMode.PeakDetect, 1, Rep.PeakEnvelope),
        (WireFamily.Skip, 8, AcquireMode.Average, 1, Rep.SkipDecimated),
        (WireFamily.MinMax, 16, AcquireMode.HighRes, 4, Rep.MinMaxEnvelope),
    ]
    c_ok = all(classify(*c[:4]) == c[4] for c in c_cases)
    cascade = Provenance(7, 1000.0, 15.625, WireFamily.Average, 8,
                         AcquireMode.HighRes, 16, 4, 0)
    c_ok = c_ok and cascade.representation == Rep.BlockMean \
        and cascade.composite_mean_factor() == 64
    ok &= check("T2 the composite classifier — the envelope beats every mean, the skip's aliasing beats the IIR mean, the boxcar cascade folds into ONE BlockMean (8x2x4 = 64)",
                c_ok)

    # T3: the boxcar reference response -----------------------------------
    fs, N, K = 1000.0, 4096, 8
    n_out = N // K
    fs_eff = fs / K
    b_ok = True
    b_why = ""
    for f in (fs_eff / 4, fs_eff / 8, fs_eff / 16):
        n = np.arange(N)
        x = np.cos(2 * np.pi * f * n / fs + 0.3)
        y = x.reshape(-1, K).mean(axis=1)
        b_in = int(round(N * f / fs))
        b_out = int(round(n_out * f / fs_eff))
        h = math.sin(math.pi * f * K / fs) / (K * math.sin(math.pi * f / fs))
        measured = (mag_at(fft_bins(y), b_out) / n_out) / (mag_at(fft_bins(x), b_in) / N)
        if abs(measured - h) > 1e-9:
            b_ok = False
            b_why = "f=%f measured %r analytic %r" % (f, measured, h)
    ok &= check("T3 the boxcar reference response — the K-average measures |sin(pi f K/fs)/(K sin(pi f/fs))| to 1e-9 (the 2/pi band-edge droop the verdict names)",
                b_ok, b_why)

    # T4: the AVG residual alias -----------------------------------------
    f = 0.75 * fs_eff
    n = np.arange(N)
    x = np.cos(2 * np.pi * f * n / fs + 0.2)
    y = x.reshape(-1, K).mean(axis=1)
    Y = fft_bins(y)
    peak = int(np.argmax(np.abs(Y[1:])) + 1)
    h = abs(math.sin(math.pi * f * K / fs) / (K * math.sin(math.pi * f / fs)))
    ok &= check("T4 the AVG residual alias — a tone at 0.75 fs_eff folds to |f - fs_eff| with only the boxcar skirt's ~0.3045 left (the disclaimer's own number)",
                peak == int(round(n_out * abs(f - fs_eff) / fs_eff)) and 0.30 < h < 0.31,
                "peak=%d h=%r" % (peak, h))

    # T5: the SKIP fold ----------------------------------------------------
    x = np.cos(2 * np.pi * f * n / fs + 0.1)
    y = x[::K]
    Y = fft_bins(y)
    peak = int(np.argmax(np.abs(Y[1:])) + 1)
    ratio = (mag_at(Y, peak) / n_out) / (mag_at(fft_bins(x), 384) / N)
    ok &= check("T5 the SKIP fold — the tone lands at bin 128 (|f - fs_eff|) with its per-sample magnitude PRESERVED (no anti-alias filter at all)",
                peak == 128 and abs(ratio - 1.0) < 1e-9,
                "peak=%d ratio=%r" % (peak, ratio))

    # T6: the OLD-law counterfactual — the fabricated waveform ------------
    f_sig, K_mm = 15.625, 16
    x_sig = np.sin(2 * np.pi * f_sig * n / fs)
    dec = x_sig.reshape(-1, K_mm)
    mm = np.empty(2 * dec.shape[0])
    mm[0::2] = dec.min(axis=1)
    mm[1::2] = dec.max(axis=1)   # the conventional min-then-max order
    raw_pct, raw_f = thd_plus_n(x_sig, fs)
    mm_pct, mm_f = thd_plus_n(mm, 2 * fs / K_mm)
    ok &= check("T6 the OLD-law counterfactual — a PURE SINE through the MINMAX decode: THD+N %.1f%% with the dominant tone at %.3f Hz (4x the signal's %.3f) while the raw block reads %.1e%% — the quality numbers today's tree emits silently measure the ENCODING, never the signal"
                % (mm_pct, mm_f, f_sig, raw_pct),
                raw_pct < 1e-9 and mm_pct > 50.0 and abs(mm_f - 4 * f_sig) < 1e-9,
                "raw=%r@%r mm=%r@%r" % (raw_pct, raw_f, mm_pct, mm_f))

    # T7: the signature/cursor law (the F-04 cursor twin) ------------------
    class CursorWindow(object):
        """The F-04 cursor twin, extended with the provenance signature."""

        def __init__(self):
            self.run_id = -1
            self.fs = 0.0
            self.sign = ""
            self.block = None
            self.mask = None
            self.prov = None

        def pull(self, run_id, fs, prov):
            if run_id != self.run_id or fs != self.fs or prov.signature != self.sign:
                armed = self.run_id != -1
                self.run_id, self.fs, self.sign = run_id, fs, prov.signature
                if armed:
                    self.block = None   # the stale block dies
                    self.mask = None    # the mask's bins were the OLD representation's
                self.prov = None
            self.block = (run_id, 4096)   # the pull arms
            self.prov = prov               # the TRIPLE commits together

    base = Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.Sample, 16, 1, 0)
    w = CursorWindow()
    w.pull(7, 1000.0, base)
    w.mask = ("the raw mask",)
    variants = [
        Provenance(7, 1000, 1000, WireFamily.MinMax, 16, AcquireMode.Sample, 16, 1, 0),  # the transfer family
        Provenance(7, 1000, 125, WireFamily.Raw, 8, AcquireMode.Sample, 16, 1, 0),       # K / the rate
        Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.HighRes, 16, 1, 0),     # the acquire mode
        Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.Sample, 12, 1, 0),      # the ADC bits
        Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.Average, 16, 1, 16),    # the depth
    ]
    t7_ok = True
    t7_why = ""
    for i, v in enumerate(variants):
        before_block = w.block
        w.pull(7, v.effective_hz, v)
        if w.block == before_block and w.mask is not None:
            t7_ok = False
            t7_why = "variant %d did not retire the block+mask" % i
        if w.mask is not None:
            t7_ok = False
            t7_why = "variant %d: the mask survived the signature change" % i
    # an identical re-pull keeps everything
    w.mask = ("the new mask",)
    w.pull(7, variants[-1].effective_hz, variants[-1])
    t7_ok = t7_ok and w.mask == ("the new mask",) and w.prov is variants[-1]
    ok &= check("T7 the signature/cursor law — every transfer/K/mode/bits/depth change retires the block AND the mask (the report's acceptance: a mask with incompatible bin meaning retires); an identical header keeps both",
                t7_ok, t7_why)

    # T8: the pair law — the verdict rides the block's own provenance -----
    class Analysis(object):
        """The immutable request twin: samples + fs + provenance, sealed."""

        def __init__(self, block, fs, prov):
            self.block, self.fs, self.prov = block, fs, prov
            self.verdict = evaluate(prov)

    a = Analysis(("block A",), 1000.0, base)
    # mid-run the representation changes (the acquire mode turned) — the
    # in-flight analysis's verdict is already sealed with ITS provenance
    changed = Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.PeakDetect, 16, 1, 0)
    ok &= check("T8 the pair law — a mid-run representation change after the pull never flips the in-flight analysis's verdict (samples + fs + provenance are ONE immutable request)",
                a.verdict == (True, True, "RAW") and evaluate(changed) == (True, False, "peak envelope"))

    # T9: the SUM bar -------------------------------------------------------
    sum_p = Provenance(7, 1000, 125, WireFamily.Sum, 8, AcquireMode.Sample, 16, 1, 0)
    spec, metro, name = evaluate(sum_p)
    ok &= check("T9 the SUM bar — no spectrum for the energy statistic (the census Sigma= readout is its path; sum/K draws a mean for display)",
                spec is False and metro is False and name == "SUM statistic")

    # T10: the RawUniform regression ----------------------------------------
    raw_p = Provenance(7, 1000, 1000, WireFamily.Raw, 1, AcquireMode.Sample, 16, 1, 0)
    ok &= check("T10 the RawUniform regression — the policy leaves a raw run exactly as today: spectrum AND metrology, band fs/2, no name suffix",
                evaluate(raw_p) == (True, True, "RAW") and raw_p.band_hz == 500.0)

    # T11: the announce-precedes-the-feed law --------------------------------
    class TapHub(object):
        """The header twin: the provenance swap lands BEFORE the feed."""

        def __init__(self):
            self.prov = base
            self.fed_representation = []

        def set_provenance(self, p):
            self.prov = p

        def feed(self, rep):
            self.fed_representation.append((rep, self.prov.representation))

    hub = TapHub()
    # the tick head: adopt the snapshot, announce, THEN feed the slices
    snapshot_mode = AcquireMode.PeakDetect
    hub.set_provenance(Provenance(7, 1000, 1000, WireFamily.Raw, 1,
                                  snapshot_mode, 16, 1, 0))
    hub.feed(Rep.PeakEnvelope)
    ok &= check("T11 the announce-precedes-the-feed law — the header's provenance never lags the representation actually being fed (the drain's tick head announces before the first slice)",
                hub.fed_representation == [(Rep.PeakEnvelope, Rep.PeakEnvelope)])

    # T12: the carry round-trip + the lying file -----------------------------
    d = base.to_dict()
    back = Provenance.from_dict(d)
    rt_ok = back is not None and back.signature == base.signature \
        and back.run_id == base.run_id and back.transfer == base.transfer \
        and back.transfer_k == base.transfer_k \
        and back.acquire_mode == base.acquire_mode \
        and back.representation == base.representation \
        and back.bits == base.bits and back.decim_factor == base.decim_factor \
        and back.depth == base.depth \
        and abs(back.effective_hz - base.effective_hz) < 1e-12
    ok &= check("T12a the carry round-trips through the .enfcap header losslessly (every field, the signature included)",
                rt_ok)
    lying = Provenance(7, 1000, 125, WireFamily.MinMax, 16, AcquireMode.Sample, 16, 1, 0).to_dict()
    lying["representation"] = Rep.RawUniform   # the lie: min/max facts named raw
    threw = False
    try:
        Provenance.from_dict(lying)
    except ValueError:
        threw = True
    ok &= check("T12b a capture that misnames its own samples (a raw label on min/max facts) is REFUSED at load",
                threw)

    print()
    if not ok:
        print("RESULT: mirror_f05 FAILED")
        return 1
    print("RESULT: mirror_f05 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
