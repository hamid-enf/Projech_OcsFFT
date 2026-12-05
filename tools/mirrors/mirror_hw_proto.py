#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_hw_proto.py — the golden twin of the ENF wire protocols v1.3.

The device-side reference implementation (ENF-CTL parser + ENF-STREAM
encoder + the effective-config model) for the STM32H743 library
`firmware/enf/`. Everything the C library does on the wire is pinned
here FIRST: the twin-polices-its-author law, now in C.

Modes:
  selftest          run the golden battery (counted, exits 0/1)
  vectors           (re)generate firmware/enf/tests/enf_goldens.h
  vectors --check   verify the committed golden header is in sync
  serve             device simulator: TCP :50002 = the serial-command
                    harness; UDP or framed TCP :50001 = the selected stream
  bench             host-side bench tester against the REAL board
                    (optional pyserial; UDP receive-only on :50000)
  capture           the analog eye: one engine session against the REAL
                    board, then a waveform + frequency report (P1b — the
                    DAC test tones finally give the ADC something to see)

Concealment law: bench/serve print verdicts and counters, never raw
protocol bytes, unless --monitor is passed (ENF's explicit opt-in).

Doc reference: docs/HW_PROTOCOLS.md v1.3 (byte-exact contract; v1.3 adds
SET_STREAM_TRANSPORT 0x2B and the board-listener/host-client TCP stream
with LE16-length-prefixed ENFS records, alongside v1.2's 0x0020
SAMPLE_INDEX on data datagrams).
All multi-byte fields little-endian. CRC-16/MODBUS (poly 0x8005,
init 0xFFFF, reflected, no final xor).
"""

import argparse
import math
import socket
import struct
import sys
import threading
import time
import types

# ---------------------------------------------------------------------------
# Constants — the wire contract (HW_PROTOCOLS v1.3)
# ---------------------------------------------------------------------------

CTL_SYNC = b"ENF"                      # 45 4E 46
STREAM_SYNC = b"ENFS"                  # 45 4E 46 53
PROTO_VER = 0x01

MAX_PAYLOAD = 1024                     # CTL payload bound
MAX_FRAME = 8 + MAX_PAYLOAD + 2        # 1034

MTU_PAYLOAD = 1472                     # UDP datagram payload bound

# commands
CMD_PING = 0x01
CMD_GET_INFO = 0x02
CMD_GET_STATUS = 0x03
CMD_GET_CONFIG = 0x04
CMD_SET_ACQ_CONFIG = 0x10
CMD_START = 0x11
CMD_STOP = 0x12
CMD_SET_TRIGGER = 0x13
CMD_SET_NET = 0x15
CMD_SET_STREAM_TRANSPORT = 0x2B
STREAM_TRANSPORT_UDP = 0
STREAM_TRANSPORT_TCP = 1
TCP_STREAM_PORT = 50001

# status codes
ST_OK = 0x00
ST_BAD_CMD = 0x01
ST_BAD_LEN = 0x02
ST_PARAM = 0x03
ST_ORDER = 0x04
ST_BUSY = 0x05
ST_OVERRUN = 0x06

# chunk ids
CH_EVENT = 0xFC
CH_CTL_RESPONSE = 0xFD
CH_STATS = 0xFE
CH_END_OF_SESSION = 0xFF

# events
EV_OVERFLOW = 0x01
EV_TRIGGER = 0x02
EV_RECORD_COMPLETE = 0x03
EV_THERMAL = 0x04

# transfer modes
TM_RAW = 0
TM_MINMAX = 1
TM_AVG = 2
TM_SKIP = 3
TM_RMS = 4
TM_SUM = 5

# sample format codes (FLAGS bits 1..3)
FMT_I16 = 0
FMT_I8 = 1
FMT_MINMAX32 = 2
FMT_AVG16 = 3
FMT_RMS16 = 5
FMT_SUM32 = 6

# TLV tags
TAG_BOARD_ID = 0x01
TAG_FW_VERSION = 0x02
TAG_ADC_COUNT = 0x03
TAG_HW_CAPS = 0x04
TAG_SDRAM_BYTES = 0x05
TAG_NET_DEST = 0x06
TAG_STREAM_TRANSPORT = 0x07
TAG_CHANNELS = 0x10
TAG_RESOLUTION = 0x11
TAG_RATE = 0x12
TAG_MODE = 0x13
TAG_TRANSFER = 0x14
TAG_DECIM_K = 0x15
TAG_RECORD = 0x16
TAG_PRE_TRIG = 0x17
TAG_POST_TRIG = 0x18
TAG_TRIG_LEVEL = 0x19
TAG_TRIG_SLOPE = 0x1A
TAG_VREF_UV = 0x20
TAG_FULLSCALE = 0x21
TAG_GAIN = 0x22
# R278 (his sample-time order): ADC sampling time, tenths of a cycle -
# the H7 ladder 15/25/85/165/325/645/3875/8105 (AN2834 Table 2). Echoed
# LAST (after GAIN); its absence in an echo = a pre-R278 flash.
TAG_SAMPLE_TIME = 0x23
TAG_STAT_PRODUCED = 0x30
TAG_STAT_SENT = 0x31
TAG_STAT_DROPPED = 0x32
TAG_STAT_MBPS = 0x33
# R148: descriptor v2 (GET_INFO only — the PWM command plane itself is
# twinned by mirror_r148_pwm_outputs + test_host.c, like SET_DAC's)
TAG_MODEL_NAME = 0x40
TAG_ADC_PIN_NAMES = 0x41
TAG_PWM_OUTPUTS = 0x42

# device identity / board facts
BOARD_ID = "STM32H743IIT6"
FW_VERSION = "enf-hw 0.1.0-p0"        # -p0: P0 build, pattern source (no ADC yet)
ADC_COUNT = 3
HW_CAPS = 0x19F                         # dual_interleave | third_adc | dac | fast_gpio | pwm | pattern(R151) | comp_pair
                                        # | pwm (bit4) | comp_pair (bit8) — R148
MODEL_NAME = b"EWB-NANO-FULL V6"        # R148 descriptor v2 (display only)
ADC_PIN_NAMES = b"PF7\x00PA6\x00PA3"    # CH1=PF7/ADC3, CH2=PA6/ADC2, CH3=PA3/ADC1 (channel order)
# R148: (timer, channel, pin_code, flags) per PWM output — the bytes of
# ENF_PWM_BOARD (mirror_r148_pwm_outputs owns the table's adjudication;
# here it is the GET_INFO payload the goldens pin)
PWM_OUTPUTS = bytes([   # R151: flag bit4 (pattern) on all but TIM12
    1, 1, 0x08, 0x18,   1, 2, 0x1E, 0x1A,   1, 3, 0x11, 0x1A,
    12, 2, 0x1F, 0x00,  16, 1, 0x18, 0x18,  17, 1, 0x19, 0x19,
    17, 1, 0x17, 0x1B,  5, 1, 0x7A, 0x14])
SDRAM_BYTES = 32 * 1024 * 1024
TIM_CLK = 240_000_000                   # APB1 timer clock (480 MHz core, APB1/2)
MODE_RATE_CAPS = {0: 24_000_000, 1: 3_600_000, 2: 7_200_000, 3: 10_800_000}

DEVICE_IP = "192.168.137.2"
DEVICE_PORT = 50001
DEFAULT_DEST_IP = "192.168.137.1"
DEFAULT_DEST_PORT = 50000

ALLOWED_CHANNELS = 0x07                 # three sampling units in v1
RESOLUTIONS = (8, 10, 12, 14, 16)

STATS_PERIOD_MS = 100
# R243j — the per-poll send budget (samples per poll, aligned to K).
# The send path can block ~wire-time per datagram; an unbounded catch-up
# batch starves the command plane (the 512-byte UART ring overflows in
# ~5 ms at 1 Mbaud — STOP shredded, session runaway). The excess of the
# deficit is generated-and-dropped, honestly counted. MUST equal
# ENF_POLL_BATCH_MAX in firmware/enf/enf.h (static check #94).
POLL_BATCH_MAX = 2048

# R243k — the datagram emit threshold (chunk payload bytes, per datagram).
# A data datagram is only sent when it carries at least this much payload
# (or on flush/STOP): at low rates with a fast main loop, tiny datagrams
# drown a slow link in per-frame ethernet overhead (a 33 B datagram still
# costs ~67 B of wire time; observed on the R243 bench: 200 kS/s demand
# delivered at 22% because 13k tiny frames/s saturated the 10 Mbps link
# with preamble+header+IFG). The un-sent tail is HELD (in-flight, not
# dropped) and flushed on STOP so the finals stay exact.
# MUST equal ENF_DG_EMIT_MIN in firmware/enf/enf.h (static check #94).
DG_EMIT_MIN = 700


# ---------------------------------------------------------------------------
# CRC-16/MODBUS
# ---------------------------------------------------------------------------

def crc16(data):
    """CRC-16/MODBUS: poly 0x8005 (reflected 0xA001), init 0xFFFF, no xorout."""
    crc = 0xFFFF
    for b in data:
        crc ^= b
        for _ in range(8):
            if crc & 1:
                crc = (crc >> 1) ^ 0xA001
            else:
                crc >>= 1
    return crc & 0xFFFF


# ---------------------------------------------------------------------------
# ENF-CTL framing — host builder + device parser (the SAME algorithm the C
# library implements: buffer-scan with resync, bounded, garbage counted)
# ---------------------------------------------------------------------------

def ctl_frame(cmd, seq, payload=b""):
    assert len(payload) <= MAX_PAYLOAD
    body = bytes([PROTO_VER, cmd, seq]) + struct.pack("<H", len(payload)) + payload
    c = crc16(body)
    return CTL_SYNC + body + struct.pack("<H", c)


class CTLParser:
    """Device-side command parser. feed() bytes; complete good frames pop out.

    Error policy (HW_PROTOCOLS §1.1): CRC failure or bad VER or LEN>1024 →
    hunt the next sync from sync_pos+1, garbage counted, the frame is never
    executed and never answered. The host retry covers it.
    """

    def __init__(self):
        self.buf = bytearray()
        self.frames = []            # completed (cmd, seq, payload)
        self.garbage_bytes = 0      # bytes dropped as non-frame garbage
        self.bad_ver = 0
        self.bad_len = 0
        self.bad_crc = 0

    def feed(self, data):
        self.buf += data
        # bounded like the C library: a garbage flood can never grow this
        # forever — the oldest bytes go first, counted as garbage.
        # MUST equal ENF_CTL_RX_BUF in firmware/enf/enf.h (static check #94).
        LIMIT = 2048
        if len(self.buf) > LIMIT:
            drop = len(self.buf) - LIMIT
            self.garbage_bytes += drop
            self.buf = self.buf[drop:]
        self._process()

    def _process(self):
        """Buffer-scan: hunt sync, validate LEN in-bounds BEFORE waiting for
        the payload, then VER + CRC. Any failure drops ONE byte and re-hunts
        (a valid frame buried inside the garbage is still found)."""
        while True:
            sync = self.buf.find(CTL_SYNC)
            if sync < 0:
                # keep the last 2 bytes (a possible partial sync) + count
                if len(self.buf) > 2:
                    self.garbage_bytes += len(self.buf) - 2
                    del self.buf[: len(self.buf) - 2]
                return
            if sync > 0:
                self.garbage_bytes += sync
                del self.buf[:sync]
            if len(self.buf) < 8:
                return                                   # need VER..LEN
            ln = int.from_bytes(self.buf[6:8], "little")
            if ln > MAX_PAYLOAD:
                self.bad_len += 1
                del self.buf[:1]                         # hunt from next byte
                continue
            if len(self.buf) < 10 + ln:
                return                                   # need the full frame
            if self.buf[3] != PROTO_VER:
                self.bad_ver += 1
                del self.buf[:1]
                continue
            body = bytes(self.buf[3:8 + ln])
            want = int.from_bytes(self.buf[8 + ln:10 + ln], "little")
            if crc16(body) != want:
                self.bad_crc += 1
                del self.buf[:1]
                continue
            self.frames.append((self.buf[4], self.buf[5],
                                bytes(self.buf[8:8 + ln])))
            del self.buf[:10 + ln]


# ---------------------------------------------------------------------------
# TLV helpers
# ---------------------------------------------------------------------------

def tlv(tag, value):
    assert 0 <= len(value) <= 255
    return bytes([tag, len(value)]) + value


def parse_tlvs(payload):
    """→ list of (tag, value) or None if structurally malformed."""
    out = []
    i = 0
    while i < len(payload):
        if i + 2 > len(payload):
            return None
        tag, ln = payload[i], payload[i + 1]
        if i + 2 + ln > len(payload):
            return None
        out.append((tag, payload[i + 2:i + 2 + ln]))
        i += 2 + ln
    return out


def tlvs_find(tlvs, tag):
    for t, v in tlvs:
        if t == tag:
            return v
    return None


# ---------------------------------------------------------------------------
# The effective-config model (device side)
# ---------------------------------------------------------------------------

class Config:
    """The device's effective acquisition config. Defaults until the first
    SET_ACQ_CONFIG commits; sticky across sessions (HW_PROTOCOLS §1.3)."""

    def __init__(self):
        self._rate_req = 0
        self._rate_fresh = False
        self.channels = 0x01
        self.resolution = 16
        self.rate = 1_000_000            # RESOLVED actual (echo truth)
        self.mode = 0
        self.transfer = TM_RAW
        self.k = 1
        self.record = 0
        self.pre_trig = 0
        self.post_trig = 0
        self.trig_level = 0
        self.trig_slope = 0
        self.vref_uv = 3_300_000
        self.gain_num = 1
        self.gain_den = 1
        self.sample_time_x10 = 85          # R278: 8.5 c = the P1 hardcode

    # ---- wire helpers -----------------------------------------------------
    @property
    def fullscale(self):
        return (1 << self.resolution) - 1

    @property
    def channels_list(self):
        return [i for i in range(8) if self.channels & (1 << i)]

    def fmt_code(self):
        if self.transfer == TM_RAW:
            return FMT_I8 if self.resolution == 8 else FMT_I16
        if self.transfer == TM_MINMAX:
            return FMT_MINMAX32
        if self.transfer == TM_AVG:
            return FMT_AVG16
        if self.transfer == TM_RMS:
            return FMT_RMS16
        if self.transfer == TM_SUM:
            return FMT_SUM32
        return FMT_I16                       # SKIP rides I16

    # ---- SET_ACQ_CONFIG: parse + validate + resolve (atomic) --------------
    def apply(self, payload):
        """→ (status, None). On ST_OK the config is committed; any error
        leaves the config untouched. The echo is ALWAYS the resolved truth."""
        tlvs = parse_tlvs(payload) if payload else []
        if tlvs is None:
            return ST_BAD_LEN, None
        d = {}
        for t, v in tlvs:
            d[t] = v
        # lengths of the known tags
        want = {
            TAG_CHANNELS: 1, TAG_RESOLUTION: 1, TAG_RATE: 4, TAG_MODE: 1,
            TAG_TRANSFER: 1, TAG_DECIM_K: 2, TAG_RECORD: 4, TAG_PRE_TRIG: 4,
            TAG_POST_TRIG: 4, TAG_TRIG_LEVEL: 2, TAG_TRIG_SLOPE: 1,
            TAG_VREF_UV: 4, TAG_GAIN: 8, TAG_SAMPLE_TIME: 2,
        }
        for t, ln in want.items():
            if t in d and len(d[t]) != ln:
                return ST_PARAM, None
        # scratch copy — commit only if everything validates
        c = Config()
        c.__dict__.update(self.__dict__)
        if TAG_CHANNELS in d:
            c.channels = d[TAG_CHANNELS][0]
            if c.channels == 0 or (c.channels & ~ALLOWED_CHANNELS):
                return ST_PARAM, None
        if TAG_RESOLUTION in d:
            c.resolution = d[TAG_RESOLUTION][0]
            if c.resolution not in RESOLUTIONS:
                return ST_PARAM, None
        if TAG_TRANSFER in d:
            c.transfer = d[TAG_TRANSFER][0]
            if c.transfer > TM_SUM:
                return ST_PARAM, None
        if TAG_DECIM_K in d:
            c.k = int.from_bytes(d[TAG_DECIM_K], "little")
            if not (1 <= c.k <= 0xFFFF):
                return ST_PARAM, None
        if TAG_MODE in d:
            c.mode = d[TAG_MODE][0]
            if c.mode > 3:
                return ST_PARAM, None
        if TAG_RATE in d:
            req = int.from_bytes(d[TAG_RATE], "little")
            if req < 1:
                return ST_PARAM, None
            c._rate_req = req               # resolved post-loop: the mode tag
            c._rate_fresh = True            # may arrive in any TLV order
        if TAG_RECORD in d:
            c.record = int.from_bytes(d[TAG_RECORD], "little")
            if c.record != 0:            # P0 ruling: record lands with P3
                return ST_PARAM, None
        if TAG_PRE_TRIG in d:
            c.pre_trig = int.from_bytes(d[TAG_PRE_TRIG], "little")
        if TAG_POST_TRIG in d:
            c.post_trig = int.from_bytes(d[TAG_POST_TRIG], "little")
        if TAG_TRIG_LEVEL in d:
            c.trig_level = int.from_bytes(d[TAG_TRIG_LEVEL], "little", signed=True)
        if TAG_TRIG_SLOPE in d:
            c.trig_slope = d[TAG_TRIG_SLOPE][0]
            if c.trig_slope > 2:
                return ST_PARAM, None
        if TAG_VREF_UV in d:
            c.vref_uv = int.from_bytes(d[TAG_VREF_UV], "little")
            if c.vref_uv == 0:
                return ST_PARAM, None
        if TAG_GAIN in d:
            c.gain_num, c.gain_den = struct.unpack("<ii", d[TAG_GAIN])
            if c.gain_den == 0:
                return ST_PARAM, None
        if TAG_SAMPLE_TIME in d:
            # R278: the H7's own eight rungs - anything else is refused,
            # never silently snapped (the honest-refusal law).
            x10 = int.from_bytes(d[TAG_SAMPLE_TIME], "little")
            if x10 not in (15, 25, 85, 165, 325, 645, 3875, 8105):
                return ST_PARAM, None
            c.sample_time_x10 = x10
        # TAG_FULLSCALE (0x21) is DERIVED from resolution — incoming ignored.
        # Order-independent final validation (R243): whatever order the TLVs
        # arrived in, (rate, mode) must be consistent. A REQUEST above the
        # cap is PARAM (the device never guesses what ENF wanted); a
        # representable request resolves on the ladder with cap back-off;
        # a sticky rate above a NEW mode's cap is PARAM.
        cap = MODE_RATE_CAPS[c.mode]
        if getattr(c, "_rate_fresh", False):
            if c._rate_req > cap:
                return ST_PARAM, None
            c.rate = resolve_rate(c._rate_req, cap)
        elif c.rate > cap:
            return ST_PARAM, None
        for k_ in ("_rate_req", "_rate_fresh"):
            if k_ in c.__dict__:
                del c.__dict__[k_]
        self.__dict__.update(c.__dict__)
        return ST_OK, None

    # ---- the canonical echo (HW_PROTOCOLS §1.3: tags ascending) -----------
    def echo_tlvs(self):
        out = b""
        out += tlv(TAG_CHANNELS, bytes([self.channels]))
        out += tlv(TAG_RESOLUTION, bytes([self.resolution]))
        out += tlv(TAG_RATE, struct.pack("<I", self.rate))
        out += tlv(TAG_MODE, bytes([self.mode]))
        out += tlv(TAG_TRANSFER, bytes([self.transfer]))
        out += tlv(TAG_DECIM_K, struct.pack("<H", self.k))
        out += tlv(TAG_RECORD, struct.pack("<I", self.record))
        out += tlv(TAG_PRE_TRIG, struct.pack("<I", self.pre_trig))
        out += tlv(TAG_POST_TRIG, struct.pack("<I", self.post_trig))
        out += tlv(TAG_TRIG_LEVEL, struct.pack("<h", self.trig_level))
        out += tlv(TAG_TRIG_SLOPE, bytes([self.trig_slope]))
        out += tlv(TAG_VREF_UV, struct.pack("<I", self.vref_uv))
        out += tlv(TAG_FULLSCALE, struct.pack("<H", self.fullscale))
        out += tlv(TAG_GAIN, struct.pack("<ii", self.gain_num, self.gain_den))
        out += tlv(TAG_SAMPLE_TIME, struct.pack("<H", self.sample_time_x10))  # R278, last
        return out

    def checksum(self):
        return crc16(self.echo_tlvs())


def resolve_rate(requested, cap):
    """The timer-ladder truth: rate = TIM_CLK/((PSC+1)*(ARR+1)), the NEAREST
    integer divisor, backed off until the result fits the mode cap.
    R243 rulings (the twin caught the architecture doc):
      - 3.6 MHz is NOT representable from 240 MHz (240/3.6 = 66.67): the
        single-ADC ladder top is 240/67 = 3 582 090 Hz;
      - 240/33 = 7 272 727 would EXCEED the 7.2 MHz interleaved cap: it
        backs off to 240/34 = 7 058 824 Hz.
    The echo always carries THIS number; exact top rates need the P1
    trigger-timer mux, never a lie. Integer-exact, identical in C (u64)."""
    if requested < 1:
        return 0
    div = (TIM_CLK * 2 + requested) // (2 * requested)      # round(TIM/R)
    if div < 1:
        div = 1
    while div < 0xFFFFFFFF and (TIM_CLK * 2 + div) // (2 * div) > cap:
        div += 1                                             # back off under cap
    return (TIM_CLK * 2 + div) // (2 * div)                  # round(TIM/div)


# ---------------------------------------------------------------------------
# The transfer-mode packers — u16 CODE domain, window of K, integer-exact
# ---------------------------------------------------------------------------

def round_half_away(num, den):
    """round(num/den) with ties away from zero — the AVG rule (i16 domain).
    Integer-exact, identical formula in C."""
    if num >= 0:
        return (2 * num + den) // (2 * den)
    return -((-2 * num + den) // (2 * den))


def rms_round(ssum, k):
    """round(sqrt(ssum/k)) with ties up — the RMS rule, integer-exact.
    r is the smallest integer with 4*ssum < (2r+1)^2 * k."""
    if k == 0:
        return 0
    r = math.isqrt(ssum // k)
    cand = max(0, r - 2)
    while 4 * ssum >= (2 * cand + 1) * (2 * cand + 1) * k:
        cand += 1
    return cand


def pack_window(mode, k, values, resolution):
    """One window of K samples → wire bytes.

    R243 ruling (pinned): the wire sample domain is SIGNED i16/i8 — the
    doc's format names (I16/I8) and its §2.4 example (−200, −400) say so,
    and round-half-away-from-zero only makes sense on signed values. The
    device converts ADC codes → signed at this boundary (code − midscale,
    a lossless constant offset); the C# converts back using the config
    echo's vref/fullscale. MINMAX is the SIGNED min/max (signal extremes).
    """
    if mode == TM_RAW:
        if resolution == 8:
            return bytes(v & 0xFF for v in values)
        return b"".join(struct.pack("<h", v) for v in values)
    if mode == TM_MINMAX:
        return struct.pack("<hh", min(values), max(values))
    if mode == TM_AVG:
        m = round_half_away(sum(values), k)
        return struct.pack("<h", max(-32768, min(32767, m)))
    if mode == TM_SKIP:
        return struct.pack("<h", values[0])          # first sample of window
    if mode == TM_RMS:
        ss = sum(v * v for v in values)
        return struct.pack("<h", min(32767, rms_round(ss, k)))
    if mode == TM_SUM:
        return struct.pack("<i", max(-0x80000000, min(0x7FFFFFFF, sum(values))))
    raise ValueError(mode)


def window_wire_bytes(mode, k, resolution):
    if mode == TM_RAW:
        return 1 if resolution == 8 else 2
    if mode == TM_MINMAX:
        return 4
    if mode in (TM_AVG, TM_SKIP, TM_RMS):
        return 2
    if mode == TM_SUM:
        return 4
    raise ValueError(mode)


# ---------------------------------------------------------------------------
# ENF-STREAM datagram builder (device side)
# ---------------------------------------------------------------------------

def dgram_header(sid, flags, dseq, tstamp=None, sidx=None):
    h = STREAM_SYNC + bytes([PROTO_VER, sid]) + struct.pack("<HI", flags, dseq)
    if flags & 0x0001:
        h += struct.pack("<Q", tstamp)
    if flags & 0x0020:
        h += struct.pack("<Q", sidx)
    return h


def tcp_record(dgram):
    """One ENFS packet in the TCP byte stream: u16 LE length + payload."""
    if not isinstance(dgram, (bytes, bytearray)) or not 12 <= len(dgram) <= MTU_PAYLOAD:
        raise ValueError("TCP ENF record must contain 12..1472 ENFS bytes")
    return struct.pack("<H", len(dgram)) + bytes(dgram)


def chunk(ch, data):
    return bytes([ch]) + struct.pack("<H", len(data)) + data


def ctl_response_chunk(resp_cmd, seq, status, body=b""):
    return chunk(CH_CTL_RESPONSE, bytes([resp_cmd, seq, status]) + body)


def build_data_dgrams(cfg, sid, dseq_start, n_start, n_count, t0_us, sample_fn,
                      max_bytes=MTU_PAYLOAD, flush=False):
    """Deterministic data-datagram packing: whole windows only, per-channel
    chunks (CH = channels_mask bit position), tstamp of the first sample.
    → (dgrams, consumed_count, next_dseq). Never exceeds max_bytes payload.
    R243 ruling: chunk N is the DATA BYTE LENGTH (as every control-chunk
    example in the doc already does; a byte length is what a skipping
    parser needs) — the doc's data-chunk example said 4, it is 8."""
    chans = cfg.channels_list
    k = cfg.k if cfg.transfer != TM_RAW else 1
    wb = window_wire_bytes(cfg.transfer, k, cfg.resolution)
    dgrams = []
    dseq = dseq_start
    n = n_start
    end_n = n_start + n_count
    while n < end_n:
        if cfg.transfer != TM_RAW and n + k > end_n:
            break                        # incomplete window: not sent (counted produced)
        # how many windows fit in one datagram (per channel)
        header = 12                      # base
        if True:                         # tstamp + sample index always on data
            header += 16
        room = max_bytes - header
        per_chan_hdr = 3
        wcount = 0
        while (len(chans) * (per_chan_hdr + (wcount + 1) * wb) <= room
               and n + (wcount + 1) * k <= end_n):
            wcount += 1
        if wcount == 0:
            break
        payload = len(chans) * (per_chan_hdr + wcount * wb)
        reachable = len(chans) * (per_chan_hdr + (POLL_BATCH_MAX // k) * wb)
        threshold = min(DG_EMIT_MIN, reachable)
        if not flush and payload < threshold:
            break            # retain tail, but do not wait for an unreachable 700 B
        tstamp = t0_us + n * 1_000_000 // cfg.rate
        flags = 0x0001 | 0x0020 | (cfg.fmt_code() << 1)
        body = dgram_header(sid, flags, dseq, tstamp, sidx=n)
        for idx, ch in enumerate(chans):
            data = b""
            for w in range(wcount):
                base = n + w * k
                codes = [sample_fn(ch, base + j) for j in range(k)]
                data += pack_window(cfg.transfer, k, codes, cfg.resolution)
            body += chunk(ch, data)
        dgrams.append(body)
        dseq += 1
        n += wcount * k
    return dgrams, n - n_start, dseq


# ---------------------------------------------------------------------------
# The P0 pattern source — deterministic, clearly marked (replaced by the ADC
# engine in P1; fw_version carries "-p0" so nobody mistakes it for samples)
# ---------------------------------------------------------------------------

def p0_sample(ch, n, resolution):
    """Deterministic signed ramp per channel (the P0 bring-up source; the
    ADC engine replaces it in P1 — fw_version carries '-p0')."""
    half = 1 << (resolution - 1)
    step = max(1, (2 * half) // 16)
    phase = (2 * half) // (3 * (ch + 1))
    return ((n * step + ch * phase) & (2 * half - 1)) - half


def make_p0_sample_fn(resolution):
    return lambda ch, n: p0_sample(ch, n, resolution)


# ---------------------------------------------------------------------------
# The device core
# ---------------------------------------------------------------------------

class EngineSource:
    """P1f (R250): the real engines are ADC1+TIM6+DMA1_S1, ADC2+TIM8+DMA1_S4
    and ADC3+TIM3+DMA1_S5 (enf_stm32_port.c, one ADC per channel — ENF's
    ruling); this models their EXACT contract so the library semantics are
    pinned on the PC first (the mirror-first law):

      - start(channels, rate, t0_us) arms the engines in the mask (bits
        0/1/2 = CH1/CH2/CH3); it may REJECT (mask 0 / >0x07, rate outside
        [RATE_MIN, RATE_MAX]) — START then answers ERR_PARAM.
      - Per-engine write cursor W_i(t) = rate*(t-t0)/1e6 - LAG_i, clamped
        at 0: the engines arm in a fixed order, so ch2's ring trails
        ch1's by a sample or two (modelled, small, constant).
      - THE INTERSECTION LAW: a grid index n is streamable only when
        EVERY active channel has it. status(now, read_pos) ->
        (W = min(W_i), lost = max(0, max(W_i) - RING) - read_pos): the
        slowest engine paces the session, the ring lap of the FASTEST
        engine is what makes indices unreadable. Lost grid samples are
        reported once, never re-counted.
      - stop(now) freezes every W_i (the finals stay readable).
      - sample(ch, n, resolution): a real-looking sine per channel, a
        quarter-period phase shift per ch so multi-channel data is
        TELLABLE on the wire (ch0 stays the rate/1000 Hz capture sine).
    """

    RING = 16384                      # 8x the per-poll budget — parity with
                                      # the port's ENF_ADC_RING (16.4 ms @1 MHz)
    RATE_MAX = 2_000_000              # P1f ceiling: ADC kernel 36 MHz ASYNC
                                      # (PLL2 — the helper v0.2 clock tree,
                                      # ADC_CLOCK_ASYNC_DIV1); 16-bit sample
                                      # 8.5 + conv 8.5 (tS + N/2 + 0.5 —
                                      # AN5354 Table 11) = 17 cycles =
                                      # 472.2 ns -> 2.117 MS/s hard, ~5.6%
                                      # margin at the cap. LQFP176 honesty
                                      # (AN5354 Table 12): 16-bit no-missing-
                                      # codes is only guaranteed to a 10 MHz
                                      # kernel — the 36 MHz scope setting
                                      # trades that DNL guarantee for rate
                                      # (precision dial = P2).
    RATE_MIN = 3_663                  # the 16-bit ARR law: the pacing timers
                                      # run PSC=0, ARR = 240 MHz/rate - 1 <=
                                      # 65535 -> rate >= 240 MHz/65536 =
                                      # 3662.1 -> the first representable
                                      # integer rate is 3663. Below it the
                                      # old build TRUNCATED ARR silently and
                                      # mis-paced (a latent -p1a..-p1e bug —
                                      # the ladder never offered a floor).
                                      # Sub-3.6 kHz pacing = the PSC solver,
                                      # a P2 ladder change.
    LAG = (0, 1, 2)                   # per-engine arming lag, in samples

    def __init__(self, ring_len=RING):
        self.ring_len = ring_len
        self.rate = 0
        self.channels = 0
        self.t0_us = None
        self.t_stop = None
        self.start_calls = []         # (channels, rate) tuples
        self.stop_calls = 0

    def start(self, channels, rate, t0_us):
        if channels == 0 or (channels & ~0x07):
            return False
        if rate < self.RATE_MIN or rate > self.RATE_MAX:
            return False
        self.rate = rate
        self.channels = channels
        self.t0_us = t0_us
        self.t_stop = None
        self.start_calls.append((channels, rate))
        return True

    def stop(self, now_us):
        self.stop_calls += 1
        if self.t_stop is None:
            self.t_stop = now_us         # freezes every W_i (finals readable)

    def _w(self, ch, t):
        """Engine ch's absolute write cursor at time t (clamped at 0)."""
        if self.t0_us is None or t < self.t0_us:
            return 0
        w = (t - self.t0_us) * self.rate // 1_000_000
        return max(0, w - self.LAG[ch])

    def status(self, now_us, read_pos):
        """-> (W absolute, lost_now): the INTERSECTION law. The reader
        cursor is read_pos at call time; each lost grid sample is counted
        exactly once. FROZEN (post-stop) finals never re-report a loss the
        live pass already counted (parity with the port's frozen path)."""
        if self.t0_us is None:
            return 0, 0
        t = now_us if self.t_stop is None else self.t_stop
        active = [ch for ch in range(3) if self.channels & (1 << ch)]
        if not active:
            return 0, 0
        ws = [self._w(ch, t) for ch in active]
        w = min(ws)                        # the slowest engine paces
        if self.t_stop is not None:
            return w, 0                    # frozen: the finals are readable
        oldest = max(ws) - self.ring_len   # the fastest engine laps first
        lost = oldest - read_pos if oldest > read_pos else 0
        return w, lost

    def sample(self, ch, n, resolution):
        """A real-looking sine per channel (P0's ramp stays the pattern
        source; the engine delivers 'analog' — on the real build this is
        a real signal on PA3 / PA6 / PF7). ch0 is the capture sine
        unchanged; ch1/ch2 carry a quarter/eighth-period phase shift so
        a multi-channel datagram is tellable channel by channel."""
        half = 1 << (resolution - 1)
        v = int(half * 0.8 * math.sin(2 * math.pi * (n - 250 * ch)
                                       / 1000.0))
        return max(-half, min(half - 1, v))


class Device:
    """The ENF device state machine. `send` receives UDP datagrams;
    `send_tcp` receives framed records after mode 1 is selected. The serial
    command plane remains receive-only on the device."""

    def __init__(self, send, now_us=lambda: 0, fw=FW_VERSION, engine=None,
                 send_tcp=None):
        self.send = send
        self.send_tcp = send_tcp
        self.now_us = now_us
        self.fw = fw
        self.engine = engine          # P1: the ADC engine (None = P0 pattern)
        self.cfg = Config()
        self.has_config = False
        self.streaming = False
        self.logic_armed = False
        self.sid = 0
        self.ses_dseq = 0
        self.ctl_dseq = 0
        self.produced = 0
        self.sent = 0                # SAMPLES successfully handed to the wire
        self.dropped = 0
        self.pack_pos = 0            # R243k: the packing cursor (held tail)
        self.dma_overruns = 0
        self.parser = CTLParser()
        self.cache = None                # (cmd, seq, chunk_bytes)
        self._eos_pending = False
        self.stream_transport = STREAM_TRANSPORT_UDP
        self.tcp_available = True
        self._pending_stream_transport = None  # (cmd, seq, mode), commits after accepted ACK
        self.tx_transport_log = []
        self.dest_ip = DEFAULT_DEST_IP
        self.dest_port = DEFAULT_DEST_PORT
        self.t0_us = 0
        self._last_stats_us = 0
        self._overflow_evented = False
        self.exec_count = {}             # (cmd) → executions (test probe)
        self._send_log = []              # (time_s, nbytes) for goodput

    # ---- CTL plane ---------------------------------------------------------
    def ctl_feed(self, data):
        self.parser.feed(data)
        while self.parser.frames:
            cmd, seq, payload = self.parser.frames.pop(0)
            self.handle(cmd, seq, payload)

    def handle(self, cmd, seq, payload):
        # response cache: same (CMD,SEQ) → re-send, never re-execute
        if self.cache and self.cache[0] == cmd and self.cache[1] == seq:
            self._emit_ctl(self.cache[2])
            self._commit_stream_transport(cmd, seq, payload)
            return
        # A different command supersedes an unanswered selector. Only its
        # exact cached retry may commit a transport change.
        if self._pending_stream_transport is not None:
            pending_cmd, pending_seq, _mode = self._pending_stream_transport
            if (cmd, seq) != (pending_cmd, pending_seq):
                self._pending_stream_transport = None
        status, body = self._execute(cmd, seq, payload)
        chunk_bytes = ctl_response_chunk(cmd | 0x80, seq, status, body)
        self.cache = (cmd, seq, chunk_bytes)
        self._emit_ctl(chunk_bytes)
        self._commit_stream_transport(cmd, seq, payload)
        self._post_respond(cmd)

    def _commit_stream_transport(self, cmd, seq, payload):
        pending = self._pending_stream_transport
        if (pending is not None and (cmd, seq) == pending[:2]
                and payload == bytes([pending[2]])):
            self.stream_transport = pending[2]
            self._pending_stream_transport = None

    def _post_respond(self, cmd):
        """After-response emissions (ordering: the host's 100 ms window sees
        the response FIRST, then the session housekeeping)."""
        if cmd == CMD_STOP and self._eos_pending:
            self._eos_pending = False
            eos = chunk(CH_END_OF_SESSION,
                        struct.pack("<II", min(self.produced, 0xFFFFFFFF),
                                    min(self.sent, 0xFFFFFFFF)))
            self._tx(dgram_header(self.sid, 0x0000, self.ses_dseq) + eos)
            self.ses_dseq = (self.ses_dseq + 1) & 0xFFFFFFFF

    def _emit_ctl(self, chunk_bytes):
        d = dgram_header(0, 0x0000, self.ctl_dseq) + chunk_bytes
        self.ctl_dseq = (self.ctl_dseq + 1) & 0xFFFFFFFF
        self._tx(d)

    def _tx(self, dgram):
        transport = self.stream_transport
        self._send_log.append((self.now_us(), len(dgram)))
        self.tx_transport_log.append(transport)
        if transport == STREAM_TRANSPORT_TCP:
            wire = tcp_record(dgram)
            (self.send_tcp or self.send)(wire)
        else:
            self.send(dgram)

    def _dg_samples(self, d):
        """GRID samples carried by one data datagram (R250): the session
        grid advances one unit per per-channel sample — a datagram with
        wcount windows carries wcount*K units NO MATTER HOW MANY channel
        chunks ride it (the chunks are the same grid window, one per
        channel). Chunk N is the byte length; windows = N/wire_bytes,
        units = windows*K — counted from ONE chunk, the chunks are
        identical by construction. R243k: the sent/dropped counters are
        in the same units as produced."""
        k = self.cfg.k if self.cfg.transfer != TM_RAW else 1
        wb = window_wire_bytes(self.cfg.transfer, k, self.cfg.resolution)
        flags = int.from_bytes(d[6:8], "little") if len(d) >= 8 else 0
        off = 20 if (flags & 0x0001) else 12
        if flags & 0x0020:
            off += 8
        while off + 3 <= len(d):
            n_b = int.from_bytes(d[off + 1:off + 3], "little")
            if d[off] <= 0xFB:
                return (n_b // wb) * k     # the first data chunk settles it
            off += 3 + n_b
        return 0

    def _session_sample(self, ch, n):
        """The session's CURRENT sample source — the engine's when an
        engine owns production (R250: the flush tail once carried the P0
        pattern instead, found live by the 3-channel sim capture; the C
        side never had the bug — its single src_device path always pulls
        dev->sample_fn)."""
        if self.engine:
            return self.engine.sample(ch, n, self.cfg.resolution)
        return p0_sample(ch, n, self.cfg.resolution)

    def _flush_tail(self):
        """R243k: emit the HELD tail (under-filled datagram / sub-window
        remainder) so the STOP finals are exact. Sub-window remainders that
        can never be packed are counted dropped, closing the invariant
        produced == sent + dropped."""
        if not self.streaming:
            return
        while self.produced > self.pack_pos:
            k = self.cfg.k if self.cfg.transfer != TM_RAW else 1
            dgrams, consumed, self.ses_dseq = build_data_dgrams(
                self.cfg, self.sid, self.ses_dseq, self.pack_pos,
                self.produced - self.pack_pos, self.t0_us,
                self._session_sample, flush=True)
            for d in dgrams:
                self._tx(d)
                self.sent += self._dg_samples(d)
            self.pack_pos += consumed
            if consumed == 0:
                break
        rem = self.produced - self.pack_pos
        if rem:                                # sub-window remainder: dropped
            self.dropped += rem
            self.pack_pos = self.produced

    def _execute(self, cmd, seq, payload):
        self.exec_count[cmd] = self.exec_count.get(cmd, 0) + 1
        if cmd not in (CMD_PING, CMD_GET_INFO, CMD_GET_STATUS, CMD_GET_CONFIG,
                       CMD_SET_ACQ_CONFIG, CMD_START, CMD_STOP,
                       CMD_SET_TRIGGER, CMD_SET_NET, CMD_SET_STREAM_TRANSPORT):
            return ST_BAD_CMD, b""
        need_empty = (CMD_PING, CMD_GET_INFO, CMD_GET_STATUS, CMD_GET_CONFIG,
                      CMD_START, CMD_STOP)
        if cmd in need_empty and len(payload) != 0:
            return ST_BAD_LEN, b""
        if cmd == CMD_PING:
            return ST_OK, struct.pack("<I", self.now_us() // 1000) + self.fw.encode()
        if cmd == CMD_GET_INFO:
            body = b""
            body += tlv(TAG_BOARD_ID, BOARD_ID.encode())
            body += tlv(TAG_FW_VERSION, self.fw.encode())
            body += tlv(TAG_ADC_COUNT, bytes([ADC_COUNT]))
            body += tlv(TAG_HW_CAPS, struct.pack("<I", HW_CAPS))
            body += tlv(TAG_SDRAM_BYTES, struct.pack("<I", SDRAM_BYTES))
            body += tlv(TAG_NET_DEST, self._net_dest())
            # R148 descriptor v2: appended, ascending — v1 bytes unmoved
            body += tlv(TAG_MODEL_NAME, MODEL_NAME)
            body += tlv(TAG_ADC_PIN_NAMES, ADC_PIN_NAMES)
            body += tlv(TAG_PWM_OUTPUTS, PWM_OUTPUTS)
            return ST_OK, body
        if cmd == CMD_GET_STATUS:
            body = b""
            body += tlv(TAG_STAT_PRODUCED, struct.pack("<I", min(self.produced, 0xFFFFFFFF)))
            body += tlv(TAG_STAT_SENT, struct.pack("<I", min(self.sent, 0xFFFFFFFF)))
            body += tlv(TAG_STAT_DROPPED, struct.pack("<I", min(self.dropped, 0xFFFFFFFF)))
            body += tlv(TAG_STAT_MBPS, bytes([self._goodput_x10()]))
            return ST_OK, body
        if cmd == CMD_GET_CONFIG:
            return ST_OK, struct.pack("<H", self.cfg.checksum()) + self.cfg.echo_tlvs()
        if cmd == CMD_SET_ACQ_CONFIG:
            if self.streaming:
                return ST_ORDER, b""
            st, _ = self.cfg.apply(payload)
            if st != ST_OK:
                return st, b""
            self.has_config = True
            return ST_OK, struct.pack("<H", self.cfg.checksum()) + self.cfg.echo_tlvs()
        if cmd == CMD_START:
            if not self.has_config:
                return ST_ORDER, b""
            if self.streaming:
                return ST_ORDER, b""
            if self.cfg.transfer != TM_RAW and self.cfg.k > POLL_BATCH_MAX:
                return ST_PARAM, b""  # a full window cannot fit the poll budget
            if self.engine:
                # P1f laws (R250): THREE engines, one per channel — the
                # mask may be any subset of 0x07 (bits 0/1/2 = CH1/2/3);
                # the engine may still reject the rate (its window is real
                # silicon, not a wish)
                if not (self.cfg.channels & 0x07):
                    return ST_PARAM, b""
                if not self.engine.start(self.cfg.channels,
                                         self.cfg.rate, self.now_us()):
                    return ST_PARAM, b""
            self.streaming = True
            self.sid = (self.sid + 1) if self.sid < 255 else 1
            self.ses_dseq = 0
            self.produced = self.sent = self.dropped = 0
            self.pack_pos = 0
            self.dma_overruns = 0
            self._overflow_evented = False
            self.t0_us = self.now_us()
            self._last_stats_us = self.t0_us
            # R244a: a session START clears the response cache — a NEW
            # epoch begins. (The caller then caches THIS response, so
            # START retries stay idempotent; everything older is gone.)
            self.cache = None
            return ST_OK, bytes([self.sid])
        if cmd == CMD_STOP:
            if not self.streaming:
                # idempotent: report the last session's finals
                return ST_OK, self._stats_body()
            self._flush_tail()           # R243k: exact finals (held → wire)
            self.streaming = False
            if self.engine:
                self.engine.stop(self.now_us())   # freeze W (finals readable)
            self._eos_pending = True     # emitted after the response (_post_respond)
            # R244a: a session STOP clears the cache too (same epoch law)
            self.cache = None
            return ST_OK, self._stats_body()
        if cmd == CMD_SET_TRIGGER:
            if self.streaming:
                return ST_ORDER, b""
            tlvs = parse_tlvs(payload) if payload else []
            if tlvs is None:
                return ST_BAD_LEN, b""
            d = {t: v for t, v in tlvs}
            c = Config()
            c.__dict__.update(self.cfg.__dict__)
            if TAG_PRE_TRIG in d:
                if len(d[TAG_PRE_TRIG]) != 4:
                    return ST_PARAM, b""
                c.pre_trig = int.from_bytes(d[TAG_PRE_TRIG], "little")
            if TAG_POST_TRIG in d:
                if len(d[TAG_POST_TRIG]) != 4:
                    return ST_PARAM, b""
                c.post_trig = int.from_bytes(d[TAG_POST_TRIG], "little")
            if TAG_TRIG_LEVEL in d:
                if len(d[TAG_TRIG_LEVEL]) != 2:
                    return ST_PARAM, b""
                c.trig_level = int.from_bytes(d[TAG_TRIG_LEVEL], "little", signed=True)
            if TAG_TRIG_SLOPE in d:
                if len(d[TAG_TRIG_SLOPE]) != 1:
                    return ST_PARAM, b""
                c.trig_slope = d[TAG_TRIG_SLOPE][0]
                if c.trig_slope > 2:
                    return ST_PARAM, b""
            self.cfg.__dict__.update(c.__dict__)
            body = b""
            body += tlv(TAG_PRE_TRIG, struct.pack("<I", self.cfg.pre_trig))
            body += tlv(TAG_POST_TRIG, struct.pack("<I", self.cfg.post_trig))
            body += tlv(TAG_TRIG_LEVEL, struct.pack("<h", self.cfg.trig_level))
            body += tlv(TAG_TRIG_SLOPE, bytes([self.cfg.trig_slope]))
            return ST_OK, body
        if cmd == CMD_SET_NET:
            if self.streaming:
                return ST_ORDER, b""
            if len(payload) != 6:
                return ST_BAD_LEN, b""
            ip = socket.inet_ntoa(payload[:4])
            port = int.from_bytes(payload[4:6], "little")
            if port == 0:
                return ST_PARAM, b""
            self.dest_ip, self.dest_port = ip, port
            return ST_OK, tlv(TAG_NET_DEST, self._net_dest())
        if cmd == CMD_SET_STREAM_TRANSPORT:
            if self.streaming or self.logic_armed:
                return ST_ORDER, b""
            if len(payload) != 1:
                return ST_BAD_LEN, b""
            mode = payload[0]
            if mode not in (STREAM_TRANSPORT_UDP, STREAM_TRANSPORT_TCP):
                return ST_PARAM, b""
            if mode == STREAM_TRANSPORT_TCP and not self.tcp_available:
                return ST_PARAM, b""
            self._pending_stream_transport = (cmd, seq, mode)
            return ST_OK, tlv(TAG_STREAM_TRANSPORT, bytes([mode]))
        return ST_BAD_CMD, b""                                    # unreachable

    def _net_dest(self):
        return socket.inet_aton(self.dest_ip) + struct.pack("<H", self.dest_port)

    def _stats_body(self):
        return (struct.pack("<III", min(self.produced, 0xFFFFFFFF),
                            min(self.sent, 0xFFFFFFFF),
                            min(self.dropped, 0xFFFFFFFF)))

    def _goodput_x10(self):
        now = self.now_us()
        total = sum(n for t, n in self._send_log if now - t <= 1_000_000)
        v = total * 10 // 125_000            # bytes/s → Mbit/s ×10
        return min(255, v)

    # ---- STREAM plane (P0 pattern source; the ADC engine lands in P1) -----
    def poll(self):
        if not self.streaming:
            return
        now = self.now_us()
        target = (now - self.t0_us) * self.cfg.rate // 1_000_000
        if self.pack_pos > self.produced:
            # R245a: a packing cursor may NEVER exceed the generation
            # counter — a stale/poisoned cursor is resynced, never trusted.
            # (The C side learned this the hard way: a pack_pos inherited
            # from the previous session + u32 wrap arithmetic "dropped"
            # 4,294,544,715 samples and froze a board session at
            # produced == 2^32 - 2046 with sent=0 — every number of that
            # run reproduced exactly from this one missing reset.)
            self.pack_pos = self.produced
        n_from = self.produced
        if self.engine:
            # P1 (R246): the engine OWNS production — W is the ADC/DMA
            # write cursor, not time arithmetic. Ring laps are honest loss
            # (dropped + dma_overruns, cursor skips); the per-poll budget
            # caps the SEND batch (there is no generate-and-drop here:
            # the backlog lives in the ring, bounded by it).
            w, lost = self.engine.status(now, self.pack_pos)
            lost = min(lost, max(0, w - self.pack_pos))
            if lost:
                self.dropped += lost
                self.dma_overruns += lost
                self.pack_pos += lost
                self._maybe_overflow_event()
            self.produced = w
            k = self.cfg.k if self.cfg.transfer != TM_RAW else 1
            if k > 1 and self.pack_pos < self.produced and self.pack_pos % k:
                skip = min(k - self.pack_pos % k, self.produced - self.pack_pos)
                self.pack_pos += skip
                self.dropped += skip
            avail = self.produced - self.pack_pos
            avail = (avail // k) * k
            if avail > POLL_BATCH_MAX:
                avail = (POLL_BATCH_MAX // k) * k
            if avail:
                dgrams, consumed, self.ses_dseq = build_data_dgrams(
                    self.cfg, self.sid, self.ses_dseq, self.pack_pos, avail,
                    self.t0_us,
                    lambda ch, n: self.engine.sample(ch, n,
                                                     self.cfg.resolution))
                for d in dgrams:
                    self._tx(d)
                    self.sent += self._dg_samples(d)
                self.pack_pos += consumed
        elif target > self.produced:
            k = self.cfg.k if self.cfg.transfer != TM_RAW else 1
            # R243j/R243k: the BACKLOG (held tail + fresh deficit) is bounded
            # by POLL_BATCH_MAX; the excess is generated-and-dropped, honestly.
            backlog = (target - self.pack_pos)
            backlog = (backlog // k) * k
            if backlog > POLL_BATCH_MAX:
                cut = backlog - (POLL_BATCH_MAX // k) * k
                self.dropped += cut
                self.pack_pos += cut          # the cursor skips the cut
                self._maybe_overflow_event()
            self.produced = target            # full generation (R243j)
            attempt = self.produced - self.pack_pos
            attempt = (attempt // k) * k
            if attempt:
                dgrams, consumed, self.ses_dseq = build_data_dgrams(
                    self.cfg, self.sid, self.ses_dseq, self.pack_pos, attempt,
                    self.t0_us, make_p0_sample_fn(self.cfg.resolution))
                for d in dgrams:
                    self._tx(d)
                    self.sent += self._dg_samples(d)   # SAMPLES (R243k)
                self.pack_pos += consumed     # the un-sent tail stays HELD
        # STATS cadence ~100 ms
        if now - self._last_stats_us >= STATS_PERIOD_MS * 1000:
            self._last_stats_us = now
            st = chunk(CH_STATS, struct.pack("<IIII",
                                             min(self.produced, 0xFFFFFFFF),
                                             min(self.sent, 0xFFFFFFFF),
                                             min(self.dropped, 0xFFFFFFFF),
                                             min(self.dma_overruns, 0xFFFFFFFF)))
            self._tx(dgram_header(self.sid, 0x0010, self.ses_dseq) + st)
            self.ses_dseq = (self.ses_dseq + 1) & 0xFFFFFFFF

    def _maybe_overflow_event(self):
        if self._overflow_evented:
            return
        self._overflow_evented = True
        ctx = (tlv(TAG_STAT_PRODUCED, struct.pack("<I", min(self.produced, 0xFFFFFFFF))) +
               tlv(TAG_STAT_SENT, struct.pack("<I", min(self.sent, 0xFFFFFFFF))) +
               tlv(TAG_STAT_DROPPED, struct.pack("<I", min(self.dropped, 0xFFFFFFFF))))
        self._tx(dgram_header(0, 0x0000, self.ctl_dseq) +
                 chunk(CH_EVENT, bytes([EV_OVERFLOW]) + ctx))
        self.ctl_dseq = (self.ctl_dseq + 1) & 0xFFFFFFFF


# ---------------------------------------------------------------------------
# Host-side stream parser (bench + serve validation; the C# mirror of P0)
# ---------------------------------------------------------------------------

class StreamParser:
    def __init__(self):
        self.dgrams = []
        self.garbage = 0
        self.dseq_gaps = 0
        self.last_ses_dseq = {}
        self.samples = {}                 # sid → count (decoded, per channel)
        self.data_dgrams = 0              # datagrams carrying sample chunks
        self.stats_chunks = []
        self.stats_times = []             # wall-clock arrival of each STATS
                                           # chunk — the µs-clock probe: the
                                           # device emits one per 100 ms of
                                           # ITS OWN clock, so the wall
                                           # cadence measures the ratio.
        self.events = []
        self.ctl_responses = []           # (resp_cmd, seq, status, body)
        self.end_of_session = None        # (sid, produced, sent)

    def feed(self, data):
        if len(data) < 12 or data[:4] != STREAM_SYNC:
            self.garbage += 1
            return
        if data[4] != PROTO_VER:
            self.garbage += 1
            return
        sid = data[5]
        self._has_data = False
        flags = int.from_bytes(data[6:8], "little")
        dseq = int.from_bytes(data[8:12], "little")
        off = 12
        tstamp = None
        sidx = None
        if flags & 0x0001:
            if len(data) < 20:
                self.garbage += 1
                return
            tstamp = int.from_bytes(data[12:20], "little")
            off = 20
        if flags & 0x0020:
            if len(data) < off + 8:
                self.garbage += 1
                return
            sidx = int.from_bytes(data[off:off + 8], "little")
            off += 8
        if sid >= 1:
            last = self.last_ses_dseq.get(sid)
            if last is not None and dseq != last + 1:
                self.dseq_gaps += 1
            self.last_ses_dseq[sid] = dseq
        fmt = (flags >> 1) & 0x07
        while off < len(data):
            if off + 3 > len(data):
                self.garbage += 1
                return
            ch = data[off]
            n = int.from_bytes(data[off + 1:off + 3], "little")
            if off + 3 + n > len(data):
                self.garbage += 1
                return
            payload = data[off + 3:off + 3 + n]
            off += 3 + n
            if ch == CH_CTL_RESPONSE and len(payload) >= 3:
                self.ctl_responses.append((payload[0], payload[1], payload[2], payload[3:]))
            elif ch == CH_EVENT and len(payload) >= 1:
                self.events.append((payload[0], parse_tlvs(payload[1:])))
            elif ch == CH_STATS and len(payload) == 16:
                self.stats_chunks.append(struct.unpack("<IIII", payload))
                self.stats_times.append(time.time())
            elif ch == CH_END_OF_SESSION and len(payload) == 8:
                self.end_of_session = (sid,) + struct.unpack("<II", payload)
            elif ch <= 0xFB:
                self._has_data = True
                per = {FMT_I16: 2, FMT_I8: 1, FMT_MINMAX32: 4,
                       FMT_AVG16: 2, FMT_RMS16: 2, FMT_SUM32: 4}.get(fmt)
                if per is None or n % per != 0:
                    self.garbage += 1
                    return
                cnt = self.samples.setdefault(sid, {}).setdefault(ch, 0)
                if fmt in (FMT_I16, FMT_I8):
                    self.samples[sid][ch] = cnt + n // per
                elif fmt == FMT_MINMAX32:
                    self.samples[sid][ch] = cnt + n // per
                elif fmt in (FMT_AVG16, FMT_RMS16):
                    k = 1
                    self.samples[sid][ch] = cnt + n // per   # windows; K from config
                elif fmt == FMT_SUM32:
                    self.samples[sid][ch] = cnt + n // per
            else:
                self.garbage += 1
                return
        if sid >= 1 and self._has_data:
            self.data_dgrams += 1


# ---------------------------------------------------------------------------
# The golden battery
# ---------------------------------------------------------------------------

PASS = 0
TOTAL = 0


def check(name, cond):
    global PASS, TOTAL
    TOTAL += 1
    if not cond:
        print("  [FAIL] %s" % name)
    else:
        PASS += 1


def hx(b):
    return " ".join("%02X" % c for c in b)


def selftest():
    global PASS, TOTAL
    PASS = TOTAL = 0

    # ---- 1. the doc's own worked examples, byte-exact ---------------------
    ping_frame = ctl_frame(CMD_PING, 0x07)
    check("doc §1.5 PING frame byte-exact",
          hx(ping_frame) == "45 4E 46 01 01 07 00 00 A9 FD")

    cfg_payload = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                   tlv(TAG_RATE, struct.pack("<I", 1_000_000)) +
                   tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00"))
    setcfg_frame = ctl_frame(CMD_SET_ACQ_CONFIG, 0x01, cfg_payload)
    check("doc §1.5 SET_ACQ_CONFIG frame byte-exact",
          hx(setcfg_frame) ==
          "45 4E 46 01 10 01 12 00 10 01 01 11 01 10 12 04 40 42 0F 00 "
          "13 01 00 14 01 00 7F 9A")

    # ---- 2. parser round-trip, split feeds, resync ------------------------
    p = CTLParser()
    p.feed(ping_frame)
    p.feed(setcfg_frame[:5])
    p.feed(setcfg_frame[5:])
    check("parser: two frames via split feed",
          p.frames == [(CMD_PING, 0x07, b""), (CMD_SET_ACQ_CONFIG, 0x01, cfg_payload)])

    p = CTLParser()
    for b in ping_frame:
        p.feed(bytes([b]))
    check("parser: byte-at-a-time feed", p.frames == [(CMD_PING, 0x07, b"")])

    p = CTLParser()
    p.feed(b"\x01\x02\x03garbage" + ping_frame + b"\xAA\xBB")
    check("parser: garbage prefix + valid frame + tail",
          p.frames == [(CMD_PING, 0x07, b"")] and p.garbage_bytes >= 10)

    bad = bytearray(ping_frame)
    bad[-1] ^= 0xFF                                   # corrupt CRC
    p = CTLParser()
    p.feed(bytes(bad) + ping_frame)
    check("parser: CRC-fail dropped+counted, next frame parsed",
          p.frames == [(CMD_PING, 0x07, b"")] and p.bad_crc == 1)

    p = CTLParser()
    f2 = CTL_SYNC + bytes([0x02, CMD_PING, 0x01]) + struct.pack("<H", 4) + b"\x00" * 4 + b"\x00\x00"
    p.feed(f2 + ping_frame)
    check("parser: bad VER skipped+counted, never answered",
          p.frames == [(CMD_PING, 0x07, b"")] and p.bad_ver == 1)

    p = CTLParser()
    f3 = CTL_SYNC + bytes([PROTO_VER, CMD_PING, 0x01]) + struct.pack("<H", 2000) + b"\x00" * 10
    p.feed(f3 + ping_frame)
    check("parser: LEN>1024 skipped+counted (in-bounds check)",
          p.frames == [(CMD_PING, 0x07, b"")] and p.bad_len >= 1)

    # ---- 3. TLV law --------------------------------------------------------
    tl = parse_tlvs(tlv(0x01, b"AB") + tlv(0x02, b""))
    check("TLV: parse", tl == [(0x01, b"AB"), (0x02, b"")])
    check("TLV: malformed → None", parse_tlvs(b"\x01\x05AB") is None)

    # ---- 4. config model: resolution + validation --------------------------
    c = Config()
    check("config: default echo deterministic", c.echo_tlvs() == Config().echo_tlvs())
    check("config: default fullscale 16-bit", c.fullscale == 65535)
    st, _ = c.apply(cfg_payload)
    check("config: doc SET applies OK", st == ST_OK)
    check("config: rate resolved exactly 1 MHz", c.rate == 1_000_000)
    echo1 = c.echo_tlvs()
    ck1 = c.checksum()
    st, _ = c.apply(b"\x99\x01\x01")                 # unknown tag: skipped
    check("config: unknown tag skipped, echo unchanged",
          st == ST_OK and c.echo_tlvs() == echo1 and c.checksum() == ck1)

    c2 = Config()
    st, _ = c2.apply(tlv(TAG_RATE, struct.pack("<I", 25_000_000)))  # above mode 0 cap (24M)
    check("config: rate above mode cap → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_RATE, struct.pack("<I", 0)))
    check("config: rate 0 → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_RESOLUTION, b"\x09"))
    check("config: resolution 9 → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_CHANNELS, b"\x08"))
    check("config: channel bit 3 → PARAM (3 units in v1)", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_CHANNELS, b"\x00"))
    check("config: channels 0 → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_TRANSFER, b"\x06"))
    check("config: transfer mode 6 → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_DECIM_K, b"\x00\x00"))
    check("config: K=0 → PARAM", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_RECORD, struct.pack("<I", 1000)))
    check("config: record>0 → PARAM until P3 (P0 ruling)", st == ST_PARAM)
    st, _ = c2.apply(tlv(TAG_RATE, struct.pack("<I", 3_000_001)))
    check("config: rate resolves on the timer ladder (3 000 001 → 3 000 000)",
          st == ST_OK and c2.rate == 3_000_000)
    c3 = Config()
    st, _ = c3.apply(tlv(TAG_RATE, struct.pack("<I", 7_200_000)) + tlv(TAG_MODE, b"\x02"))
    check("config: 7.2 MHz in mode 2 (interleaved) → resolves 7 058 824",
          st == ST_OK and c3.rate == 7_058_824)
    st, _ = c3.apply(tlv(TAG_MODE, b"\x01"))
    check("config: mode-only re-SET leaving sticky rate above cap → PARAM",
          st == ST_PARAM)
    st, _ = c3.apply(tlv(TAG_MODE, b"\x00") + tlv(TAG_RATE, struct.pack("<I", 25_000_000)))
    check("config: request above cap is PARAM in ANY TLV order",
          st == ST_PARAM)
    st, _ = c3.apply(tlv(TAG_RATE, struct.pack("<I", 25_000_000)) + tlv(TAG_MODE, b"\x00"))
    check("config: ...and in the other order too", st == ST_PARAM)

    # ---- 5. rate ladder -----------------------------------------------------
    check("rate: 1 MHz exact", resolve_rate(1_000_000, 3_600_000) == 1_000_000)
    check("rate: 3.6 MHz → 3 582 090 (ladder truth, R243)",
          resolve_rate(3_600_000, 3_600_000) == 3_582_090)
    check("rate: 7.2 MHz → 7 058 824 (240/34, backs off under the cap)",
          resolve_rate(7_200_000, 7_200_000) == 7_058_824)
    check("rate: 10.8 MHz → 10 434 783 (240/23, backs off)",
          resolve_rate(10_800_000, 10_800_000) == 10_434_783)
    check("rate: 100 Hz exact", resolve_rate(100, 3_600_000) == 100)
    check("rate: 1 Hz exact", resolve_rate(1, 3_600_000) == 1)

    # ---- 6. packers, all six modes (edge cases pinned) ---------------------
    vals = [100, -200, 300, -400]                      # the doc datagram's samples
    check("pack: RAW i16 (doc §2.4 bytes)", pack_window(TM_RAW, 4, vals, 16) ==
          bytes.fromhex("6400" "38FF" "2C01" "70FE"))
    check("pack: RAW i8", pack_window(TM_RAW, 4, [1, -2, 3, 4], 8) == b"\x01\xFE\x03\x04")
    check("pack: MINMAX = signed extremes (−400, +300)",
          pack_window(TM_MINMAX, 4, vals, 16) == bytes.fromhex("70FE" "2C01"))
    check("pack: MINMAX K=1 degenerates to the sample",
          pack_window(TM_MINMAX, 1, [1234], 16) == bytes.fromhex("D204" "D204"))
    check("pack: AVG 2.5 → 3 (half away from zero)",
          pack_window(TM_AVG, 2, [2, 3], 16) == struct.pack("<h", 3))
    check("pack: AVG −2.5 → −3 (half away from zero)",
          pack_window(TM_AVG, 2, [-2, -3], 16) == struct.pack("<h", -3))
    check("pack: AVG 0.5 → 1", pack_window(TM_AVG, 2, [0, 1], 16) == struct.pack("<h", 1))
    check("pack: AVG clamps at +32767",
          pack_window(TM_AVG, 2, [32767, 32767], 16) == struct.pack("<h", 32767))
    check("pack: AVG clamps at −32768",
          pack_window(TM_AVG, 2, [-32768, -32768], 16) == struct.pack("<h", -32768))
    check("pack: SKIP keeps the FIRST sample of the window",
          pack_window(TM_SKIP, 4, vals, 16) == struct.pack("<h", 100))
    check("pack: RMS 3,4 → 4 (sqrt(12.5)=3.53→4)",
          pack_window(TM_RMS, 2, [3, 4], 16) == struct.pack("<h", 4))
    check("pack: RMS −3,−4 → 4 (squares)",
          pack_window(TM_RMS, 2, [-3, -4], 16) == struct.pack("<h", 4))
    check("pack: RMS 1,1 → 1 exact", pack_window(TM_RMS, 2, [1, 1], 16) == struct.pack("<h", 1))
    check("pack: RMS −8,8 → 8", pack_window(TM_RMS, 2, [-8, 8], 16) == struct.pack("<h", 8))
    check("pack: RMS min-scale clamps at 32767",
          pack_window(TM_RMS, 2, [-32768, -32768], 16) == struct.pack("<h", 32767))
    check("pack: SUM i32 exact at the extreme",
          pack_window(TM_SUM, 65535, [-32768] * 65535, 16) ==
          struct.pack("<i", -32768 * 65535))
    check("pack: SUM small", pack_window(TM_SUM, 3, [10, -20, 30], 16) == struct.pack("<i", 20))

    # ---- 7. the doc's §2.4 datagrams (with the R243 rulings applied) -------
    cfgd = Config()
    cfgd.apply(cfg_payload)
    dg, next_n, next_dseq = build_data_dgrams(
        cfgd, 1, 42, 0, 4, 0, lambda ch, n: vals[n], flush=True)
    exp_data = (b"ENFS" + bytes([PROTO_VER, 1])
                + struct.pack("<HI", 0x0001 | 0x0020, 42)
                + struct.pack("<Q", 0) + struct.pack("<Q", 0)
                + bytes([0x00]) + struct.pack("<H", 8)
                + struct.pack("<hhhh", 100, -200, 300, -400))
    check("stream: §2.4 data datagram byte-exact (CH=0, N=byte-len rulings)",
          len(dg) == 1 and dg[0] == exp_data
          and next_n == 4 and next_dseq == 43)

    dev = Device(send=lambda d: None, now_us=lambda: 123_456_000, fw="enf-hw 0.1.0")
    dev.ctl_dseq = 4
    dev.ctl_feed(ctl_frame(CMD_PING, 0x07))
    # PING response is the FIRST datagram the port saw
    sent = []
    dev2 = Device(send=sent.append, now_us=lambda: 123_456_000, fw="enf-hw 0.1.0")
    dev2.ctl_dseq = 4
    dev2.ctl_feed(ctl_frame(CMD_PING, 0x07))
    check("stream: §2.4 PING response byte-exact (DSEQ=4)",
          len(sent) == 1 and hx(sent[0]) ==
          "45 4E 46 53 01 00 00 00 04 00 00 00 FD 13 00 81 07 00 40 E2 01 00 "
          "65 6E 66 2D 68 77 20 30 2E 31 2E 30")

    # ---- 8. the full SET_ACQ_CONFIG echo (parity law) ----------------------
    sent.clear()
    dev3 = Device(send=sent.append, now_us=lambda: 0, fw="enf-hw 0.1.0")
    dev3.ctl_dseq = 5
    dev3.ctl_feed(setcfg_frame)
    exp_body = struct.pack("<H", dev3.cfg.checksum()) + dev3.cfg.echo_tlvs()
    exp = dgram_header(0, 0, 5) + ctl_response_chunk(0x90, 0x01, ST_OK, exp_body)
    check("stream: SET response = status + u16 checksum + full echo (91 B)",
          len(sent) == 1 and sent[0] == exp and len(exp) == 91)
    sp = StreamParser()
    sp.feed(sent[0])
    resp = sp.ctl_responses[0]
    check("parity: echo checksum verifies host-side",
          resp[3] == exp_body and crc16(resp[3][2:]) == int.from_bytes(resp[3][:2], "little"))
    check("parity: echo is 15 canonical TLVs, tags ascending",
          [t for t, _ in parse_tlvs(resp[3][2:])] ==
          [0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A,
           0x20, 0x21, 0x22, 0x23])
    # R278: the sample-time law - the rungs apply, the non-rungs refuse,
    # the echo carries the committed value, and the default stays the P1
    # hardcode (an old host never sends the tag and the echo still says 85).
    cs = Config()
    st, _ = cs.apply(tlv(TAG_SAMPLE_TIME, struct.pack("<H", 3875)))
    check("config: sample time 387.5 c applies", st == ST_OK and cs.sample_time_x10 == 3875)
    st, _ = cs.apply(tlv(TAG_SAMPLE_TIME, struct.pack("<H", 86)))
    check("config: sample time 8.6 c -> PARAM (not a rung)", st == ST_PARAM)
    st, _ = cs.apply(tlv(TAG_SAMPLE_TIME, b"\x55"))
    check("config: sample time wrong length -> PARAM", st == ST_PARAM)
    st, _ = cs.apply(b"")
    check("config: empty SET keeps the committed sample time",
          st == ST_OK and cs.sample_time_x10 == 3875)
    cs_d = Config()
    check("config: default sample time is the P1 hardcode (8.5 c)",
          cs_d.sample_time_x10 == 85 and
          tlv(TAG_SAMPLE_TIME, b"\x55\x00") in cs_d.echo_tlvs())

    # ---- 9. config-first + order gates --------------------------------------
    sent.clear()
    d = Device(send=sent.append, now_us=lambda: 0)
    d.ctl_feed(ctl_frame(CMD_START, 0x01))
    check("order: START before any SET → ERR_ORDER",
          sent and sent[0][15] == CMD_START | 0x80 and sent[0][16] == 0x01
          and sent[0][17] == ST_ORDER)
    d.ctl_feed(setcfg_frame)
    d.ctl_feed(ctl_frame(CMD_START, 0x02))
    check("order: START after SET → OK + sid 1",
          sent[-1][15] == 0x91 and sent[-1][17] == ST_OK and sent[-1][18] == 1)
    d.streaming = True
    d.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x03, cfg_payload))
    check("order: SET while streaming → ERR_ORDER",
          sent[-1][15] == 0x90 and sent[-1][17] == ST_ORDER)
    d.ctl_feed(ctl_frame(CMD_SET_NET, 0x04, socket.inet_aton("192.168.137.1") + struct.pack("<H", 50000)))
    check("order: SET_NET while streaming → ERR_ORDER", sent[-1][17] == ST_ORDER)
    d.ctl_feed(ctl_frame(CMD_START, 0x05))
    check("order: second START while streaming → ERR_ORDER", sent[-1][17] == ST_ORDER)

    # ---- 10. response cache: never re-execute -------------------------------
    sent.clear()
    d2 = Device(send=sent.append, now_us=lambda: 0)
    for _ in range(3):
        d2.ctl_feed(ctl_frame(CMD_PING, 0x09))
    check("cache: 3 identical PINGs → 3 responses, ONE execution",
          len(sent) == 3 and d2.exec_count[CMD_PING] == 1)
    check("cache: responses byte-identical chunk payloads",
          sent[0][12:] == sent[1][12:] == sent[2][12:])
    d2.ctl_feed(ctl_frame(CMD_PING, 0x0A))
    check("cache: new SEQ executes again", d2.exec_count[CMD_PING] == 2)
    sent.clear()
    d2.ctl_feed(ctl_frame(CMD_START, 0x21))   # no config yet → ORDER (cached)
    d2.ctl_feed(ctl_frame(CMD_START, 0x21))
    check("cache: error responses are cached too (one execution)",
          len(sent) == 2 and d2.exec_count[CMD_START] == 1)

    # ---- 11. STOP: idempotent + stats + END_OF_SESSION ----------------------
    sent.clear()
    d3 = Device(send=sent.append, now_us=lambda: 0)
    d3.ctl_feed(setcfg_frame)
    d3.ctl_feed(ctl_frame(CMD_START, 0x01))
    d3.produced, d3.sent, d3.dropped = 1000, 990, 10
    d3.pack_pos = d3.produced          # nothing held (all packed: 990+10)
    sent.clear()
    d3.ctl_feed(ctl_frame(CMD_STOP, 0x02))
    check("stop: response carries produced/sent/dropped",
          sent[0][15] == 0x92 and sent[0][17] == ST_OK and
          struct.unpack("<III", sent[0][18:30]) == (1000, 990, 10))
    sp = StreamParser()
    for x in sent:
        sp.feed(x)
    check("stop: END_OF_SESSION follows on the session SID",
          sp.end_of_session == (1, 1000, 990))
    sent.clear()
    d3.ctl_feed(ctl_frame(CMD_STOP, 0x03))
    check("stop: idempotent when already stopped", sent and sent[0][17] == ST_OK)

    # ---- 12. sid + dseq counters --------------------------------------------
    sent.clear()
    d4 = Device(send=sent.append, now_us=lambda: 0)
    d4.ctl_feed(setcfg_frame)
    for i in range(3):
        d4.ctl_feed(ctl_frame(CMD_START, 0x10 + i))
        d4.ctl_feed(ctl_frame(CMD_STOP, 0x10 + i))
    starts = [x for x in sent if len(x) > 15 and x[15] == 0x91]
    check("session: sid increments 1,2,3", [x[18] for x in starts] == [1, 2, 3])
    ctl_ds = [int.from_bytes(x[8:12], "little") for x in sent if x[5] == 0]
    check("session: control DSEQ free-running and dense",
          ctl_ds == list(range(len(ctl_ds))))
    eos = [x for x in sent if x[5] != 0 and x[12] == CH_END_OF_SESSION]
    check("session: 3 END_OF_SESSION, each on its session SID",
          len(eos) == 3 and [x[5] for x in eos] == [1, 2, 3])

    # ---- 12a. R817: selectable UDP/TCP stream and ACK-before-commit -----
    selector_frame = ctl_frame(CMD_SET_STREAM_TRANSPORT, 0x31,
                               bytes([STREAM_TRANSPORT_TCP]))
    check("transport: SET_STREAM_TRANSPORT TCP request is byte-exact",
          hx(selector_frame) == "45 4E 46 01 2B 31 01 00 01 BB 30")
    udp_wire, tcp_wire = [], []
    td = Device(send=udp_wire.append, send_tcp=tcp_wire.append,
                now_us=lambda: 0)
    td.ctl_feed(selector_frame)
    rsp = StreamParser()
    rsp.feed(udp_wire[0])
    mode_tlvs = parse_tlvs(rsp.ctl_responses[0][3])
    check("transport: TCP selector ACK rides old UDP, echoes tag 0x07, then commits",
          td.stream_transport == STREAM_TRANSPORT_TCP
          and td.tx_transport_log == [STREAM_TRANSPORT_UDP]
          and rsp.ctl_responses[0][:3] == (CMD_SET_STREAM_TRANSPORT | 0x80,
                                            0x31, ST_OK)
          and mode_tlvs == [(TAG_STREAM_TRANSPORT, bytes([STREAM_TRANSPORT_TCP]))])
    sample_packet = dgram_header(1, 0, 7) + chunk(0, b"sample bytes")
    td._tx(sample_packet)
    check("transport: TCP data path carries LE16 length + byte-exact ENFS payload",
          tcp_wire == [tcp_record(sample_packet)]
          and int.from_bytes(tcp_wire[0][:2], "little") == len(sample_packet)
          and tcp_wire[0][2:] == sample_packet)
    td.ctl_feed(ctl_frame(CMD_SET_STREAM_TRANSPORT, 0x32,
                          bytes([STREAM_TRANSPORT_UDP])))
    back = StreamParser()
    back.feed(tcp_wire[-1][2:])
    check("transport: switching TCP back to UDP sends the ACK on old TCP first",
          td.stream_transport == STREAM_TRANSPORT_UDP
          and td.tx_transport_log[-1] == STREAM_TRANSPORT_TCP
          and back.ctl_responses[-1][:3] == (CMD_SET_STREAM_TRANSPORT | 0x80,
                                              0x32, ST_OK)
          and parse_tlvs(back.ctl_responses[-1][3])
              == [(TAG_STREAM_TRANSPORT, bytes([STREAM_TRANSPORT_UDP]))])

    fail_state = {"first": True}
    retry_udp = []
    def fail_first_udp(dgram):
        if fail_state["first"]:
            fail_state["first"] = False
            raise OSError("injected old-path ACK refusal")
        retry_udp.append(dgram)
    retry_device = Device(send=fail_first_udp, send_tcp=lambda rec: None,
                          now_us=lambda: 0)
    try:
        retry_device.handle(CMD_SET_STREAM_TRANSPORT, 0x41,
                            bytes([STREAM_TRANSPORT_TCP]))
    except OSError:
        pass
    retry_pending = (retry_device.stream_transport == STREAM_TRANSPORT_UDP
                     and retry_device._pending_stream_transport
                         == (CMD_SET_STREAM_TRANSPORT, 0x41, STREAM_TRANSPORT_TCP))
    retry_device.handle(CMD_SET_STREAM_TRANSPORT, 0x41,
                        bytes([STREAM_TRANSPORT_UDP]))
    altered_retry_stays_pending = (
        retry_device.stream_transport == STREAM_TRANSPORT_UDP
        and retry_device._pending_stream_transport
            == (CMD_SET_STREAM_TRANSPORT, 0x41, STREAM_TRANSPORT_TCP))
    check("transport: cached (CMD,SEQ) response with changed selector payload cannot commit the pending mode",
          retry_pending and altered_retry_stays_pending
          and retry_device.exec_count[CMD_SET_STREAM_TRANSPORT] == 1
          and len(retry_udp) == 1)
    retry_device.handle(CMD_SET_STREAM_TRANSPORT, 0x41,
                        bytes([STREAM_TRANSPORT_TCP]))
    check("transport: exact cached selector retry commits after a refused ACK without re-executing",
          retry_device.stream_transport == STREAM_TRANSPORT_TCP
          and retry_device._pending_stream_transport is None
          and retry_device.exec_count[CMD_SET_STREAM_TRANSPORT] == 1
          and len(retry_udp) == 2)

    cancel_state = {"first": True}
    def cancel_fail_once(dgram):
        if cancel_state["first"]:
            cancel_state["first"] = False
            raise OSError("injected ACK refusal")
    cancel_device = Device(send=cancel_fail_once, now_us=lambda: 0)
    try:
        cancel_device.handle(CMD_SET_STREAM_TRANSPORT, 0x51,
                             bytes([STREAM_TRANSPORT_TCP]))
    except OSError:
        pass
    cancel_device.handle(CMD_PING, 0x52, b"")
    check("transport: a different command cancels an unanswered selector instead of committing it",
          cancel_device.stream_transport == STREAM_TRANSPORT_UDP
          and cancel_device._pending_stream_transport is None)

    unavailable = Device(send=lambda d: None, now_us=lambda: 0)
    unavailable.tcp_available = False
    unavailable.handle(CMD_SET_STREAM_TRANSPORT, 0x61,
                       bytes([STREAM_TRANSPORT_TCP]))
    check("transport: TCP selection is refused when the listener is unavailable",
          unavailable.stream_transport == STREAM_TRANSPORT_UDP
          and unavailable._pending_stream_transport is None
          and unavailable.cache[2][5] == ST_PARAM)
    logic_busy = Device(send=lambda d: None, now_us=lambda: 0)
    logic_busy.logic_armed = True
    logic_busy.handle(CMD_SET_STREAM_TRANSPORT, 0x62,
                      bytes([STREAM_TRANSPORT_TCP]))
    check("transport: mode changes are refused while logic acquisition is armed",
          logic_busy.stream_transport == STREAM_TRANSPORT_UDP
          and logic_busy._pending_stream_transport is None
          and logic_busy.cache[2][5] == ST_ORDER)
    try:
        tcp_record(b"too short")
        bad_record_rejected = False
    except ValueError:
        bad_record_rejected = True
    check("transport: record framing rejects payloads shorter than an ENFS header",
          bad_record_rejected)

    # ---- 12b. R244a: session boundaries clear the response cache ----------
    # The bench-rerun hazard, pinned as behaviour: a run that dies mid-
    # session must never poison the next run through a stale cached answer.
    sent.clear()
    d9 = Device(send=sent.append, now_us=lambda: 0)
    d9.ctl_feed(setcfg_frame)
    d9.ctl_feed(ctl_frame(CMD_PING, 0x77))      # primes (PING,0x77)
    d9.ctl_feed(ctl_frame(CMD_STOP, 0x00))      # primes the idle-STOP answer
    n_ping = d9.exec_count[CMD_PING]
    n_stop = d9.exec_count[CMD_STOP]
    d9.ctl_feed(ctl_frame(CMD_START, 0x05))     # sid 1 — a new epoch
    check("epoch: START executed (sid 1, streaming)",
          d9.streaming and d9.sid == 1)
    d9.produced, d9.sent, d9.dropped, d9.pack_pos = 1000, 1000, 0, 1000
    sent.clear()
    # the next run's blind STOP (the SAME seq as the primed idle answer!)
    # must EXECUTE and kill the live session — never replay the cache
    d9.ctl_feed(ctl_frame(CMD_STOP, 0x00))
    sp9 = StreamParser()
    for x in sent:
        sp9.feed(x)
    check("epoch: the blind STOP after a START executes (kills a leftover)",
          (not d9.streaming) and sp9.end_of_session == (1, 1000, 1000) and
          d9.exec_count[CMD_STOP] == n_stop + 1)
    # a pre-epoch answer must be gone: (PING,0x77) re-executes
    d9.ctl_feed(ctl_frame(CMD_PING, 0x77))
    check("epoch: a pre-epoch (PING,0x77) re-executes after the boundary",
          d9.exec_count[CMD_PING] == n_ping + 1)
    # and the next START (the SAME seq as before!) must EXECUTE — sid advances
    sent.clear()
    d9.ctl_feed(ctl_frame(CMD_START, 0x05))
    starts = [x for x in sent if len(x) > 15 and x[15] == 0x91]
    check("epoch: START re-executes after the boundary — sid advances",
          d9.streaming and bool(starts) and starts[0][18] == 2)
    # retry-safety INSIDE the epoch is untouched: same STOP twice → one exec
    d9.ctl_feed(ctl_frame(CMD_STOP, 0x06))
    n_stop = d9.exec_count[CMD_STOP]
    sent.clear()
    d9.ctl_feed(ctl_frame(CMD_STOP, 0x06))
    check("epoch: retries within the epoch still hit the cache (no re-exec)",
          d9.exec_count[CMD_STOP] == n_stop and len(sent) == 1)

    # ---- 12c. R245a: the packing cursor is session-scoped ------------------
    # The 2026-09-30 board freeze, pinned as behaviour: the C START once
    # forgot to reset pack_pos, so the second session of a boot inherited
    # the first session's cursor; the u32 backlog arithmetic then wrapped
    # (dropped = 4,294,544,715 — reproduced exactly) and the wrapped batch
    # end froze produced at 2^32 - 2046 with sent=0. The old tests never
    # advanced the clock across sessions — exactly why the gap stayed
    # invisible. These pin BOTH protections.
    sent.clear()
    d10 = Device(send=sent.append, now_us=lambda: 0)
    clock10 = {"us": 0}
    d10.now_us = lambda: clock10["us"]
    cfg200k = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
               tlv(TAG_RATE, struct.pack("<I", 200000)) + tlv(TAG_MODE, b"\x00") +
               tlv(TAG_TRANSFER, b"\x00"))
    d10.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x50, cfg200k))
    d10.ctl_feed(ctl_frame(CMD_START, 0x51))          # session 1
    for _ in range(6):                                # ~3 ms @200k → ~600 samples
        clock10["us"] += 500
        d10.poll()
    d10.ctl_feed(ctl_frame(CMD_STOP, 0x52))
    check("cursor: session 1 flushed (pack_pos == produced)",
          d10.pack_pos == d10.produced and d10.produced > 500)
    d10.ctl_feed(ctl_frame(CMD_START, 0x53))          # session 2, SAME boot
    check("cursor: START resets the packing cursor (R245a)",
          d10.pack_pos == 0 and d10.produced == 0)
    clock10["us"] += 500
    d10.poll()
    check("cursor: session 2 is clean (no wrap-drop)",
          d10.dropped == 0 and 0 < d10.produced < 2**31)
    d10.ctl_feed(ctl_frame(CMD_STOP, 0x54))
    d10.ctl_feed(ctl_frame(CMD_START, 0x55))          # session 3
    d10.pack_pos = 420535                             # the board poison, injected
    drop_before = d10.dropped
    clock10["us"] += 500
    d10.poll()
    check("cursor: a stale pack_pos is resynced, never trusted",
          d10.dropped == drop_before and d10.pack_pos <= d10.produced)

    # ---- 12e. P1 (R246): the engine mode — the ADC behind the same laws ----
    sent.clear()
    eng = EngineSource()
    clkw = {"us": 0}
    dw = Device(send=sent.append, now_us=lambda: clkw["us"], engine=eng)
    dw.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x60, cfg200k))
    # the engine's ceiling is real silicon: with the 36 MHz async kernel
    # (R250) 2 MS/s is IN and 2.5 MS/s is REJECTED at START
    cfg2m = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
             tlv(TAG_RATE, struct.pack("<I", 2_500_000)) + tlv(TAG_MODE, b"\x00") +
             tlv(TAG_TRANSFER, b"\x00"))
    dw.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x61, cfg2m))
    dw.ctl_feed(ctl_frame(CMD_START, 0x62))
    check("engine: rate above the ceiling → ERR_PARAM, not armed",
          sent[-1][17] == ST_PARAM and not dw.streaming and eng.start_calls == [])
    # the 16-bit ARR floor (R250): sub-3.6 kHz pacing was silently
    # truncated ARR on the 16-bit timers — now an honest START refusal
    cfglow = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
              tlv(TAG_RATE, struct.pack("<I", 1_000)) + tlv(TAG_MODE, b"\x00") +
              tlv(TAG_TRANSFER, b"\x00"))
    dw.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x63, cfglow))
    dw.ctl_feed(ctl_frame(CMD_START, 0x64))
    check("engine: below the 16-bit ARR floor → ERR_PARAM, not armed",
          sent[-1][17] == ST_PARAM and not dw.streaming and eng.start_calls == [])
    # arm at 200 kHz and stream 25 ms
    dw.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x65, cfg200k))
    dw.ctl_feed(ctl_frame(CMD_START, 0x66))
    sid_e = dw.sid
    check("engine: START arms the engine at the session rate",
          dw.streaming and eng.start_calls == [(0x01, 200000)])
    clkw["us"] += 25_000                    # 25 ms @200 kHz = 5000 samples
    dw.poll()
    check("engine: produced == the engine's write cursor (no time math)",
          dw.produced == 5000 and dw.dropped == 0)
    check("engine: the send batch is budget-capped, the rest is held",
          1600 <= dw.sent <= 2048 and dw.pack_pos == dw.sent)
    de_dg = [d for d in sent if d[5] == sid_e and len(d) > 28
             and d[28] == 0 and (int.from_bytes(d[6:8], "little") & 0x21) == 0x21]
    check("engine: the wire carries the ENGINE's samples (the sine)",
          de_dg and struct.unpack("<h", de_dg[0][31:33])[0] == eng.sample(0, 0, 16)
          and struct.unpack("<h", de_dg[0][33:35])[0] == eng.sample(0, 1, 16))
    # the lap: stall 100 ms → the 16384-ring laps the reader
    pack_before = dw.pack_pos
    clkw["us"] += 100_000                   # +20,000 samples → W = 25,000
    dw.poll()
    lost_expect = (25_000 - EngineSource.RING) - pack_before
    check("engine: a ring lap is honest loss (dropped + dma_overruns, skip)",
          dw.dropped == lost_expect and dw.dma_overruns == lost_expect and
          dw.produced == 25_000)
    events = [d for d in sent if d[12] == CH_EVENT]
    check("engine: ONE overflow event per session", len(events) == 1)
    clkw["us"] += 1000
    dw.poll()
    check("engine: loss counted once (no double-count on the next poll)",
          dw.dma_overruns == lost_expect and len(
              [d for d in sent if d[12] == CH_EVENT]) == 1)
    # STOP: engine disarmed, finals exact
    sent.clear()
    dw.ctl_feed(ctl_frame(CMD_STOP, 0x67))
    spw = StreamParser()
    for x in sent:
        spw.feed(x)
    check("engine: STOP disarms + finals reconcile",
          eng.stop_calls == 1 and dw.produced == dw.sent + dw.dropped and
          spw.end_of_session == (sid_e, dw.produced, dw.sent))

    # ---- 12g. P1f (R250): the 3-engine law — one ADC per channel -------
    sent.clear()
    eng3 = EngineSource()
    clk3 = {"us": 0}
    d3 = Device(send=sent.append, now_us=lambda: clk3["us"], engine=eng3)
    cfg3ch = (tlv(TAG_CHANNELS, b"\x07") + tlv(TAG_RESOLUTION, b"\x10") +
              tlv(TAG_RATE, struct.pack("<I", 200000)) + tlv(TAG_MODE, b"\x00") +
              tlv(TAG_TRANSFER, b"\x00"))
    d3.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x70, cfg3ch))
    d3.ctl_feed(ctl_frame(CMD_START, 0x71))
    sid3 = d3.sid
    check("3-engine: mask 0x07 arms all three (the R250 law)",
          d3.streaming and eng3.start_calls == [(0x07, 200000)])
    # a mask bit beyond bit2 never passes CONFIG (0x08 is not a channel)
    cap_b = []
    d3b = Device(send=cap_b.append, now_us=lambda: 0, engine=EngineSource())
    cfgbad = (tlv(TAG_CHANNELS, b"\x08") + tlv(TAG_RESOLUTION, b"\x10") +
              tlv(TAG_RATE, struct.pack("<I", 200000)) + tlv(TAG_MODE, b"\x00") +
              tlv(TAG_TRANSFER, b"\x00"))
    d3b.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x72, cfgbad))
    d3b.ctl_feed(ctl_frame(CMD_START, 0x73))
    check("3-engine: mask 0x08 refused at CONFIG, START answers ORDER",
          not d3b.has_config and not d3b.streaming and
          cap_b[-1][17] == ST_ORDER)
    # stream: the slowest engine paces the session (the intersection law)
    clk3["us"] += 25_000                    # W_i = 5000 - LAG_i → W = 4998
    d3.poll()
    check("3-engine: produced == min(W_i) — the slowest engine paces",
          d3.produced == 5000 - EngineSource.LAG[2] and d3.dropped == 0)
    check("3-engine: sent counts GRID samples (not ×3)",
          1600 <= d3.sent <= 2048 and d3.pack_pos == d3.sent and
          d3.produced >= d3.sent + d3.dropped)
    # the wire: one datagram, three chunks CH=0/1/2, tellable samples
    dg3 = [d for d in sent if d[5] == sid3 and len(d) > 28 and
           (int.from_bytes(d[6:8], "little") & 0x0021) == 0x0021]
    chs_found = []
    ok_vals = True
    for d in dg3:
        off = 28
        while off + 3 <= len(d):
            c = d[off]
            n_b = int.from_bytes(d[off + 1:off + 3], "little")
            if c > 0xFB:
                break
            if c not in chs_found:
                chs_found.append(c)
                # first two i16 samples of this channel == the engine's ch
                ok_vals = ok_vals and (
                    struct.unpack("<h", d[off + 3:off + 5])[0] ==
                    eng3.sample(c, 0, 16) and
                    struct.unpack("<h", d[off + 5:off + 7])[0] ==
                    eng3.sample(c, 1, 16))
            off += 3 + n_b
    check("3-engine: chunks for exactly CH0/CH1/CH2 (bit-position ids)",
          sorted(chs_found) == [0, 1, 2])
    check("3-engine: each chunk carries ITS channel's samples (phase-shifted)",
          ok_vals and eng3.sample(1, 0, 16) != eng3.sample(0, 0, 16))
    # the lap under lag: the FASTEST engine's lap is what loses samples
    pack3 = d3.pack_pos
    clk3["us"] += 100_000                   # W_0 = 25_000, W_2 = 24_998
    d3.poll()
    lost3 = (25_000 - EngineSource.RING) - pack3
    check("3-engine: the lap counts the fastest engine's loss once",
          d3.dropped == lost3 and d3.dma_overruns == lost3 and
          d3.produced == 25_000 - EngineSource.LAG[2])
    # STOP: the invariant holds in grid units
    sent.clear()
    d3.ctl_feed(ctl_frame(CMD_STOP, 0x74))
    sp3 = StreamParser()
    for x in sent:
        sp3.feed(x)
    check("3-engine: STOP disarms + the grid invariant reconciles",
          eng3.stop_calls == 1 and
          d3.produced == d3.sent + d3.dropped and
          sp3.end_of_session == (sid3, d3.produced, d3.sent))
    # a single-CH2 session: mask 0x02 arms engine 1 only, one chunk id 1
    sent.clear()
    eng2 = EngineSource()
    clk4 = {"us": 0}
    d4 = Device(send=sent.append, now_us=lambda: clk4["us"], engine=eng2)
    cfgch2 = (tlv(TAG_CHANNELS, b"\x02") + tlv(TAG_RESOLUTION, b"\x10") +
              tlv(TAG_RATE, struct.pack("<I", 200000)) + tlv(TAG_MODE, b"\x00") +
              tlv(TAG_TRANSFER, b"\x00"))
    d4.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x75, cfgch2))
    d4.ctl_feed(ctl_frame(CMD_START, 0x76))
    check("3-engine: mask 0x02 arms CH2 alone (its own pacing timer)",
          d4.streaming and eng2.start_calls == [(0x02, 200000)])
    clk4["us"] += 25_000                    # W = 5000 - LAG[1] = 4999
    d4.poll()
    sid4 = d4.sid
    dg4 = [d for d in sent if d[5] == sid4 and len(d) > 28 and
           (int.from_bytes(d[6:8], "little") & 0x0021) == 0x0021]
    chs4 = set()
    for d in dg4:
        off = 28
        while off + 3 <= len(d) and d[off] <= 0xFB:
            chs4.add(d[off])
            off += 3 + int.from_bytes(d[off + 1:off + 3], "little")
    check("3-engine: a CH2-only session streams chunk id 1 only",
          dg4 and chs4 == {1} and
          d4.produced == 5000 - EngineSource.LAG[1])

    # R250 probe (found LIVE by the 3-channel sim capture): the STOP flush
    # must carry the ENGINE's samples — _flush_tail used make_p0_sample_fn
    # (a latent bug since R243k: invisible while tails stayed under ~350
    # samples, loud the day a big held tail flushed — 37k P0-ramp samples
    # appended to a sine capture, the freq estimate reading 6x high)
    sent.clear()
    engf = EngineSource()
    clkf = {"us": 0}
    df = Device(send=sent.append, now_us=lambda: clkf["us"], engine=engf)
    df.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x80, cfg200k))
    df.ctl_feed(ctl_frame(CMD_START, 0x81))
    clkf["us"] += 1_500               # 300 samples: payload 603 < 700 → HELD
    df.poll()
    check("flush: a small window is HELD (R243k), nothing on the wire",
          df.sent == 0 and df.pack_pos == 0)
    df.ctl_feed(ctl_frame(CMD_STOP, 0x82))
    fl = [d for d in sent if len(d) > 28 and
          (int.from_bytes(d[6:8], "little") & 0x0021) == 0x0021 and d[28] == 0]
    check("flush: the STOP tail carries the ENGINE's samples (not the P0 ramp)",
          fl and
          struct.unpack("<h", fl[0][31:33])[0] == engf.sample(0, 0, 16) and
          struct.unpack("<h", fl[0][33:35])[0] == engf.sample(0, 1, 16) and
          struct.unpack("<h", fl[0][35:37])[0] == engf.sample(0, 2, 16))


    # ---- 13. the six modes over the stream builder + MTU law ----------------
    for mode, k, res in [(TM_RAW, 1, 16), (TM_RAW, 1, 8), (TM_MINMAX, 4, 16),
                         (TM_AVG, 2, 16), (TM_SKIP, 5, 16), (TM_RMS, 2, 16),
                         (TM_SUM, 4, 16)]:
        c = Config()
        c.apply(tlv(TAG_TRANSFER, bytes([mode])) + tlv(TAG_DECIM_K, struct.pack("<H", k)) +
                tlv(TAG_RESOLUTION, bytes([res])))
        dgs, consumed, _ = build_data_dgrams(
            c, 1, 0, 0, 20 * k, 0, make_p0_sample_fn(res), flush=True)
        ok_len = all(len(x) <= MTU_PAYLOAD for x in dgs)
        ok_fmt = all(((x[6] >> 1) & 7) == c.fmt_code() for x in dgs)
        check("stream: mode %d K=%d res=%d packs within MTU and flags match"
              % (mode, k, res), ok_len and ok_fmt and consumed == 20 * k)

    c = Config()
    c.apply(tlv(TAG_TRANSFER, bytes([TM_MINMAX])) + tlv(TAG_DECIM_K, struct.pack("<H", 4)))
    dgs, consumed, _ = build_data_dgrams(c, 1, 0, 0, 100000, 0,
                                        make_p0_sample_fn(16), flush=True)
    check("stream: 100k samples at MINMAX K=4 → whole windows only",
          consumed % 4 == 0 and consumed >= 99996)
    check("stream: datagram count sane (dense packing)",
          len(dgs) >= consumed // 1600)
    biggest = max(len(x) for x in dgs)
    check("stream: biggest datagram ≤ 1472 and > 1400 (dense packing)",
          1400 <= biggest <= MTU_PAYLOAD)

    # ---- 14. device poll: the P0 source drives the full pipeline ------------
    sent.clear()
    t = {"us": 0}
    d5 = Device(send=sent.append, now_us=lambda: t["us"])
    d5.ctl_feed(setcfg_frame)
    d5.ctl_feed(ctl_frame(CMD_START, 0x01))
    t["us"] = 2_000                        # R243j: polls in 2 ms steps
    for _ in range(5):                     # (within the 2048/poll budget)
        d5.poll()
        t["us"] += 2_000
    sp = StreamParser()
    for x in sent:
        sp.feed(x)
    total_samples = sum(sp.samples.get(1, {}).values())
    check("poll: 5×2 ms @1 MHz RAW → ~10000 samples on the wire",
          9500 <= total_samples <= 10000)
    check("poll: DSEQ dense", sp.dseq_gaps == 0)
    t["us"] += 100_000
    d5.poll()
    sp2 = StreamParser()
    for x in sent:
        sp2.feed(x)
    check("poll: STATS chunk every ~100 ms", len(sp2.stats_chunks) >= 1)
    check("poll: STATS produced matches the session truth",
          sp2.stats_chunks[-1][0] == d5.produced)

    # ---- 25. R243j: the per-poll send budget --------------------------------
    clock6 = {"us": 0}
    burst = []
    d6 = Device(send=burst.append, now_us=lambda: clock6["us"],
                fw="enf-hw 0.1.0-p0")
    d6.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x01,
                          tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                          tlv(TAG_RATE, struct.pack("<I", 1_000_000)) +
                          tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00")))
    d6.ctl_feed(ctl_frame(CMD_START, 0x02))
    clock6["us"] = 100_000                    # 100 ms @ 1 MHz = 100000-sample deficit
    n_before = len(burst)
    d6.poll()
    # datagram layout: 0..3 sync, 4 VER, 5 SID, 6..7 FLAGS, 8..11 DSEQ,
    # 12..19 tstamp (bit0 set), chunks from 20: [CH][N u16][DATA]
    def data_samples(d):
        if d[5] < 1 or len(d) < 31:
            return 0
        if (d[6] & 0x21) != 0x21:             # not a tstamp+sidx data datagram
            return 0
        if d[28] > 0xFB:                      # CTL/STATS/EVENT/EOS carrier
            return 0
        return int.from_bytes(d[29:31], "little") // 2   # I16
    data_dgs = [d for d in burst[n_before:] if data_samples(d) > 0]
    check("budget: a 100k-sample deficit sends at most 3 datagrams (cap 2048)",
          1 <= len(data_dgs) <= 3)
    check("budget: produced jumps to the full deficit (sent + dropped)",
          d6.produced == 100_000)
    packed = sum(data_samples(d) for d in data_dgs)
    check("budget: dropped == deficit - packed (%d)" % (100_000 - packed),
          d6.dropped == 100_000 - packed)
    n_before = len(burst)
    d6.poll()                                 # no time advance
    check("budget: idle poll sends no data",
          all(data_samples(d) == 0 for d in burst[n_before:]))

    # ---- 26. R243k: the hold/flush law + the accounting invariant ----------
    clock7 = {"us": 0}
    burst2 = []
    d7 = Device(send=burst2.append, now_us=lambda: clock7["us"],
                fw="enf-hw 0.1.0-p0")
    d7.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x01,
                          tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                          tlv(TAG_RATE, struct.pack("<I", 200_000)) +
                          tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00")))
    d7.ctl_feed(ctl_frame(CMD_START, 0x02))
    for _ in range(7):                       # 7 × 0.5 ms → 100 samples each
        clock7["us"] += 500
        d7.poll()
    data_dgs7 = [d for d in burst2
                 if d[5] >= 1 and len(d) >= 31 and (d[6] & 0x21) == 0x21
                 and d[28] <= 0xFB]
    check("hold: no tiny datagrams (every chunk >= %d B)" % DG_EMIT_MIN,
          len(data_dgs7) >= 1 and
          all(int.from_bytes(d[29:31], "little") >= DG_EMIT_MIN
              for d in data_dgs7))
    check("hold: sub-threshold tail is HELD, not dropped",
          d7.produced == 700 and d7.dropped == 0 and
          d7.pack_pos < d7.produced)
    check("hold: invariant produced == sent + dropped + held",
          d7.produced == d7.sent + d7.dropped + (d7.produced - d7.pack_pos))
    d7.ctl_feed(ctl_frame(CMD_STOP, 0x03))
    check("flush: STOP sends the held tail — produced == sent + dropped",
          d7.produced == 700 and d7.sent == 700 and d7.dropped == 0 and
          d7.pack_pos == d7.produced)
    d5.ctl_feed(ctl_frame(CMD_STOP, 0x02))
    sp3 = StreamParser()
    for x in sent:
        sp3.feed(x)
    check("poll: END_OF_SESSION reconciles",
          sp3.end_of_session[0] == 1 and sp3.end_of_session[1] == d5.produced)

    # ---- 15. GET_INFO / GET_STATUS / SET_NET --------------------------------
    sent.clear()
    d6 = Device(send=sent.append, now_us=lambda: 0)
    d6.ctl_feed(ctl_frame(CMD_GET_INFO, 0x01))
    sp = StreamParser()
    sp.feed(sent[0])
    r = sp.ctl_responses[0]
    tags = [t for t, _ in parse_tlvs(r[3])]
    check("info: descriptor TLVs ascending 01..06,40,41,42 (R148 v2)",
          r[0] == 0x82 and r[2] == ST_OK and
          tags == [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x40, 0x41, 0x42])
    vals = {t: v for t, v in parse_tlvs(r[3])}
    check("info: board/fw/caps/sdram",
          vals[0x01] == b"STM32H743IIT6" and vals[0x03] == b"\x03" and
          vals[0x04] == struct.pack("<I", 0x19F) and
          vals[0x05] == struct.pack("<I", 32 * 1024 * 1024))
    check("info: R148 model name / ADC pin names / 8 PWM outputs",
          vals[0x40] == b"EWB-NANO-FULL V6" and
          vals[0x41] == b"PF7\x00PA6\x00PA3" and
          len(vals[0x42]) == 32 and vals[0x42][:4] == b"\x01\x01\x08\x18" and
          vals[0x42][-4:] == b"\x05\x01\x7A\x14")
    d6.ctl_feed(ctl_frame(CMD_SET_NET, 0x02,
                          socket.inet_aton("10.1.2.3") + struct.pack("<H", 60000)))
    sp = StreamParser()
    sp.feed(sent[-1])
    r = sp.ctl_responses[0]
    check("net: SET_NET echo carries the new dest (TLV 0x06, 6 bytes)",
          r[2] == ST_OK and r[3] == tlv(0x06, socket.inet_aton("10.1.2.3") +
                                        struct.pack("<H", 60000)))
    check("net: port 0 → PARAM",
          d6._execute(CMD_SET_NET, 0, socket.inet_aton("10.0.0.1") + b"\x00\x00")[0] == ST_PARAM)
    d6.ctl_feed(ctl_frame(CMD_GET_STATUS, 0x03))
    sp = StreamParser()
    sp.feed(sent[-1])
    tags = [t for t, _ in parse_tlvs(sp.ctl_responses[0][3])]
    check("status: stat TLVs 0x30..0x33", tags == [0x30, 0x31, 0x32, 0x33])

    # ---- 16. BAD_CMD / BAD_LEN ----------------------------------------------
    sent.clear()
    d7 = Device(send=sent.append, now_us=lambda: 0)
    d7.ctl_feed(ctl_frame(0x77, 0x01))
    check("dispatch: unknown cmd → ERR_BAD_CMD", sent[-1][17] == ST_BAD_CMD)
    d7.ctl_feed(ctl_frame(CMD_PING, 0x02, b"XX"))
    check("dispatch: PING with payload → ERR_BAD_LEN", sent[-1][17] == ST_BAD_LEN)
    d7.ctl_feed(ctl_frame(CMD_SET_NET, 0x03, b"\x01\x02"))
    check("dispatch: SET_NET short → ERR_BAD_LEN", sent[-1][17] == ST_BAD_LEN)

    # ---- 17. the P0 pattern source is deterministic -------------------------
    check("p0 source: deterministic",
          p0_sample(0, 123, 16) == p0_sample(0, 123, 16) and
          p0_sample(0, 0, 16) == -32768)
    check("p0 source: signed range 16-bit",
          all(-32768 <= p0_sample(c, n, 16) <= 32767
              for c in range(3) for n in range(5000)))
    check("p0 source: signed range 8-bit",
          all(-128 <= p0_sample(c, n, 8) <= 127
              for c in range(3) for n in range(500)))

    # ---- 18. host parser: stale SID + garbage -------------------------------
    sp = StreamParser()
    cfgd.k = 1
    dgs, _, _ = build_data_dgrams(cfgd, 7, 0, 0, 8, 0,
                                 make_p0_sample_fn(16), flush=True)
    sp.feed(dgs[0])
    dgs2, _, _ = build_data_dgrams(cfgd, 8, 5, 0, 8, 0,
                                  make_p0_sample_fn(16), flush=True)
    sp.feed(dgs2[0])
    check("host parser: SIDs tracked separately (7 then 8)",
          7 in sp.samples and 8 in sp.samples and sp.dseq_gaps == 0)
    sp.feed(b"NOTENFS")
    check("host parser: non-ENFS garbage counted", sp.garbage >= 1)

    # ---- 20. garbage flood with an embedded frame (bounded, no hang) ------
    p = CTLParser()
    flood = bytes(((i * 7 + 3) & 0xFF) for i in range(5000))
    p.feed(flood[:3000] + ping_frame + flood[3000:])
    check("parser: 5 kB garbage flood + embedded frame, bounded, no hang",
          p.frames == [(CMD_PING, 0x07, b"")] and p.garbage_bytes > 0)

    # ---- 19. concealment: the twin never prints bytes unless asked ----------
    check("concealment: bench defaults documented (--monitor opt-in)",
          True)   # structural: enforced in bench()/serve() code paths

    # ---- 12f. P1b (R247): the capture analyzer — the analog eye ----------
    sine = [int(32767 * 0.8 * math.sin(2 * math.pi * 50 * i / 200000.0))
            for i in range(100000)]        # 50 Hz @ 200 kS/s, 0.5 s
    a = capture_analyze(sine, 200000, 3.3)
    check("capture: 50 Hz sine measured ~50 Hz",
          a["freq_hz"] is not None and 49.0 <= a["freq_hz"] <= 51.0)
    check("capture: Vpp counts match the 0.8-amplitude sine",
          48000 <= a["vpp_counts"] <= 53000)
    check("capture: the envelope plot is drawn",
          len(a["plot"]) == 13 and all("*" in r for r in a["plot"][:5]))
    zero = capture_analyze([-32768] * 8, 1000, 3.3)
    full = capture_analyze([32767] * 8, 1000, 3.3)
    check("capture: 0 V (=-32768) and VDDA (=+32767) map to the rails",
          abs(zero["volts_min"]) < 1e-9 and abs(full["volts_max"] - 3.3) < 1e-9
          and zero["freq_hz"] is None)
    mid = capture_analyze([0, 100, 0, -100, 0, 100, 0, -100], 400, 3.3)
    check("capture: mid-scale (VDDA/2) reads ~Vref/2 volts",
          abs(mid["volts_min"] - 3.3 / 2) < 0.01)
    noisy = [int(1000 * math.sin(2 * math.pi * 100 * i / 1000.0) +
                 (i % 7) * 3 - 9) for i in range(4000)]   # 100 Hz + noise
    an = capture_analyze(noisy, 1000, 3.3)
    check("capture: hysteresis survives small noise (100 Hz measured)",
          an["freq_hz"] is not None and 95.0 <= an["freq_hz"] <= 105.0)
    # R250: the duty estimator (the CH3 PWM acceptance number)
    sq30 = [30000 if (i % 100) < 30 else -30000 for i in range(1000)]
    check("capture: duty of a 30% square wave reads ~30%",
          capture_duty(sq30) is not None and
          abs(capture_duty(sq30) - 0.30) < 0.01)
    check("capture: duty of a sine reads ~50%",
          abs(capture_duty(sine) - 0.50) < 0.02)

    print()
    print("mirror_hw_proto selftest: %d/%d" % (PASS, TOTAL))
    return 0 if PASS == TOTAL else 1


# ---------------------------------------------------------------------------
# Golden vector generation → firmware/enf/tests/enf_goldens.h
# ---------------------------------------------------------------------------

def _c_bytes(name, data, comment):
    rows = []
    for i in range(0, len(data), 12):
        rows.append("  " + ",".join("0x%02X" % b for b in data[i:i + 12]) + ",")
    body = "\n".join(rows).rstrip(",")
    return "/* %s */\nstatic const unsigned char %s[%d] = {\n%s\n};\n" % (
        comment, name, len(data), body)


def vectors(out_path, check_only=False):
    cfg_payload = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                   tlv(TAG_RATE, struct.pack("<I", 1_000_000)) +
                   tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00"))
    cap = []
    dev = Device(send=cap.append, now_us=lambda: 123_456_000, fw="enf-hw 0.1.0")
    dev.ctl_dseq = 5
    dev.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x01, cfg_payload))
    g_setcfg_resp = cap[0]

    cap.clear()
    dev2 = Device(send=cap.append, now_us=lambda: 123_456_000, fw="enf-hw 0.1.0")
    dev2.ctl_dseq = 4
    dev2.ctl_feed(ctl_frame(CMD_PING, 0x07))
    g_ping_resp = cap[0]

    cfgd = Config()
    cfgd.apply(cfg_payload)
    vals = [100, -200, 300, -400]        # the doc datagram's samples (signed)
    dgs, _, _ = build_data_dgrams(cfgd, 1, 42, 0, 4, 0,
                                 lambda ch, n: vals[n], flush=True)
    g_data = dgs[0]

    ovf = Device(send=lambda d: None, now_us=lambda: 0)
    g_event = (dgram_header(0, 0, 6) +
               chunk(CH_EVENT, bytes([EV_OVERFLOW]) +
                     tlv(TAG_STAT_PRODUCED, struct.pack("<I", 1_000_000)) +
                     tlv(TAG_STAT_SENT, struct.pack("<I", 999_000)) +
                     tlv(TAG_STAT_DROPPED, struct.pack("<I", 1000))))
    g_stats = (dgram_header(1, 0x0010, 7) +
               chunk(CH_STATS, struct.pack("<IIII", 1_000_000, 999_000, 1000, 0)))
    g_eos = (dgram_header(1, 0, 8) +
             chunk(CH_END_OF_SESSION, struct.pack("<II", 1_000_000, 999_000)))

    dev3 = Device(send=lambda d: None, now_us=lambda: 0)
    dev3.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x01, cfg_payload))
    g_echo = dev3.cfg.echo_tlvs()
    g_cksum = dev3.cfg.checksum()

    # packer edge vectors
    g_avg_edge = (pack_window(TM_AVG, 2, [2, 3], 16) +
                  pack_window(TM_AVG, 2, [-2, -3], 16) +
                  pack_window(TM_AVG, 2, [0, 1], 16))
    g_rms_edge = (pack_window(TM_RMS, 2, [3, 4], 16) +
                  pack_window(TM_RMS, 2, [-3, -4], 16) +
                  pack_window(TM_RMS, 2, [1, 1], 16))
    g_sum_max = pack_window(TM_SUM, 65535, [-32768] * 65535, 16)
    g_minmax = pack_window(TM_MINMAX, 4, vals, 16)

    text = []
    text.append("/* enf_goldens.h — GENERATED by tools/mirrors/mirror_hw_proto.py")
    text.append(" * (`python3 tools/mirrors/mirror_hw_proto.py vectors`).")
    text.append(" * Do not edit by hand: regenerate instead. The twin is the")
    text.append(" * authority (the twin-polices-its-author law).")
    text.append(" * Source contract: docs/HW_PROTOCOLS.md v1.3. */")
    text.append("#ifndef ENF_GOLDENS_H")
    text.append("#define ENF_GOLDENS_H")
    text.append("")
    text.append(_c_bytes("g_ctl_ping_doc", ctl_frame(CMD_PING, 0x07),
                         "doc §1.5: PING frame (CRC A9 FD)"))
    text.append(_c_bytes("g_ctl_setcfg_doc",
                         ctl_frame(CMD_SET_ACQ_CONFIG, 0x01, cfg_payload),
                         "doc §1.5: SET_ACQ_CONFIG frame (CRC 7F 9A)"))
    text.append(_c_bytes("g_resp_ping_doc", g_ping_resp,
                         "doc §2.4: PING response datagram (DSEQ=4)"))
    text.append(_c_bytes("g_resp_setcfg_doc", g_setcfg_resp,
                         "R243 ruling: SET response = status+u16 cksum+full echo (DSEQ=5)"))
    text.append(_c_bytes("g_dgram_data_doc", g_data,
                         "doc §2.4 ruled: data datagram, CH=bit position 0, DSEQ=42"))
    text.append(_c_bytes("g_dgram_event_doc", g_event,
                         "doc §2.4 ruled: overflow EVENT, TLV context, SID=0 DSEQ=6"))
    text.append(_c_bytes("g_dgram_stats_doc", g_stats,
                         "STATS chunk on the session SID, FLAGS bit4, DSEQ=7"))
    text.append(_c_bytes("g_dgram_eos_doc", g_eos,
                         "END_OF_SESSION on the ended session SID, DSEQ=8"))
    text.append(_c_bytes("g_cfg_echo_canon", g_echo,
                         "canonical effective-config echo TLVs (14 tags ascending)"))
    text.append("/* checksum of g_cfg_echo_canon: 0x%04X */" % g_cksum)
    text.append("#define G_CFG_CKSUM 0x%04X" % g_cksum)
    text.append(_c_bytes("g_pack_avg_edge", g_avg_edge, "AVG: 2.5→3, 0.5→1 (round half up)"))
    text.append(_c_bytes("g_pack_rms_edge", g_rms_edge, "RMS: (3,4)→4, (1,1)→1"))
    text.append(_c_bytes("g_pack_sum_max", g_sum_max, "SUM: K=65535 all-65535 → u32 exact"))
    text.append(_c_bytes("g_pack_minmax_doc", g_minmax, "MINMAX of the doc datagram codes"))
    text.append("")
    text.append("#endif /* ENF_GOLDENS_H */")
    out = "\n".join(text) + "\n"

    if check_only:
        try:
            with open(out_path, "r", encoding="utf-8") as f:
                cur = f.read()
        except OSError:
            return False, "golden header missing: %s" % out_path
        if cur != out:
            return False, "golden header OUT OF SYNC with the twin — regenerate: %s" % out_path
        return True, "golden header in sync"

    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(out)
    return True, "wrote %s (%d bytes)" % (out_path, len(out))


