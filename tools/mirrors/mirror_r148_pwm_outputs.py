# -*- coding: utf-8 -*-
# mirror_r148_pwm_outputs.py — R148 (R282.249): the PWM outputs,
# phase 1 (ENF, voice 2026-10-21: outputs first — «میتونیم به
# خروجیمون با ایدیسی ها ببینیم» (we can watch our outputs with the
# ADCs); the Digital Output window becomes the real instrument).
#
# THE LAW, frozen in docs/PWM_DIO_ANALYSIS §4 and adjudicated
# against the shipped code this round:
#
#  * The wire is DAC-shaped (R282m): SET_PWM 0x19 carries HOST
#    INTEGERS (PSC, ARR, CCR, DTG) solved by the C# Core planner;
#    the device obeys them verbatim, validates honestly and echoes
#    its OWN state behind a CRC16 (the config-parity law). ARR/CCR
#    are u32 here (TIM5 is a 32-bit counter — the one deliberate
#    widening vs SET_DAC's u16).
#  * The solver is the DacClock exact-divide law with the PWM
#    factorization preference: total divider d must factor into
#    (PSC+1)·(ARR+1) with ARR+1 MAXIMAL (duty resolution lives in
#    ARR), scanning outward ring by ring from round(fclk/f) for
#    the nearest factorable divider; error reported, never bent.
#  * Duty is integer counts: high = round(duty·(ARR+1)); a main
#    pin's CCR = high, an N pin's CCR = (ARR+1) − high (the N pin
#    is the complement — the same register, the host owns the
#    law, the firmware stays dumb).
#  * Dead-time is the raw BDTR DTG byte (host-computed from ns at
#    tDTS = 1/240 MHz, CKD = DIV1), four encoding ranges, nearest
#    step, achieved ns reported.
#  * Descriptor v2 (GET_INFO, additive TLVs): the pwm_outputs
#    table below IS the board (timer, channel, pin, flags) — the
#    firmware validates SET_PWM against it and the host builds
#    the whole rack from it (هر برد خودش رو معرفی کنه).
#
# This mirror is the numeric judge: the C# PwmClockSolver and
# the C enf_pwm validator must reproduce these integers exactly.
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

FCLK = 240_000_000
PSC_MAX_PLUS1 = 65536

# ---------------- the solver (reference implementation) ----------------

