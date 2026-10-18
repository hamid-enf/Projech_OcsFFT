#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R98 mirror — S17a3-04 (the session container's memory peak) +
S17a3-05 (the history ring's byte budget), from his V2 line-by-line
report. The executable spec: both laws are modeled here BEFORE the
C# moves, the old shapes pinned by the code as it stands.

S17a3-04 — the .enfsession container (SessionFile) allocated TWO full
copies of the payload beyond the document on save (every channel
copied into a RETAINED chunks list, then the chunks assembled into
one giant payload array: 400 MB + 400 MB at the 50M-sample ceiling)
and TWO on load (File.ReadAllBytes pulls the whole file, then the
payload is copied OUT of it for the checksum: 400 + 400, plus the
channels themselves = 1.2 GB alive for a 400 MB file). THE LAW: one
64 KB slice buffer. Save = two passes over the document the caller
already owns (pass 1 hashes the slices — the checksum must be known
before the header is written; pass 2 writes them). Load = stream the
8-byte magic, the length, the header, then every channel straight
through the slice into its final array, the checksum riding the same
slices — strict load keeps its exact contract (any inconsistency
throws; the checksum is verified once the last slice has been read,
nothing partial ever escapes). The file is BYTE-IDENTICAL to the old
assembler's (law 2).

S17a3-05 — HistoryStore bounded COUNT (1..10000 captures), never
MEMORY: 10000 x 50M samples was a legal OOM. THE LAW: a byte budget
on the retained sample payload (default 2 GiB). The ring evicts the
oldest past the budget; the ONE live capture that alone busts it
stays (the caller already owns its arrays — the ring never keeps
PAST captures alive beyond the budget, and DroppedCount tells the
story). Strings and headers are not counted: the count cap already
bounds them; the channels were the unbounded axis. Each entry's
bytes count independently — sharing an array across entries is the
caller's business, the bound stays conservative.
"""

import json
import random
import struct

FNV_OFFSET = 14695981039346656037
FNV_PRIME = 1099511628211
MAGIC = b"ENFSESS1"
SLICE_BYTES = 64 * 1024
SLICE_DOUBLES = SLICE_BYTES // 8
MAX_SAMPLES = 50 * 1000 * 1000
MAX_HEADER_BYTES = 8 * 1024 * 1024


class CorruptError(Exception):
    pass


# ----------------------------------------------------------------------
# the checksum, whole and in flight
# ----------------------------------------------------------------------
def fnv_whole(data):
    h = FNV_OFFSET
    for b in data:
        h ^= b
        h = (h * FNV_PRIME) & 0xFFFFFFFFFFFFFFFF
    return h


def fnv_update(h, data):
    for b in data:
        h ^= b
        h = (h * FNV_PRIME) & 0xFFFFFFFFFFFFFFFF
    return h


def fnv_hex(h):
    return "%016X" % h


# ----------------------------------------------------------------------
# the allocation ledger (the peak law's instrument)
# ----------------------------------------------------------------------
class Ledger(object):
    def __init__(self):
        self.live = 0
        self.peak = 0

    def alloc(self, n):
        self.live += n
        if self.live > self.peak:
            self.peak = self.live
        return n

    def free(self, n):
        self.live -= n
        assert self.live >= 0


# ----------------------------------------------------------------------
# the document (channels of raw doubles, results with the R94 null law)
# ----------------------------------------------------------------------
def pack_channel(ch):
    return struct.pack("<%dd" % len(ch), *ch)


def build_header(doc, checksum_hex):
    header = {
        "schema_version": 1,
        "name": doc["name"],
        "captures": [
            {
                "label": c["label"],
                "sample_rate": c["sample_rate"],
                "channel_counts": [len(ch) for ch in c["channels"]],
                "trigger_index": c["trigger_index"],
            }
            for c in doc["captures"]
        ],
        "results": [
            # the R94 null law: a non-finite result rides as null (the
            # only standard-JSON spelling of "not measurable")
            {"name": r["name"],
             "value": None if (r["value"] is None or r["value"] != r["value"]
                               or r["value"] in (float("inf"), float("-inf")))
                     else r["value"]}
            for r in doc["results"]
        ],
        "checksum_fn": "fnv1a64",
        "payload_checksum": checksum_hex,
    }
    return json.dumps(header).encode("utf-8")


# ----------------------------------------------------------------------
# the OLD save (the current C# shape: retained chunks + assembled payload)
# ----------------------------------------------------------------------
def save_old(doc, ledger):
    payload_chunks = []                      # ToLittleEndianBytes per channel,
    chunk_sizes = []                         # ALL retained until the end
    for cap in doc["captures"]:
        for ch in cap["channels"]:
            chunk_sizes.append(ledger.alloc(len(ch) * 8))
            payload_chunks.append(pack_channel(ch))
    total = sum(len(c) for c in payload_chunks)
    payload = ledger.alloc(total)            # the assembled payload array,
    try:                                     # alive until the final Write
        payload_bytes = b"".join(payload_chunks)
        checksum = fnv_whole(payload_bytes)
        header_bytes = build_header(doc, fnv_hex(checksum))
        header_alloc = ledger.alloc(len(header_bytes))
        out = bytearray()
        out += MAGIC
        out += struct.pack("<i", len(header_bytes))
        out += header_bytes
        out += payload_bytes                 # stream.Write(payload, ...)
        ledger.free(header_alloc)
        return bytes(out)
    finally:
        ledger.free(payload)                 # the method ends, the list and
        for n in chunk_sizes:                # the payload go out of scope
            ledger.free(n)


# ----------------------------------------------------------------------
# the NEW save (the R98 law: one slice, two passes, byte-identical)
# ----------------------------------------------------------------------
def save_new(doc, ledger):
    slice_buf = ledger.alloc(SLICE_BYTES)    # ONE buffer for the whole save
    checksum = FNV_OFFSET
    for cap in doc["captures"]:              # pass 1: hash the slices
        for ch in cap["channels"]:
            blob = pack_channel(ch)
            for off in range(0, len(blob), SLICE_BYTES):
                piece = blob[off:off + SLICE_BYTES]
                checksum = fnv_update(checksum, piece)
    header_bytes = build_header(doc, fnv_hex(checksum))
    header_alloc = ledger.alloc(len(header_bytes))
    out = bytearray()
    out += MAGIC
    out += struct.pack("<i", len(header_bytes))
    out += header_bytes
    for cap in doc["captures"]:              # pass 2: write the slices
        for ch in cap["channels"]:
            blob = pack_channel(ch)
            for off in range(0, len(blob), SLICE_BYTES):
                out += blob[off:off + SLICE_BYTES]
    ledger.free(header_alloc)
    ledger.free(slice_buf)
    return bytes(out)


# ----------------------------------------------------------------------
# the OLD load (ReadAllBytes + the payload copy + the channels)
# ----------------------------------------------------------------------
def load_old(file_bytes, ledger):
    all_size = ledger.alloc(len(file_bytes))          # File.ReadAllBytes
    if len(file_bytes) < 8 + 4 + 8:
        raise CorruptError("file too small for header + payload")
    if file_bytes[:8] != MAGIC:
        raise CorruptError("bad magic")
    header_length = struct.unpack("<i", file_bytes[8:12])[0]
    if header_length <= 0 or header_length > MAX_HEADER_BYTES:
        raise CorruptError("implausible header length")
    payload_length = len(file_bytes) - 12 - header_length
    if payload_length < 0 or payload_length % 8 != 0:
        raise CorruptError("payload length is not a multiple of 8")
    payload_size = ledger.alloc(payload_length)       # the checksum copy
    header = json.loads(file_bytes[12:12 + header_length].decode("utf-8"))
    checksum = fnv_whole(file_bytes[12 + header_length:])
    ledger.free(payload_size)
    doc = carve(header, file_bytes[12 + header_length:])
    ledger.free(all_size)
    return doc


# ----------------------------------------------------------------------
# the NEW load (the R98 law: stream through one slice, strict as ever)
# ----------------------------------------------------------------------
def load_new(file_bytes, ledger, chunk=SLICE_BYTES):
    slice_buf = ledger.alloc(SLICE_BYTES)             # ONE buffer for the load
    try:
        if len(file_bytes) < 8 + 4 + 8:
            raise CorruptError("file too small for header + payload")
        if file_bytes[:8] != MAGIC:
            raise CorruptError("bad magic")
        header_length = struct.unpack("<i", file_bytes[8:12])[0]
        if header_length <= 0 or header_length > MAX_HEADER_BYTES:
            raise CorruptError("implausible header length")
        payload_length = len(file_bytes) - 12 - header_length
        if payload_length < 0 or payload_length % 8 != 0:
            raise CorruptError("payload length is not a multiple of 8")
        total_samples = payload_length // 8
        if total_samples > MAX_SAMPLES:
            raise CorruptError("payload exceeds the session sample ceiling")
        header = json.loads(file_bytes[12:12 + header_length].decode("utf-8"))
        if header.get("schema_version") != 1:
            raise CorruptError("unsupported schema version")
        stored = header.get("payload_checksum", "")
        if not stored or header.get("checksum_fn") != "fnv1a64":
            raise CorruptError("checksum declaration missing")

        # the channels stream straight through the slice; the checksum
        # rides the same slices and is verified once the LAST slice has
        # been read — nothing partial ever escapes.
        pos = 12 + header_length
        end = len(file_bytes)
        checksum = FNV_OFFSET
        consumed = 0
        captures = []
        for centry in header["captures"]:
            counts = centry["channel_counts"]
            if len(counts) < 1:
                raise CorruptError("capture needs at least one channel")
            channels = []
            longest = 0
            for count in counts:
                if count < 1:
                    raise CorruptError("channel count must be >= 1")
                if consumed + count > total_samples:
                    raise CorruptError("channel counts exceed the payload")
                channel = []
                got = 0
                while got < count:
                    want = min(chunk, (count - got) * 8)
                    piece = file_bytes[pos:pos + want]
                    if len(piece) < want:
                        raise CorruptError("payload truncated")
                    checksum = fnv_update(checksum, piece)
                    channel.extend(struct.unpack("<%dd" % (len(piece) // 8), piece))
                    pos += want
                    got += len(piece) // 8
                channels.append(channel)
                consumed += count
                if count > longest:
                    longest = count
            if not (-1 <= centry["trigger_index"] < longest):
                raise CorruptError("trigger index outside the capture")
            captures.append({
                "label": centry["label"],
                "sample_rate": centry["sample_rate"],
                "channels": channels,
                "trigger_index": centry["trigger_index"],
            })
        if consumed != total_samples:
            raise CorruptError("channel counts do not sum to the payload")
        if fnv_hex(checksum) != stored.upper():
            raise CorruptError("payload checksum mismatch — file is damaged")
        results = []
        for r in header.get("results", []):
            value = r.get("value")            # the R94 null law: null rides
            results.append({"name": r["name"], "value": value})
        return {
            "name": header.get("name", ""),
            "captures": captures,
            "results": results,
        }
    finally:
        ledger.free(slice_buf)


def carve(header, payload):
    """the channel carving the OLD load did from the assembled copy."""
    pos = 0
    captures = []
    for centry in header["captures"]:
        channels = []
        longest = 0
        for count in centry["channel_counts"]:
            blob = payload[pos:pos + count * 8]
            pos += count * 8
            channels.append(list(struct.unpack("<%dd" % count, blob)))
            if count > longest:
                longest = count
        if not (-1 <= centry["trigger_index"] < longest):
            raise CorruptError("trigger index outside the capture")
        captures.append({
            "label": centry["label"],
            "sample_rate": centry["sample_rate"],
            "channels": channels,
            "trigger_index": centry["trigger_index"],
        })
    return {"name": header.get("name", ""), "captures": captures,
            "results": header.get("results", [])}


# ----------------------------------------------------------------------
# the history ring, old (count cap only) and new (count cap + byte budget)
# ----------------------------------------------------------------------
DEFAULT_BUDGET = 2 * 1024 * 1024 * 1024


class RingOld(object):
    def __init__(self, capacity):
        assert 1 <= capacity <= 10000
        self.cap = capacity
        self.entries = []          # [0] = newest: (id, bytes)
        self.last_id = 0
        self.dropped = 0
        self.total = 0

    def add(self, nbytes):
        self.last_id += 1
        self.total += 1
        self.entries.insert(0, (self.last_id, nbytes))
        if len(self.entries) > self.cap:
            self.entries.pop()
            self.dropped += 1

    def retained_bytes(self):
        return sum(n for _, n in self.entries)


class RingNew(RingOld):
    def __init__(self, capacity, budget=DEFAULT_BUDGET):
        RingOld.__init__(self, capacity)
        if budget < 1:
            raise ValueError("History budget must be positive.")
        self.budget = budget

    def add(self, nbytes):
        self.last_id += 1
        self.total += 1
        self.entries.insert(0, (self.last_id, nbytes))
        if len(self.entries) > self.cap:      # the count cap first
            self.entries.pop()
            self.dropped += 1
        while self.retained_bytes() > self.budget and len(self.entries) > 1:
            self.entries.pop()                # then the byte budget
            self.dropped += 1


def ring_oracle(cap, budget, sizes):
    """the independent oracle: after every add, the retained set is the
    LONGEST newest-first prefix P with len(P) <= cap AND
    (bytes(P) <= budget OR len(P) == 1) — brute-forced from scratch."""
    entries = []          # newest first: (id, bytes)
    next_id = 0
    dropped = 0
    total = 0
    for nbytes in sizes:
        next_id += 1
        total += 1
        entries.insert(0, (next_id, nbytes))
        best = None
        for k in range(1, len(entries) + 1):           # longest valid prefix
            prefix = entries[:k]
            if len(prefix) <= cap and (
                    sum(n for _, n in prefix) <= budget or len(prefix) == 1):
                best = k
        if best is None:
            best = 1                                     # the live capture stays
        dropped += len(entries) - best
        entries = entries[:best]
    return entries, dropped, total


# ----------------------------------------------------------------------
# the laws
# ----------------------------------------------------------------------
def random_doc(rng, big=0):
    captures = []
    ncap = rng.randint(1, 3)
    if big:
        captures.append({"label": "big", "sample_rate": 1000.0,
                         "channels": [[0.0] * big, [1.5, -2.5]], "trigger_index": 1})
    for i in range(ncap):
        nch = rng.randint(1, 3)
        channels = []
        for _ in range(nch):
            channels.append([rng.uniform(-1e6, 1e6) for _ in range(rng.randint(1, 40))])
        captures.append({"label": "c%d" % i, "sample_rate": rng.uniform(1.0, 5e4),
                         "channels": channels,
                         "trigger_index": rng.choice([-1, 0])})
    results = [
        {"name": "Vpp", "value": rng.uniform(0, 10)},
        {"name": "mean", "value": float("nan")},        # the R94 null law
        {"name": "rms", "value": float("inf")},
    ]
    return {"name": "mirror doc", "captures": captures, "results": results}


def doc_payload_bytes(doc):
    return sum(len(ch) * 8 for c in doc["captures"] for ch in c["channels"])


def law1_the_peak(rng):
    """THE CATCH: the old container's own allocations are TWO full payload
    copies (save: chunks + assembled; load: whole file + payload copy)
    while the new law holds ONE 64 KB slice. The document itself (the
    caller's arrays / the loaded channels) sits on top of both."""
    doc = random_doc(rng, big=120000)                  # ~1 MB payload
    payload_bytes = doc_payload_bytes(doc)

    ledger = Ledger()
    file_old = save_old(doc, ledger)
    old_save_own = ledger.peak
    assert old_save_own >= 2 * payload_bytes, (old_save_own, payload_bytes)

    ledger = Ledger()
    save_new(doc, ledger)
    new_save_own = ledger.peak
    assert new_save_own <= SLICE_BYTES + 64 * 1024, new_save_own

    ledger = Ledger()
    load_old(file_old, ledger)
    old_load_own = ledger.peak
    # the whole file PLUS a full payload copy for the checksum
    assert old_load_own >= len(file_old) + payload_bytes, (old_load_own, len(file_old), payload_bytes)

    ledger = Ledger()
    doc_back = load_new(file_old, ledger)
    new_load_own = ledger.peak
    assert new_load_own <= SLICE_BYTES + 64 * 1024, new_load_own
    assert doc_back["captures"][0]["channels"][0][:3] == [0.0, 0.0, 0.0]

    # the honest total (document included): old load ~3x the file, new ~1x
    ledger = Ledger()
    ledger.alloc(payload_bytes)                        # the channels being built
    load_old(file_old, ledger)
    assert ledger.peak >= 3 * payload_bytes
    ledger = Ledger()
    ledger.alloc(payload_bytes)
    load_new(file_old, ledger)
    assert ledger.peak <= payload_bytes + SLICE_BYTES + 64 * 1024
    return True


def law2_byte_identity(rng):
    """the two-pass slice writer produces BYTE-IDENTICAL files to the old
    assembler (same header, same payload, same checksum — the golden
    format is untouched, only the road to it)."""
    for _ in range(6):
        doc = random_doc(rng)
        a = save_old(doc, Ledger())
        b = save_new(doc, Ledger())
        assert a == b, "the slice writer changed the file bytes"
        assert a[:8] == MAGIC
        hlen = struct.unpack("<i", a[8:12])[0]
        header = json.loads(a[12:12 + hlen].decode("utf-8"))
        payload = a[12 + hlen:]
        assert header["payload_checksum"] == fnv_hex(fnv_whole(payload))
    return True


def law3_checksum_in_flight(rng):
    """the FNV-1a-64 over SLICES equals the FNV-1a-64 over the whole —
    random slice boundaries, including sizes no real save would pick."""
    for _ in range(20):
        data = bytes(rng.getrandbits(8) for _ in range(rng.randint(1, 5000)))
        h = FNV_OFFSET
        pos = 0
        while pos < len(data):
            n = rng.randint(1, 777)
            h = fnv_update(h, data[pos:pos + n])
            pos += n
        assert h == fnv_whole(data)
    return True


def law4_round_trip(rng):
    """new writer -> streaming reader -> the same document, bit-exact:
    doubles (incl. NaN/-0.0/+Inf), channels, counts, trigger, labels,
    and the R94 null law (NaN result -> null -> NaN)."""
    for _ in range(6):
        doc = random_doc(rng)
        doc["captures"][0]["channels"][0][:3] = [float("nan"), -0.0, float("inf")]
        file_bytes = save_new(doc, Ledger())
        back = load_new(file_bytes, Ledger())
        assert back["name"] == doc["name"]
        assert len(back["captures"]) == len(doc["captures"])
        for ca, cb in zip(doc["captures"], back["captures"]):
            assert ca["label"] == cb["label"]
            assert ca["sample_rate"] == cb["sample_rate"]
            assert ca["trigger_index"] == cb["trigger_index"]
            assert len(ca["channels"]) == len(cb["channels"])
            for cha, chb in zip(ca["channels"], cb["channels"]):
                assert len(cha) == len(chb)
                for x, y in zip(cha, chb):
                    assert struct.pack("<d", x) == struct.pack("<d", y)
        assert len(back["results"]) == 3
        assert back["results"][0]["value"] == doc["results"][0]["value"]
        assert back["results"][1]["value"] is None      # NaN rode as null
        assert back["results"][2]["value"] is None      # +Inf rode as null
    return True


def law5_truncation(rng):
    """a truncated file never loads: off by a non-multiple of 8 (the
    length law) and off by a multiple (the counts/EOF law)."""
    doc = random_doc(rng)
    file_bytes = save_new(doc, Ledger())
    for cut in (3, 1, 8, 16, 40):
        truncated = file_bytes[:-cut]
        try:
            load_new(truncated, Ledger())
        except CorruptError:
            pass
        else:
            raise AssertionError("a truncated file loaded (cut=%d)" % cut)
    return True


def law6_the_flip(rng):
    """a flipped payload byte still fails the checksum — the streaming
    reader walks the whole payload, then judges it."""
    doc = random_doc(rng)
    file_bytes = save_new(doc, Ledger())
    for _ in range(10):
        damaged = bytearray(file_bytes)
        pos = rng.randrange(len(file_bytes) - 8, len(file_bytes))
        damaged[pos] ^= 0xFF
        try:
            load_new(bytes(damaged), Ledger())
        except CorruptError:
            pass
        else:
            raise AssertionError("a flipped payload byte loaded")
    return True


def law7_counts_sum(rng):
    """counts that do not sum to the payload are refused — both ways
    (sum > payload caught by the per-channel bound, sum < payload by
    the final sum rule)."""
    doc = random_doc(rng)
    file_bytes = save_new(doc, Ledger())
    hlen = struct.unpack("<i", file_bytes[8:12])[0]
    header = json.loads(file_bytes[12:12 + hlen].decode("utf-8"))
    for new_counts in (None,):
        pass
    for delta in (+1, -1):
        header2 = json.loads(file_bytes[12:12 + hlen].decode("utf-8"))
        counts = header2["captures"][0]["channel_counts"]
        counts[0] += delta
        hb = json.dumps(header2).encode("utf-8")
        patched = file_bytes[:8] + struct.pack("<i", len(hb)) + hb \
            + file_bytes[12 + hlen:]
        try:
            load_new(patched, Ledger())
        except CorruptError:
            pass
        else:
            raise AssertionError("counts off by %d loaded" % delta)
    return True


def law8_budget_randomized(rng):
    """the ring obeys BOTH bounds — whichever binds first — and matches
    the independent brute-force oracle: after every add the retained set
    is the longest newest-first prefix with count <= cap and
    (bytes <= budget or count == 1)."""
    for _ in range(60):
        cap = rng.randint(1, 8)
        budget = rng.choice([0, 8, 40, 120, 400])
        ring = RingNew(cap, max(budget, 1))
        sizes = [rng.choice([8, 16, 24, 60, 150, 300]) for _ in range(rng.randint(1, 15))]
        for s in sizes:
            ring.add(s)
        ids = [i for i, _ in ring.entries]
        nbytes = [n for _, n in ring.entries]
        want_entries, want_dropped, want_total = ring_oracle(cap, max(budget, 1), sizes)
        assert ids == [i for i, _ in want_entries], (cap, budget, sizes)
        assert nbytes == [n for _, n in want_entries]
        assert ring.dropped == want_dropped and ring.total == want_total
        if len(ring.entries) > 1:
            assert ring.retained_bytes() <= max(budget, 1)
    return True


def law9_the_giant(rng):
    """the ONE live capture that alone busts the budget stays — the
    caller already owns its arrays; the ring never keeps PAST captures
    beyond the budget, and the drop accounting tells the story."""
    ring = RingNew(10, 40)
    for _ in range(5):
        ring.add(8)                       # five 8-byte entries
    assert len(ring.entries) == 5 and ring.retained_bytes() == 40
    ring.add(80)                          # the giant: 80 > the whole budget
    assert len(ring.entries) == 1
    assert ring.entries[0][0] == 6        # the NEWEST — ids never recycle
    assert ring.retained_bytes() == 80    # the documented overshoot
    assert ring.dropped == 5              # everything older, honestly counted
    assert ring.total == 6
    return True


def law10_shared_default_refused(rng):
    """each entry's bytes count independently (a shared array is the
    caller's business — the bound stays conservative); the one-arg
    constructor carries the documented 2 GiB default; a non-positive
    budget is refused."""
    ring = RingNew(2, 24)
    ring.add(24)                          # the SAME 3-sample array, twice
    ring.add(24)
    assert len(ring.entries) == 1         # conservative: counted twice
    assert ring.entries[0][0] == 2 and ring.dropped == 1

    default = RingNew(4)                  # the App's own shape
    assert default.budget == DEFAULT_BUDGET == 2 * 1024 * 1024 * 1024

    try:
        RingNew(4, 0)
    except ValueError:
        pass
    else:
        raise AssertionError("budget 0 must be refused")

    # the count cap still rules when the budget is generous: the R105
    # goldens (capacity 3 over 5 adds -> ids {5,4,3}, drops 2) hold.
    r105 = RingNew(3)
    for i in range(5):
        r105.add(24)
    assert [i for i, _ in r105.entries] == [5, 4, 3]
    assert r105.dropped == 2 and r105.total == 5
    return True


LAWS = [
    ("the catch: the old container's own peak is TWO payload copies (save and load); the law holds ONE 64 KB slice", law1_the_peak),
    ("byte identity: the two-pass slice writer writes the assembler's exact bytes (the golden format untouched)", law2_byte_identity),
    ("the checksum in flight: FNV-1a-64 over slices == over the whole, at random boundaries", law3_checksum_in_flight),
    ("the round trip: new writer -> streaming reader -> bit-exact doubles, channels, triggers, and the R94 null law", law4_round_trip),
    ("truncation refused: off by a non-multiple of 8 AND off by a multiple (the counts/EOF law)", law5_truncation),
    ("the flip refused: a flipped payload byte fails the checksum after the full walk", law6_the_flip),
    ("the counts sum: counts off by +1 and -1 are both refused", law7_counts_sum),
    ("the budget law: the ring matches the brute-force oracle over 60 randomized trials (count cap AND byte budget, whichever binds first)", law8_budget_randomized),
    ("the giant: the ONE live capture that busts the budget stays — past captures never do; the drop accounting tells", law9_the_giant),
    ("the shared array counts twice (conservative); the 2 GiB default; budget 0 refused; the R105 count-cap goldens hold", law10_shared_default_refused),
]


def main():
    rng = random.Random(98)
    for name, fn in LAWS:
        fn(rng)
        print("PASS  %s" % name)
    print("RESULT: PASS")


if __name__ == "__main__":
    main()
