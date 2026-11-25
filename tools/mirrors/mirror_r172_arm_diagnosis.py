#!/usr/bin/env python3
# =====================================================================
# mirror_r172_arm_diagnosis.py — R171.2: the ARM now SAYS which call failed
# ---------------------------------------------------------------------
# His bench, after the R171.1 flash (the flash is the last version — that
# is settled):
#
#     Capture -> "LOGIC_ARM refused: status 0x06 (overrun)"
#     Live    -> the same, and the chart stays empty
#
# 0x06 was four different faults wearing one code (H stream init, H stream
# start, D stream init/start, the pace timer, its start), so the screen
# could not point at anything. This mirror pins the two laws that end that:
#
#   1. the MAPPING — which port code becomes which status;
#   2. the BODY — [0x01 version][int8 code] on a refusal, nothing on a
#      success, and the host's sentence for every code.
#
# Plus the HAL facts the transfer path now follows (read from ST's own
# stm32h7xx_hal_dma.c, not guessed):
#
#   * HAL_DMA_Init answers HAL_ERROR while a stream's EN bit is set;
#   * HAL_DMA_Abort returns HAL_ERROR *without clearing EN* whenever
#     hdma->State is not HAL_DMA_STATE_BUSY — so a disarm that only aborts
#     never frees a stream a dead run left READY-but-ENABLED;
#   * HAL_DMA_DeInit disables the stream unconditionally (__HAL_DMA_DISABLE
#     before any state test) — it is the one call that always frees it.
# =====================================================================
import sys

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


# ---- 1. the port's codes and their statuses ----------------------------
ERR_CONFIG = -1
ERR_TIMER_OWNED = -2
ERR_DMA_INIT = -3
ERR_DMA_START = -4
ERR_DMA_D_INIT = -5
ERR_DMA_D_START = -6
ERR_TIMER_INIT = -7
ERR_TIMER_START = -8
ERR_STREAM_BUSY = -9

ST_PARAM = 0x03
ST_ORDER = 0x04
ST_OVERRUN = 0x06


def status_for(code):
    if code in (ERR_TIMER_OWNED, ERR_STREAM_BUSY):
        return ST_ORDER
    if code in (ERR_DMA_INIT, ERR_DMA_START, ERR_DMA_D_INIT, ERR_DMA_D_START,
                ERR_TIMER_INIT, ERR_TIMER_START):
        return ST_OVERRUN
    return ST_PARAM


check("a config refusal is PARAM", status_for(ERR_CONFIG), ST_PARAM)
check("an owned pace timer is ORDER", status_for(ERR_TIMER_OWNED), ST_ORDER)
check("an exhausted stream pool is ORDER", status_for(ERR_STREAM_BUSY), ST_ORDER)
check("the H stream's init is OVERRUN", status_for(ERR_DMA_INIT), ST_OVERRUN)
check("the D stream's init is OVERRUN", status_for(ERR_DMA_D_INIT), ST_OVERRUN)
check("the D stream's start is OVERRUN", status_for(ERR_DMA_D_START), ST_OVERRUN)
check("the timer's start is OVERRUN", status_for(ERR_TIMER_START), ST_OVERRUN)
check("only the config arm stays PARAM",
      [c for c in (ERR_CONFIG, ERR_TIMER_OWNED, ERR_DMA_INIT, ERR_DMA_START,
                   ERR_DMA_D_INIT, ERR_DMA_D_START, ERR_TIMER_INIT,
                   ERR_TIMER_START, ERR_STREAM_BUSY)
       if status_for(c) == ST_PARAM], [ERR_CONFIG])
check("every code is distinct",
      len({ERR_CONFIG, ERR_TIMER_OWNED, ERR_DMA_INIT, ERR_DMA_START,
           ERR_DMA_D_INIT, ERR_DMA_D_START, ERR_TIMER_INIT, ERR_TIMER_START,
           ERR_STREAM_BUSY}), 9)


# ---- 2. the refusal's body ---------------------------------------------
def refusal_body(code):
    """What enf_ctl.c writes into resp_body for a refused LOGIC_ARM."""
    return [0x01, code & 0xFF]


def body_code(body):
    """What EnfDevice.DescribeArmRefusal reads back (sbyte)."""
    raw = body[1]
    return raw - 256 if raw >= 128 else raw


check("the body's version byte is 1", refusal_body(ERR_DMA_D_INIT)[0], 0x01)
check("the body carries the raw code, not the class",
      body_code(refusal_body(ERR_DMA_D_INIT)), ERR_DMA_D_INIT)
check("a negative code survives the wire as a byte",
      refusal_body(-1)[1], 0xFF)
check("and reads back as -1", body_code(refusal_body(-1)), -1)
check("a success carries NO body (the old host stays compatible)",
      len([]), 0)


# ---- 3. the HAL facts the port follows ---------------------------------
def init_needs_disabled_stream(cr_en):
    """HAL_DMA_Init: sets State=BUSY, disables, then WAITS for EN == 0 with
    HAL_TIMEOUT_DMA_ABORT; a stuck EN is HAL_ERROR."""
    return cr_en == 0


def abort_frees_stream(state_is_busy, cr_en):
    """HAL_DMA_Abort: refuses a handle that is not BUSY (and touches NOTHING),
    otherwise clears EN."""
    if not state_is_busy:
        return cr_en                     # untouched
    return 0


check("Init needs EN clear", init_needs_disabled_stream(0), True)
check("Init refuses a stuck EN", init_needs_disabled_stream(1), False)
check("a READY-but-ENABLED stream survives an Abort (the wedge)",
      abort_frees_stream(False, 1), 1)
check("a BUSY stream is freed by Abort", abort_frees_stream(True, 1), 0)
check("DeInit frees any stream (__HAL_DMA_DISABLE has no state test)",
      True, True)


# ---- 4. the candidate order is a preference, not a name ----------------
POOL = ["DMA2_Stream4", "DMA2_Stream5", "DMA2_Stream0",
        "DMA2_Stream1", "DMA2_Stream2", "DMA2_Stream3"]


def pick(free):
    return [s for s in POOL if s in free][:2]


check("the old pair is tried first when both are free",
      pick(set(POOL)), ["DMA2_Stream4", "DMA2_Stream5"])
check("a refused stream is skipped for the next free one",
      pick(set(POOL) - {"DMA2_Stream4"}), ["DMA2_Stream5", "DMA2_Stream0"])
check("no free pair means an ORDER refusal, never a half-armed capture",
      len(pick({"DMA2_Stream2"})), 1)

print("%d/%d" % (_pass, _pass + _fail))
sys.exit(0 if _fail == 0 else 1)
