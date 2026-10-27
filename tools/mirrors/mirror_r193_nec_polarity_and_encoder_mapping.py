#!/usr/bin/env python3
"""R193 mirrors: NEC active-level normalization and physical encoder output assignment."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def normalize_levels(raw_levels, active_level):
    return [0 if value == active_level else 1 for value in raw_levels]


def runs(levels):
    result = []
    for value in levels:
        if not result or result[-1][0] != value:
            result.append([value, 1])
        else:
            result[-1][1] += 1
    return [tuple(run) for run in result]


def validate(roles, outputs, timers, pattern_capable):
    if len(outputs) != len(roles) or len(timers) != len(roles) or len(pattern_capable) != len(roles):
        return "descriptor mismatch"
    for i, role in enumerate(roles):
        if outputs[i] < 0:
            return f"select output for {role}"
        if not pattern_capable[i]:
            return f"{role}: no hardware update-DMA request"
        for j in range(i):
            if outputs[i] == outputs[j]:
                return "same output pin"
            if timers[i] == timers[j]:
                return "one timer has one update-DMA channel"
    return ""


def main():
    # Arbitrary active-low demodulated envelope and its electrical inversion
    # must reduce to identical logical NEC pulses/spaces before timing decode.
    normal = [1] * 20 + [0] * 9 + [1] * 5 + [0] * 3 + [1] * 8
    inverted = [1 - bit for bit in normal]
    assert runs(normalize_levels(normal, 0)) == runs(normalize_levels(inverted, 1))

    roles = ["SCK", "WS", "SD"]
    assert validate(roles, [1, 4, 5], [1, 16, 17], [True, True, True]) == ""
    assert validate(["TX"], [1], [1], [True]) == ""  # PB14 / TIM1_CH2N is legal
    assert validate(["A", "B"], [5, 6], [17, 17], [True, True]) == "one timer has one update-DMA channel"
    assert validate(["A", "B"], [1, 3], [1, 12], [True, False]) == "B: no hardware update-DMA request"

    nec = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/NecIrDecoder.cs").read_text(encoding="utf-8-sig")
    nec_tests = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")
    ui = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml").read_text(encoding="utf-8-sig")
    ui_cs = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    encoder_ui = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs").read_text(encoding="utf-8-sig")
    engine = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs").read_text(encoding="utf-8-sig")
    firmware = (ROOT / "firmware/enf/enf_stm32_port.c").read_text(encoding="utf-8-sig")

    assert 'public const string ActiveLevelOption = "active_level";' in nec
    assert 'activeLevelText == "high" ? 1 : -1' in nec
    assert 'raw == activeLevel ? 0 : 1' in nec
    assert 'x:Name="NecActiveLevelCombo"' in ui
    assert "NecIrDecoder.ActiveLevelOption" in ui_cs
    assert '"nec polarity: an inverted active-high receiver' in nec_tests
    assert 'outputs[i] == outputs[j]' in engine and 'outputTimers[i] == outputTimers[j]' in engine
    assert '_encoderBoardOutputs[outIdx].IsNegative' in encoder_ui
    assert 'PwmPatterns.CcrTable(seg.RoleDuties[r], plan.Clock.Arr, isNeg)' in encoder_ui
    assert 'CC1NE << shift' in firmware
    for entry in (
        "{  1u, 2u, 0x1Eu, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN }",
        "{ 16u, 1u, 0x18u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_PATTERN }",
        "{ 17u, 1u, 0x19u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_COMP | ENF_PWM_FLAG_PATTERN }",
        "{ 12u, 2u, 0x1Fu, 0u }",
    ):
        assert entry in firmware, f"board descriptor changed: {entry}"
    print("R193 NEC polarity + encoder mapping mirror: active-low/high normalization, N-pin identity, 3-wire timers, conflict refusals PASS")


if __name__ == "__main__":
    main()
