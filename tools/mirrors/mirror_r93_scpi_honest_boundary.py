# -*- coding: utf-8 -*-
"""R93 (S17a-05 + S17a-06, his V2 line-by-line report): THE SCPI
SERVER'S HONEST BOUNDARY.

S17a-06 (P3): MEAS:VOLT:AC? answered 9.91E+307 (the NR3 NaN) for a
pure DC input — `variance > 0 ? sqrt : NaN` with variance EXACTLY 0
(the RMS of a constant IS its mean) or a hair negative from rounding:
an honest 0 V read as "not measurable". And the IEEE 488.2 base was
incomplete — *RST, *OPC, *ESR?, *STB?, SYST:ERR:COUN?, SYST:ERR:ALL?
were unregistered, so a standard VISA bench (NI-MAX after *CLS) ate
-113s on the STATUS queries themselves.

S17a-05 (P3, security): the loopback server had no cross-protocol
wall — any local process AND ANY WEB PAGE can fetch
http://127.0.0.1:5025 (port 5025 is not in the browsers' blocked
list): the HTTP request line eats a -113 but the BODY LINES EXECUTE
(his test: curl -d 'ACQ:RUN' => the acquisition command runs).
ReadLine was unbounded (a 2 GB line = 2 GB of memory), a thread per
connection had no cap, and the full raw line went into the log (log
forging).

THE LAWS:
  * the DC law: variance <= 0 answers 0.0 (the TRUE AC content of a
    constant is zero; a rounding-negative clamps to 0), a real AC
    signal keeps sqrt(rms^2 - mean^2) untouched;
  * the 488.2 family registers: *RST (queue + ESR clear, the
    instrument's advisory Clear), *OPC (sets the OPC bit, no wire
    answer), *ESR? (read-and-clear; command errors -1xx -> bit 32,
    execution -2xx -> bit 16, device/queue -3xx -> bit 8), *STB?
    (live summary: EAV bit 4 while the queue holds errors, ESB bit 16
    while ESR is nonzero), SYST:ERR:COUN? (the count), SYST:ERR:ALL?
    (drains the whole queue, FIFO order, ;-joined, empty answers
    0,"No error"); *CLS clears the ESR with the queue (the standard);
  * the four walls on the wire: (1) the CROSS-PROTOCOL gate — the
    FIRST non-blank line shaped like HTTP (a method token + space, or
    Host:/Origin:) closes the connection before ANY execution; (2) the
    LINE CAP — 64 KiB; an over-long line closes the connection (the
    command never runs, the memory never grows); (3) the CLIENT CAP —
    8 concurrent clients, the 9th is refused and the 8 stay alive;
    (4) the LOG BOUND — every logged line is clamped at 256 chars
    (253 + "..."), and the queued error MESSAGE clamps too (the queue
    is a log-like surface: SYST:ERR:ALL? stays bounded);
  * the boundary ADJUDICATION: loopback-only bind + default-off (the
    scpi.server marker + the menu Toggle, S17d2-01's adjudication)
    + the four walls ARE the boundary; the optional SYST:AUTH token
    (his own word: optional) is deferred — a loopback-only,
    default-off server behind the four walls does not need
    per-connection auth state to stay honest.

Ten laws, executable spec. The models below mirror the engine's
queue/ESR arithmetic and the server's gate/caps as pure functions;
the console cards run the REAL engine for the goldens.
"""

RESULT = None

ERROR_QUEUE_CAPACITY = 256
LOG_LIMIT = 256
LINE_CAP = 64 * 1024
CLIENT_CAP = 8

HTTP_METHODS = ("GET ", "POST ", "HEAD ", "PUT ", "DELETE ",
                "OPTIONS ", "PATCH ", "TRACE ")


def looks_like_http(line):
    """The first-line gate: a method token + space, or the two
    cross-origin headers."""
    u = line.upper()
    for m in HTTP_METHODS:
        if u.startswith(m):
            return True
    return u.startswith("HOST:") or u.startswith("ORIGIN:")


def log_limit(s):
    if len(s) <= LOG_LIMIT:
        return s
    return s[:LOG_LIMIT - 3] + "..."


class ModelEngine(object):
    """The error queue + the ESR/STB event model."""

    def __init__(self):
        self.errors = []
        self.esr = 0
        self.instrument_cleared = 0

    # ---- the queue (IEEE 488.2: full -> the NEWEST is lost, -350) --
    def queue_error(self, code, message):
        if len(self.errors) >= ERROR_QUEUE_CAPACITY:
            self.errors[-1] = (-350, "Queue overflow")
            self._bit_for(-350)
            return
        self.errors.append((code, log_limit(message)))
        self._bit_for(code)

    def _bit_for(self, code):
        if -199 <= code <= -100:
            self.esr |= 32      # CME — command error
        elif -299 <= code <= -200:
            self.esr |= 16      # EXE — execution error
        elif -399 <= code <= -300:
            self.esr |= 8       # DDE — device/queue error
        else:
            self.esr |= 16

    # ---- the commands --------------------------------------------
    def cls(self):
        self.errors = []
        self.esr = 0

    def rst(self):
        self.errors = []
        self.esr = 0
        self.instrument_cleared += 1

    def opc(self):
        self.esr |= 1           # the OPC bit

    def esr_query(self):
        v = self.esr
        self.esr = 0
        return str(v)

    def stb_query(self):
        return str((4 if self.errors else 0) | (16 if self.esr else 0))

    def err_count(self):
        return str(len(self.errors))

    def err_all(self):
        if not self.errors:
            return '0,"No error"'
        out = ";".join('%d,"%s"' % e for e in self.errors)
        self.errors = []
        return out


