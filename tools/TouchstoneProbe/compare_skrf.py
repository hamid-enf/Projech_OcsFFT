#!/usr/bin/env python3
"""Read the generated S1P files with scikit-rf and check Z-to-S conversion."""
import sys
from pathlib import Path

import numpy as np
import skrf


FREQUENCIES = np.array([0, 1, 1000, 100000, 200000, 1000000], dtype=float)
IMPEDANCES = np.array([50, 0, 100, 50 + 50j, 25 - 20j, -100], dtype=complex)


def check(path, z0, origin):
    data = path.read_bytes()
    assert data.isascii() and not data.startswith(b"\xef\xbb\xbf")
    assert b"\n" not in data.replace(b"\r\n", b"") and b"\r" not in data.replace(b"\r\n", b"")
    assert origin in data and b"No S-parameter port calibration" in data
    assert b"Port Z0 is independent" in data
    network = skrf.Network(str(path))
    assert network.nports == 1
    np.testing.assert_array_equal(network.f, FREQUENCIES)
    np.testing.assert_allclose(network.z0[:, 0], z0, rtol=0, atol=0)
    # Use scikit-rf's independent network-matrix Z->S implementation as well
    # as its parser; this is not a copy of our formatter's arithmetic.
    impedance_matrices = IMPEDANCES.reshape((-1, 1, 1))
    expected = skrf.network.z2s(impedance_matrices, z0=z0)[:, 0, 0]
    np.testing.assert_allclose(network.s[:, 0, 0], expected, rtol=1e-13, atol=1e-14)
    assert network.s[-1, 0, 0].real > 1  # active result must not be clipped


def main(directory):
    path = Path(directory)
    check(path / "model.s1p", 50, b"simulated impedance model")
    check(path / "hardware.s1p", 75, b"hardware LCR divider impedance estimate")
    print("scikit-rf {}: 2/2 S1P files, 12/12 network points, Z0 and provenance OK".format(skrf.__version__))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: compare_skrf.py <output-directory>")
    main(sys.argv[1])