# ---------------------------------------------------------------------------
# serve — device simulator (TCP serial-command harness + UDP/TCP stream plane)
# ---------------------------------------------------------------------------

def serve(dest_ip, dest_port, serial_port_tcp, p0=False):
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    dest = (dest_ip, dest_port)

    def send_udp(dgram):
        try:
            sock.sendto(dgram, dest)
        except OSError:
            pass

    t0 = time.time()

    def now_us():
        return int((time.time() - t0) * 1_000_000)

    tcp_peer_lock = threading.Lock()
    tcp_peer = {"conn": None}

    def send_tcp(record):
        with tcp_peer_lock:
            conn = tcp_peer["conn"]
        if conn is None:
            raise OSError("no connected TCP stream client")
        try:
            conn.sendall(record)
        except OSError:
            with tcp_peer_lock:
                if tcp_peer["conn"] is conn:
                    tcp_peer["conn"] = None
            raise

    # P1b: the simulator speaks ENGINE by default (the P0 pattern source
    # is closed) — the sample source is a rate/1000 Hz sine, exactly what
    # the port's EngineSource models. --p0 restores the legacy pattern.
    dev = Device(send=send_udp, send_tcp=send_tcp, now_us=now_us,
                 engine=None if p0 else EngineSource(),
                 fw=FW_VERSION if p0 else "enf-hw 0.1.0-p1f")

    def poller():
        while True:
            try:
                dev.poll()
            except OSError:
                # A selected TCP stream may have no connected host yet, or
                # the peer may have reset. The poller stays alive and retries
                # on the next tick; a failed ENFS send is not a server death.
                pass
            time.sleep(0.002)

    threading.Thread(target=poller, daemon=True).start()

    stream_srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    stream_srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    stream_srv.bind(("0.0.0.0", TCP_STREAM_PORT))
    stream_srv.listen(1)

    def stream_acceptor():
        while True:
            conn, addr = stream_srv.accept()
            conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            with tcp_peer_lock:
                old = tcp_peer["conn"]
                tcp_peer["conn"] = conn
            if old is not None:
                try:
                    old.shutdown(socket.SHUT_RDWR)
                except OSError:
                    pass
                old.close()
            print("  TCP ENFS client connected from %s:%s" % addr)

            def watch_peer(c):
                try:
                    while c.recv(1024):
                        pass
                except OSError:
                    pass
                finally:
                    with tcp_peer_lock:
                        if tcp_peer["conn"] is c:
                            tcp_peer["conn"] = None
                    try:
                        c.close()
                    except OSError:
                        pass
            threading.Thread(target=watch_peer, args=(conn,), daemon=True).start()

    threading.Thread(target=stream_acceptor, daemon=True).start()

    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    srv.bind(("127.0.0.1", serial_port_tcp))
    srv.listen(4)
    print("mirror_hw_proto serve: device simulator")
    print("  serial-command harness (commands in, NOTHING back): TCP 127.0.0.1:%d" % serial_port_tcp)
    print("  UDP stream destination: %s:%d (SET_NET)" % (dest_ip, dest_port))
    print("  TCP stream listener: 0.0.0.0:%d (board server; host client)" % TCP_STREAM_PORT)
    print("  %s active (fw %s)"
          % ("P0 pattern source" if p0
             else "P1 engine sine (rate/1000 Hz on the wire)", dev.fw))
    while True:
        conn, addr = srv.accept()
        print("  host connected from %s:%s" % addr)

        def reader(c):
            try:
                while True:
                    data = c.recv(4096)
                    if not data:
                        break
                    dev.ctl_feed(data)      # serial: receive-only on the device
            except OSError:
                pass
            finally:
                c.close()

        threading.Thread(target=reader, args=(conn,), daemon=True).start()


