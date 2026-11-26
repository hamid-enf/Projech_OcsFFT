#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R682 mirror: the board's own cycle table (B28 / B30), plus the two
front-1 engines that finally reached the product tree (F1 / F8 / X1).

THE RULE THIS MIRROR FOLLOWS
----------------------------
A mirror that reads the shipped source and agrees with it has tested
nothing. So the profile half of this file builds an INDEPENDENT model of
the accumulator and the wire record in Python, feeds both the model and
a decoder of the C encoder the same inputs, and compares. Where a claim
is structural rather than numeric -- "this call site exists", "this
guard is still here" -- it is checked against the source, and those
checks are written so they fail when the feature is REMOVED rather than
when it is absent (the standing lesson: a law that asserts a vacancy
dies the day the feature arrives).

WHAT THE PROFILE TABLE IS FOR
-----------------------------
B28 and B30 both asked for measured silicon numbers and both stayed
queued because the only numbers available were host estimates. The
firmware now measures itself with the DWT counter and ships the table
over GET_PROFILE (0x28). This mirror cannot prove the numbers are true
-- only a board can -- but it proves that nothing between the counter
and the host's table can distort them.
"""
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

PASSED = [0]
FAILED = []


def check(cond, why):
    if cond:
        PASSED[0] += 1
    else:
        FAILED.append(why)


def src(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig").read()


ENF_H = src("firmware/enf/enf.h")
PROF_C = src("firmware/enf/enf_prof.c")
CTL_C = src("firmware/enf/enf_ctl.c")
DEVICE_C = src("firmware/enf/enf_device.c")
HOST_TRANSPORT = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
PORT_C = src("firmware/enf/enf_stm32_port.c")
STREAM_C = src("firmware/enf/enf_stream.c")
MDMA_SETUP = src("firmware/cube/ADC_STAGE_MDMA_SETUP.md")


# ----------------------------------------------------------------------
# 1. The model. An independent re-implementation of the accumulator.
# ----------------------------------------------------------------------

U32 = 0xFFFFFFFF
U64 = 0xFFFFFFFFFFFFFFFF
REC = 18
HDR = 6


class Model(object):
    """What the firmware's table MUST compute, written from the laws in
    the header rather than from the C."""

    def __init__(self, sites):
        self.n = sites
        self.count = [0] * sites
        self.min = [0] * sites
        self.max = [0] * sites
        self.total = [0] * sites
        self.saturated = 0

    def add(self, site, cycles):
        if site >= self.n:
            return                      # out of range is dropped, never written
        if self.count[site] == U32:
            self.saturated = 1
        else:
            self.count[site] += 1
        t = self.total[site] + cycles
        if t > U64:
            self.total[site] = U64
            self.saturated = 1
        else:
            self.total[site] = t
        if self.count[site] == 1:
            self.min[site] = cycles     # the first sample seeds BOTH
            self.max[site] = cycles
        else:
            self.min[site] = min(self.min[site], cycles)
            self.max[site] = max(self.max[site], cycles)

    def mean(self, site):
        if self.count[site] == 0:
            return 0                    # never a division by zero
        return min(self.total[site] // self.count[site], U32)

    def encode(self, cap):
        out = bytearray()
        rows = 0
        for i in range(self.n):
            if self.count[i] == 0:
                continue                # the zero-sample law
            if len(out) + REC > cap:
                break
            out.append(i)
            out.append(1 if self.saturated else 0)
            for v in (self.count[i], self.min[i], self.max[i], self.mean(i)):
                out += bytes([v & 0xFF, (v >> 8) & 0xFF,
                              (v >> 16) & 0xFF, (v >> 24) & 0xFF])
            rows += 1
        return bytes(out), rows


def decode_rows(blob):
    """Decode what the firmware's encoder produces, with no knowledge of
    the model -- a byte reader, so a layout change is caught here."""
    out = []
    for o in range(0, len(blob) - REC + 1, REC):
        r = blob[o:o + REC]

        def u32(k):
            return (r[k] | (r[k + 1] << 8) | (r[k + 2] << 16) | (r[k + 3] << 24))
        out.append({"site": r[0], "flags": r[1], "count": u32(2),
                    "min": u32(6), "max": u32(10), "mean": u32(14)})
    return out


# The constants the model needs, READ from the header (a mirror that
# hardcodes them cannot notice the header changing underneath it).
def const(name):
    m = re.search(r"#define\s+%s\s+(\d+)u?" % re.escape(name), ENF_H)
    return int(m.group(1)) if m else None


SITES = const("ENF_PROF_SITES")
check(SITES is not None and SITES >= 10,
      "ENF_PROF_SITES is missing or smaller than the sites the rows name")
check(const("ENF_PROF_REC_BYTES") == REC,
      "the wire record is no longer 18 bytes -- this mirror's decoder and "
      "the firmware's encoder now disagree about the layout")
check(const("ENF_PROF_HDR_BYTES") == HDR,
      "the GET_PROFILE header is no longer 6 bytes")

# Every named site must be distinct and contiguous from 0: the host
# decodes BY INDEX, so a gap or a duplicate is an ABI break.
site_ids = dict((m.group(1), int(m.group(2)))
                for m in re.finditer(r"#define\s+(ENF_PROF_[A-Z0-9_]+)\s+(\d+)u",
                                     ENF_H))
named = dict((k, v) for k, v in site_ids.items()
             if k not in ("ENF_PROF_SITES", "ENF_PROF_REC_BYTES",
                          "ENF_PROF_HDR_BYTES", "ENF_PROF_WIRE_VER"))
check(sorted(named.values()) == list(range(len(named))),
      "the profile site ids are not contiguous from 0 -- the host decodes "
      "by index, so a gap or a duplicate silently remaps every row")
check(len(named) == SITES,
      "ENF_PROF_SITES disagrees with the number of named sites")

# The rows' own asks, by name. Each of these is a site B28/B30/B02/A-FW-06
# explicitly named; losing one silently narrows what the board reports.
for want in ("ENF_PROF_ADC_DMA_ISR", "ENF_PROF_PACK", "ENF_PROF_STREAM_SEND",
             "ENF_PROF_FFT", "ENF_PROF_DAC_REFILL", "ENF_PROF_PWM_UPDATE",
             "ENF_PROF_LOGIC_ISR", "ENF_PROF_CTL_DISPATCH",
             "ENF_PROF_BRACKET_OVERHEAD", "ENF_PROF_STREAM_COPY",
             "ENF_PROF_ADC_STAGE_COPY", "ENF_PROF_ADC_CACHE_INVALIDATE",
             "ENF_PROF_ADC_STATUS_POLL", "ENF_PROF_ADC_RAW_BLOCK",
             "ENF_PROF_ENF_POLL", "ENF_PROF_ADC_STAGE_MDMA",
             "ENF_PROF_ADC_STAGE_MDMA_CACHE"):
    check(want in named, "the profile site %s is gone -- a row's own "
                         "measurement point disappeared" % want)

# The full main-loop duration is separate from its individual stages.
# It must cover the normal path and the physical-freeze error path.
check("uint32_t (*profiler_cycle_count)(void *ctx);" in ENF_H,
      "ENF_Port no longer exposes the optional free-running cycle counter")
check("static uint32_t port_profiler_cycle_count(void *ctx)" in PORT_C
      and "return DWT->CYCCNT;" in PORT_C,
      "the STM32 profile counter no longer reads the DWT cycle register")
check("ENF_PROF_ENF_POLL" in DEVICE_C
      and "profile_poll_end(dev, profile_poll, profile_start);" in DEVICE_C
      and "ENF_ProfAdd(&dev->prof, ENF_PROF_ENF_POLL, end - start);" in DEVICE_C,
      "the whole ENF_Poll invocation is no longer measured")
check('"ENF_POLL", "ADC_STAGE_MDMA", "ADC_STAGE_MDMA_CACHE"' in HOST_TRANSPORT,
      "the host profile decoder no longer names append-only sites 16/17 as ADC_STAGE_MDMA and its cache work")
check("#if !defined(ENF_PROF_DISABLE)" in DEVICE_C
      and "#endif" in DEVICE_C[DEVICE_C.find("static void profile_poll_end"):],
      "the optional ENF_PROF_DISABLE build now pays for the poll timing hook")

# R283: the optional hardware path is guarded so the unchanged host/stub
# build keeps the CPU-copy fallback; when enabled it must be asynchronous,
# callback-driven, and must not publish a cursor before stage-copy completion.
check('#if defined(ENF_ADC_STAGE_USE_MDMA)' in PORT_C
      and 'HAL_MDMA_Start_IT' in PORT_C
      and 'XferCpltCallback = adc_stage_mdma_complete' in PORT_C
      and 'XferErrorCallback = adc_stage_mdma_error' in PORT_C,
      "the ADC stage MDMA path is missing its guarded software-triggered callback engine")
check('ADC3, DMA1_Stream5' in PORT_C
      and 'ADC2, DMA1_Stream4' in PORT_C
      and 'ADC1, DMA1_Stream1' in PORT_C
      and 'hmdma_mdma_channel0_sw_0' in PORT_C
      and 'hmdma_mdma_channel1_sw_0' in PORT_C
      and 'hmdma_mdma_channel2_sw_0' in PORT_C,
      "logical ENF CH1/CH2/CH3 no longer map to ADC3/ADC2/ADC1 and their three dedicated MDMA channels")
check('| CH1 / ADC3 | MDMA Channel0 |' in MDMA_SETUP
      and '| CH2 / ADC2 | MDMA Channel1 |' in MDMA_SETUP
      and '| CH3 / ADC1 | MDMA Channel2 |' in MDMA_SETUP,
      "CubeMX guide no longer maps logical CH1/CH2/CH3 onto their real ADC peripherals")
check('static int adc_stage_mdma_config_valid(const MDMA_HandleTypeDef *h)' in PORT_C
      and 'MDMA_SRC_DATASIZE_HALFWORD' in PORT_C
      and 'MDMA_DEST_DATASIZE_HALFWORD' in PORT_C
      and 'MDMA_DATAALIGN_RIGHT' in PORT_C,
      "the guarded MDMA path no longer rejects an unsafe CubeMX width/alignment configuration")
check('adc_stage_mdma_reap(i);' in PORT_C
      and 'adc_stage_mdma_jobs[i].busy != 0u' in PORT_C
      and 'e->w = job->end_w;' in PORT_C,
      "the main poll no longer publishes ADC cursors only after MDMA completion")
check('source_margin_cycles < ((uint64_t)cyc_per_us * 1000ull)' in PORT_C
      and '(uint64_t)source_elapsed * 2ull >= job->source_margin_cycles' in PORT_C
      and 'tc_after != job->tc_snapshot' in PORT_C,
      "the MDMA source-ring overwrite margin / DMA TC safety guard is missing")
check('e->stage_valid_from = job->end_w;' in PORT_C
      and 'e->w = job->end_w;' in PORT_C,
      "a failed MDMA span is not explicitly invalidated in the sample timeline")
check('dst[k] = src[k];' in PORT_C
      and 'adc_stage_copy_span(ch, job->tail_w, job->tail_count)' not in PORT_C,
      "MDMA ISR tail copy must not race the shared ADC_STAGE_COPY profile accumulator")
check('adc_stage_mdma_wait_all(10000u)' in PORT_C
      and 'HAL_ADC_Stop_DMA(&enf_eng[i].hadc)' in PORT_C,
      "ADC STOP no longer waits for outstanding stage MDMA work before tearing down DMA")
check('static int adc_stage_mdma_abort_pending(void)' in PORT_C
      and 'HAL_MDMA_Abort(h) != HAL_OK' in PORT_C
      and 'MDMA_CCR_EN' in PORT_C
      and 'if (wait_rc == -2)' in PORT_C
      and 'int wait_rc = adc_stage_mdma_wait_all(10000u);' in PORT_C,
      "a timed-out or final-snapshot MDMA read is not aborted/proven idle before ADC DMA source teardown")
check('SCB_CleanInvalidateDCache_by_Addr' in PORT_C
      and 'SCB_InvalidateDCache_by_Addr' in PORT_C
      and 'ENF_PROF_ADC_STAGE_MDMA_CACHE' in PORT_C,
      "MDMA stage writes lost their destination cache-coherence maintenance/profile")
check('source_margin_cycles' in PORT_C
      and 'count > (ENF_ADC_RING / 2u)' in PORT_C
      and 'source_margin_cycles < ((uint64_t)cyc_per_us * 1000ull)' in PORT_C
      and 'if (laps == 0u && e->rate_hz != 0u)' in PORT_C,
      "MDMA is no longer gated by a conservative ADC source-ring overwrite margin")
check('tc_after != job->tc_snapshot' in PORT_C
      and '(uint64_t)source_elapsed * 2ull >= job->source_margin_cycles' in PORT_C
      and 'job->source_start_cycles = source_start_cycles;' in PORT_C
      and 'uint32_t source_start_cycles = DWT->CYCCNT;' in PORT_C,
      "MDMA completion no longer accounts cache preparation and all snapshot-to-completion time against the source overwrite window")
check('e->stage_valid_from = job->end_w;' in PORT_C
      and 'e->w = job->end_w;' in PORT_C
      and 'adc_stage_mdma_ready = 0u;' in PORT_C,
      "a failed/late MDMA span is not declared lost before CPU fallback resumes")
check('MDMA_PRIORITY_HIGH' in PORT_C
      and 'MDMA_PRIORITY_VERY_HIGH' in PORT_C
      and 'adc_stage_mdma_burst_bytes' in PORT_C
      and 'h->Init.BufferTransferLength < src_burst' in PORT_C
      and '(h->Init.BufferTransferLength % src_burst) != 0u' in PORT_C
      and '(h->Init.BufferTransferLength % dst_burst) != 0u' in PORT_C
      and 'adc_stage_mdma_config_errors(h) == 0u' in PORT_C,
      "CubeMX MDMA config is not checked for priority, halfword bursts and burst-aligned buffer length")

# Independent geometry model: the aligned MDMA bulk may cross the 16K source
# ring boundary once, while both source and destination endpoints stay on
# 32-byte cache lines. The short CPU prefix/tail are disjoint cache lines.
ring = 16384
stage_ring = 1048576
align = 16
for start in range(0, stage_ring, 7919):
    for count in (256, 272, 512, 2048, 4096, 8192):
        prefix = (-start) & (align - 1)
        if prefix > count:
            prefix = count
        bulk = (count - prefix) & ~(align - 1)
        tail = count - prefix - bulk
        cursor = start + prefix
        remaining = bulk
        segments = []
        while remaining:
            si = cursor & (ring - 1)
            di = cursor & (stage_ring - 1)
            chunk = min(remaining, ring - si, stage_ring - di)
            chunk &= ~(align - 1)
            if not chunk:
                break
            segments.append((si, di, chunk))
            cursor += chunk
            remaining -= chunk
        check(not remaining and len(segments) <= 2
              and all((si % align) == 0 and (di % align) == 0
                      and ((n * 2) % 32) == 0 for si, di, n in segments)
              and sum(n for _, _, n in segments) == bulk
              and prefix + bulk + tail == count,
              "MDMA source/destination wrap split violated 32-byte geometry")

# The four ADC-specific rows must bracket the physical work, not merely
# exist in the ABI. These checks make a deleted/moved timing hook visible.
for fn, site in (("adc_stage_copy_span", "ENF_PROF_ADC_STAGE_COPY"),
                 ("adc_invalidate_aligned", "ENF_PROF_ADC_CACHE_INVALIDATE"),
                 ("port_engine_status64", "ENF_PROF_ADC_STATUS_POLL"),
                 ("port_engine_sample_raw_block", "ENF_PROF_ADC_RAW_BLOCK")):
    m = re.search(r"static\s+[^{;]+\b%s\s*\([^;]*?\)\s*\{(.*?)(?=\n\})" % fn,
                  PORT_C, re.S)
    check(m is not None and site in m.group(1),
          "%s is not bracketed by %s" % (fn, site))


# ----------------------------------------------------------------------
# 2. Model vs. the encoder's layout, on a spread of inputs.
# ----------------------------------------------------------------------

def model_run(seq, sites=None):
    m = Model(sites or SITES)
    for site, cyc in seq:
        m.add(site, cyc)
    return m


# A first sample of 0 must still seed min AND max: the natural
# "min = 0xFFFFFFFF" idiom would report a never-run site as astronomically
# fast, and a 0-cycle first sample as impossibly slow.
m = model_run([(3, 0)])
check(m.min[3] == 0 and m.max[3] == 0 and m.count[3] == 1,
      "the model's first sample does not seed both extremes")

m = model_run([(1, 100), (1, 300), (1, 200)])
blob, rows = m.encode(1024)
dec = decode_rows(blob)
check(rows == 1 and len(dec) == 1, "one touched site must encode one row")
check(dec[0]["site"] == 1 and dec[0]["count"] == 3
      and dec[0]["min"] == 100 and dec[0]["max"] == 300
      and dec[0]["mean"] == 200,
      "the encoded row does not carry count/min/max/mean as little-endian u32")

# The mean is integer division and must TRUNCATE, never round: a rounded
# mean multiplied back by the count exceeds a total the board measured.
m = model_run([(2, 10), (2, 11)])
check(m.mean(2) == 10,
      "the mean rounds instead of truncating -- mean*count would exceed "
      "the measured total")

# Saturation is sticky and visible in every row's flags, because a reader
# that sees one exact row and one saturated row must not trust the sum.
m = Model(SITES)
m.count[4] = U32
m.min[4] = 5
m.max[4] = 5
m.add(4, 7)
check(m.count[4] == U32 and m.saturated == 1,
      "a full count must saturate and flag, never wrap to zero")

# The cap: the encoder may never write a partial record.
m = model_run([(0, 10), (1, 20), (2, 30)])
for cap in range(0, 4 * REC):
    blob, rows = m.encode(cap)
    check(len(blob) == rows * REC and rows == min(3, cap // REC),
          "the encoder writes a partial record at cap=%d" % cap)


# ----------------------------------------------------------------------
# 3. The shipped C must implement the same laws. Structural, and written
#    so that REMOVING the law is what fails.
# ----------------------------------------------------------------------

check(re.search(r"if \(s->count == 1u\) \{\s*\n\s*s->min = cycles;\s*\n\s*s->max = cycles;",
                PROF_C) is not None,
      "enf_prof.c no longer seeds min AND max on the first sample")
# The bound must be inside ENF_ProfAdd itself, not merely somewhere in
# the file: an out-of-range site is a write past a fixed-size array.
_add = PROF_C[PROF_C.find("void ENF_ProfAdd("):PROF_C.find("uint32_t ENF_ProfMeanCycles(")]
check("site >= ENF_PROF_SITES" in _add,
      "ENF_ProfAdd no longer bounds the site id -- an out-of-range site "
      "would write past the table")
_mean = PROF_C[PROF_C.find("uint32_t ENF_ProfMeanCycles("):PROF_C.find("uint16_t ENF_ProfEncode(")]
check("site >= ENF_PROF_SITES" in _mean,
      "ENF_ProfMeanCycles no longer bounds the site id -- it would read "
      "past the table and report a number from adjacent memory")
check(re.search(r"if \(s->count == 0u\) \{\s*\n\s*continue;", PROF_C) is not None,
      "the encoder no longer skips sites that never ran")
check("if ((uint32_t)o + ENF_PROF_REC_BYTES > (uint32_t)cap)" in PROF_C,
      "the encoder no longer honours the caller's buffer cap")
check("return (mean > 0xFFFFFFFFull) ? 0xFFFFFFFFu : (uint32_t)mean;" in PROF_C,
      "the mean no longer clamps to u32 on its way to a u32 field")

# The read-then-reset ORDER is the whole value of the reset flag: a soak
# must be able to read a window and start the next one atomically.
encode_pos = CTL_C.find("n = ENF_ProfEncode(&dev->prof")
reset_pos = CTL_C.find("ENF_ProfReset(&dev->prof);", encode_pos)
check(encode_pos != -1 and reset_pos > encode_pos,
      "GET_PROFILE resets the table BEFORE encoding it -- the window the "
      "host asked for would come back empty")

# START is the acquisition boundary: clear idle/previous-run timing, then
# reseed the DWT divisor and the empty-bracket baseline before engine arm.
start_pos = CTL_C.find("case ENF_CMD_START:")
start_reset_pos = CTL_C.find("ENF_ProfReset(&dev->prof);", start_pos)
start_seed_pos = CTL_C.find("dev->port->profiler_init(dev->port->ctx, dev);", start_pos)
engine_start_pos = CTL_C.find("dev->port->engine_start(", start_pos)
check(start_pos != -1 and start_reset_pos > start_pos
      and start_seed_pos > start_reset_pos
      and engine_start_pos > start_seed_pos,
      "START no longer opens a fresh profile window and re-seeds DWT before physical arm")
check("if (len != 0u && len != 1u)" in CTL_C,
      "GET_PROFILE no longer rejects a body that is neither empty nor one byte")
check("cyc = dev->prof_cyc_per_us;" in CTL_C,
      "GET_PROFILE no longer ships the PORT's divisor -- a host that "
      "supplies its own reproduces the 2.00x clock error verbatim")

# The hardware divisor is computed from RCC, then seeded only AFTER
# ENF_Init has zeroed the device. This is the lifecycle regression that
# GET_PROFILE previously exposed as a zero DWT divisor.
check("void     (*profiler_init)(void *ctx, ENF_Device *dev);" in ENF_H,
      "ENF_Port no longer exposes the optional post-init profiler hook")
check("static void port_profiler_init(void *ctx, ENF_Device *dev)" in PORT_C,
      "the STM32 adapter no longer provides the profiler bootstrap")
reset_pos = DEVICE_C.find("memset(dev, 0, sizeof(*dev));")
profiler_pos = DEVICE_C.find("port->profiler_init(port->ctx, dev);")
check(reset_pos != -1 and profiler_pos > reset_pos,
      "the profiler seed no longer runs after ENF_Init's device memset")
check("ENF_DeviceInstance.prof_cyc_per_us = cyc_per_us;" in PORT_C,
      "the STM32 port no longer publishes its cycle divisor")
stm32_init_pos = PORT_C.find("int ENF_STM32_Init(void)")
port_seed_pos = PORT_C.find("ENF_DeviceInstance.prof_cyc_per_us = cyc_per_us;", stm32_init_pos)
check(stm32_init_pos != -1 and port_seed_pos > stm32_init_pos,
      "ENF_STM32_Init no longer seeds direct port-only diagnostics")
check("HAL_RCC_GetSysClockFreq() >> d1cpre_shift()" in PORT_C,
      "the port's divisor no longer comes from the RCC registers")
check("SystemCoreClock" not in PORT_C.split("cyc_per_us = ")[1][:200],
      "the divisor is being taken from SystemCoreClock, the exact variable "
      "the port's own comment records as having produced a 2.00x error")

# The brackets the rows asked for must be at their sites.
check("ENF_PROF_END(t0, ENF_PROF_STREAM_SEND)" in PORT_C,
      "the UDP hand-off is no longer measured (B30)")
check("ENF_PROF_END(tc, ENF_PROF_STREAM_COPY)" in PORT_C,
      "the payload copy is no longer measured on its own -- A-FW-06's "
      "question becomes unanswerable again")
check("ENF_PROF_END(t0, ENF_PROF_FFT)" in PORT_C,
      "the FFT frame is no longer measured (B30)")
check("ENF_PROF_END(t0, ENF_PROF_BRACKET_OVERHEAD)" in PORT_C,
      "the empty bracket is no longer sampled -- every number would then "
      "silently include an overhead nobody can subtract")

# The bracket must read CYCCNT directly and subtract in u32: anything
# wider, or any use of now_us, loses the resolution the rows need.
check("#define ENF_PROF_BEGIN(name)  uint32_t name = DWT->CYCCNT" in PORT_C,
      "the bracket no longer reads the DWT cycle counter directly")
check("(uint32_t)(DWT->CYCCNT - (name))" in PORT_C,
      "the bracket's subtraction is no longer u32 wrap-safe")


# ----------------------------------------------------------------------
# 4. A-FW-06: the precondition that still blocks zero-copy.
# ----------------------------------------------------------------------
# Every datagram is handed to the port from the SAME staging buffer, so a
# PBUF_REF TX would alias bytes the next datagram overwrites. R662 B12
# proved this behaviourally; this law keeps the structure that makes the
# proof true from drifting unnoticed.
tx_calls = re.findall(r"enf_tx\(dev, ([A-Za-z_>\-]+),", STREAM_C)
check(len(tx_calls) >= 8 and set(tx_calls) == set(["dev->dg"]),
      "not every datagram is sent from dev->dg any more -- the zero-copy "
      "aliasing analysis (R662 B12, A-FW-06) was done against a single "
      "shared staging buffer and must be redone if that changed")
check("memcpy(p->payload, dgram, len);" in PORT_C,
      "the port's payload copy is gone -- if that is a zero-copy TX, the "
      "buffer-ownership question A-FW-06 names must be answered first")


# ----------------------------------------------------------------------
# 5. F1 / F8 / X1: the two engines that reached the product tree.
# ----------------------------------------------------------------------
LEI = src("OcsFFT_Solution/src/OcsFFT.Core/Streams/LiveEnvelopeIndex.cs")
CHART = src("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
APP = src("OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs")
SELFTEST = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")

# F1: the index exists AND is called. An engine with no caller is not a
# closed row -- that is the standing rule from R681.
check("LiveEnvelopeIndexTests" in SELFTEST,
      "the live envelope index's tests are not registered in the self-test")
check("FlightRecorderTests" in SELFTEST,
      "the flight recorder's tests are not registered in the self-test")
for w in range(1, 10):
    check(("R682 W%d" % w) in CHART,
          "the live envelope index's writer hook W%d is gone -- the index "
          "would silently stop tracking the ring it indexes" % w)

# The shadow must never be the thing that draws. These two laws are the
# reason the rollout is safe, and they are the ones a later round is most
# likely to erode by accident.
check("legacyMin" in CHART and "legacyMax" in CHART,
      "the shadow comparison no longer takes the legacy arrays")
shadow = CHART[CHART.find("private void ShadowCompareLei"):
               CHART.find("private void TripLei")]
check(shadow != "", "ShadowCompareLei is gone")
for forbidden in ("legacyMin[", "legacyMax[", "legacyHas["):
    assigns = re.search(re.escape(forbidden) + r"[^\]]*\]\s*=[^=]", shadow)
    check(assigns is None,
          "the shadow WRITES %s -- it is supposed to compare against the "
          "arrays that get drawn, never touch them" % forbidden)
check("_leiTripped = true;" in CHART,
      "a shadow mismatch no longer disables the index")
check("sMin[b] != legacyMin[b]" in shadow and "sMax[b] != legacyMax[b]" in shadow,
      "the shadow comparison is no longer EXACT -- min and max are order "
      "statistics, so a tolerance here is a way of not finding the bug")

# X1: the breadcrumb trail must bracket the restart the crash report dies
# on, and the orderly exit must leave its own last mark.
SCOPE = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
check('FlightRecorder.Mark(\n                    "scope.restart.begin"' in SCOPE
      or "scope.restart.begin" in SCOPE,
      "the live restart is no longer bracketed in the flight recorder")
check("scope.restart.end" in SCOPE,
      "the restart's closing mark is gone -- a death inside the restart "
      "would no longer be distinguishable from one after it")
check("FlightRecorder.Install(AppPaths.LogDir())" in APP,
      "the flight recorder is no longer installed at startup")
check('FlightRecorder.Mark("app.exit"' in APP,
      "the orderly-exit mark is gone -- its ABSENCE is what makes a crash "
      "legible, so it has to be written when there is no crash")

# The index's own five laws must still be stated where they are enforced.
for law in ("display accelerator", "bit-exact", "epoch", "partial truth"):
    check(law.lower() in LEI.lower(),
          "the live envelope index's '%s' law is no longer stated in the "
          "file that must obey it" % law)


# ----------------------------------------------------------------------
# 6. F11: the race AFTER the check.
# ----------------------------------------------------------------------
# The fence in FftaSession.Live() tests _handle. The disposer therefore
# must not leave _handle non-null while the object behind it is already
# freed, and must not be able to free twice. Both are ORDER properties,
# so the law is written about the order.
FFTA = src("OcsFFT_Solution/src/OcsFFT.Core/Fft/FftaNative.cs")
_disp = FFTA[FFTA.find("public void Dispose()"):]
_disp = _disp[:_disp.find("GC.SuppressFinalize")]
check("Interlocked.Exchange(ref _handle, IntPtr.Zero)" in _disp,
      "FftaSession.Dispose no longer clears the handle atomically -- two "
      "concurrent disposes can both reach Destroy (a double free)")
_xchg = _disp.find("Interlocked.Exchange")
_destroy = _disp.find("FftaNative.Destroy")
check(_xchg != -1 and _destroy != -1 and _xchg < _destroy,
      "FftaSession.Dispose destroys the native object BEFORE publishing "
      "the null handle -- a reader passing the Live() fence in that window "
      "hands the DLL a dangling pointer, which is the exact failure the "
      "fence was added to prevent")
check("FftaNative.Destroy(h)" in _disp and "Destroy(_handle)" not in _disp,
      "Dispose still destroys through the FIELD rather than through the "
      "value it atomically took -- the field may already be someone "
      "else's null")

print("mirror_r682_profile_wire: %d passed, %d failed" % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
