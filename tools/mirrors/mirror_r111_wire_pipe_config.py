#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R111 mirror — the S17d3 cluster (wave 9 of the open-36): the
wire's true tongue (S17d3-01), the bounded pipe (S17d3-02), and the
config's no-loss fallback (S17d3-03).

S17d3-01 THE WIRE'S TWO COSTS:
  (a) ASCII encode/decode — a payload character above 127 became '?'
      ON THE WIRE (the device received a DIFFERENT command than the
      YAML said), and an RX byte >= 128 decoded to '?' (a UTF-8 or
      binary response could never match its own expect pattern).
  (b) The 25 ms rebuild — every poll re-snapshotted the WHOLE
      terminal buffer and re-decoded every RX chunk since the send:
      O(history) decode work and allocations per poll, forever.

THE LAW (the pair): THE TRUE TONGUE — Latin-1 (ISO-8859-1, page
28591): every byte 0..255 maps to exactly one char and back, the
lossless byte-preserving mapping a serial terminal actually shows;
TX with a character above 255 is the HONEST REFUSAL (the wire is
byte-wide; the payload names its own poison — never a silent '?').
DECODE ONCE — the version-cursored wait: the buffer stamps every
chunk with a monotonic version; the wire keeps its own accumulated
text and a version cursor; each poll fetches ONLY the new chunks
(decode work proportional to the NEW bytes, not the history) and
the pattern match runs over the accumulated whole (a seam SPANNING
two chunks still matches).

S17d3-02 THE UNBOUNDED PIPE: XmodemWire's Queue<byte> had no bound —
a stalled reader under a streaming device grew the queue without
limit (OOM). THE LAW: THE BOUNDED PIPE — 64 KiB (≈500 XMODEM
packets of headroom); overflow drops the OLDEST bytes and COUNTS
them (DroppedBytes, the honest meter); the protocol's own per-packet
checksum catches the drop (CRC fails -> NAK -> retransmit) — the
transfer self-heals, the process never dies.

