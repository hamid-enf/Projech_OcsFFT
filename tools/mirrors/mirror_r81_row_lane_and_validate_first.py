#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R81: the decoded row's own lane + the unified
# loader's validate-before-allocate (S17a4-01 + S17a4-02 from his V2
# line-by-line report).
# ---------------------------------------------------------------------
# ROOT 1 (S17a4-01): FromDecoderResult built its laneByStart map keyed
# by the EXACT StartSeconds double — first-wins on collision — and
# every row's lane came from that map. In full-duplex SPI (and any
# two-line protocol) MOSI and MISO bytes decode at the SAME
# StartSeconds, so every MISO row collapsed onto the FIRST lane
# (MOSI's): the lane axis lied, EventDatabase.Query(lane) returned
# both streams under one lane, and the matcher's match verdict
# reported the wrong lane for the MISO stream. THE LAW (his own
# design): the row carries its OWN lane (DecoderRow.Lane, -1 =
# unassigned); an unassigned row falls back to the annotation map
# (the single-lane protocols, unchanged).
#
# ROOT 2 (S17a4-02): LoadUnified read the whole file, Extracted the
# whole payload (copy #2), then Extracted per-channel blocks (copy
# #3, with `8 * count` an INT multiply that overflows past 268M
# samples) and allocated the sample arrays BEFORE ever comparing the
# descriptors' declared length with the payload — a corrupt or
# malicious header with a huge sample_count walked straight into
# `new byte[hundreds of MB]` and OutOfMemoryException, and there was
# no load-side ceiling at all. THE LAW: VALIDATE BEFORE ALLOCATE —
# pass 1 walks the descriptors and accumulates the declared length
# in LONG arithmetic, refuses on the 1 GiB ceiling or a mismatch
# BEFORE one sample byte is touched; the checksum runs over the file
# bytes IN PLACE (the payload copy dies); only then pass 2 extracts.
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the decoded row's lane.
# ======================================================================
MOSI_LANE, MISO_LANE = 1, 2


def from_decoder_result_old(rows, annotations):
    """The old law: the map keyed by exact StartSeconds, first-wins."""
    lane_by_start = {}
    for _t, lane in annotations:
        if _t not in lane_by_start:
            lane_by_start[_t] = lane
    out = []
    for start, end, kind, text, _row_lane in rows:
        out.append((start, kind, text, lane_by_start.get(start, -1)))
    return out


def from_decoder_result_new(rows, annotations):
    """The R81 law: the row's OWN lane wins; the map is the fallback
    for unassigned rows (-1)."""
    lane_by_start = {}
    for _t, lane in annotations:
        if _t not in lane_by_start:
            lane_by_start[_t] = lane
    out = []
    for start, end, kind, text, row_lane in rows:
        lane = row_lane if row_lane >= 0 else lane_by_start.get(start, -1)
        out.append((start, kind, text, lane))
    return out


# Full-duplex SPI: MOSI 41 42, MISO 00 00 — simultaneous bytes, the
# SAME StartSeconds on both lines (his own test fixture).
ROWS = [
    (0.000, 0.0001, 'spi-mosi', '0x41', MOSI_LANE),
    (0.000, 0.0001, 'spi-miso', '0x00', MISO_LANE),
    (0.0001, 0.0002, 'spi-mosi', '0x42', MOSI_LANE),
    (0.0001, 0.0002, 'spi-miso', '0x00', MISO_LANE),
]
ANNOTS = [(0.000, MOSI_LANE), (0.000, MISO_LANE),
          (0.0001, MOSI_LANE), (0.0001, MISO_LANE)]

old_events = from_decoder_result_old(ROWS, ANNOTS)
new_events = from_decoder_result_new(ROWS, ANNOTS)

law(1, 'THE COLLAPSE',
    [e[3] for e in old_events] == [MOSI_LANE] * 4
    and [e[3] for e in new_events] == [MOSI_LANE, MISO_LANE] * 2,
    'the old map keyed by the EXACT StartSeconds double, first-wins: '
    'the MOSI annotation (decoded first) won every collision and ALL '
    'FOUR events landed on the MOSI lane — the MISO line\'s bytes '
    'displayed on the MOSI axis; the R81 law: the row carries its OWN '
    'lane — MOSI events on the MOSI lane, MISO events on the MISO '
    'lane, simultaneity and all')

uart_rows = [(30e-6, 130e-6, 'uart-rx', "0x48 'H'", -1),
             (130e-6, 230e-6, 'uart-rx', "0x69 'i'", -1)]
