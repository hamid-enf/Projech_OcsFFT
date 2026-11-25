#!/usr/bin/env python3
"""R59 — the console-debt round, part 2 (the bench's remaining 4). Every
number proven BEFORE the code lands:

  A. the 30%-duty born-high square: the band law + the born-high marker
     read NINE complete cycles (10 rises: the marker owns sample 0), duty
     exactly 0.3 on every one — the old test's 8 was the cold-arm count
     of the pre-R37 raw-mid era.
  B. the 400-sample 1 kHz sine: cycle 0 (which starts at the band rise
     ~sample 2) has NO rise time — its 10% bracket predates the block
     (prevFalling = 0, and samples 0..2 sit at ~0, never <= low10) — the
     honest null; cycles 1 and 2 carry rise in [0.28, 0.31] ms, duty
     0.50, frequency 1000 Hz.
  C. the NaN-as-FIRST-in-span-bin verdict: the violation names 160 kHz,
     the worst margin is the FINITE worst (exactly 6.0 dB at 1 MHz — the
     QP line's flat 56 dB segment minus 50), never the frozen-bug NaN
     the old test enshrined.
  D. THE TRANSPORT ROOT, PROVEN: R55's allocation-free pump edit put the
     before-counts SIZING outside the liveness guard — during Open
     sessionChannelBytes is null and the sizing read threw an NRE on
     EVERY datagram (after the received-counter, before the matcher):
     the mock swallowed it, the responses never reached _pending, and
     every command timed out with "4 received, 0 garbage" — exactly his
     bench. The sim runs the Open chain both ways: the R55 shape times
     out with count=4; the guarded shape matches the PING.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math

checks = []
def check(name, ok, detail=""):
    checks.append((name, ok, detail))
    print(("  ok   " if ok else "  FAIL ") + name + ((" — " + detail) if detail else ""))

# ---- the DeepMeasure band-law engine (the R58-fixed shape) ------------
def deep_measure(x, fs):
    n = len(x)
    mn = min(x); mx = max(x)
    mid = 0.5 * (mn + mx); band = 0.05 * (mx - mn)
    vpp = mx - mn
    low10 = mn + 0.1 * vpp; high90 = mn + 0.9 * vpp
    rising, falling = [], []
    up_armed, down_armed = True, False
    if x[0] >= mid + band:
        rising.append(0); up_armed = False
    for i in range(1, n):
        s = x[i]
        if not up_armed:
            if s < mid: up_armed = True
        elif s >= mid + band:
            rising.append(i); up_armed = False
        if not down_armed:
            if s > mid: down_armed = True
        elif s <= mid - band:
            falling.append(i); down_armed = False
    cycles = []
    fc = 0; prev_falling = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        while fc < len(falling) and falling[fc] <= r:
            prev_falling = falling[fc]; fc += 1
        f = falling[fc] if fc < len(falling) and falling[fc] < rnext else -1
        cycles.append((r, rnext, f, prev_falling))
    return cycles, low10, high90

def rise_of(x, fs, cyc, low10, high90):
    """DeepMeasure's rise law on one cycle (None = the honest null)."""
    r, rnext, f, prev_falling = cyc
    n = len(x)
    iLow = -1
    for i in range(r, prev_falling - 1, -1):
        if x[i] <= low10: iLow = i; break
    forwardBound = f if f >= 0 else rnext
    iHigh = -1
    for i in range(r, min(forwardBound, n - 1) + 1):
        if x[i] >= high90: iHigh = i; break
    if iLow < 0 or iHigh < 0 or iLow + 1 > rnext or iHigh <= 0:
        return None
    tLow = iLow + (low10 - x[iLow]) / (x[iLow + 1] - x[iLow])
    tHigh = (iHigh - 1) + (high90 - x[iHigh - 1]) / (x[iHigh] - x[iHigh - 1])
    if tHigh <= tLow:
        return None
    return (tHigh - tLow) / fs

# ---------------------------------------------------------------- A
duty3 = [1.0 if (i % 10) < 3 else 0.0 for i in range(100)]
cycles, low10, high90 = deep_measure(duty3, 1000.0)
duties = [(c[2] - c[0]) / 10.0 for c in cycles if c[2] >= 0]
check("A the 30% born-high square: NINE complete cycles, duty exactly 0.3",
      len(cycles) == 9 and all(abs(d - 0.3) < 1e-12 for d in duties),
      "cycles=%d duties=%s" % (len(cycles), sorted(set(round(d, 6) for d in duties))))

# ---------------------------------------------------------------- B
sine = [math.sin(2.0 * math.pi * i / 100.0) for i in range(400)]
cycles, low10, high90 = deep_measure(sine, 100000.0)
check("B the sine fixture: 3 cycles (the band rise at sample 2 owns the first)",
      len(cycles) == 3 and cycles[0][0] == 2,
      "starts=%s" % [c[0] for c in cycles])