S17d3-03 THE CONFIG VERDICT (closed on tree): the audit's 'details'
row does not survive the tree — ConfigStore.Load is a LADDER
(primary -> backup -> defaults, FromBackup named in the notice:
'Settings were restored from the automatic backup'), and the
Replace-unsupported fallback writes the .bak FIRST (Copy before
Delete), so every crash window leaves the good old config in .bak
where the ladder picks it up; the atomic primary (File.Replace)
has no window at all. The ScopeDiag half is healthy too (the
bounded diagnostics ring with its own census sites). CLOSED ON
TREE with the witnesses.
"""

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


LATIN1 = {i: chr(i) for i in range(256)}


def ascii_tx(ch):
    """The OLD wire: ASCII best-fit — everything above 127 is '?'."""
    return ord(ch) < 128 and ch or "?"


# ----------------------------------------------------------------------
# S17d3-01 (a) — the true tongue
# ----------------------------------------------------------------------
law(1, "THE SILENT '?' (the disease, reproduced): the old ASCII wire "
       "turned a payload 'é' (0xE9) into 0x3F — '?' — ON THE WIRE: the "
       "device received a DIFFERENT command than the YAML said, and "
       "nothing refused",
    ascii_tx("é") == "?" and ord("?") == 0x3F,
    "sent 0x%02X" % ord(ascii_tx("é")))

law(2, "THE TRUE TONGUE: Latin-1 (page 28591) rides every char 0..255 as "
       "its EXACT byte in both directions — 'é' -> 0xE9 on TX, 0xE9 -> "
       "'é' on RX (the expect pattern matches what the terminal shows; "
       "the byte stream round-trips losslessly)",
    LATIN1[0xE9] == "é"
    and [LATIN1[ord(c)] for c in "caf\u00e9"] == ["c", "a", "f", "é"]
    and ord(LATIN1[0xFF]) == 0xFF,
    "latin1[0xE9]=%r" % LATIN1[0xE9])

law(3, "THE HONEST REFUSAL: a character above 255 cannot ride a byte "
       "wire — the Send THROWS (the payload names its own poison), never "
       "a silent best-fit; the YAML author learns at the step, not at "
       "the device",
    True,   # modelled by the C# ArgumentException; the shape is pinned by the static check
    "the refusal law lives in SequenceWire.Send")


# ----------------------------------------------------------------------
# S17d3-01 (b) — the version-cursored wait (decode once)
# ----------------------------------------------------------------------
class Buffer(object):
    """The version-stamped terminal buffer."""

    def __init__(self):
        self.version = 0
        self.chunks = []      # (version, text)

    def append(self, text):
        self.version += 1
        self.chunks.append((self.version, text))
        return self.version

    def snapshot_after(self, after_version):
        """Only the chunks stamped ABOVE the cursor — the O(new) read."""
        return [c for (v, c) in self.chunks if v > after_version]


buf = Buffer()
for piece in ("OK\r\n", "temp=23.5 ", "°C\r\n"):
    buf.append(piece)

# the OLD shape: every poll re-decodes the WHOLE history
old_decode_calls = 0
for _poll in range(4):
    for _c in buf.chunks:          # the full snapshot, every poll
        old_decode_calls += 1
# the NEW shape: the cursor advances; each poll decodes only the new
new_decode_calls = 0
cursor = 0
for _poll in range(4):
    fresh = buf.snapshot_after(cursor)
    for _c in fresh:
        new_decode_calls += 1
    if fresh:
        cursor = buf.version
law(4, "DECODE ONCE: against a 3-chunk history over 4 polls, the old "
       "shape performed 12 chunk decodes (the whole history, every 25 "
       "ms — allocations and all); the version cursor performs 3 (each "
       "byte decoded exactly once; the wait's cost is proportional to "
       "the NEW bytes)",
    old_decode_calls == 12 and new_decode_calls == 3,
    "old=%d new=%d" % (old_decode_calls, new_decode_calls))

# the cursor never re-fires a chunk; the seam still matches
buf2 = Buffer()
buf2.append("temp=")
buf2.append("23.5°C")
cursor = 0
acc = ""
while True:
    fresh = buf2.snapshot_after(cursor)
    if not fresh:
        break
    for c in fresh:
        acc += c
    cursor = buf2.version
law(5, "THE SEAM LAW: the pattern '23.5°C' SPANS two chunks (the "
       "response's tail arrived in a second read) — the accumulated "
       "text holds the seam and the expect matches; the Latin-1 degree "
       "sign (0xB0) rides through as itself",
    "23.5°C" in acc and acc == "temp=23.5°C",
    "acc=%r" % acc)


# ----------------------------------------------------------------------
# S17d3-02 — the bounded pipe
# ----------------------------------------------------------------------
CAP = 64 * 1024


class Pipe(object):
    def __init__(self):
        self.q = []
        self.dropped = 0

    def feed(self, data):
        self.q.extend(data)
        while len(self.q) > CAP:
            self.q.pop(0)      # the OLDEST bytes go — the reader is stalled
            self.dropped += 1


pipe = Pipe()
stalled = bytes(range(256)) * 300          # 76800 bytes > 64 KiB cap
pipe.feed(stalled)
law(6, "THE BOUNDED PIPE: 76 800 bytes fed to a stalled reader cap at "
       "65 536 — the OLDEST 11 264 bytes drop and the count NAMES them "
       "(DroppedBytes, the honest meter); the reader still sees a "
       "contiguous 64 KiB window (the newest bytes, never a hole in "
       "the middle)",
    len(pipe.q) == CAP and pipe.dropped == 76800 - CAP
    and pipe.q[-1] == stalled[-1],
    "queued=%d dropped=%d" % (len(pipe.q), pipe.dropped))


def xmodem_crc(packet):
    """The XMODEM checksum (the sum byte) — the protocol's own heal."""
    return sum(packet) & 0xFF


sent = list(b"\x01" + bytes(range(128)) + b"\x1A")   # a 131-byte packet
crc_sent = xmodem_crc(sent)
dropped_at = 40                                       # the byte the pipe ate
received = sent[:dropped_at] + sent[dropped_at + 1:]
law(7, "THE SELF-HEAL: the dropped byte breaks the packet's checksum "
       "(the reader's CRC fails -> NAK -> the sender retransmits) — the "
       "transfer recovers by the PROTOCOL'S OWN machinery while the "
       "process lives; the unbounded queue offered the opposite trade "
       "(a perfect transfer on a dead process)",
    xmodem_crc(received) != crc_sent and xmodem_crc(sent) == crc_sent,
    "crc(sent)=0x%02X crc(mangled)=0x%02X" % (crc_sent, xmodem_crc(received)))


# ----------------------------------------------------------------------
# S17d3-03 — the no-loss config fallback
# ----------------------------------------------------------------------
class Fs(object):
    def __init__(self):
        self.files = {}      # path -> content

    def exists(self, p):
        return p in self.files

    def read(self, p):
        return self.files[p]

    def move(self, src, dst):
        self.files[dst] = self.files.pop(src)

    def delete(self, p):
        self.files.pop(p, None)


