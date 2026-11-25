# R133 mirror -- the CAN FD CRC field's leading fixed stuff bit (S17b2-02)
#
# The adjudication evidence (fetched 2026-10-20): "CAN FD and the CRC
# issue", CAN Newsletter (the ISO task-force authors), Figure 13 +
# text: "Recall that the CRC field starts with a fixed stuff bit. Then
# a fixed stuff bit is inserted after each 4 bits of the CRC field."
# Exemplary sequences (S = fixed stuff bit, C = CRC bit):
#   CRC17, count 0: S00001CCCCSCCCCSCCCCSCCCCSC
#   CRC21, count 0: S00001CCCCSCCCCSCCCCSCCCCSCCCCSC
#   CRC17, count 3: S01010CCCCSCCCCSCCCCSCCCCSC
#   CRC21, count 3: S01010CCCCSCCCCSCCCCSCCCCSCCCCSC
# (the count region shows gray+parity concretely; the FSB right after
# the parity bit is shown as its concrete value -- Table 1.)
# Our decoder + demo builder + test builder placed FSBs only after
# complete 4-bit groups (5/6 total), missing the LEADING one (6/7 is
# the ISO truth) -- a three-way self-consistent lie: every DEMO
# decoded, every REAL ISO frame would miscarry. The CRC computation
# itself (input = stuffed SOF..data + count bits; the CANalyzer
# anchor 0x6BD) is unaffected: FSBs are not CRC input.
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


# ---- independent re-implementations (from the published constants) ----
def crc_fd(bits, poly, order, init):
    reg = init
    top = 1 << (order - 1)
    mask = (1 << order) - 1
    for b in bits:
        nxt = b ^ (1 if reg & top else 0)
        reg = ((reg << 1) & mask)
        if nxt:
            reg ^= poly & mask
    return reg


def crc17(bits):
    return crc_fd(bits, 0x1685B, 17, 0x10000)


def crc21(bits):
    return crc_fd(bits, 0x102899, 21, 0x100000)


def gray3(n):
    return (n ^ (n >> 1)) & 0x7


def parity3(gray):
    return bin(gray & 0x7).count("1") & 1


def count_bits(stuffs):
    g = gray3(stuffs % 8)
    return [(g >> 2) & 1, (g >> 1) & 1, g & 1, parity3(g)]


def stuff_dynamic(fields):
    out, positions = [], []
    run, last = 0, None
    for bit in fields:
        if run == 5:
            out.append(1 - last)
            positions.append(len(out) - 1)
            last, run = 1 - last, 1
        out.append(bit)
        if bit == last:
            run += 1
        else:
            last, run = bit, 1
    return out, positions


def uint_bits(v, n):
    return [(v >> i) & 1 for i in range(n - 1, -1, -1)]


# ---- the CANalyzer anchor, from scratch --------------------------------
fields = [0] + uint_bits(0x5AA, 11) + [0, 0, 1, 0, 1, 0] + uint_bits(8, 4)
for _ in range(8):
    fields += uint_bits(0xFF, 8)
stuffed, positions = stuff_dynamic(fields)
cnt = count_bits(len(positions))
check("anchor: 98 stuffed bits, 12 stuffs at 27..93, count field 1100",
      len(stuffed) == 98 and len(positions) == 12 and positions[0] == 27
      and positions[-1] == 93 and cnt == [1, 1, 0, 0],
      "stuffed=%d stuffs=%d [%d..%d] count=%s"
      % (len(stuffed), len(positions), positions[0], positions[-1],
         "".join(map(str, cnt))))
check("anchor: CRC-17(stuffed + count) == 0x6BD (independent CRC)",
      crc17(stuffed + cnt) == 0x6BD, hex(crc17(stuffed + cnt)))


# ---- Figure 13 verbatim under the ISO builder ---------------------------
def iso_crc_field(count4, crc_value, crc_len, last_before):
    body = count4 + uint_bits(crc_value, crc_len)
    wire = [1 - last_before]                     # the LEADING FSB
    for i, b in enumerate(body):
        wire.append(b)
        if (i + 1) % 4 == 0 and (i + 1) < len(body):
            wire.append(1 - b)
    return wire


def as_pattern(wire, count4, crc_len):
    """Render like Figure 13: S for FSBs (except the one right after the
    count, which the article prints concretely), digits for the count,
    C for CRC bits."""
    out = ["S"]
    body = wire[1:]
    i = 0
    produced = 0
    total = 4 + crc_len
    while produced < total:
        b = body[i]
        i += 1
        produced += 1
        out.append(str(b) if produced <= 4 else "C")
        if produced % 4 == 0 and produced < total:
            out.append(str(body[i]) if produced == 4 else "S")
            i += 1
    return "".join(out)