r0 = rise_of(sine, 100000.0, cycles[0], low10, high90)
check("B cycle 0's rise is the honest NULL (its 10% bracket predates the block)",
      r0 is None, "rise=%r" % r0)
ok_b = True
det = []
for idx in (1, 2):
    r, rnext, f, _ = cycles[idx]
    freq = 100000.0 / (rnext - r)
    duty = (f - r) / float(rnext - r)
    rise = rise_of(sine, 100000.0, cycles[idx], low10, high90)
    det.append("c%d: f=%.1f duty=%.3f rise=%s" % (idx, freq, duty,
              ("%.4f ms" % (rise * 1e3)) if rise else "None"))
    if not (990.0 <= freq <= 1010.0 and abs(duty - 0.5) <= 0.02
            and rise is not None and 0.00028 <= rise <= 0.00031):
        ok_b = False
check("B cycles 1-2: 1000 Hz, duty 0.50, rise in [0.28, 0.31] ms", ok_b, "; ".join(det))

# ---------------------------------------------------------------- C
QP = [(0.15, 66.0), (0.5, 56.0), (5.0, 56.0), (30.0, 60.0)]
def value_at_mhz(points, mhz):
    if mhz < points[0][0] or mhz > points[-1][0]:
        return None
    for k in range(len(points) - 1):
        f0, v0 = points[k]; f1, v1 = points[k + 1]
        if f0 <= mhz <= f1:
            if f1 == f0: return v0
            t = math.log10(mhz / f0) / math.log10(f1 / f0)
            return v0 + (v1 - v0) * t
    return None

def evaluate_fixed(frequencies, db):
    """the R58 law: the NaN never poisons the margin race."""
    verdict = None; non_finite = False
    for i in range(len(frequencies)):
        limit = value_at_mhz(QP, frequencies[i] / 1e6)
        if limit is None: continue
        v = db[i]
        if not (v >= -1e30 and v <= 1e30):
            non_finite = True
            if verdict is None:
                verdict = {'worst': float('nan'), 'worstf': frequencies[i]}
            verdict.setdefault('first', frequencies[i])
            continue
        margin = limit - v
        if verdict is None or verdict['worst'] != verdict['worst']:
            if verdict is None: verdict = {}
            verdict['worst'] = margin; verdict['worstf'] = frequencies[i]
        elif margin < verdict['worst']:
            verdict['worst'] = margin; verdict['worstf'] = frequencies[i]
        if margin < 0 and 'first' not in verdict:
            verdict['first'] = frequencies[i]
    if verdict is not None:
        verdict['pass'] = verdict['worst'] >= 0 and not non_finite
    return verdict

passF = [160000, 1000000, 10000000]
vFirst = evaluate_fixed(passF, [float('nan'), 50.0, 45.0])
check("C the NaN-first verdict: FAIL, the violation at 160 kHz, the worst = the FINITE worst (6.0 dB at 1 MHz)",
      vFirst is not None and not vFirst['pass']
      and vFirst.get('first') == 160000
      and abs(vFirst['worst'] - 6.0) < 1e-9 and vFirst['worstf'] == 1000000,
      "pass=%s first=%s worst=%.4f @ %s" % (vFirst['pass'], vFirst.get('first'), vFirst['worst'], vFirst['worstf']))

# ---------------------------------------------------------------- D
# the Open chain, both shapes. The mock is R58's synchronous one; the
# device's OnDatagram is the R55 pump code — the sizing is the variable.
def crc16(data, off, count):
    crc = 0xFFFF
    for i in range(off, off + count):
        crc ^= data[i]
        for _ in range(8):
            crc = (crc >> 1) ^ (0xA001 if (crc & 1) else 0)
    return crc & 0xFFFF

PROTO_VER = 1
def build_frame(cmd, seq, payload):
    f = bytearray(8 + len(payload) + 2)
    f[0:3] = b'ENF'; f[3] = PROTO_VER; f[4] = cmd; f[5] = seq
    f[6] = len(payload) & 0xFF; f[7] = (len(payload) >> 8) & 0xFF
    f[8:8 + len(payload)] = payload
    c = crc16(f, 3, 5 + len(payload))
    f[8 + len(payload)] = c & 0xFF; f[9 + len(payload)] = (c >> 8) & 0xFF
    return bytes(f)

def try_decode_frame(fr):
    if len(fr) < 10 or fr[0:3] != b'ENF' or fr[3] != PROTO_VER: return None
    cmd, seq = fr[4], fr[5]
    ln = fr[6] | (fr[7] << 8)
    if 10 + ln != len(fr): return None
    c = crc16(fr, 3, 5 + ln)
    if c != (fr[8 + ln] | (fr[9 + ln] << 8)): return None
    return cmd, seq, bytes(fr[8:8 + ln])