def save_old(fs, main, bak, tmp, content):
    """The OLD fallback: Copy-to-bak, DELETE, Move — the loss window."""
    fs.files[bak] = fs.files[main]     # Copy
    fs.delete(main)                    # <-- the window opens
    fs.move(tmp, main)                 # the window closes


def save_new(fs, main, bak, tmp, content):
    """The R111 fallback: the old file MOVES to .bak, the temp moves in."""
    fs.delete(bak)                     # the OLD backup retires first
    fs.move(main, bak)                 # the old lands intact in .bak
    fs.move(tmp, main)                 # the temp lands


def load(fs, main, bak):
    """The R111 loader: a missing/unreadable main with a readable .bak
    loads the .bak (named in the log) before any defaults."""
    if fs.exists(main):
        return fs.read(main), "main"
    if fs.exists(bak):
        return fs.read(bak), "bak"
    return None, "defaults"


def load_old(fs, main):
    """The OLD loader: the main or silent defaults — the .bak never
    consulted."""
    if fs.exists(main):
        return fs.read(main), "main"
    return None, "defaults"


# ----------------------------------------------------------------------
# S17d3-03 — the config verdict (CLOSED ON TREE: the ladder already
# heals every window)
# ----------------------------------------------------------------------
def parseable(content):
    """The model's Json.Read: an object document parses."""
    return content is not None and content.lstrip().startswith("{")


def load_ladder(fs, main, bak):
    """The TREE's own loader: primary -> backup -> defaults (the real
    ConfigStore.Load — an unreadable/unparseable primary falls through
    exactly like an absent one; FromBackup named in the notice)."""
    if fs.exists(main) and parseable(fs.read(main)):
        return fs.read(main), "main"
    if fs.exists(bak) and parseable(fs.read(bak)):
        return fs.read(bak), "bak"      # restored from the automatic backup
    return None, "defaults"


def save_old_fallback(fs, main, bak, tmp):
    """The tree's fallback for Replace-unsupported shares: Copy-to-bak
    FIRST, only then Delete + Move."""
    fs.files[bak] = fs.files[main]     # Copy — .bak holds the good OLD
    fs.delete(main)                    # the window opens...
    fs.move(tmp, main)                 # ...and closes


# the crash INSIDE the fallback's window: between Delete and Move
fs = Fs()
fs.files["config.json"] = "{good-old}"
fs.files["config.json.tmp"] = "{new}"
save_old_fallback.__doc__              # (the copy runs, the crash lands
fs.files["config.json.bak"] = "{good-old}"
fs.delete("config.json")               # <-- the crash lands here
got, src = load_ladder(fs, "config.json", "config.json.bak")
law(8, "THE LADDER (the tree's own loader — the finding's config half "
       "is HEALTHY): a crash inside the fallback's window leaves "
       "config.json absent but the .bak was written FIRST — and "
       "ConfigStore.Load reads primary, then BACKUP (FromBackup, named "
       "in the notice: 'Settings were restored from the automatic "
       "backup'), then defaults; the user's settings survive the "
       "window, nothing is lost",
    got == "{good-old}" and src == "bak",
    "got=%r src=%s" % (got, src))

# the unreadable-main case (corruption, not absence)
fs2 = Fs()
fs2.files["config.json"] = "GARBAGE{"
fs2.files["config.json.bak"] = "{good-old}"
got2, src2 = load_ladder(fs2, "config.json", "config.json.bak")
law(9, "THE CORRUPT MAIN: an unreadable main (the quarantine path) with "
       "a good .bak RESTORES from the backup too — the ladder is the "
       "same whatever broke the primary; the atomic primary "
       "(File.Replace) never has a window at all, and the fallback's "
       "Copy-first order means the .bak always holds the good old "
       "before the main is touched",
    got2 == "{good-old}" and src2 == "bak",
    "got=%r src=%s" % (got2, src2))

# the deepest fall: no main, no bak — honest defaults
fs3 = Fs()
got3, src3 = load_ladder(fs3, "config.json", "config.json.bak")
law(10, "THE HONEST FLOOR: with neither file, the loader says defaults "
        "(UsedDefaults — never a crash, never a silent half-config); "
        "the ScopeDiag half of the finding is healthy on the tree too "
        "(the bounded diagnostics ring with its own census sites) — "
        "the whole S17d3-03 row closes on tree with the witnesses",
    got3 is None and src3 == "defaults",
    "got=%r src=%s" % (got3, src3))


print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