def factor_max_arr(d, limit):
    """smallest a >= ceil(d/limit), a <= 65536, a | d, b = d/a <= limit.
    Returns (a, b) or None."""
    if d < 1: return None
    lo = max(1, -(-d // limit))          # ceil(d/limit)
    a = lo
    while a <= PSC_MAX_PLUS1:
        if d % a == 0:
            b = d // a
            if b <= limit: return (a, b)
            # b only shrinks as a grows; keep scanning
        a += 1
    return None

def solve(freq, wide32):
    """-> (psc, arr, achieved_hz) or None (refusal)."""
    limit = (1 << 32) if wide32 else 65536
    if freq > FCLK / 2: return None            # ARR >= 1 law (the DAC ceiling shape)
    d0 = int(FCLK / freq + 0.5)
    if d0 < 2: return None
    for delta in range(0, 8193):
        cands = (d0 + delta,) if delta == 0 else (d0 + delta, d0 - delta)
        best = None
        for d in cands:
            if d < 2: continue
            f = factor_max_arr(d, limit)
            if f is None: continue
            a, b = f
            ach = FCLK / d
            err = abs(ach - freq)
            if best is None or err < best[0]: best = (err, a - 1, b - 1, ach)
        if best is not None:
            return (best[1], best[2], best[3])
    return None

def duty_ccr(duty, arr, is_n):
    period = arr + 1
    high = int(duty * period + 0.5)
    high = max(0, min(period, high))
    ccr = (period - high) if is_n else high
    achieved = (1.0 - ccr / period) if is_n else (ccr / period)
    return ccr, achieved

# DTG: tDTS = 1/240 MHz = 25/6 ns. ticks = ns * 6 / 25.
def dtg_encode(ns):
    ticks = ns * 6.0 / 25.0
    if ticks <= 127:  return max(0, int(ticks + 0.5))
    if ticks <= 254:  return 128 + max(0, min(63, int((ticks / 2 - 64) + 0.5)))
    if ticks <= 504:  return 192 + max(0, min(31, int((ticks / 8 - 32) + 0.5)))
    return 224 + max(0, min(31, int((ticks / 16 - 32) + 0.5)))

def dtg_decode_ns(dtg):
    if dtg < 128: ticks = dtg
    elif dtg < 192: ticks = (64 + (dtg & 0x3F)) * 2
    elif dtg < 224: ticks = (32 + (dtg & 0x1F)) * 8
    else: ticks = (32 + (dtg & 0x1F)) * 16
    return ticks * 25.0 / 6.0

# ---------------- laws ----------------

def t_solver_exact():
    # The bench defaults must stay bit-exact: TIM5 1 kHz -> the
    # historical PSC=3/ARR=59999 is NOT what max-ARR picks (it
    # picks PSC=0/ARR=239999 on the 32-bit timer — better duty
    # resolution, same exact 1 kHz). Pin BOTH facts.
    p, a, f = solve(1000, wide32=True)
    check("TIM5 1kHz exact", f == 1000.0 and p == 0 and a == 239999, f"{p}/{a}/{f}")
    p, a, f = solve(1000, wide32=False)
    check("16-bit 1kHz exact", f == 1000.0 and (p + 1) * (a + 1) == 240000, f"{p}/{a}/{f}")
    check("16-bit 1kHz max ARR", a + 1 == 60000 and p == 3, f"{p}/{a}")
    for fq in (50, 60, 100, 1000, 10000, 20000, 100000, 1000000):
        p, a, f = solve(fq, wide32=False)
        check(f"exact {fq} Hz", abs(f - fq) < 1e-9 * fq, f"{p}/{a}/{f}")
    # 440 Hz is NOT representable (240 MHz/440 = 545454.54 ticks):
    # the solver must land on the nearest divider and say so.
    p, a, f = solve(440, wide32=False)
    check("440 Hz nearest", (p + 1) * (a + 1) == 545455 and abs(f - 440) < 0.001,
          f"{p}/{a}/{f}")

def t_solver_edges():
    p, a, f = solve(120_000_000, wide32=False)     # fclk/2: ARR=1
    check("120 MHz ceiling", p == 0 and a == 1 and f == 120_000_000, f"{p}/{a}/{f}")
    check("above ceiling refused", solve(121_000_000, wide32=False) is None)
    fmin16 = FCLK / (65536 * 65536)
    p, a, f = solve(fmin16, wide32=False)
    check("16-bit floor exact", p == 65535 and a == 65535, f"{p}/{a}")
    p, a, f = solve(0.01, wide32=True)             # below 16-bit floor
    check("wide 0.01 Hz exact", abs(f - 0.01) < 1e-12 and (p + 1) * (a + 1) == 24_000_000_000, f"{p}/{a}/{f}")
    # an awkward prime-ish target: error stays tiny and honest
    p, a, f = solve(123457, wide32=False)
    ppm = abs(f - 123457) / 123457 * 1e6
    check("123457 Hz near", ppm < 1000, f"{p}/{a}/{f} ppm={ppm:.1f}")
    p, a, f = solve(999983, wide32=False)          # near-prime Hz
    ppm = abs(f - 999983) / 999983 * 1e6
    check("999983 Hz near", ppm < 5000, f"{p}/{a}/{f} ppm={ppm:.1f}")

def t_duty():
    p, a, f = solve(1000, wide32=False)            # ARR+1 = 60000
    ccr, ach = duty_ccr(0.30, a, is_n=False)
    check("duty .30 main", ccr == 18000 and abs(ach - 0.30) < 1e-12, f"{ccr}")
    ccr, ach = duty_ccr(0.30, a, is_n=True)
    check("duty .30 N-pin", ccr == 42000 and abs(ach - 0.30) < 1e-12, f"{ccr}")
    ccr, ach = duty_ccr(0.0, a, is_n=False)
    check("duty 0 main", ccr == 0 and ach == 0.0)
    ccr, ach = duty_ccr(1.0, a, is_n=True)
    check("duty 1 N-pin", ccr == 0 and ach == 1.0)
    ccr, ach = duty_ccr(1.0, a, is_n=False)
    check("duty 1 main (CCR=ARR+1 legal)", ccr == 60000 and ach == 1.0)
    # resolution law: ERR <= half a count
    for duty in (0.001, 0.333, 0.5, 0.777, 0.999):
        _, ach = duty_ccr(duty, a, is_n=False)
        check(f"duty res {duty}", abs(ach - duty) <= 0.5 / 60000 + 1e-15)

def t_dtg():
    cases = [(0, 0), (100, 24), (500, 120), (1000, None), (2000, None), (4200, 255)]
    for ns, want in cases:
        g = dtg_encode(ns)
        ach = dtg_decode_ns(g)
        ok = (want is None and abs(ach - ns) <= max(25.0 / 6 * 8, ns * 0.02)) or g == want
        check(f"dtg {ns}ns", ok, f"dtg={g} ach={ach:.1f}")
    check("dtg max", abs(dtg_decode_ns(255) - 4200.0) < 1e-9)
    check("dtg monotone", all(dtg_decode_ns(g) <= dtg_decode_ns(g + 1) for g in range(255)))
    check("dtg encode clamps high", dtg_encode(100000) == 255)

# ---------------- the descriptor (this board) ----------------
# (timer, channel, pin_code, flags)  pin_code = (port<<4)|pin, A=0
# flags: 1 comp-present, 2 is-N, 4 wide32, 8 advanced
# R151 evolution: flag bit4 (pattern-DMA) turned on for every output
# except TIM12 (no DMA request in silicon); the R148 bytes are the
# same table with that bit off.
PWM_BOARD = [
    (1,  1, 0x08, 0x18),   # TIM1 CH1  PA8
    (1,  2, 0x1E, 0x1A),   # TIM1 CH2N PB14
    (1,  3, 0x11, 0x1A),   # TIM1 CH3N PB1
    (12, 2, 0x1F, 0x00),   # TIM12 CH2 PB15
    (16, 1, 0x18, 0x18),   # TIM16 CH1 PB8
    (17, 1, 0x19, 0x19),   # TIM17 CH1 PB9
    (17, 1, 0x17, 0x1B),   # TIM17 CH1N PB7
    (5,  1, 0x7A, 0x14),   # TIM5 CH1  PH10
]
PORT_LETTERS = "ABCDEFGHIJK"
def pin_name(code): return "P" + PORT_LETTERS[code >> 4] + str(code & 15)

def t_descriptor():
    names = [pin_name(e[2]) for e in PWM_BOARD]
    check("board pins", names == ["PA8", "PB14", "PB1", "PB15", "PB8", "PB9", "PB7", "PH10"], str(names))
    blob = bytes(b for e in PWM_BOARD for b in e)
    check("descriptor bytes", blob.hex() ==
          "01010818" "01021e1a" "0103111a" "0c021f00"
          "10011818" "11011919" "1101171b" "05017a14", blob.hex())
    timers = [e[0] for e in PWM_BOARD]
    check("five timers", sorted(set(timers)) == [1, 5, 12, 16, 17])
    phys = {(e[0], e[1]) for e in PWM_BOARD}
    check("seven physical channels", len(phys) == 7)
    check("only TIM17 is a pair",
          sum(1 for e in PWM_BOARD if e[3] & 1) == 2)

# ---------------- the wire shapes ----------------
def tlv8(tag, v):  return bytes([tag, 1, v])
def tlv16(tag, v): return bytes([tag, 2, v & 255, (v >> 8) & 255])
def tlv32(tag, v): return bytes([tag, 4]) + v.to_bytes(4, "little")

TAG_OUT, TAG_EN, TAG_PSC, TAG_ARR, TAG_CCR, TAG_DTG, TAG_INV = 0x38, 0x39, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E
E_OUT, E_PSC, E_ARR, E_CCR, E_DTG, E_INV, E_RUN = 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x4C, 0x4D

def t_wire():
    # SET_PWM: output 0 (PA8), enable, 1 kHz / 30% on the 16-bit law
    p, a, f = solve(1000, wide32=False)
    ccr, _ = duty_ccr(0.30, a, is_n=False)
    payload = (tlv8(TAG_OUT, 0) + tlv8(TAG_EN, 1) + tlv16(TAG_PSC, p)
               + tlv32(TAG_ARR, a) + tlv32(TAG_CCR, ccr)
               + tlv8(TAG_DTG, 0) + tlv8(TAG_INV, 0))
    check("payload golden", payload.hex() ==
          "380100" "390101" "3a020300" "3b045fea0000" "3c0450460000"
          "3d0100" "3e0100", payload.hex())
    # echo byte count law: 3 + 4 + 6 + 6 + 3 + 3 + 3 = 28
    echo = (tlv8(E_OUT, 0) + tlv16(E_PSC, p) + tlv32(E_ARR, a)
            + tlv32(E_CCR, ccr) + tlv8(E_DTG, 0) + tlv8(E_INV, 0) + tlv8(E_RUN, 1))
    check("echo is 28 bytes", len(echo) == 28, len(echo))

# ---------------- the preview truth ----------------
def level_at(t, period_counts, high_counts):
    """register truth at an integer timer tick: PWM1 main pin."""
    return 1 if (t % period_counts) < high_counts else 0

def t_preview():
    # the preview renders from the SOLVED integers, so the drawn
    # duty/freq equal the register law (not the typed request)
    p, a, f = solve(3000, wide32=False)
    ccr, ach = duty_ccr(0.25, a, is_n=False)
    period = (p + 1) * (a + 1)
    N = 4 * period
    highs = sum(level_at(t, period, ccr * (p + 1)) for t in range(N))
    check("preview duty = CCR law", abs(highs / N - ach) < 1e-12,
          f"{highs}/{N} vs {ach}")
    ccr_n, ach_n = duty_ccr(0.25, a, is_n=True)
    # the N pin is the complement of the same compare
    highs_n = sum(1 - level_at(t, period, ccr_n * (p + 1)) for t in range(N))
    check("preview N duty", abs(highs_n / N - ach_n) < 1e-12)

# ---------------- the shipped source shape (this round's law) -------
# The mirror is the design; these pins prove the C/C# trees carry it.
import os
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

def _read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()

def t_source_shape():
    enf_h = _read("firmware/enf/enf.h")
    check("C: SET_PWM opcode", "ENF_CMD_SET_PWM" in enf_h and "0x19" in enf_h)
    check("C: caps raise bits 4+8 (+7 since R151)", "0x19F" in enf_h)
    check("C: descriptor v2 tags", "ENF_TAG_PWM_OUTPUTS" in enf_h and "0x42" in enf_h)
    check("C: echo tags", "ENF_TAG_PWM_E_OUTPUT" in enf_h and "0x47" in enf_h)
    pwm_c = _read("firmware/enf/enf_pwm.c")
    check("C: the core is HAL-free", "stm32" not in pwm_c.lower().split("enf.h")[0][-200:])
    check("C: ATOMIC RUN law stated", "ride atomically" in pwm_c)
    port = _read("firmware/enf/enf_stm32_port.c")
    check("C: port owns the board table", "ENF_PWM_BOARD" in port)
    check("C: CCER start/stop law", "CC1NE" in port and "BDTR_MOE" in port)
    runsh = _read("firmware/enf/tests/run.sh")
    check("C: battery links the core x4", runsh.count("../enf_pwm.c") >= 4)
    # the three C copies of the table must be byte-identical rows
    def rows(txt):
        out = []
        for line in txt.splitlines():
            ls = line.strip()
            if ls.startswith("{") and "0x" in ls and ("ENF_PWM_FLAG" in ls or ", 0u }" in ls):
                core = ls.split("/*")[0]
                out.append(" ".join(core.split()))
        return out
    r_port = rows(port)
    r_host = rows(_read("firmware/enf/tests/test_host.c"))
    r_par = rows(_read("firmware/enf/tests/test_ffta_parity.c"))
    check("C: 8 table rows in the port", len(r_port) == 8, str(len(r_port)))
    check("C: test copies byte-identical", r_port == r_host == r_par)
    proto = _read("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    check("C#: CmdSetPwm = 0x19", "CmdSetPwm = 0x19" in proto)
    check("C#: echo verifier", "EnfPwmEcho.TryVerifyEcho" in _read("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs"))
    model = _read("OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceModel.cs")
    check("C#: caps carry the rack", "List<PwmOutputInfo> PwmOutputs" in model)
    solver = _read("OcsFFT_Solution/src/OcsFFT.Core/Signals/PwmClockSolver.cs")
    check("C#: solver radius = the mirror's", "SearchRadius = 8192" in solver)
    win = _read("OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs")
    check("C#: no simulator in the rack window", "new DigitalBusGenerator" not in win and "_generator" not in win)
    check("C#: the one-session board", "BoardSession.UsableDevice" in win
          and "BoardSession.EnsureOpenForConfiguredPort" in win
          and "CreateSerialUdp" not in win)   # R152: the window borrows the app's usable session; never creates a second device
    check("C#: the wire verbs", "captured.SetPwm(action.Run)" in win and "captured.SetPwmStop(" in win)
    selft = _read("OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs")
    check("C#: the selftest pins the golden", "echo.Ccr == 18000" in selft)

section("solver exact", t_solver_exact)
section("solver edges", t_solver_edges)
section("duty law", t_duty)
section("deadtime DTG", t_dtg)
section("descriptor", t_descriptor)
section("wire shapes", t_wire)
section("preview truth", t_preview)
section("source shape", t_source_shape)

print(f"{passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
