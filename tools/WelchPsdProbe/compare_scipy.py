#!/usr/bin/env python3
"""Compare WelchPsdProbe JSONL with independently computed SciPy Welch PSDs.

Usage: python compare_scipy.py path-to-new-probe-output.jsonl
Requires NumPy and SciPy. A file created by the C# probe contains the actual
input samples; SciPy independently windows, transforms and normalizes them.
"""
import json
import sys

import numpy as np
from scipy import signal


def window_for(name, n):
    if name == "Rect":
        return signal.windows.boxcar(n)
    if name == "Hann":
        return signal.windows.hann(n, sym=False)
    if name == "Hamming":
        return signal.windows.hamming(n, sym=False)
    if name == "FlatTop":
        return signal.windows.flattop(n, sym=False)
    if name == "BlackmanHarris":
        return signal.windows.blackmanharris(n, sym=False)
    if name == "Blackman":
        return signal.windows.blackman(n, sym=False)
    if name == "Kaiser":
        return signal.windows.kaiser(n, 8.6, sym=True)
    if name == "Gaussian":
        return signal.windows.gaussian(n, 0.25 * (n - 1), sym=True)
    raise ValueError("unknown window " + name)


def main(path):
    with open(path, encoding="utf-8") as stream:
        rows = [json.loads(line) for line in stream if line.strip()]
    samples = np.asarray(rows[0]["samples"], dtype=np.float64)
    for c in rows[1:]:
        n, hop = c["frame"], c["frame"] - c["overlap"]
        edges = [0] + c["boundaries"] + [len(samples)]
        win = window_for(c["window"], n)
        energy = np.dot(win, win)
        expected_enbw = c["fs"] * energy / np.sum(win) ** 2
        acc = np.zeros(n // 2 + 1)
        frames = used = short = unused = 0
        for a, b in zip(edges, edges[1:]):
            lo, hi = max(a, c["start"]), min(b, c["end"])
            if hi <= lo:
                continue
            if hi - lo < n:
                short += 1
                unused += hi - lo
                continue
            count = 1 + (hi - lo - n) // hop
            frequencies, density = signal.welch(
                samples[lo:hi], fs=c["fs"], window=win, nperseg=n,
                noverlap=c["overlap"], nfft=n,
                detrend="constant" if c["remove_mean"] else False,
                return_onesided=True, scaling="density", average="mean")
            acc += density * count
            frames += count
            used += 1
            unused += hi - (lo + (count - 1) * hop + n)
        if not frames:
            raise AssertionError(c["name"] + ": no frames")
        expected = acc / frames
        actual = np.asarray(c["density"])
        np.testing.assert_allclose(c["frequencies"], frequencies, rtol=2e-14, atol=1e-12)
        # Kaiser uses the repository's documented I0 approximation, so its
        # weights differ slightly from SciPy's full-precision implementation.
        rtol = 2e-6 if c["window"] == "Kaiser" else 1e-10
        atol = max(1e-25, float(np.max(expected)) * (2e-10 if c["window"] == "Kaiser" else 1e-13))
        np.testing.assert_allclose(actual, expected, rtol=rtol, atol=atol,
                                   err_msg=c["name"])
        if not np.isclose(c["enbw"], expected_enbw, rtol=rtol, atol=1e-12):
            raise AssertionError(c["name"] + ": ENBW mismatch")
        if (frames, used, short, unused) != (c["averages"], c["runs_used"], c["runs_short"], c["unused"]):
            raise AssertionError(c["name"] + ": frame/run accounting mismatch")
        print("PASS %s: %d bins, %d frames, %d runs, %d unused samples" %
              (c["name"], len(actual), frames, used, unused))
    print("RESULT: %d independent SciPy comparisons passed" % (len(rows) - 1))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: compare_scipy.py <probe-output.jsonl>")
    main(sys.argv[1])
