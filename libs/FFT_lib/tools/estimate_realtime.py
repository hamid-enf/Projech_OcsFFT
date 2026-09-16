from __future__ import annotations

import argparse
import math
from dataclasses import dataclass


@dataclass(frozen=True)
class Board:
    name: str
    core: str
    cpu_hz: float
    fft_size: int
    adc_bits: int
    family_factor: str


BOARDS = {
    "h743_h750": Board("STM32H743/H750", "Cortex-M7F", 400e6, 4096, 16, "m7"),
    "f407_f429": Board("STM32F407/F429", "Cortex-M4F", 168e6, 2048, 12, "m4"),
    "g4": Board("STM32G4", "Cortex-M4F", 170e6, 2048, 12, "m4"),
}


def rfft_cycles(n: int, family: str) -> float:
    l = math.log2(n)
    if family == "m7":
        return 5.5 * n * l + 10.0 * n
    return 12.0 * n * l + 28.0 * n


def linear_cycles(n: int, family: str, kind: str) -> float:
    bins = n // 2 + 1
    if family == "m7":
        c = {
            "adc_scale": 10.0 * n,
            "dc": 4.0 * n,
            "detrend": 18.0 * n,
            "window": 3.5 * n,
            "magnitude": 18.0 * bins,
            "phase": 80.0 * bins,
            "norm": 4.0 * bins,
            "peak": 4.0 * bins,
            "harm_metrics": 14.0 * bins,
            "mask": 4.0 * bins,
        }
    else:
        c = {
            "adc_scale": 14.0 * n,
            "dc": 7.0 * n,
            "detrend": 28.0 * n,
            "window": 6.0 * n,
            "magnitude": 35.0 * bins,
            "phase": 160.0 * bins,
            "norm": 8.0 * bins,
            "peak": 7.0 * bins,
            "harm_metrics": 22.0 * bins,
            "mask": 7.0 * bins,
        }
    return c[kind]


def estimate_cycles(board: Board, mode: str, enable_detrend: bool = False) -> float:
    n = board.fft_size
    fam = board.family_factor
    base = linear_cycles(n, fam, "adc_scale") + linear_cycles(n, fam, "dc") + linear_cycles(n, fam, "window")
    if enable_detrend:
        base += linear_cycles(n, fam, "detrend")

    if mode == "rfft_only":
        return rfft_cycles(n, fam)
    if mode == "analysis_fast_no_phase":
        return base + rfft_cycles(n, fam) + linear_cycles(n, fam, "magnitude") + linear_cycles(n, fam, "norm") + linear_cycles(n, fam, "peak")
    if mode == "analysis_full_phase_metrics":
        return base + rfft_cycles(n, fam) + linear_cycles(n, fam, "magnitude") + linear_cycles(n, fam, "phase") + linear_cycles(n, fam, "norm") + linear_cycles(n, fam, "peak") + linear_cycles(n, fam, "harm_metrics")
    if mode == "spectral_edit_ifft":
        return base + rfft_cycles(n, fam) + linear_cycles(n, fam, "magnitude") + linear_cycles(n, fam, "mask") + rfft_cycles(n, fam)
    raise ValueError(mode)


def report(cpu_load: float) -> None:
    modes = ["rfft_only", "analysis_fast_no_phase", "analysis_full_phase_metrics", "spectral_edit_ifft"]
    print(f"Assumed real-time CPU budget: {cpu_load*100:.0f}%")
    print("board,core,N,mode,cycles_est,frames_per_sec,fs_adc_max_sps,nyquist_hz,recommended_input_hz")
    for b in BOARDS.values():
        for mode in modes:
            cycles = estimate_cycles(b, mode)
            fps = b.cpu_hz * cpu_load / cycles
            fsmax = fps * b.fft_size
            print(f"{b.name},{b.core},{b.fft_size},{mode},{cycles:.0f},{fps:.1f},{fsmax:.0f},{fsmax/2:.0f},{0.4*fsmax:.0f}")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--cpu-load", type=float, default=0.70, help="allowed CPU fraction, default 0.70")
    args = ap.parse_args()
    report(args.cpu_load)
