#!/usr/bin/env python3
"""R193 regression mirror: distinguish Manchester first-mid from first-boundary captures."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def wire(data, idle_level, samples_per_bit=10):
    half = samples_per_bit // 2
    levels = [idle_level] * 40
    for value in data:
        for shift in range(7, -1, -1):
            bit = (value >> shift) & 1
            first = 0 if bit == 0 else 1  # IEEE 802.3: 0 rises at mid-bit.
            levels.extend([first] * half)
            levels.extend([1 - first] * half)
    levels.extend([levels[-1]] * 40)
    return levels


def decode(levels, start_mode, samples_per_bit=10):
    spb = float(samples_per_bit)
    tolerance = spb / 4.0
    bits, output = [], []
    next_mid = None

    def emit():
        for offset in range(0, (len(bits) // 8) * 8, 8):
            value = 0
            for bit in bits[offset:offset + 8]:
                value = (value << 1) | bit
            output.append(value)

    for index in range(1, len(levels)):
        if levels[index - 1] == levels[index]:
            continue
        bit = 0 if levels[index] == 1 else 1
        if next_mid is None:
            if start_mode == "boundary":
                next_mid = index + spb / 2.0
                continue
            bits.append(bit)
            next_mid = index + spb
        elif abs(index - next_mid) <= tolerance:
            bits.append(bit)
            next_mid += spb
        elif abs(index - (next_mid - spb / 2.0)) <= tolerance:
            pass  # Manchester boundary transition; not a data bit.
        else:
            emit()
            bits.clear()
            if start_mode == "boundary":
                next_mid = index + spb / 2.0
            else:
                bits.append(bit)
                next_mid = index + spb
    emit()
    return output


def main():
    payload = [0x45, 0x4E]
    # Idle=1 differs from the first IEEE bit's low half: first transition is
    # the start/boundary edge, then the first actual data transition is mid-bit.
    boundary_capture = wire(payload, idle_level=1)
    assert decode(boundary_capture, "boundary") == payload
    assert decode(boundary_capture, "mid") != payload

    # Idle=0 matches the first bit's low half: the first observed transition
    # is already the data mid-bit, preserving the historical/default mode.
    mid_capture = wire(payload, idle_level=0)
    assert decode(mid_capture, "mid") == payload
    assert decode(mid_capture, "boundary") != payload

    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/ManchesterDecoder.cs").read_text(encoding="utf-8-sig")
    ui = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml").read_text(encoding="utf-8-sig")
    code = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    tests = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")
    assert 'public const string StartModeOption = "start";' in source
    assert 'startMode != "mid" && startMode != "boundary"' in source
    assert 'nextMid = i + spb / 2.0;' in source
    assert 'x:Name="ManchesterStartCombo"' in ui
    assert 'ManchesterDecoder.StartModeOption' in code
    assert 'ManchesterBoundaryWire(new[] { 0x45, 0x4E }' in tests
    assert '"manchester start phase:' in tests
    print("Manchester phase mirror: first-mid + first-boundary captures decode with explicit matching mode PASS")


if __name__ == "__main__":
    main()