def stream_header(sid, flags, dseq):
    h = bytearray(12)
    h[0:4] = b'ENFS'; h[4] = PROTO_VER; h[5] = sid
    h[6] = flags & 0xFF; h[7] = (flags >> 8) & 0xFF
    h[8] = dseq & 0xFF; h[9] = (dseq >> 8) & 0xFF
    h[10] = (dseq >> 16) & 0xFF; h[11] = (dseq >> 24) & 0xFF
    return bytes(h)

def chunk(cid, data):
    return bytes([cid, len(data) & 0xFF, (len(data) >> 8) & 0xFF]) + data

def feed_ctl(dgram):
    ln = len(dgram)
    if ln < 12 or dgram[0:4] != b'ENFS' or dgram[4] != PROTO_VER: return None
    off = 12; out = []
    while off < ln:
        if off + 3 > ln: return None
        ch = dgram[off]; clen = dgram[off + 1] | (dgram[off + 2] << 8); off += 3
        if off + clen > ln: return None
        if ch == 0xFD and clen >= 3:
            out.append((dgram[off], dgram[off + 1]))
        elif ch in (0xFE, 0xFF) or ch <= 0xFB:
            pass
        else:
            return None
        off += clen
    return out

class Sim:
    """the device's Open, with the R55 or the R59 OnDatagram shape."""
    def __init__(self, guarded):
        self.guarded = guarded
        self.received = 0
        self.pending = []
        self.before = None          # _beforeCounts
        self.session_bytes = None   # null until a session starts
        self.state = 'opening'
        self.seq = 0x21
        self.dseq = 0

    def board_respond(self, cmd, seq, body):
        dgram = stream_header(0, 0, self.dseq) + chunk(0xFD, bytes([cmd | 0x80, seq, 0]) + body)
        self.dseq += 1
        # the R58 synchronous mock: the handler runs inline, exceptions swallowed
        try:
            self.on_datagram(dgram)
        except Exception:
            pass

    def on_datagram(self, dgram):
        self.received += 1
        session_bytes = self.session_bytes
        live = self.state == 'streaming' and session_bytes is not None
        if self.guarded:
            # R59: the sizing rides the liveness guard
            before = None
            if live:
                if self.before is None or len(self.before) != len(session_bytes):
                    self.before = [0] * len(session_bytes)
                before = self.before
        else:
            # R55: the sizing sits OUTSIDE the guard — session_bytes is
            # None during Open and len(None) raises (the C# NRE)
            if self.before is None or len(self.before) != len(session_bytes):
                self.before = [0] * len(session_bytes)
            before = self.before
        ctl = feed_ctl(dgram)
        if ctl:
            self.pending.extend(ctl)

    def write(self, frame):
        dec = try_decode_frame(frame)
        assert dec is not None
        cmd, seq, payload = dec
        if cmd == 0x12:
            self.board_respond(cmd, seq, bytes(12))
        elif cmd == 0x15:
            self.board_respond(cmd, seq, bytes([0x06, len(payload)]) + payload)
        elif cmd == 0x01:
            self.board_respond(cmd, seq, (123456).to_bytes(4, 'little') + b'enf-hw 0.1.0-p1f')

    def send(self, cmd, payload, timeout_ms, tries):
        s = self.seq; self.seq += 1
        for _ in range(tries):
            self.write(build_frame(cmd, s, payload))
            # the wait scans _pending (synchronous delivery: the response
            # is already there unless OnDatagram threw)
            for i, (c, q) in enumerate(self.pending):
                if c == (cmd | 0x80) and q == s:
                    del self.pending[i]
                    return (c, q)
        raise TimeoutException("0x%02x (seq %d): no response after %d tries. Wire: %d received"
                               % (cmd, s, tries, self.received))

class TimeoutException(Exception):
    pass

def run_open(guarded):
    sim = Sim(guarded)
    try:
        sim.send(0x12, b'', 150, 1)       # STOP (blind, swallowed on timeout)
    except TimeoutException:
        pass
    try:
        sim.send(0x15, bytes([192, 168, 137, 1, 0xC3, 0x50]), 150, 1)   # SET_NET
    except TimeoutException:
        pass
    try:
        sim.send(0x01, b'', 500, 2)       # PING
        return ('open', sim.received)
    except TimeoutException as e:
        return ('timeout: ' + str(e), sim.received)

r55, n55 = run_open(False)
r59, n59 = run_open(True)
check("D the R55 shape: PING times out with 4 received, 0 matched (his bench's exact numbers)",
      r55.startswith('timeout') and '4 received' in r55 and n55 == 4, r55)
check("D the R59 shape (the sizing inside the guard): PING matches, Open completes",
      r59 == 'open' and n59 == 3, "%s (received=%d)" % (r59, n59))

# ----------------------------------------------------------------
print()
fails = [c for c in checks if not c[1]]
print("the console-debt-2 ledger: %d laws, %d hold" % (len(checks), len(checks) - len(fails)))
for name, _ok, det in fails:
    print("  FAILED: " + name + " — " + det)
if not fails:
    print("RESULT: PASS")
else:
    print("RESULT: FAIL")
    raise SystemExit(1)