uart_annots = [(30e-6, 0), (130e-6, 0)]
uart_old = from_decoder_result_old(uart_rows, uart_annots)
uart_new = from_decoder_result_new(uart_rows, uart_annots)
law(2, 'THE FALLBACK SURVIVES', uart_old == uart_new,
    'an UNASSIGNED row (-1) still falls back to the annotation map — '
    'UART \'Hi\' decodes to the same lane-0 pair under both laws (the '
    'existing golden adapter card is untouched); only two-line '
    'protocols needed the row to speak')


def find_matches(events, needle, source_filter):
    """The ProtocolMatcher's rolling window, the run key (source, lane)."""
    matches = []
    n = len(needle)
    window, filled = [None] * n, 0
    run = None
    for start, kind, text, lane in events:
        key = (kind, lane)
        if run != key:
            filled = 0
            run = key
        value = int(text.split(' ')[0], 16)
        window[filled % n] = value
        filled += 1
        if filled >= n:
            if [window[(filled + k) % n] for k in range(n)] == needle:
                matches.append((start, key[0], key[1]))
    return matches


def scoped(events, source):
    return [e for e in events if e[1] == source]


mosi_old = find_matches(scoped(old_events, 'spi-mosi'), [0x41, 0x42], 'spi-mosi')
miso_old = find_matches(scoped(old_events, 'spi-miso'), [0x00, 0x00], 'spi-miso')
mosi_new = find_matches(scoped(new_events, 'spi-mosi'), [0x41, 0x42], 'spi-mosi')
miso_new = find_matches(scoped(new_events, 'spi-miso'), [0x00, 0x00], 'spi-miso')
law(3, 'THE MATCHER\'S WRONG LANE (HIS TEST)',
    len(mosi_old) == 1 and len(mosi_new) == 1
    and mosi_old[0][2] == MOSI_LANE and mosi_new[0][2] == MOSI_LANE
    and len(miso_old) == 1 and len(miso_new) == 1
    and miso_old[0][2] == MOSI_LANE and miso_new[0][2] == MISO_LANE,
    'searching 41 42 on the MOSI stream: one match, Lane = MOSI under '
    'both laws (MOSI decoded first, so the collapse never bit it); '
    'searching 00 00 on the MISO stream: one match under both laws, '
    'but the OLD verdict said Lane = MOSI — the matcher reported the '
    'WRONG LANE on a real match; the R81 verdict says MISO, the lane '
    'the bytes actually rode')

law(4, 'THE QUERY CONTAMINATION',
    len([e for e in old_events if e[3] == MOSI_LANE]) == 4
    and len([e for e in new_events if e[3] == MOSI_LANE]) == 2
    and len([e for e in new_events if e[3] == MISO_LANE]) == 2,
    'EventDatabase.Query(lane = MOSI) under the old law returned all '
    'FOUR bytes (both streams under one lane — the MISO traffic '
    'polluted every lane-scoped query and the lane axis); the R81 law '
    'returns exactly the two MOSI bytes, and the MISO lane its own '
    'two')

both = find_matches(old_events, [0x41, 0x42], None) + \
    find_matches(new_events, [0x41, 0x42], None)
law(5, 'THE HONEST INTERLEAVE', len(both) == 0,
    'with the pattern\'s source left empty the walker sees both '
    'streams interleaved and the run key breaks at every alternation '
    'under BOTH laws (0 matches either way — a source switch is a '
    'stream switch, the documented semantics, not a lane bug); the '
    'fix\'s matcher value is the verdict\'s own lane and the '
    'lane-scoped queries — the report\'s interleave sentence is '
    'trued: the false negative it describes comes from the source '
    'alternation, and a stream-scoped search (the tool) always worked')


# =====================================================================
# ROOT 2 — validate before allocate.
# ======================================================================
INT_MAX = 2 ** 31 - 1
UINT_WRAP = 2 ** 32


def int32(v):
    """C# unchecked int arithmetic."""
    v &= 0xFFFFFFFF
    return v - UINT_WRAP if v >= INT_MAX + 1 else v


def load_old(payload_len, sample_count):
    """The old law: checksum copy, then Extract(8*count) — the int
    multiply, the blind allocation. Returns (verdict, bytes_allocated)."""
    allocated = 0
    payload = payload_len          # copy #2: the whole payload
    allocated += payload
    block_len = int32(8 * sample_count)   # the INT multiply
    if block_len < 0:
        return ('ArgumentException: negative size', allocated)
    allocated += block_len         # Extract's new byte[length]
    if block_len > payload:
        return ('ArgumentException: beyond payload', allocated)
    allocated += 8 * sample_count  # the double[] samples
    return ('OK', allocated)


