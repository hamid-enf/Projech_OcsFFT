#!/usr/bin/env python3
# =====================================================================
# R661 - THE FIVE CONTRACTS THIS ROUND MEASURED.
#
# Each of these rows had been open because something was DESCRIBED but
# never MEASURED. This file pins the measurement so the description
# cannot drift back to a guess:
#
#   B23      the resync bench: ten engines, each against its own
#            standard's anchor, each with a negative control
#   A-FW-04  the exact paced cursor: carry, wrap ceiling, stop scope
#   A-FW-09  every START refusal carries a substage
#   A-FW-02  the ring contract and the forty-lap bench
#   B3       the aggregate formula, measured against the real packer
#
# A mirror cannot run C, so what it guards is the SHAPE: that the laws
# are still stated, still wired in, and still have their controls. The
# numbers themselves are asserted by the host battery.
# =====================================================================
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_n = [0]
_bad = []


def check(ok, what, detail=""):
    _n[0] += 1
    if not ok:
        _bad.append(what)
    print(("  ok  " if ok else "  FAIL") + "  " + what
          + ((" - " + detail) if detail else ""))


def read(*parts):
    return io.open(os.path.join(ROOT, *parts), encoding="utf-8").read()


def main():
    th = read("firmware", "enf", "tests", "test_host.c")
    hdr = read("firmware", "enf", "enf.h")
    dev = read("firmware", "enf", "enf_device.c")
    ctl = read("firmware", "enf", "enf_ctl.c")
    strm = read("firmware", "enf", "enf_stream.c")
    port = read("firmware", "enf", "enf_stm32_port.c")
    host = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfProtocol.cs")
    host_device = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfDevice.cs")
    host_tests = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfProtocolSelfTest.cs")
    host_device_tests = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfDeviceSelfTest.cs")

    # -----------------------------------------------------------------
    # B23 - the resync bench
    # -----------------------------------------------------------------
    protos = ["UART", "I2C", "SPI", "PS/2", "1-Wire", "NEC", "I2S",
              "JTAG", "Parallel", "Manchester"]
    missing = [p for p in protos if ("R661 B23 " + p) not in th]
    check(not missing,
          "B23 all ten engines are benched, not the eight the row asked "
          "for", "missing: %s" % missing if missing else "")
    controls = len(re.findall(r"R661 B23 [^\"]*control", th))
    check(controls >= 6,
          "B23 the bench carries negative controls - without them "
          "'the right byte came out' is satisfied by an engine that "
          "never tracked a frame at all", "%d controls" % controls)
    check("r661_resync_bench();" in th,
          "B23 and the bench is actually CALLED from main - a suite that "
          "is never run is a comment")

    # The standard's JTAG anchor lives on the PC, and the bench says so
    # rather than pretending the board does it.
    jtag = read("OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                "Decoders", "JtagDecoder.cs")
    check(re.search(r"onesRun\s*==\s*5", jtag) is not None,
          "B23 the PC's JTAG decoder really does implement the standard's "
          "five-TMS-high Test-Logic-Reset anchor")
    check("TAP state machine is the host's business" in
          read("firmware", "enf", "enf_logic_decode.c"),
          "B23 and the board's engine still declares the split rather "
          "than silently claiming TAP alignment it does not do")

    # -----------------------------------------------------------------
    # A-FW-04 - the exact paced cursor
    # -----------------------------------------------------------------
    check("p0_target" not in dev,
          "A-FW-04 the time x rate ESTIMATE is gone from the device - not "
          "wrapped, not deprecated, gone")
    check("static uint64_t p0_step(" in dev,
          "A-FW-04 and an accumulator took its place")
    check("p0_carry_us" in hdr and "dev->p0_carry_us" in dev,
          "A-FW-04 the sub-sample remainder is carried, so an accumulator "
          "cannot drift where the absolute estimate could not")
    check("ENF_P0_STEP_MAX_US" in hdr and "ENF_P0_STEP_MAX_US" in dev,
          "A-FW-04 a single step is BOUNDED, so a widened-timer slip "
          "cannot become billions of imaginary samples")
    check("p0_clock_jumps" in hdr and "p0_clock_backsteps" in hdr,
          "A-FW-04 and both clock faults are counted rather than "
          "silently absorbed into `dropped`")
    check(re.search(r"dev->p0_last_us\s*=\s*dev->t0_us", ctl) is not None,
          "A-FW-04 STOP/START scope: the cursor is re-based on each "
          "session's own epoch")
    for w in ("A-FW-04 WRAP", "A-FW-04 STOP"):
        check(w in th, "A-FW-04 the %s clause the row named is witnessed"
              % w.split()[-1])

    # -----------------------------------------------------------------
    # A-FW-09 - every refusal explains itself
    # -----------------------------------------------------------------
    subs = re.findall(r"#define (ENF_START_SUB_\w+)", hdr)
    check(len(subs) >= 13,
          "A-FW-09 every START refusal has a named substage",
          "%d substages" % len(subs))
    wired = [s for s in subs if s in ctl]
    check(len(wired) == len(subs),
          "A-FW-09 and every one of them is actually wired to a refusal "
          "path - a constant nobody returns explains nothing",
          "%d/%d wired" % (len(wired), len(subs)))
    bare = re.search(r"case ENF_CMD_START:.*?case ENF_CMD_STOP:", ctl,
                     re.S)
    # A return is "bare" only if no evidence body was built for it. The
    # ADC-stage path returns ENF_ST_PARAM too, but fills the 20-byte
    # body first - that one has explained itself since R250.
    naked = []
    if bare is not None:
        body = bare.group(0)
        for m in re.finditer(r"return ENF_ST_(PARAM|ORDER|BUSY|"
                             r"UNSUPPORTED|BAD_LEN);", body):
            before = body[:m.start()]
            if "resp_body_len = 20u;" not in before[-400:]:
                naked.append(m.group(0))
    check(bare is not None and not naked,
          "A-FW-09 no UNEXPLAINED status return survives inside START - "
          "that was the whole defect: five different ERR_PARAMs the host "
          "could not tell apart", "%s" % naked if naked else "")
    check("b[6] = 0xFFu;" in ctl,
          "A-FW-09 a refusal that never reached silicon reports hal_status "
          "0xFF rather than a zero that reads like a successful HAL call")
    check("A-FW-09 CYCLES" in th,
          "A-FW-09 real arm/stop cycles are exercised, not assumed")

    # -----------------------------------------------------------------
    # A-FW-02 - the ring contract and the lap bench
    # -----------------------------------------------------------------
    check("THE RING CONTRACT" in hdr,
          "A-FW-02 the contract the row asked for is WRITTEN, next to the "
          "callback it governs")
    for clause in ("pack_pos == sent + dropped", "MONOTONE",
                   "EXACTLY ONCE", "legacy"):
        check(clause in hdr,
              "A-FW-02 the contract states its '%s' clause" % clause)
    check("r661_ring_lap_bench();" in th and "forty laps" in th,
          "A-FW-02 and the bench runs the laps rather than describing "
          "them")
    check("overruns > 0" in th,
          "A-FW-02 the bench CONFIRMS it really overran the ring - a lap "
          "bench that never overflows proves nothing about overflow")

    # -----------------------------------------------------------------
    # B3 - the aggregate formula
    # -----------------------------------------------------------------
    check("ENF_StreamWireBytes" in strm and "ENF_StreamWireBytes" in hdr,
          "B3 the aggregate formula is a function, not a paragraph")
    check("ENF_LINK_BUDGET_BPS" in hdr and "ENF_LINK_BUDGET_BPS" in ctl,
          "B3 and the budget is wired to a GUARD, so an impossible "
          "configuration is refused before anything is armed")
    check("ENF_START_SUB_LINK_BUDGET" in ctl,
          "B3 the guard's refusal explains itself like every other one")
    check("3u * (uint32_t)nch" in strm,
          "B3 the formula counts the PER-CHANNEL chunk header - the term "
          "the original estimate omitted, and the reason it was wrong")
    check("ENF_DATA_HEADER_BYTES 28u" in hdr
          and "dgrams * (ENF_DATA_HEADER_BYTES + 3u * (uint64_t)nch)" in strm
          and "StreamDataHeaderBytes = 28" in host
          and "dgrams * ((ulong)StreamDataHeaderBytes + 3ul * (ulong)channelCount)" in host,
          "B3 firmware and host both charge the actual 28-byte DATA header "
          "plus each channel chunk on every datagram")
    check("max_count = packed_raw_max_count(nch);" in strm
          and "maxSamplesPerDatagram = (perChannel16 - 7L) / 2L;" in host
          and "ENF_StreamPackedAggregateBps(2u, 12u, 714u)" in th
          and "StreamAggregateBytesPerSecond(714, 2, EnfProtocol.TmRaw, 1, 12, true) == 2228L" in host_tests,
          "B3 packed RAW shares the emitter's 16-bit escape geometry and per-chunk padding law")
    check("transfer == ENF_TM_SUM" in strm,
          "B3 SUM is four bytes per window, not two - the bench caught "
          "that on its first run, which is what a bench is for")
    check("REFUTED by measurement" in th,
          "B3 and the package's own ~5 MS/s claim is recorded as refuted "
          "rather than quietly corrected")

    # -----------------------------------------------------------------
    # R817 - timestamped refusal / backlog / TCP send-buffer telemetry
    # -----------------------------------------------------------------
    check("ENF_STATUS_DIAG_BYTES    72u" in hdr
          and "ENF_TAG_STAT_DIAGNOSTICS 0x34u" in hdr
          and "StatusDiagnosticsV1Bytes = 72" in host
          and "StatusDiagnosticsVersion = 1" in host,
          "R817 firmware and host pin the same command-scoped 72-byte v1 status block")
    check("note_data_tx_refused(dev);" in strm
          and "tx_refused_count" in hdr and "tx_refused_window_count" in hdr
          and "tx_refused_last_us" in hdr
          and "ENF_STATUS_DIAG_TX_REFUSAL_SEEN" in ctl
          and "reset_window" in ctl,
          "R817 each refused DATA send is timed/counted, and GET_STATUS snapshots then optionally rebases the interval")
    check("ENF_STATUS_DIAG_ADC_STAGE_VALID" in ctl
          and "adc_stage_window_high_water" in dev
          and "adc_stage_high_water" in ctl,
          "R817 current grid backlog and session/window ADC-stage high-water remain distinct")
    check("TCP_SND_BUF" in port
          and port.count("port_tcp_sndbuf_observe(pcb);") >= 3
          and "tcp_sndbuf(pcb)" in port
          and "stream_tx_diagnostics" in hdr,
          "R817 STM32 samples actual lwIP free bytes before/after sends and at status time, tracking run/window peaks")
    check("TryParseStatus" in host
          and "GetStatus(bool resetIntervalAfterRead)" in host_device
          and "R817 GET_STATUS:" in host_tests
          and "public device query" in host_device_tests
          and "r817_status_telemetry_tests();" in th,
          "R817 parser/API and firmware wire/reset tests are both wired into their batteries")

    print("")
    print("mirror_r661_contracts: %d/%d laws hold"
          % (_n[0] - len(_bad), _n[0]))
    for b in _bad:
        print("  FAILED: " + b)
    return 1 if _bad else 0


if __name__ == "__main__":
    sys.exit(main())
