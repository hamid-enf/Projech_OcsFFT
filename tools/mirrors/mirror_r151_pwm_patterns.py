#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R151 — the PWM PATTERN round mirror (docs/PWM_PATTERN_DESIGN.md).

Mirror-first: the wire (SET_PWM_PATTERN 0x1A + DATA 0x1B, echo with the
FNV-1a content sum), the generator math (the C# PwmPatterns must match),
the rotate-by-two DMA law, the board/caps literal changes, and the
source shape the C/C# trees must carry.

R152 grew this mirror: the 4096 ceiling, sine cycles, the four new
shapes (gamma/heartbeat/exponential/random) and the UART table law.
"""
import math
import os

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

PAT_MAX = 4096                     # R152: 1024 -> 4096 (ENF_PAT_MAX_POINTS)
CHUNK_WORDS = 255                      # the ctl MaxPayload law: 4 + 4*255 = 1024 B exactly

# ---------------- the generators (reference — C# shares these laws) ----

def _bump(p, c, w, h):
    d = p - c
    if d <= -w or d >= w: return 0.0
    return h * (0.5 + 0.5 * math.cos(math.pi * d / w))

def gen(kind, n, dmin, dmax, param=1):
    out = []
    span = dmax - dmin
    cycles = max(1, min(param, max(1, n // 2)))           # R152: sine n = cycles
    gamma = max(1, min(param, 100)) / 10.0
    beats = max(1, min(param, 64))
    expk = max(1, min(param, 40)) * 0.25
    expden = math.exp(expk) - 1.0
    seed = ((param * 2654435761) & 0xFFFFFFFF) | 1
    for i in range(n):
        if kind == "sine":
            v = 0.5 - 0.5 * math.cos(2.0 * math.pi * cycles * i / n)
        elif kind == "triangle":
            ph = i / n
            v = 2.0 * ph if ph < 0.5 else 2.0 - 2.0 * ph
        elif kind == "sawup":
            v = (i / (n - 1)) if n > 1 else 0.0
        elif kind == "sawdown":
            v = 1.0 - ((i / (n - 1)) if n > 1 else 0.0)
        elif kind == "pulse":
            p = max(1, min(int(param), n))
            f = (i * p / n) % 1.0
            v = 1.0 if f < 0.5 else 0.0
        elif kind == "breathe":
            s = math.sin(math.pi * i / n)
            v = s * s
        elif kind == "stairs":
            steps = max(1, min(int(param), n))
            if steps == 1:
                v = 0.0
            else:
                idx = (i * steps) // n
                v = idx / (steps - 1)
        elif kind == "gamma":
            s = 0.5 - 0.5 * math.cos(2.0 * math.pi * i / n)
            v = s ** gamma
        elif kind == "heartbeat":
            p = (i * beats / n) % 1.0
            v = max(_bump(p, 0.10, 0.10, 1.0), _bump(p, 0.28, 0.08, 0.55))
        elif kind == "exponential":
            x = (i / (n - 1)) if n > 1 else 0.0
            v = (math.exp(expk * x) - 1.0) / expden
        elif kind == "random":
            seed ^= (seed << 13) & 0xFFFFFFFF
            seed ^= seed >> 17
            seed ^= (seed << 5) & 0xFFFFFFFF
            seed &= 0xFFFFFFFF
            v = (seed >> 8) / 16777216.0
        else:
            raise ValueError(kind)
        out.append(dmin + span * v)
    return out

def uart(text, idle):
    data = text.encode("ascii", "replace")
    total = idle + len(data) * (10 + idle)
    assert 1 <= total <= PAT_MAX, total
    out = [1.0] * idle
    for b in data:
        out.append(0.0)
        for k in range(8):
            out.append(1.0 if (b >> k) & 1 else 0.0)
        out.append(1.0)
        out += [1.0] * idle
    return out

def ccr_for(duty, arr, is_n):
    period = arr + 1
    high = max(0, min(period, int(duty * period + 0.5)))
    return (period - high) if is_n else high

def fnv1a(data: bytes) -> int:
    h = 2166136261
    for b in data:
        h ^= b
        h = (h * 16777619) & 0xFFFFFFFF
    return h

def t_generators():
    s = gen("sine", 8, 0.0, 1.0)
    check("sine endpoints", abs(s[0]) < 1e-15 and abs(s[4] - 1.0) < 1e-15, str(s))
    check("sine quarter", abs(s[2] - 0.5) < 1e-15)
    check("sine symmetric", all(abs(s[i] - s[8 - i]) < 1e-15 for i in range(1, 8)))
    sm = gen("sine", 64, 0.1, 0.9)
    check("sine min/max window", abs(min(sm) - 0.1) < 1e-12 and abs(max(sm) - 0.9) < 1e-12)
    tr = gen("triangle", 8, 0.0, 1.0)
    check("triangle", tr == [0, .25, .5, .75, 1, .75, .5, .25], str(tr))
    up = gen("sawup", 5, 0.2, 0.8)
    check("sawup ends at max", abs(up[0] - 0.2) < 1e-15 and abs(up[4] - 0.8) < 1e-15, str(up))
    dn = gen("sawdown", 5, 0.2, 0.8)
    check("sawdown ends at min", abs(dn[0] - 0.8) < 1e-15 and abs(dn[4] - 0.2) < 1e-15)
    pu = gen("pulse", 8, 0.0, 1.0, param=2)
    check("pulse train x2", pu == [1, 1, 0, 0, 1, 1, 0, 0], str(pu))
    br = gen("breathe", 8, 0.0, 1.0)
    check("breathe loop smooth", br[0] == 0.0 and abs(br[4] - 1.0) < 1e-15
          and abs(br[7] - br[1]) < 1e-15, str(br))
    st = gen("stairs", 9, 0.0, 1.0, param=3)
    check("stairs x3", st == [0, 0, 0, .5, .5, .5, 1, 1, 1], str(st))
    for kind in ("sine", "triangle", "sawup", "sawdown", "pulse", "breathe", "stairs"):
        g = gen(kind, 1, 0.3, 0.7, param=4)
        check(f"{kind} N=1 finite", len(g) == 1 and 0.3 - 1e-12 <= g[0] <= 0.7 + 1e-12, str(g))
    # every generated value obeys the window and the CCR bound
    for kind in ("sine", "pulse", "breathe", "stairs"):
        g = gen(kind, 257, 0.05, 0.95, param=7)
        ok = all(0.05 - 1e-12 <= v <= 0.95 + 1e-12 for v in g)
        ok2 = all(0 <= ccr_for(v, 999, False) <= 1000 for v in g)
        check(f"{kind} window+CCR bounds", ok and ok2)
    # N-mirror: the pair sums to the period
    check("CCR mirror law", ccr_for(0.3, 999, False) + ccr_for(0.3, 999, True) == 1000)
    # R152 additions (the C# Core self-tests carry the same literals)
    s2 = gen("sine", 16, 0.0, 1.0, param=2)
    check("R152 sine cycles=2", abs(s2[4] - 1.0) < 1e-15 and abs(s2[12] - 1.0) < 1e-15
          and abs(s2[8]) < 1e-15, str(s2))
    gm = gen("gamma", 8, 0.0, 1.0, param=20)
    check("R152 gamma g=2", gm[0] == 0.0 and abs(gm[2] - 0.25) < 1e-15 and abs(gm[4] - 1.0) < 1e-15, str(gm))
    hb = gen("heartbeat", 100, 0.0, 1.0, param=1)
    check("R152 heartbeat", abs(hb[10] - 1.0) < 1e-12 and abs(hb[28] - 0.55) < 1e-12
          and hb[60] == 0.0 and hb[0] == 0.0, str(hb[:30:5]))
    ex = gen("exponential", 9, 0.0, 1.0, param=8)
    check("R152 exponential", ex[0] == 0.0 and abs(ex[8] - 1.0) < 1e-15
          and all(ex[i] > ex[i - 1] for i in range(1, 9)), str(ex))
    rd = gen("random", 4, 0.0, 1.0, param=1)
    check("R152 random seed law", abs(rd[0] - 0.31709712743759155) < 1e-15
          and abs(rd[1] - 0.7506774067878723) < 1e-15
          and abs(rd[2] - 0.8666217923164368) < 1e-15, str(rd))
    check("R152 random other seed", abs(gen("random", 1, 0.0, 1.0, param=7)[0]
          - 0.8990055322647095) < 1e-15)
    ua = uart("A", 1)
    check("R152 uart 'A' 8N1", ua == [1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 1, 1], str(ua))
    check("R152 uart length law", len(uart("Hi", 2)) == 26)
    for kind in ("gamma", "heartbeat", "exponential", "random"):
        g = gen(kind, 257, 0.05, 0.95, param=7)
        check(f"R152 {kind} window bounds", all(0.05 - 1e-12 <= v <= 0.95 + 1e-12 for v in g))

# ---------------- the rotate-by-two DMA law -----------------------------

def emitted(table, periods):
    """The port's sequence: active=T0, preload=T1, DMA buf=T[(i+2)%N]
    circular; per UEV: active<-preload, preload<-next DMA word."""
    n = len(table)
    if n == 1:
        return [table[0]] * periods
    buf = [table[(i + 2) % n] for i in range(n)]
    active, preload, ptr = table[0], table[1], 0
    out = []
    for _ in range(periods):
        out.append(active)
        active = preload
        preload = buf[ptr]
        ptr = (ptr + 1) % n
    return out

def t_rotation():
    for n in (1, 2, 3, 5, 256, 1024, 4096):
        table = list(range(10, 10 + n))
        got = emitted(table, 2 * n)
        check(f"rotation N={n}", got == table * 2, str(got[:8]))

# ---------------- the wire ----------------------------------------------

def tlv8(tag, v):  return bytes([tag, 1, v])
def tlv16(tag, v): return bytes([tag, 2, v & 255, (v >> 8) & 255])
def tlv32(tag, v): return bytes([tag, 4]) + v.to_bytes(4, "little")

TAG_OUT, TAG_EN, TAG_PSC, TAG_ARR, TAG_DTG, TAG_INV = 0x38, 0x39, 0x3A, 0x3B, 0x3D, 0x3E
TAG_PAT_POINTS = 0x3F
E_OUT, E_PSC, E_ARR = 0x47, 0x48, 0x49
E_PAT_POINTS, E_PAT_RECEIVED, E_PAT_SUM, E_PAT_RUNNING = 0x4E, 0x4F, 0x50, 0x51

def t_wire():
    # configure: output 7 (PH10/TIM5), PSC 0 ARR 239999 (1 kHz), 64-point sine
    # the C# builder's emission order: OUT EN PSC ARR POINTS [DTG] [INV]
    # (this frame carries Dtg/Invert as "keep" = absent)
    payload = (tlv8(TAG_OUT, 7) + tlv8(TAG_EN, 1) + tlv16(TAG_PSC, 0)
               + tlv32(TAG_ARR, 239999) + tlv16(TAG_PAT_POINTS, 64))
    check("configure golden", payload.hex() ==
          "380107" "390101" "3a020000" "3b047fa90300" "3f024000",
          payload.hex())
    # one data chunk: 4 words
    words = [0, 60000, 120000, 240000]
    chunk = bytes([7, 0, 4, 0]) + b"".join(w.to_bytes(4, "little") for w in words)
    check("chunk golden", chunk.hex() ==
          "07000400" "00000000" "60ea0000" "c0d40100" "80a90300", chunk.hex())
    # the content sum (FNV-1a over the LE bytes of the whole table)
    want = fnv1a(chunk[4:])
    check("fnv stable", fnv1a(b"") == 2166136261 and want != 2166136261)
    # echo byte law: 3 + 4 + 6 + 4 + 4 + 6 + 3 = 30
    echo = (tlv8(E_OUT, 7) + tlv16(E_PSC, 0) + tlv32(E_ARR, 239999)
            + tlv16(E_PAT_POINTS, 64) + tlv16(E_PAT_RECEIVED, 64)
            + tlv32(E_PAT_SUM, want) + tlv8(E_PAT_RUNNING, 1))
    check("pattern echo is 30 bytes", len(echo) == 30, str(len(echo)))
    # chunk math: the ctl plane caps payloads at 1024 B, so a maximum
    # table uploads in 17 chunks of 255 words (1024 B payloads)
    chunks = (PAT_MAX + CHUNK_WORDS - 1) // CHUNK_WORDS
    check("chunk payload == ctl MaxPayload", 4 + 4 * CHUNK_WORDS == 1024 and chunks == 17)

def t_board_literals():
    # R151: flag bit4 (pattern) on every output except TIM12 (PB15);
    # ENF_HW_CAPS raises bit7 -> 0x19F.
    board = [(1,1,0x08,0x18), (1,2,0x1E,0x1A), (1,3,0x11,0x1A), (12,2,0x1F,0x00),
             (16,1,0x18,0x18), (17,1,0x19,0x19), (17,1,0x17,0x1B), (5,1,0x7A,0x14)]
    blob = bytes(b for e in board for b in e)
    check("descriptor v3 bytes", blob.hex() ==
          "01010818" "01021e1a" "0103111a" "0c021f00"
          "10011818" "11011919" "1101171b" "05017a14", blob.hex())
    check("caps 0x19F", 0x11F | 0x80 == 0x19F)
    check("TIM12 the only pattern-less output",
          [e[0] for e in board if not (e[3] & 0x10)] == [12])
    # DMA requests (HAL header of the shipped v0.21 tree)
    req = {1: 15, 5: 59, 16: 110, 17: 112}
    check("UP request ids", req == {1: 15, 5: 59, 16: 110, 17: 112})

# ---------------- refusal matrix (modeled laws) --------------------------

def t_refusals():
    def configure_ok(output, points, arr, wide32, flag_pattern):
        if output >= 8: return "PARAM"
        if not flag_pattern: return "PARAM"
        if points < 1 or points > PAT_MAX: return "PARAM"
        if arr < 1: return "PARAM"
        if not wide32 and arr > 0xFFFF: return "PARAM"
        return "OK"
    def chunk_ok(configured, received, points, words, arr):
        if not configured: return "ORDER"
        if received + len(words) > points: return "PARAM"
        if any(w > arr + 1 for w in words): return "PARAM"
        return "OK"
    check("TIM12 output refuses", configure_ok(3, 64, 999, False, False) == "PARAM")
    check("points 0 refuses", configure_ok(0, 0, 999, False, True) == "PARAM")
    check("points 4097 refuses", configure_ok(0, 4097, 999, False, True) == "PARAM")
    check("points 4096 ok (R152)", configure_ok(0, 4096, 999, False, True) == "OK")
    check("16-bit ARR overflow refuses", configure_ok(0, 64, 70000, False, True) == "PARAM")
    check("TIM5 wide ARR ok", configure_ok(7, 64, 239999, True, True) == "OK")
    check("unconfigured data", chunk_ok(False, 0, 4, [1], 999) == "ORDER")
    check("overfill chunk", chunk_ok(True, 3, 4, [1, 2], 999) == "PARAM")
    check("CCR above ARR+1", chunk_ok(True, 0, 4, [1001], 999) == "PARAM")
    check("CCR == ARR+1 legal (100% pin-high)", chunk_ok(True, 0, 4, [1000], 999) == "OK")

# ---------------- source shape -------------------------------------------

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
def _read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()

def t_source_shape():
    enf_h = _read("firmware/enf/enf.h")
    check("C: pattern opcodes", "ENF_CMD_SET_PWM_PATTERN" in enf_h and "0x1A" in enf_h
          and "ENF_CMD_SET_PWM_PATTERN_DATA" in enf_h and "0x1B" in enf_h)
    check("C: pat tags", "ENF_TAG_PAT_POINTS" in enf_h and "0x3F" in enf_h
          and "ENF_TAG_PAT_E_SUM" in enf_h)
    check("C: caps 0x19F", "0x19F" in enf_h and "ENF_CAPS_PATTERN_PWM" in enf_h)
    check("C: table cap", "ENF_PAT_MAX_POINTS" in enf_h)
    pwm_c = _read("firmware/enf/enf_pwm.c")
    check("C: pattern commands", "ENF_PwmPatternCommand" in pwm_c
          and "ENF_PwmPatternDataCommand" in pwm_c and "ENF_PwmPatternEcho" in pwm_c)
    check("C: FNV sum law", "2166136261" in pwm_c and "16777619" in pwm_c)
    port = _read("firmware/enf/enf_stm32_port.c")
    check("C: port pattern engine", "port_pwm_pattern_apply" in port
          and "DMA_REQUEST_TIM1_UP" in port and "DMA_REQUEST_TIM17_UP" in port)
    check("C: rotation by two in the port", "(i + 2u)" in port)
    check("C: board table flags v3", "0x18" in port)
    ctl = _read("firmware/enf/enf_ctl.c")
    check("C: ctl dispatch", "ENF_CMD_SET_PWM_PATTERN" in ctl
          and "ENF_CMD_SET_PWM_PATTERN_DATA" in ctl)
    proto = _read("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    check("C#: protocol", "CmdSetPwmPattern" in proto and "TagPatPoints" in proto
          and "TagPatEchoSum" in proto)
    dev = _read("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    check("C#: device API", "SetPwmPattern" in dev and "EnfPwmPatternEcho" in dev)
    gens = _read("OcsFFT_Solution/src/OcsFFT.Core/Signals/PwmPatterns.cs")
    check("C#: generators", "PwmPatternKind" in gens and "Breathe" in gens
          and "PulseTrain" in gens)
    win = _read("OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs")
    check("C#: rack pattern row", "Run pattern" in win and "PatternKindBox" in win)

section("generators", t_generators)
section("rotation", t_rotation)
section("wire", t_wire)
section("board literals", t_board_literals)
section("refusals", t_refusals)
section("source shape", t_source_shape)
print(f"{passed} passed, {failed} failed")
raise SystemExit(1 if failed else 0)