FIG13 = {
    (17, 0): "S00001CCCCSCCCCSCCCCSCCCCSC",
    (21, 0): "S00001CCCCSCCCCSCCCCSCCCCSCCCCSC",
    (17, 3): "S01010CCCCSCCCCSCCCCSCCCCSC",
    (21, 3): "S01010CCCCSCCCCSCCCCSCCCCSCCCCSC",
}
for (clen, count), want in FIG13.items():
    w = iso_crc_field(count_bits(count), 0, clen, 0)
    got = as_pattern(w, count_bits(count), clen)
    check("Figure 13 reproduced: CRC%d count=%d -> %s" % (clen, count, want),
          got == want, "got " + got)

for clen, want_fsb in ((17, 6), (21, 7)):
    w = iso_crc_field(count_bits(0), 0, clen, 0)
    check("FSB total: CRC%d carries %d fixed stuff bits (ours carried %d)"
          % (clen, want_fsb, want_fsb - 1), len(w) == 4 + clen + want_fsb)


# ---- the OLD decoder loop on an ISO field: the catch --------------------
def read_old(wire, want_bits):
    body, i = [], 0
    read = 0
    while read < want_bits:
        bit = wire[i]; i += 1
        body.append(bit); read += 1
        if read % 4 == 0 and read < want_bits:
            fsb = wire[i]; i += 1
            if fsb != 1 - bit:
                return body, "form error at FSB after bit %d" % read
    return body, "ok (%d wire bits consumed)" % i


def read_new(wire, want_bits, last_before):
    i = 0
    lead = wire[i]; i += 1
    if lead != 1 - last_before:
        return None, "form error at the leading FSB"
    body, read = [], 0
    while read < want_bits:
        bit = wire[i]; i += 1
        body.append(bit); read += 1
        if read % 4 == 0 and read < want_bits:
            fsb = wire[i]; i += 1
            if fsb != 1 - bit:
                return body, "form error at FSB after bit %d" % read
    return body, "ok (%d wire bits consumed)" % i


crc_val = crc17(stuffed + cnt)
iso_wire = iso_crc_field(cnt, crc_val, 17, stuffed[-1])
body_old, how_old = read_old(iso_wire, 21)
got_count_old = body_old[:4] if len(body_old) >= 4 else body_old
check("OLD decoder on a REAL ISO field: the leading FSB is eaten as the "
      "gray MSB -- count %s != 1100 (or a form error): every real frame refused"
      % "".join(map(str, got_count_old)),
      got_count_old != [1, 1, 0, 0] or "form error" in how_old,
      how_old)
body_new, how_new = read_new(iso_wire, 21, stuffed[-1])
check("NEW decoder on the same field: count + CRC recovered exactly",
      body_new == cnt + uint_bits(crc_val, 17), how_new)


# ---- the old wire (no leading FSB) is now refused LOUDLY ----------------
old_wire = iso_wire[1:]                      # exactly what our demo emitted
_lead = old_wire[0]
body_x, how_x = read_new(old_wire, 21, stuffed[-1])
# old wire's first bit is gray MSB (1); last stuffed bit of the anchor
# is 1 -> leading-FSB expectation 0 -> form error, loud and immediate.
check("NEW decoder on an OLD-style wire: refused loudly at the leading "
      "FSB, never silently wrong", "leading FSB" in how_x, how_x)


# ---- CRC-21 round trip + the DLC=0 edge ---------------------------------
f21 = [0] + uint_bits(0x456, 11) + [0, 0, 1, 0, 0, 0] + uint_bits(11, 4)
for i in range(20):
    f21 += uint_bits((i * 37) & 0xFF, 8)
st21, pos21 = stuff_dynamic(f21)
c21 = count_bits(len(pos21))
v21 = crc21(st21 + c21)
w21 = iso_crc_field(c21, v21, 21, st21[-1])
b21, h21 = read_new(w21, 25, st21[-1])
check("CRC-21 (>16 bytes) round trip exact under the ISO grid",
      b21 == c21 + uint_bits(v21, 21), h21)

f0 = [0] + uint_bits(0x001, 11) + [0, 0, 1, 0, 1, 0] + uint_bits(0, 4)
st0, pos0 = stuff_dynamic(f0)
c0 = count_bits(len(pos0))
v0 = crc17(st0 + c0)
w0 = iso_crc_field(c0, v0, 17, st0[-1])
b0, h0 = read_new(w0, 21, st0[-1])
check("DLC=0 (CRC field right after DLC): the leading FSB is the "
      "complement of the last header wire bit -- exact",
      b0 == c0 + uint_bits(v0, 17) and w0[0] == 1 - st0[-1], h0)

print()
print("R133 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