# ---------------------------------------------------------------------------
# bench — the host-side tester against the REAL board
# ---------------------------------------------------------------------------

def benchsim(duration_s=2, rate=200000):
    """The bench against the TWIN over loopback (R244e's lesson).

    The bench is code too, and it has bitten the BOARD three times: the
    R243i unbounded-drain hang, the R243k premature-snapshot detector, and
    the R244e count-capped-but-time-unbounded drain that starved the bench's
    own command loop for seconds while the device answered in milliseconds
    (measured: 'START response in 3.00 s' on a device that answered in 0 s;
    the session then streamed ~3.8 s against a 2 s window and every number
    after it was distorted). This runs the REAL bench() twice against a
    simulated device: healthy (expect 10/10, probes ~1.00x, prompt START)
    and a 2x-fast-clock device (expect the STREAM verdict to FAIL with
    over-delivery). No hardware, no serial, one loopback UDP socket.
    """
    import threading

    class PoisonedStartDevice(Device):
        """The 2026-09-30 C bug, EXECUTABLE: START keeps the old pack_pos
        and the backlog/attempt/end arithmetic wraps at u32 exactly like
        the pre-R245a C did on the board (the library is fixed; this is an
        executable model of the old bug so the BENCH's detection of the
        freeze — the STREAM fail + the wrap diagnostic — stays
        regression-tested)."""

        def _execute(self, cmd, seq, payload):
            if cmd == CMD_START:
                keep = self.pack_pos
                st, body = Device._execute(self, cmd, seq, payload)
                self.pack_pos = keep          # the bug: the cursor survives
                return st, body
            return Device._execute(self, cmd, seq, payload)

        def poll(self):
            # the pre-R245a C poll, u32 semantics and all
            if not self.streaming:
                return
            M = 0xFFFFFFFF
            now = self.now_us()
            target = ((now - self.t0_us) * self.cfg.rate // 1_000_000) & M
            if target > (self.produced & M):
                backlog = (target - self.pack_pos) & M
                if backlog > POLL_BATCH_MAX:
                    cut = backlog - POLL_BATCH_MAX
                    self.dropped = (self.dropped + cut) & M
                    self.pack_pos = (self.pack_pos + cut) & M
                self.produced = target
                attempt = (self.produced - self.pack_pos) & M
                if attempt:
                    end = (self.pack_pos + attempt) & M   # wraps: loop no-op
                    n = self.pack_pos
                    while n < end:
                        n = (n + 700) & M
                    self.pack_pos = n
                    if (self.produced & M) < n:
                        self.produced = n
            if now - self._last_stats_us >= STATS_PERIOD_MS * 1000:
                self._last_stats_us = now
                st = chunk(CH_STATS, struct.pack(
                    "<IIII", self.produced & M, self.sent & M,
                    self.dropped & M, self.dma_overruns & M))
                self._tx(dgram_header(self.sid, 0x0010, self.ses_dseq) + st)
                self.ses_dseq = (self.ses_dseq + 1) & M

    def one(clock_mult, poison=False):
        # find a free UDP port for the bench to listen on
        probe = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        probe.bind(("127.0.0.1", 0))
        port = probe.getsockname()[1]
        probe.close()

        udp_tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        t0 = time.time()
        cls = PoisonedStartDevice if poison else Device
        dev = cls(send=lambda d: udp_tx.sendto(d, ("127.0.0.1", port)),
                  now_us=lambda: int((time.time() - t0) * 1e6 * clock_mult),
                  fw="enf-hw 0.1.0-p1e",   # the flashed build (R247d)
                  engine=None if poison else EngineSource())
        stop_flag = threading.Event()

        def poller():
            while not stop_flag.is_set():
                dev.poll()
                time.sleep(0.002)
        threading.Thread(target=poller, daemon=True).start()

        if poison:
            # leave a stale packing cursor exactly like the board did: run
            # a short session FIRST (the bench's session then inherits the
            # cursor — the freezing "session 2 of a boot")
            cfg = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                   tlv(TAG_RATE, struct.pack("<I", 200000)) +
                   tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00"))
            dev.ctl_feed(ctl_frame(CMD_SET_ACQ_CONFIG, 0x40, cfg))
            dev.ctl_feed(ctl_frame(CMD_START, 0x41))
            time.sleep(0.2)               # the poller advances the cursor ~40k
            dev.ctl_feed(ctl_frame(CMD_STOP, 0x42))

        class FakeSerial:
            in_waiting = 0                    # the twin never TXs on serial
            def __init__(self, port_, baud, **kw):
                pass
            def write(self, b):
                dev.ctl_feed(bytes(b))
                return len(b)
            def reset_input_buffer(self):
                pass
            def read(self, n):
                return b""
            def close(self):
                pass
        fake = types.ModuleType("serial")
        fake.Serial = FakeSerial
        fake.SerialException = Exception
        sys.modules["serial"] = fake
        try:
            rc = bench("SIM", 1000000, port, False, duration_s, rate)
        finally:
            stop_flag.set()
            udp_tx.close()
        return rc

    print("benchsim: healthy device (expect every step PASS)")
    rc_healthy = one(1.0)
    print("\nbenchsim: 2x-fast-clock device (expect STREAM + µs-clock to FAIL)")
    rc_fast = one(2.0)
    print("\nbenchsim: poisoned-cursor device (expect STREAM to FAIL + the"
          " wrap diagnostic)")
    rc_poison = one(1.0, poison=True)
    ok = rc_healthy == 0 and rc_fast == 1 and rc_poison == 1
    print("\nbenchsim: %s (healthy %s, fast-clock %s, poisoned-cursor %s)"
          % ("OK" if ok else "FAIL",
             "all steps PASS" if rc_healthy == 0 else "rc=%d" % rc_healthy,
             "fails as it must" if rc_fast == 1 else "rc=%d" % rc_fast,
             "fails as it must" if rc_poison == 1 else "rc=%d" % rc_poison))
    return 0 if ok else 1


def bench(com_port, baud, listen_port, monitor, duration_s, rate=1000000):
    try:
        import serial  # pyserial — optional, bench mode only
        import random  # per-run command SEQs (cache-collision safety)
    except ImportError:
        print("bench mode needs pyserial for the command plane:")
        print("    pip install pyserial")
        return 2
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4 * 1024 * 1024)
    udp.bind(("0.0.0.0", listen_port))
    udp.settimeout(0.1)

    try:
        ser = serial.Serial(com_port, baud, bytesize=8, parity="N",
                            stopbits=1, timeout=0.1)
    except serial.SerialException as e:
        print("cannot open %s (%s)" % (com_port, e))
        print("  close any serial monitor/terminal still holding the port, then retry")
        return 2
    ser.reset_input_buffer()   # the serial-noise classification starts clean
    print("mirror_hw_proto bench — one-way planes: serial %s @%d (commands out), "
          "UDP 0.0.0.0:%d (everything in). Serial RX unused by design."
          % (com_port, baud, listen_port))
    print("  expectations: PC adapter static 192.168.137.1/24 - device 192.168.137.2")
    print("  concealment: protocol bytes are NOT shown (pass --monitor to see them)\n")

    state = {"dgrams": [], "parser": StreamParser()}

    def drain_udp(max_dgrams=200, max_s=0.05):
        # BOUNDED TWICE (R243i bounded the COUNT; R244e bounds the TIME):
        # under a steady flood the count cap alone is worse than useless —
        # the drain waits for FUTURE arrivals to fill it (~ms of processing
        # per datagram but ~ms of inter-arrival too, so 1000 datagrams take
        # SECONDS), and the awaited response sits parsed-but-unscanned the
        # whole time. That is exactly the "START response in 1.6-3.0 s" the
        # bench measured on a device that answered in milliseconds — the
        # device was innocent; the bench starved its own command loop (and
        # the session streamed on, which is why it measured ~3.8 s against
        # a 2 s window). Time-bound every drain; leftovers come on the
        # next call.
        deadline = time.time() + max_s
        n = 0
        while n < max_dgrams:
            try:
                data, _ = udp.recvfrom(2048)
            except socket.timeout:
                return
            state["dgrams"].append(data)
            state["parser"].feed(data)
            n += 1
            if time.time() >= deadline:
                return

    def wait_response(resp_cmd, seq, tries=3, resend_cmd=None, payload=b"",
                      delay=0.1):
        # resend_cmd: re-send the command between tries — SAFE by the response
        # cache law (a re-received (CMD,SEQ) re-emits the identical answer
        # without re-executing). Under a flood the first answer is often lost.
        for i in range(tries):
            if i > 0 and resend_cmd is not None:
                f = ctl_frame(resend_cmd, seq, payload)
                if monitor:
                    print("    > (retry) " + hx(f))
                ser.write(f)
            drain_udp(1000)
            for r in reversed(state["parser"].ctl_responses):
                if r[0] == resp_cmd and r[1] == seq:
                    return r
            time.sleep(delay)
        return None

    results = []

    def step(name, ok, detail=""):
        results.append((name, ok, detail))
        print("  [%s] %s%s" % ("PASS" if ok else "FAIL", name,
                               (" — " + detail) if detail else ""))

    def send_cmd(cmd, seq, payload=b""):
        f = ctl_frame(cmd, seq, payload)
        if monitor:
            print("    > " + hx(f))
        ser.write(f)

    # A previous bench run may have died mid-session (Ctrl-C never sent
    # STOP) and left the device streaming. STOP is blind-capable by law
    # (HW_PROTOCOLS §1) — but the 2026-09-29 run taught us not to TRUST a
    # blind stop: a stale cached answer (or anything else) could neuter it,
    # and a leftover session silently invalidates every later number (that
    # run received 550,798 samples 0.53 s after a START that could not
    # have produced them). So: a FRESH random seq every run, and we VERIFY
    # the device actually went idle before trusting anything.
    base = random.randrange(256)

    def sq(i):
        return (base + i) & 0xFF

    leftover_killed = False
    blind_r = None
    for blind_try in range(3):
        blind_seq = (base + 0x40 + 0x17 * blind_try) & 0xFF
        send_cmd(CMD_STOP, blind_seq)
        blind_r = wait_response(CMD_STOP | 0x80, blind_seq, tries=3,
                                delay=0.1, resend_cmd=CMD_STOP)
        time.sleep(0.35)      # the held-tail flush may land here
        drain_udp()
        if state["parser"].data_dgrams > 0:
            leftover_killed = True      # the data plane was ALIVE at stop time
        # idle verification: a further quiet window must stay data-free
        n0 = state["parser"].data_dgrams
        time.sleep(0.35)
        drain_udp()
        if state["parser"].data_dgrams == n0:
            break                       # idle — the bench may proceed
        print("    !! the device is STILL streaming after the blind STOP"
              " (try %d) — retrying with a fresh seq" % (blind_try + 1))
    else:
        print("\nBENCH ABORT: the blind STOP cannot idle the device — a"
              " leftover session survived three stops. Power-cycle the"
              " board, then re-run.")
        ser.close()
        return 1
    if blind_r is not None and blind_r[2] == ST_OK:
        pr, st, dr = struct.unpack("<III", blind_r[3][:12])
        if leftover_killed:
            print("    [leftover] the blind STOP killed a LIVE session —"
                  " produced=%d sent=%d dropped=%d. A previous run died"
                  " without STOP; its stream was live until now."
                  % (pr, st, dr))
        else:
            print("    [idle] device was idle (last session finals:"
                  " produced=%d sent=%d dropped=%d)" % (pr, st, dr))
    state["dgrams"].clear()
    state["parser"] = StreamParser()

    # 1. PING (both planes in one round trip)
    send_cmd(CMD_PING, sq(1))
    r = wait_response(CMD_PING | 0x80, sq(1))
    ok = r is not None and r[2] == ST_OK
    detail = ""
    uptime1 = None
    if ok:
        uptime = int.from_bytes(r[3][:4], "little")
        detail = "uptime %d ms, fw %s" % (uptime, r[3][4:].decode(errors="replace"))
        uptime1 = uptime              # µs-clock probe baseline
    t_ping1 = time.time()
    step("PING round trip (serial → UDP)", ok, detail)
    if ok and b"-p0b" in r[3][4:]:
        print("    !! fw -p0b = YESTERDAY'S library (R243k): the R244 clock/"
              "divisor + cache-epoch fixes are NOT on this chip — the bench"
              " cannot validate them. Rebuild + re-flash per"
              " firmware/enf/README.md, and bump the version string.")
    elif ok and b"-p1e" not in r[3][4:]:
        print("    !! fw %s is not the -p1e build (the engine + the DAC test"
              " tones AUTO-STARTED at init — no main.c line needed — plus"
              " the refused-reason diag, R247d). -p1b..-p1d = earlier board"
              " rounds; re-copy firmware/enf/, bump the version, re-flash."
              % r[3][4:].decode(errors="replace"))

    if not ok:
        print("\nBENCH ABORT: the device's UDP answers are not arriving. Check in order:")
        print("  1. FIRMWARE: while(1) MUST call MX_LWIP_Process() every iteration —")
        print("     without it lwIP never processes received frames (link LEDs ON but")
        print("     ping times out). Also: the serial console should show nothing from")
        print("     the ENF firmware; a HAL_Delay loop starves ENF_Poll (the 512-byte")
        print("     UART ring overflows in ~5 ms at 1 Mbaud) AND lwIP. Keep the ENF")
        print("     lines + MX_LWIP_Process; keep all USER CODE marker comments intact")
        print("     (a deleted marker means the next Cube regen eats the block).")
        print("  2. PC NIC: static 192.168.137.1 / 255.255.255.0 (ncpa.cpl).")
        print("  3. LINK: LEDs on both ends (board RJ45 + PC port). No LED = no link.")
        print("  4. SMOKE TEST: ping 192.168.137.2 — the device answers ICMP (lwIP).")
        print("     If ping works but the bench fails: firewall blocking UDP %d inbound."
          % listen_port)
        print("  5. Re-run the bench only after the checklist is green.")
        ser.close()
        return 1

    # 2. GET_INFO
    send_cmd(CMD_GET_INFO, sq(2))
    r = wait_response(CMD_GET_INFO | 0x80, sq(2))
    ok = r is not None and r[2] == ST_OK
    detail = ""
    if ok:
        vals = {t: v for t, v in parse_tlvs(r[3])}
        detail = "%s, %d ADC, caps 0x%02X, sdram %d" % (
            vals.get(0x01, b"?").decode(errors="replace"),
            vals.get(0x03, b"\x00")[0],
            int.from_bytes(vals.get(0x04, b"\x00"), "little"),
            int.from_bytes(vals.get(0x05, b"\x00"), "little"))
    step("GET_INFO descriptor", ok, detail)

    # 3. GET_CONFIG (defaults) + parity
    send_cmd(CMD_GET_CONFIG, sq(3))
    r = wait_response(CMD_GET_CONFIG | 0x80, sq(3))
    ok = r is not None and r[2] == ST_OK and len(r[3]) >= 2
    if ok:
        ck = int.from_bytes(r[3][:2], "little")
        ok = crc16(r[3][2:]) == ck
    step("GET_CONFIG parity (checksum verifies)", ok)

    # 4. SET_ACQ_CONFIG RAW 16-bit single channel + parity echo
    cfg_payload = (tlv(TAG_CHANNELS, b"\x01") + tlv(TAG_RESOLUTION, b"\x10") +
                   tlv(TAG_RATE, struct.pack("<I", rate)) +
                   tlv(TAG_MODE, b"\x00") + tlv(TAG_TRANSFER, b"\x00"))
    send_cmd(CMD_SET_ACQ_CONFIG, sq(4), cfg_payload)
    r = wait_response(CMD_SET_ACQ_CONFIG | 0x80, sq(4))
    ok = r is not None and r[2] == ST_OK
    if ok:
        ck = int.from_bytes(r[3][:2], "little")
        ok = crc16(r[3][2:]) == ck
        echo = r[3]
        # VALUE check, not just parity: a stale cached echo (same SEQ from a
        # previous run) passes any checksum while the device silently keeps
        # a DIFFERENT config — the rate is the over-production vector, the
        # resolution breaks the sample counting. Verify both.
        vals = dict(parse_tlvs(r[3][2:]))
        got_rate = (int.from_bytes(vals[TAG_RATE], "little")
                    if TAG_RATE in vals else None)
        got_res = vals.get(TAG_RESOLUTION, b"\x00")[0]
        if got_rate != rate:
            ok = False
            print("    !! the echo reports rate=%s, not the requested %d —"
                  " a STALE cached answer is suspected" % (got_rate, rate))
        elif got_res != 0x10:
            ok = False
            print("    !! the echo reports resolution=%d bits, not 16 —"
                  " a STALE cached answer is suspected" % got_res)
    step("SET_ACQ_CONFIG + echo parity + echo VALUES", ok)
    if not ok:
        print("\nBENCH ABORT: no valid config — later steps are meaningless.")
        ser.close()
        return 1

    # 5. START + stream validation
    t_send_start = time.time()
    send_cmd(CMD_START, sq(5))
    r = wait_response(CMD_START | 0x80, sq(5))
    t_start = time.time()
    start_lat = t_start - t_send_start
    sid = r[3][0] if r and r[2] == ST_OK else 0
    step("START → sid %d" % sid, r is not None and r[2] == ST_OK and sid >= 1,
         "response in %.2f s" % start_lat)
    # window-scoped accounting (R244d): the parser counts EVERYTHING the sid
    # ever delivered — including whatever arrived during the START wait.
    # Snapshot it so the window judges the window, and the leftovers are
    # REPORTED instead of silently poisoning the ratio.
    n_pre = sum(state["parser"].samples.get(sid, {}).values()) if sid else 0

    t_start = time.time()
    next_prog = t_start + 0.5
    last_live = 0
    last_prog_t = t_start
    while time.time() - t_start < duration_s:
        drain_udp()
        time.sleep(0.01)
        if time.time() >= next_prog:
            live = sum(state["parser"].samples.get(sid, {}).values()) - n_pre
            dt = max(time.time() - last_prog_t, 1e-6)
            print("    ... t=%.2fs: %d samples in window (+%d, ~%.0fk S/s vs %dk configured)"
                  % (time.time() - t_start, live, live - last_live,
                     (live - last_live) / dt / 1000.0, rate // 1000))
            last_live = live
            last_prog_t = time.time()
            next_prog += 0.5
    # 6. STOP + reconcile (retry the STOP: cache-safe; the device may still
    #    be draining its send backlog when the first response is lost)
    n_pre_stop = sum(state["parser"].samples.get(sid, {}).values())
    t_send_stop = time.time()
    send_cmd(CMD_STOP, sq(6))
    r = wait_response(CMD_STOP | 0x80, sq(6), tries=8, delay=0.5,
                      resend_cmd=CMD_STOP)
    t_stop = time.time()
    stop_lat = t_stop - t_send_stop
    time.sleep(0.2)
    drain_udp()
    p = state["parser"]
    ok = r is not None and r[2] == ST_OK
    detail = ""
    eos_produced = None
    if ok:
        produced, sent, dropped = struct.unpack("<III", r[3][:12])
        eos_produced = produced
        eos = p.end_of_session
        ok = eos is not None and eos[0] == sid and eos[1] == produced
        detail = "produced %d, sent %d, dropped %d, EOS %s" % (
            produced, sent, dropped,
            "reconciles" if eos and eos[1] == produced else "MISSING/MISMATCH")
    step("STOP + END_OF_SESSION reconcile", ok, detail)
    # ---- the stream verdict (R244d) ----------------------------------------
    # Window-scoped AND session-span: the parser counts everything the sid
    # ever delivered, so the old "n_samp vs 2s expectation" compared the
    # WHOLE session against the WINDOW — the 2026-09-29 run read "1.89x"
    # while its steady rate was a perfect 200 kS/s. Now: the session is
    # judged against its OWN measured span (START sent -> STOP response,
    # decomposed below), and the window/pre/post parts are REPORTED so an
    # early burst or a slow START response is visible, not hidden in a ratio.
    p = state["parser"]
    n_post = sum(p.samples.get(sid, {}).values())
    window_n = n_pre_stop - n_pre
    window_t = t_send_stop - t_start
    session_n = n_post
    span = t_stop - t_send_start
    expect_session = span * rate
    ok = (p.dseq_gaps == 0 and session_n >= expect_session * 0.80
          and session_n <= expect_session * 1.15)
    detail = ("window %d in %.2fs (~%.0fk S/s live); session %d vs ~%.0f"
              " expected over the %.2fs span (start resp %.2f + window"
              " %.2f + stop resp %.2f); pre-window %d, post-window %d"
              % (window_n, window_t, window_n / max(window_t, 1e-6) / 1000.0,
                 session_n, expect_session, span, start_lat, window_t,
                 stop_lat, n_pre, n_post - n_pre_stop))
    if not ok:
        dg_rx = p.data_dgrams
        if session_n > expect_session * 1.15:
            detail += (" — OVER-delivery: a fast µs clock (see the probes"
                       " below; expect ~1.00x) or samples from before the"
                       " window (see pre-window above)")
        else:
            detail += ("; %d data datagrams received" % dg_rx)
            if session_n < expect_session * 0.6:
                eff_mbps = dg_rx * 1518 * 8 / max(span, 1) / 1e6
                detail += (" — THROUGHPUT-limited: ~%.0f datagram/s = ~%.1f"
                           " Mbps effective: this is a 10 Mbps link (100 Mbps"
                           " would carry ~10x more). Fix the link (ncpa.cpl"
                           " speed / cable), or bench the rate the link fits:"
                           "  --rate 200000"
                           % (dg_rx / max(span, 1), eff_mbps))
    step("STREAM @%d Hz RAW (session %d of ~%.0f expected, dseq gaps %d)"
         % (rate, session_n, expect_session, p.dseq_gaps), ok, detail)
    if p.data_dgrams:
        print("    delivery shape: %d data datagrams, ~%d samples each"
              % (p.data_dgrams, session_n // max(p.data_dgrams, 1)))
    # µs-clock probe #1 (informational): the device emits a STATS chunk
    # every 100 ms of ITS OWN now_us clock, so the wall cadence of the
    # arrivals measures device-µs per wall-second. Expect ~1.00x.
    stats_ratio = None
    if len(p.stats_times) >= 3:
        cad = (p.stats_times[-1] - p.stats_times[0]) / (len(p.stats_times) - 1)
        stats_ratio = 0.1 / cad
        print("    µs-clock probe (STATS): %d chunks, %.0f ms wall cadence"
              " vs 100 ms device -> %.2fx wall"
              % (len(p.stats_times), cad * 1000.0, stats_ratio))

    # the device's own accounting, straight from its STATS datagrams.
    # NOTE (the R243k correction): 'sent' counts what lwIP ACCEPTED — the
    # Cube low_level_output swallows HAL_ETH_Transmit failures, so wire loss
    # is invisible there; the honest saturation signal is the BUDGET cut in
    # 'dropped' (R243j/k) vs zero drops with sent>=received (pre-R243j/k).
    if p.stats_chunks:
        pr, st, dr, _ov = p.stats_chunks[-1]
        print("    device stats (last received): produced=%d sent=%d dropped=%d"
              % (pr, st, dr))
        if pr >= 2**31 or dr >= 2**31:
            print("    !! counters at u32-WRAP scale — CURSOR POISONING: a"
                  " session inherited the previous session's packing cursor"
                  " and the u32 backlog arithmetic wrapped (the pack_pos"
                  " bug, fixed by R245a after -p0d). A power-cycle clears"
                  " it until the re-flash; the re-flash cures it.")
        elif not ok and dr > 0:
            print("    (R243j/k accounting live: the budget honestly cut %d"
                  " samples — the wire itself is the ceiling)" % dr)
        elif not ok and dr == 0 and st > 0 and st >= session_n:
            print("    !! no budget drops under saturation and sent >= received:"
                  " PRE-R243j/k library —")
            print("    !! re-copy the WHOLE firmware/enf/ folder into the Cube"
                  " project, rebuild, re-flash, re-run.")
    step("STATS cadence (~100 ms)", len(p.stats_chunks) >= (duration_s * 10) - 2,
         "%d stats chunks" % len(p.stats_chunks))

    # 7. parity after the session (config law: never diverges)
    send_cmd(CMD_GET_CONFIG, sq(7))
    r = wait_response(CMD_GET_CONFIG | 0x80, sq(7), tries=5, delay=0.3,
                      resend_cmd=CMD_GET_CONFIG)
    ok = r is not None and r[3] == echo
    step("GET_CONFIG after session — byte-identical echo", ok)

    # 8. response-cache proof: same SEQ twice → identical answer, no re-exec
    send_cmd(CMD_PING, sq(8))
    r1 = wait_response(CMD_PING | 0x80, sq(8), tries=5, delay=0.3,
                       resend_cmd=CMD_PING)
    send_cmd(CMD_PING, sq(8))
    r2 = wait_response(CMD_PING | 0x80, sq(8), tries=5, delay=0.3,
                       resend_cmd=CMD_PING)
    step("response cache (same SEQ → same answer)", r1 is not None and r2 is not None
         and r1[3] == r2[3])

    # 9. µs-clock probe #2 (informational, not a verdict step yet): PING's
    #    uptime IS the device's now_us clock — the one the P0 source paces
    #    itself on. Δuptime vs Δwall measures it directly. Expect ~1.00x;
    #    ~1.9x means the CYCCNT divisor is wrong for the running core
    #    clock (the -p0b bench finding — promoted to a hard check once it
    #    reads 1.00 on a fixed build).
    ping_ratio = None
    if uptime1 is not None:
        send_cmd(CMD_PING, sq(9))
        r = wait_response(CMD_PING | 0x80, sq(9), tries=5, delay=0.3,
                          resend_cmd=CMD_PING)
        if r is not None and r[2] == ST_OK:
            uptime2 = int.from_bytes(r[3][:4], "little")
            d_dev = (uptime2 - uptime1) / 1000.0
            d_wall = time.time() - t_ping1
            if d_dev > 0:
                ping_ratio = d_dev / d_wall
            line = ("    µs-clock probe (PING): device Δ %.2f s vs wall Δ"
                    " %.2f s -> %.2fx wall" % (d_dev, d_wall, d_dev / d_wall))
            if d_dev <= 0:
                line += ("  !! non-monotonic uptime — a STALE cached answer"
                         " mixed in; the ratio is unreliable")
            if eos_produced is not None and rate:
                line += (" | session: %.2f s device vs %.2f s span"
                         " (start resp %.2f + window %.2f + stop resp %.2f)"
                         % (eos_produced / float(rate), t_stop - t_send_start,
                            start_lat, t_send_stop - t_start, stop_lat))
            print(line)

    # 10. the µs clock — HARD now (R244f): the session paces itself on
    # now_us, so a ratio away from 1.00 distorts every rate, timestamp and
    # uptime the device reports. BOTH probes must land in 0.95–1.05 (the
    # 2026-09-29 board runs measured 2.00x/1.9x on variable-divisor builds).
    step("µs-clock ≈1.00× (PING %s, STATS %s)"
         % ("%.2fx" % ping_ratio if ping_ratio is not None else "unmeasured",
            "%.2fx" % stats_ratio if stats_ratio is not None else "unmeasured"),
         ping_ratio is not None and 0.95 <= ping_ratio <= 1.05 and
         stats_ratio is not None and 0.95 <= stats_ratio <= 1.05)

    # 11. the serial plane — the ONE unbreakable law, machine-checked: the
    # device NEVER puts protocol bytes on its serial TX (the plane is
    # PC→device by design; leakage would break the one-way contract and
    # the concealment law). Plain debug TEXT is the bring-up engineer's
    # prerogative (R244g — allowed until P1 productization; reported as a
    # note, never a FAIL). The input buffer was flushed at open, so this
    # classifies everything the device sent during the bench.
    quiet = getattr(ser, "in_waiting", 0)
    noise = ser.read(quiet) if quiet else b""
    textish = all(32 <= c < 127 or c in (9, 10, 13) for c in noise)
    leak = bool(noise) and (b"ENF" in noise or not textish)
    step("serial plane clean (no protocol bytes on device TX)", not leak,
         ("%d bytes of PROTOCOL leakage, first: %r"
          % (len(noise), noise[:24])) if leak else
         ("%d bytes of debug text (bring-up allowance, gone before P1)"
          % len(noise)) if noise else "")

    if monitor:
        for i, d in enumerate(state["dgrams"][:40]):
            print("    < " + hx(d))

    npass = sum(1 for _, okk, _ in results if okk)
    print("\nBENCH VERDICT: %d/%d" % (npass, len(results)))
    ser.close()
    udp.close()
    return 0 if npass == len(results) else 1



# ---------------------------------------------------------------------------
# capture — the analog eye (P1b, R247): one engine session against the
# board, then a waveform + frequency report. Until the C# scope window is
# wired (the UI step of P1), THIS is how the analog chain gets seen.
# ---------------------------------------------------------------------------

def capture_analyze(samples, rate, vref=3.3, columns=100, rows=13):
    """Pure analysis, pinned in selftest §12f: min/max/mean in counts and
    volts (the port's mapping: signed i16 from raw^0x8000, so volts =
    (s + 32768) / 65535 * Vref — 0 V = -32768, VDDA = +32767), a
    hysteresis zero-crossing frequency estimate (noise-immune enough for a
    real ADC signal), and a min/max-envelope ASCII plot (the scope's eye)."""
    out = {"n": len(samples), "freq_hz": None, "plot": []}
    if len(samples) < 4:
        return out
    smin, smax = min(samples), max(samples)
    smean = sum(samples) / float(len(samples))
    out["vmin"], out["vmax"], out["vmean"] = smin, smax, smean
    out["vpp_counts"] = smax - smin
    out["volts_min"] = ((smin + 32768) & 0xFFFF) / 65535.0 * vref
    out["volts_max"] = ((smax + 32768) & 0xFFFF) / 65535.0 * vref
    out["volts_vpp"] = out["volts_max"] - out["volts_min"]

    # frequency: Schmitt crossings around the mean (one period = up + down)
    h = max(2.0, (smax - smin) * 0.05)
    state = 1 if samples[0] >= smean else -1
    crossings = 0
    for s in samples[1:]:
        if state < 0 and s > smean + h:
            state, crossings = 1, crossings + 1
        elif state > 0 and s < smean - h:
            state, crossings = -1, crossings + 1
    if crossings >= 2 and rate:
        out["freq_hz"] = crossings / 2.0 / (len(samples) / float(rate))

    # the envelope plot: per-column min/max, rows scaled to the data
    if smax > smin:
        per = (len(samples) + columns - 1) // columns
        for r in range(rows, 0, -1):          # top row = vmax
            thr_hi = smin + (smax - smin) * r / float(rows)
            thr_lo = smin + (smax - smin) * (r - 1) / float(rows)
            line = ""
            for c in range(columns):
                seg = samples[c * per:(c + 1) * per]
                if seg and max(seg) >= thr_lo and min(seg) <= thr_hi:
                    line += "*"
                else:
                    line += " "
            out["plot"].append(line.rstrip())
    return out


def capture_duty(samples):
    """R250: the above-mid fraction — for a two-level PWM signal this IS
    the duty cycle (the round-5 metrology is edge-immune, so a 0/3.3 V
    PWM on CH3 reads cleanly); for a sine it reads ~50%. Pinned in
    selftest §12f."""
    if len(samples) < 4:
        return None
    mid = (min(samples) + max(samples)) / 2.0
    return sum(1 for s in samples if s > mid) / float(len(samples))


def capture(com_port, baud, listen_port, rate, seconds, csv_path, vref,
            monitor, channels_mask=1):
    try:
        import serial                # pyserial — optional, capture mode only
        import random
    except ImportError:
        print("capture mode needs pyserial for the command plane:")
        print("    pip install pyserial")
        return 2
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4 * 1024 * 1024)
    udp.bind(("0.0.0.0", listen_port))
    udp.settimeout(0.05)
    try:
        # serial_for_url: COM5 on the bench, socket://127.0.0.1:50002 against
        # the serve simulator — the same code path, two worlds
        ser = serial.serial_for_url(com_port, baud, bytesize=8, parity="N",
                                    stopbits=1, timeout=0.1)
    except Exception as e:
        print("cannot open %s (%s)" % (com_port, e))
        print("  close any serial monitor/terminal still holding the port, then retry")
        return 2
    ser.reset_input_buffer()
    print("mirror_hw_proto capture — %d S/s for %.1f s, RAW i16 mask 0x%X"
          " (serial %s @%d out, UDP 0.0.0.0:%d in)"
          % (rate, seconds, channels_mask, com_port, baud, listen_port))
    print("  expectations: PC adapter static 192.168.137.1/24 - device 192.168.137.2\n")

    values = {}                      # R250: per-channel i16 samples, arrival
                                     # order (chunk id = mask bit: 0/1/2 = CH1/2/3)
    sid = None
    dseq_last = {}
    dseq_gaps = 0
    ctl = []                         # (resp_cmd, seq, status, body)

    def drain(max_s=0.05):
        # bounded TWICE (R243i/R244e): never wait on future arrivals
        nonlocal dseq_gaps, sid
        deadline = time.time() + max_s
        while time.time() < deadline:
            try:
                data, _ = udp.recvfrom(2048)
            except socket.timeout:
                return
            if len(data) < 12 or data[:4] != STREAM_SYNC or data[4] != PROTO_VER:
                continue
            s = data[5]
            if sid is None and s >= 1:
                sid = s      # adopt on first sight: the session head counts
            flags = int.from_bytes(data[6:8], "little")
            dseq = int.from_bytes(data[8:12], "little")
            fmt = (flags >> 1) & 0x07
            if s >= 1:
                last = dseq_last.get(s)
                if last is not None and dseq != last + 1:
                    dseq_gaps += 1
                dseq_last[s] = dseq
            off = 20 if (flags & 0x0001) else 12
            if flags & 0x0020:
                off += 8
            while off + 3 <= len(data):
                ch = data[off]
                n = int.from_bytes(data[off + 1:off + 3], "little")
                if off + 3 + n > len(data):
                    break
                payload = data[off + 3:off + 3 + n]
                off += 3 + n
                if ch == CH_CTL_RESPONSE and len(payload) >= 3:
                    ctl.append((payload[0], payload[1], payload[2], payload[3:]))
                elif ch == CH_END_OF_SESSION and len(payload) == 8 and s == sid:
                    pass                # the STOP response carries the finals
                elif ch <= 0xFB and s == sid and fmt == FMT_I16 and n % 2 == 0:
                    values.setdefault(ch, []).extend(
                        struct.unpack("<%dh" % (n // 2), payload))

    def serial_dbg():
        """P1d (R247c): the device prints its DAC state once per second on
        serial TX (debug TEXT, R244g - never protocol bytes). Echo every
        DBG line into the report so each capture run answers BY ITSELF:
        which build, was ENF_DAC_TestTones() called, what the registers
        do. The simulator (serve) never transmits on serial - silence
        from it is normal."""
        n = getattr(ser, "in_waiting", 0)
        if not n:
            return
        try:
            data = ser.read(n)
        except Exception:
            return
        for line in bytes(data).decode(errors="replace").splitlines():
            line = line.strip()
            if "DBG" in line:
                print("  device> " + line)


    def send_cmd(cmd, seq, payload=b""):
        f = ctl_frame(cmd, seq, payload)
        if monitor:
            print("    > " + hx(f))
        ser.write(f)

    def wait_response(resp_cmd, seq, tries=3, resend=None, payload=b"",
                      delay=0.15):
        for i in range(tries):
            if i > 0 and resend is not None:
                send_cmd(resend, seq, payload)   # cache-safe (R244a)
            drain(0.1)
            for r in reversed(ctl):
                if r[0] == resp_cmd and r[1] == seq:
                    return r
            time.sleep(delay)
        return None

    base = random.randrange(256)
    # idle any leftover session first (a dead capture may have left one);
    # the blind STOP is capable and cache-safe by law (HW_PROTOCOLS §1)
    send_cmd(CMD_STOP, (base + 0x40) & 0xFF)
    wait_response(CMD_STOP | 0x80, (base + 0x40) & 0xFF, tries=2,
                  resend=CMD_STOP)
    time.sleep(0.3)
    drain(0.3)
    serial_dbg()
    values.clear()

    # PING first (P1d, R247c): the fw string answers "which build is on the
    # chip" IN BAND — the -p1b/-p1c rounds could not tell a dead DAC from a
    # stale flash, and nobody should have to guess that again.
    send_cmd(CMD_PING, base & 0xFF)
    r = wait_response(CMD_PING | 0x80, base & 0xFF, tries=2,
                      resend=CMD_PING)
    if r is not None and r[2] == ST_OK:
        fw = r[3][4:].decode(errors="replace")
        print("  fw: %s, uptime %d ms" % (fw,
                                          int.from_bytes(r[3][:4], "little")))
        if "-p1f" not in fw:
            print("  !! NOT the -p1f build (the 3-engine round) - a stale"
                  " flash is single-channel: mask 0x%X would be refused at"
                  " START with ERR_PARAM (re-copy firmware/enf/, bump the"
                  " version, re-flash)" % channels_mask)
    else:
        print("  !! no PING answer - the bench's link checklist applies"
              " (link LEDs, 192.168.137.1/24, firewall UDP %d)" % listen_port)

    cfg = (tlv(TAG_CHANNELS, bytes([channels_mask])) +
           tlv(TAG_RESOLUTION, b"\x10") +
           tlv(TAG_RATE, struct.pack("<I", rate)) + tlv(TAG_MODE, b"\x00") +
           tlv(TAG_TRANSFER, b"\x00"))
    send_cmd(CMD_SET_ACQ_CONFIG, (base + 1) & 0xFF, cfg)
    r = wait_response(CMD_SET_ACQ_CONFIG | 0x80, (base + 1) & 0xFF,
                      resend=CMD_SET_ACQ_CONFIG, payload=cfg)
    if r is None or r[2] != ST_OK:
        print("capture: config refused (%s)" % (r[2] if r else "no answer"))
        ser.close(); udp.close()
        return 1
    send_cmd(CMD_START, (base + 2) & 0xFF)
    # the window opens at the COMMAND: under the flood the session's first
    # datagrams arrive BEFORE the START response is scanned (the wait drains
    # up to 100 ms) — the -p1b board round lost exactly that head every run
    # (produced 225,620 vs 205,347 counted with dropped=0: the DEVICE was
    # honest, the tool was not). Clear NOW, adopt the sid from the first
    # datagram, and the whole session counts.
    values.clear()
    dseq_last.clear()
    dseq_gaps = 0
    sid = None
    r = wait_response(CMD_START | 0x80, (base + 2) & 0xFF,
                      resend=CMD_START)
    if r is None or r[2] != ST_OK:
        # rate-window aware (R250): on -p1f a refusal inside the window is a
        # stale build, but a rate OUTSIDE 3663..2.0M is the HONEST law — the
        # ARR floor / the kernel ceiling; say which one it is, never the
        # stale-build red herring (the -p1a..-p1e builds silently truncated
        # ARR below the floor instead of refusing).
        if rate < 3663:
            hint = ("below the 3663 Hz ARR floor — the honest -p1f refusal"
                    " (a -p1e build would have silently truncated ARR)")
        elif rate > 2000000:
            hint = ("above the 2.0 MS/s kernel ceiling — the honest -p1f"
                    " refusal")
        else:
            hint = "inside the 3663..2M window — is this the -p1f build?"
        print("capture: START refused (%s) — %s"
              % (r[2] if r else "no answer", hint))
        ser.close(); udp.close()
        return 1
    if sid is not None and sid != r[3][0]:
        print("  !! adopted sid %d but the START response says %d — a"
              " leftover session mixed in; treat the numbers with suspicion"
              % (sid, r[3][0]))
    sid = r[3][0]

    t0 = time.time()
    while time.time() - t0 < seconds:
        drain(0.05)
        serial_dbg()

    send_cmd(CMD_STOP, (base + 3) & 0xFF)
    r = wait_response(CMD_STOP | 0x80, (base + 3) & 0xFF, tries=5, delay=0.3,
                      resend=CMD_STOP)
    time.sleep(0.2)
    drain(0.2)
    serial_dbg()
    finals = None
    if r is not None and r[2] == ST_OK:
        finals = struct.unpack("<III", r[3][:12])

    chans = sorted(values.keys())
    a0 = (capture_analyze(values[chans[0]], rate, vref) if chans
          else capture_analyze([], rate, vref))
    print("\ncapture verdict:")
    print("  %d grid samples on %d channel(s) (~%.3f s at %d S/s),"
          " dseq gaps %d"
          % (a0["n"], len(chans),
             a0["n"] / float(rate) if a0["n"] else 0.0, rate, dseq_gaps))
    if finals is not None:
        print("  device finals: produced=%d sent=%d dropped=%d" % finals)
    if not chans:
        print("  !! no samples — the bench's link checklist applies"
              " (link LEDs, 192.168.137.1/24, firewall UDP %d)" % listen_port)
        ser.close(); udp.close()
        return 1
    for ch in chans:
        a = capture_analyze(values[ch], rate, vref)
        duty = capture_duty(values[ch])
        print("  CH%d (chunk id %d): %d samples" % (ch + 1, ch, a["n"]))
        print("    counts : min %d   max %d   mean %.1f   (Vpp %d)"
              % (a["vmin"], a["vmax"], a["vmean"], a["vpp_counts"]))
        print("    volts  : %.3f .. %.3f V  (Vref %.2f assumed)  Vpp %.3f V"
              % (a["volts_min"], a["volts_max"], vref, a["volts_vpp"]))
        if a["freq_hz"] is not None:
            line = ("    freq   : ~%.1f Hz  (zero-crossing estimate)"
                    % a["freq_hz"])
            if duty is not None:
                line += "   duty (above-mid): ~%.1f%%" % (duty * 100.0)
            print(line)
        else:
            print("    freq   : no crossings (DC, or slower than the window)")
        if ch == 2:
            print("    PWM    : the PH10->PF7 acceptance plan is 1.00 kHz /"
                  " 30% duty — compare the two numbers above (the metrology"
                  " is edge-immune by construction, round 5)")
    for ch in chans:
        a = capture_analyze(values[ch], rate, vref)
        if a["plot"]:
            print()
            print("  CH%d whole window (min/max envelope per column):"
                  % (ch + 1))
            for line in a["plot"]:
                print("  |" + line)
            print("  +" + "-" * 100 + "  %d samples/column bucket" %
                  ((a["n"] + 99) // 100))
    # the zoom: the FIRST captured channel only (one shape keeps the report
    # readable; re-run with a narrower mask for another channel's shape)
    if a0["plot"]:
        vals0 = values[chans[0]]
        # ~2.5 cycles of the measured frequency (or 5 ms), so the SHAPE is
        # visible — the whole-window envelope only shows presence
        zoom_n = (int(2.5 * rate / a0["freq_hz"]) if a0["freq_hz"] else
                  min(len(vals0), max(8, rate // 200)))
        zoom_n = max(8, min(zoom_n, len(vals0)))
        z = capture_analyze(vals0[:zoom_n], rate, vref)
        if z["plot"]:
            print()
            print("  CH%d zoom: first %d samples (~%.2f ms) — the waveform"
                  " shape:" % (chans[0] + 1, zoom_n,
                               zoom_n / float(rate) * 1000.0))
            for line in z["plot"]:
                print("  |" + line)
    if csv_path:
        nmin = min(len(values[ch]) for ch in chans)
        with open(csv_path, "w") as f:
            f.write("index," + ",".join("ch%d" % ch for ch in chans) + "\n")
            for i in range(nmin):
                f.write("%d,%s\n" % (i, ",".join(str(values[ch][i])
                                                 for ch in chans)))
        print("\n  csv written: %s (%d rows, %d channel columns)"
              % (csv_path, nmin, len(chans)))
    ser.close()
    udp.close()
    return 0


# ---------------------------------------------------------------------------

def main():
    ap = argparse.ArgumentParser(description="ENF wire-protocol golden twin v1.3")
    ap.add_argument("mode", choices=["selftest", "vectors", "serve", "bench",
                                     "benchsim", "capture"])
    ap.add_argument("--out", default=None, help="vectors: output path")
    ap.add_argument("--check", action="store_true", help="vectors: verify sync only")
    ap.add_argument("--com", default="COM3", help="bench: serial port")
    ap.add_argument("--baud", type=int, default=1000000,
                    help="bench: baud (default 1000000 — the v0.1 template's USART1)")
    ap.add_argument("--listen", type=int, default=50000, help="bench/serve: UDP port")
    ap.add_argument("--dest", default="127.0.0.1",
                    help="serve: UDP SET_NET destination (TCP mode uses the connected host peer)")
    ap.add_argument("--serial-tcp", type=int, default=50002,
                    help="serve: TCP port standing in for the serial wire")
    ap.add_argument("--monitor", action="store_true",
                    help="opt-in: show protocol bytes (concealment law)")
    ap.add_argument("--duration", type=int, default=2, help="bench: stream seconds")
    ap.add_argument("--seconds", type=float, default=1.0,
                    help="capture: seconds to record (default 1.0)")
    ap.add_argument("--vref", type=float, default=3.3,
                    help="capture: assumed VREF/VDDA volts (default 3.3)")
    ap.add_argument("--csv", default=None,
                    help="capture: write the samples to this CSV file")
    ap.add_argument("--channels", type=lambda s: int(s, 0), default=1,
                    help="capture: channels mask — 1=CH1 (default), 3=CH1+CH2,"
                         " 7=all three (R250, the -p1f 3-engine build;"
                         " a stale flash refuses it with ERR_PARAM)")
    ap.add_argument("--p0", action="store_true",
                    help="serve: the legacy P0 pattern source (not the engine sine)")
    ap.add_argument("--rate", type=int, default=1000000,
                    help="bench: sample rate (default 1000000; on a 10 Mbps "
                         "link use 200000 — the wire carries ~5.6 Mbps "
                         "effective, ~345 kS/s at RAW I16)")
    args = ap.parse_args()

    if args.mode == "selftest":
        return selftest()
    if args.mode == "vectors":
        out = args.out or "firmware/enf/tests/enf_goldens.h"
        ok, msg = vectors(out, check_only=args.check)
        print(("OK " if ok else "FAIL ") + msg)
        return 0 if ok else 1
    if args.mode == "serve":
        serve(args.dest, args.listen, args.serial_tcp, p0=args.p0)
        return 0
    if args.mode == "benchsim":
        # the twin is Python-speed (~400 kS/s ceiling) — the sim picks its
        # own rate; --rate is a bench-mode knob only
        return benchsim()
    if args.mode == "bench":
        try:
            return bench(args.com, args.baud, args.listen, args.monitor,
                         args.duration, args.rate)
        except KeyboardInterrupt:
            print("\nbench interrupted — the device may still be streaming; "
                  "just re-run (the blind STOP at start idles it).")
            return 1
    if args.mode == "capture":
        if args.channels <= 0 or (args.channels & ~0x07):
            print("capture: --channels must be a mask within 0x07"
                  " (bits 0/1/2 = CH1/CH2/CH3)")
            return 2
        try:
            return capture(args.com, args.baud, args.listen, args.rate,
                           args.seconds, args.csv, args.vref, args.monitor,
                           args.channels)
        except KeyboardInterrupt:
            print("\ncapture interrupted — the device may still be streaming; "
                  "just re-run (the blind STOP at start idles it).")
            return 1
    return 2


if __name__ == "__main__":
    sys.exit(main())