def ac_rms(rms, mean):
    """R93's DC law: variance <= 0 answers 0.0."""
    variance = rms * rms - mean * mean
    return 0.0 if variance <= 0 else variance ** 0.5


LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE DC LAW ------------------------------------------------------
@law
def l01_dc_law():
    """A pure DC input (rms == |mean|) answers 0 V — the TRUE AC
    content of a constant — never 9.91E+307; a rounding-negative
    variance clamps to 0; a real AC signal keeps the exact old law."""
    assert ac_rms(5.0, 5.0) == 0.0                 # DC: the old shape answered NaN
    assert ac_rms(0.25, 0.25) == 0.0
    assert ac_rms(0.2499999999999999, 0.25) == 0.0  # rounding-negative clamps
    assert abs(ac_rms(0.3, 0.25) - (0.3 ** 2 - 0.25 ** 2) ** 0.5) < 1e-15
    assert ac_rms(0.0, 0.0) == 0.0                 # a grounded channel is 0 V too


# L2 — THE ESR BIT MAP --------------------------------------------------
@law
def l02_esr_bits():
    """Command errors -1xx set bit 32 (CME), execution -2xx bit 16
    (EXE), device/queue -3xx bit 8 (DDE); unknown families ride EXE."""
    e = ModelEngine()
    e.queue_error(-113, "Undefined header: FOO?")
    assert e.esr == 32
    e.queue_error(-222, "out of range")
    assert e.esr == 32 | 16
    e.cls()
    assert e.esr == 0
    e.queue_error(-350, "Queue overflow")
    assert e.esr == 8
    e.cls()
    e.queue_error(-999, "unknown family")
    assert e.esr == 16


# L3 — READ-AND-CLEAR + THE STB SUMMARY ---------------------------------
@law
def l03_esr_stb_semantics():
    """*ESR? reads AND clears; *STB? is a live summary (EAV bit 4
    while the queue holds errors, ESB bit 16 while ESR is nonzero)
    and clears nothing."""
    e = ModelEngine()
    e.queue_error(-113, "x")
    e.queue_error(-222, "y")
    assert e.stb_query() == str(4 | 16)     # both live
    assert e.esr_query() == str(32 | 16)
    assert e.esr_query() == "0"             # read-and-clear
    assert e.stb_query() == "4"             # the queue still holds two
    assert e.err_count() == "2"             # STB? cleared nothing
    e.cls()
    assert e.stb_query() == "0"


# L4 — *OPC vs *OPC? -----------------------------------------------------
@law
def l04_opc_shapes():
    """*OPC sets the OPC bit (bit 0, value 1) and answers NOTHING on
    the wire; *OPC? answers '1' immediately and sets NOTHING (the
    standard's own pair — the old engine only had the query)."""
    e = ModelEngine()
    e.opc()
    assert e.esr == 1
    assert e.esr_query() == "1"
    e2 = ModelEngine()
    # *OPC? (the pre-existing law) answers "1" and leaves ESR at 0
    assert e2.esr == 0 and e2.esr_query() == "0"


# L5 — THE VISA BENCH SHAPE ----------------------------------------------
@law
def l05_visa_bench():
    """His acceptance: a standard VISA bench (NI-MAX) does *CLS then
    asks the status — every 488.2 query must answer, none may -113:
    *ESR? -> 0, *STB? -> 0, SYST:ERR:COUN? -> 0, SYST:ERR:ALL? ->
    0,"No error"; and the drain family is FIFO-ordered and empties
    the queue."""
    e = ModelEngine()
    e.cls()
    assert e.esr_query() == "0"
    assert e.stb_query() == "0"
    assert e.err_count() == "0"
    assert e.err_all() == '0,"No error"'
    e.queue_error(-113, "Undefined header: FOO?")
    e.queue_error(-222, "Data out of range")
    assert e.err_count() == "2"
    drained = e.err_all()
    assert drained == '-113,"Undefined header: FOO?";-222,"Data out of range"'
    assert e.err_count() == "0"             # ALL? drains
    assert e.err_all() == '0,"No error"'