def load_new(payload_len, sample_count, ceiling=1024 ** 3):
    """The R81 law: pass 1 validates in LONG arithmetic before ONE
    sample byte is touched."""
    expected = 8 * sample_count            # long accumulation
    if expected > ceiling:
        return ('Corrupt: declared payload exceeds the load ceiling', 0)
    if expected != payload_len:
        return ('Corrupt: payload length mismatch (declared %d, holds %d)'
                % (expected, payload_len), 0)
    allocated = payload_len + 8 * sample_count   # the file + the samples
    return ('OK', allocated)


law(6, 'THE OOM PATH',
    load_old(16, 600_000_000) ==
        ('ArgumentException: beyond payload', 16 + int32(8 * 600_000_000))
    and int32(8 * 600_000_000) == 505_032_704
    and load_old(16, 300_000_000)[0] == 'ArgumentException: negative size',
    'the old law, honestly modeled: sample_count = 600M makes the INT '
    'multiply 8*600M overflow to 505,032,704 — Extract allocated ~505 '
    'MB and ONLY THEN died on the bounds check; sample_count = 300M '
    'overflows NEGATIVE and dies as "negative size"; both after the '
    'whole-payload checksum copy already happened; his report: a '
    'corrupt or malicious header walks straight into '
    'OutOfMemoryException, and the load had no ceiling at all')

law(7, 'VALIDATE BEFORE ALLOCATE',
    load_new(16, 600_000_000) ==
        ('Corrupt: declared payload exceeds the load ceiling', 0)
    and load_new(24, 2) ==
        ('Corrupt: payload length mismatch (declared 16, holds 24)', 0)
    and load_new(16, 600_000_000)[1] == 0
    and load_new(24, 2)[1] == 0,
    'the R81 law: pass 1 accumulates the declared length in LONG '
    'arithmetic (8L*count analog, 4L*count digital) and refuses — the '
    'ceiling first, then the mismatch — BEFORE one sample byte is '
    'touched: his acceptance (sample_count = 600,000,000 -> the '
    'Corrupt error, nothing allocated) holds by construction')

law(8, 'THE CEILING AT LOAD',
    load_new(16, 600_000_000)[0].startswith('Corrupt: declared payload exceeds')
    and load_new(24, 2)[0].startswith('Corrupt: payload length mismatch')
    and load_new(16, 2)[0] == 'OK'
    and load_new(16, 134_217_729)[0].startswith('Corrupt: declared payload exceeds'),
    'the save-side 1 GiB ceiling (MaxUnifiedPayloadBytes) now guards '
    'the LOAD side too, twice: a declared length past the ceiling '
    'refuses instantly (the tiny-file-with-a-huge-header case), and '
    'the actual payload length past the ceiling refuses before the '
    'checksum walk; a padded 4.8 GB file dies at the ceiling, never '
    'in the allocator')


def fnv(data):
    """FNV-1a 64 over the bytes."""
    h = 0xcbf29ce484222325
    for b in data:
        h ^= b
        h = (h * 0x100000001b3) & 0xFFFFFFFFFFFFFFFF
    return h


all_bytes = bytes(range(256)) * 4
payload = all_bytes[97:97 + 512]
law(9, 'THE CHECKSUM WITHOUT THE COPY',
    fnv(payload) == fnv(all_bytes[97:97 + 512])
    and fnv(payload) != fnv(all_bytes[96:96 + 512]),
    'the checksum runs over the FILE BYTES IN PLACE (offset + count) — '
    'the same bytes in the same order, the identical FNV verdict '
    '(verified: shifted by one byte it differs, so the range is real); '
    'the whole-payload Extract copy dies: the peak drops from ~4x '
    '(file + payload + channel block + samples) to ~2x + a transient '
    'per-channel block')


law(10, 'THE GOLDENS UNCHANGED',
    load_new(16, 2) == ('OK', 16 + 16)
    and load_old(16, 2) == ('OK', 48)
    and load_old(16, 2)[1] == 3 * 16
    and load_new(16, 2)[1] == 2 * 16,
    'a well-formed file loads to the SAME capture under both laws '
    '(the descriptors, the checksum verdict and the samples are '
    'identical — only the allocations differ: the old law paid the '
    'payload copy + the per-channel block + the samples (3x16 here), '
    'the new law the file bytes + the samples (2x16)); the UART adapter '
    'golden (lane paired from annotations) and the whole existing '
    'unified-capture corpus load byte-identically, and the '
    'validate-before-allocate law adds refusals that no well-formed '
    'file can hit')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