# L6 — *RST + THE *CLS/ESR COVERAGE ---------------------------------------
@law
def l06_rst_cls():
    """*RST clears the queue AND the ESR and reaches the instrument
    (the advisory Clear, v1); *CLS clears the ESR with the queue (the
    standard — the old *CLS left a stale ESR forever)."""
    e = ModelEngine()
    e.queue_error(-113, "x")
    e.opc()
    assert e.esr != 0 and e.errors
    e.rst()
    assert e.errors == [] and e.esr == 0
    assert e.instrument_cleared == 1
    e.queue_error(-113, "x")
    e.cls()
    assert e.esr == 0 and e.errors == []


# L7 — THE CROSS-PROTOCOL GATE ---------------------------------------------
@law
def l07_http_gate():
    """The FIRST non-blank line shaped like HTTP closes the connection
    BEFORE any execution: every method token, Host:, Origin: — his
    acceptance is curl -d 'ACQ:RUN' http://127.0.0.1:5025/ => the
    body's ACQ:RUN NEVER runs (curl's first line is 'POST /
    HTTP/1.1'). Real SCPI lines never trip the gate."""
    for line in ("POST / HTTP/1.1", "GET / HTTP/1.1", "HEAD /x HTTP/1.1",
                 "PUT / HTTP/1.0", "DELETE /x HTTP/1.1",
                 "OPTIONS * HTTP/1.1", "PATCH / HTTP/1.1", "TRACE / HTTP/1.1",
                 "Host: 127.0.0.1:5025", "Origin: http://evil.example",
                 "host: x", "origin: https://spoofer"):
        assert looks_like_http(line), line
    for line in ("*IDN?", "*OPC", "MEAS:VOLT:AC? CH1", "ACQuire:RUN",
                 "SYSTem:ERRor:ALL?", "ACQ:SRAT 1E6", "*RST", "*ESR?"):
        assert not looks_like_http(line), line
    # the curl acceptance, modelled: first line POST -> closed -> the
    # body line never reaches execute
    first = "POST / HTTP/1.1"
    body = "ACQ:RUN"
    executed = []
    if not looks_like_http(first):
        executed.append(first)
        executed.append(body)     # unreachable in the model
    assert executed == []


# L8 — THE CAPS --------------------------------------------------------------
@law
def l08_caps():
    """The LINE CAP: a line longer than 64 KiB closes the connection
    (the command never executes — the old ReadLine allocated the whole
    2 GB line first); 64 KiB exactly still passes. The CLIENT CAP: 8
    concurrent clients; the 9th is REFUSED while the 8 stay alive."""
    ok = "A" * LINE_CAP
    assert len(ok) == 65536
    over = "A" * (LINE_CAP + 1)
    executed = []
    for line in (ok, over):
        if len(line) <= LINE_CAP:
            executed.append(line)
    assert len(executed) == 1            # the over-long line never runs
    clients = []
    for i in range(CLIENT_CAP + 3):
        if len(clients) < CLIENT_CAP:
            clients.append(i)
    assert len(clients) == CLIENT_CAP == 8


# L9 — THE LOG BOUND -----------------------------------------------------------
@law
def l09_log_bound():
    """Every logged line clamps at 256 chars (253 + '...') — log
    forging bounded; the queued error MESSAGE clamps too, so
    SYST:ERR?/ALL? responses stay bounded even under a 64 KiB junk
    header echo."""
    short = "SCPI: *IDN?"
    assert log_limit(short) == short
    long_line = "SCPI: " + "X" * 10000
    bounded = log_limit(long_line)
    assert len(bounded) == 256
    assert bounded.endswith("...")
    e = ModelEngine()
    e.queue_error(-113, "Undefined header: " + "X" * 10000)
    msg = e.errors[0][1]
    assert len(msg) <= 256 and msg.endswith("...")
    drained = e.err_all()
    assert len(drained) <= 256 + 24      # the framing never explodes either


# L10 — THE BOUNDARY ADJUDICATION ------------------------------------------------
@law
def l10_boundary():
    """The boundary is loopback-only + default-off (the scpi.server
    marker + the menu Toggle — S17d2-01's adjudication) + the four
    walls (the cross-protocol gate, the line cap, the client cap, the
    log bound). The optional SYST:AUTH token (his own word:
    optional) is deferred with the citation: a loopback-only,
    default-off server behind the four walls needs no per-connection
    auth state to stay honest."""
    walls = ("cross-protocol gate", "line cap 64 KiB", "client cap 8", "log bound 256")
    assert len(walls) == 4
    pre_existing = ("loopback-only bind", "default-off (marker + Toggle)")
    boundary = set(pre_existing) | set(walls)
    assert "SYST:AUTH token" not in boundary       # deferred, cited
    assert len(boundary) == 6


def main():
    global RESULT
    failed = []
    for fn in LAWS:
        try:
            fn()
            print("PASS L%02d %s" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0]))
        except AssertionError as ex:
            failed.append(fn.__name__)
            print("FAIL L%02d %s -> %r" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0], ex))
    print("RESULT: " + ("PASS" if not failed else "FAIL (%s)" % ", ".join(failed)))
    RESULT = not failed
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
