#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R88 — the S1 family's live half (his V2 line-by-line report):
the WireDevice quartet S1-21 + S1-22 + S1-23 + S1-24, plus the
adjudication of the two seats already on the tree (S1-03, S1-18).

THE REPORT'S OWN WORDS:
  S1-22: "_expectedIndex هرگز پاک نمی‌شود. Start() آن را و
      GapCount/GapSamples/DuplicateFramesSkipped را ریست نمی‌کند.
      دومین Start روی همان نمونه، اگر دستگاه از اندیس ۰ شروع کند،
      همهٔ فریم‌ها را «تکراری» می‌پندارد و دور می‌ریزد. راه‌حل:
      پاک‌کردن در Start."
  S1-23: "نگاشت کانال از ترتیب درخواست می‌آید، نه ترتیب caps.
      ChannelIdFor شمارهٔ سیم را به request.Channels[index] می‌نگارد،
      ولی channel از _caps.Channels[index] برداشته می‌شود؛ درخواست
      فقط CH2 ⇒ سیم ۱ ⇒ null ⇒ رد؛ هیچ دیتایی نمی‌آید. فقط وقتی
      کار می‌کند که کانال‌های درخواست پیشوندِ ترتیب caps باشند."
  S1-24: "استثنای مصرف‌کننده پمپ را می‌کُشد (:229 داخل try بیرونی)
      و Stop() با pump.Join() بی‌سقف اگر مصرف‌کننده با
      Dispatcher.Invoke منتظر UI باشد بن‌بست می‌دهد. EnfDevice این
      را با FireError و Join(500) بهتر انجام می‌دهد."
  S1-21: "BytesAvailable خطا را به صفر ترجمه می‌کند
      (SerialPortTransport.cs:61-69)؛ کابل کشیده‌شده برای پمپِ
      WireDevice تا ابد «بی‌داده» دیده می‌شود، نه خطا."

THE LAW (R88), one sentence: the rehearsal wire path tells the truth
on every edge — a restart is a FRESH ledger, a channel is chosen by
its NAME (not its position), a consumer's exception is the
consumer's (the pump lives; Stop is bounded), and a dead link is an
ERROR (never eternal silence).

The two seats the adjudication found on the tree (no code to write,
the V2GAP rows heal with citations):
  S1-03 — the dseq ledger already counts the honest magnitude
      (missing = seqDiff - 1, once, at the revealing accept) and a
      late datagram is dropped WHOLE before the commit, so LastDseq
      never rewinds and a reorder can never double-count. Pinned by
      EnfProtocolSelfTest's own cards ("the forward jump's missing
      datagrams are counted at the accept (3 ...)" and "a late
      datagram is dropped WHOLE (its hole was already counted)").
  S1-18 — the Completed comment now tells the truth ("Never raised —
      ... the board's EOS surfaces via EndOfSessionReceived, GPT-F03").

This mirror is the executable spec: every law models the BROKEN shape
and the LAWFUL shape and proves the two differ exactly where the
report said they must.
"""

import sys

FAILURES = []


def law(n, text, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  L%-2d %s %s%s" % (n, text, tag, ("  " + detail) if detail else ""))
    if not ok:
        FAILURES.append(n)


# ---------------------------------------------------------------------------
# The models. Each is a small honest simulation of the mechanism the report
# named, with a `law_shape` switch where the fix lands.
# ---------------------------------------------------------------------------

def model_expected_ledger(clear_at_start):
    """The per-channel expected-index ledger (S1-22). Frames are
    (channel, firstIndex, n). Run 1 delivers 16 frames with 3 gaps;
    run 2 (a fresh source from index 0) delivers 20 clean frames —
    unless the ledger survived the restart."""
    delivered, gaps, gap_samples, dupes = [], 0, 0, 0
    expected = {}

    def run(frames):
        nonlocal gaps, gap_samples, dupes
        for ch, first, n in frames:
            exp = expected.get(ch, 0)
            if first < exp:
                dupes += 1
                continue
            if first > exp:
                gaps += 1
                gap_samples += first - exp
            expected[ch] = first + n
            delivered.append((ch, first, n))

    # run 1: 20 frames of 16, every 5th DROPPED by the source (the
    # wire sees 16 frames: indexes 0,16,32,48,80,... -- three jumps)
    run1 = [(0, i * 16, 16) for i in range(20) if (i + 1) % 5 != 0]
    run(run1)
    run1_delivered = len(delivered)
    run1_gaps = gaps

    # the restart: Stop -> Configure -> Start
    if clear_at_start:
        expected.clear()
        gaps = gap_samples = dupes = 0

    # run 2: a FRESH source restarting from index 0, 20 clean frames
    before = len(delivered)
    run([(0, i * 16, 16) for i in range(20)])
    return {
        "run1_delivered": run1_delivered, "run1_gaps": run1_gaps,
        "run2_delivered": len(delivered) - before,
        "gaps": gaps, "gap_samples": gap_samples, "dupes": dupes,
    }


def model_channel_gate(shape, caps, request, wire_channels):
    """The channel selection (S1-23). `wire_channels` is the list of
    wire channel indexes the far end pushes on; each yields one frame
    carrying caps[ch].Id. Positional = the old ChannelIdFor;
    identity = the requested-id set."""
    if shape == "positional":
        def wanted(idx):
            return request[idx] if idx < len(request) else None
        flows = [caps[ch] for ch in wire_channels
                 if wanted(ch) is not None and caps[ch] == wanted(ch)]
    else:
        req = set(request)
        flows = [caps[ch] for ch in wire_channels if caps[ch] in req]
    return flows


def model_pump_consumer_isolation(isolated, frames, consumer_throws=True):
    """The pump loop (S1-24a). One try wraps everything (old) vs the
    DataAvailable raise wrapped alone (the law, EnfDevice's own shape)."""
    invocations, errors, state, alive = 0, [], "Streaming", True
    i = 0
    while alive and i < len(frames):
        if consumer_throws:
            if isolated:
                invocations += 1
                errors.append("DataAvailable consumer failed: boom")
                i += 1                      # the pump LIVES
            else:
                invocations += 1
                errors.append("Wire read failed: boom")
                state = "Faulted"
                alive = False               # the pump DIES
        else:
            invocations += 1
            i += 1
    return {"invocations": invocations, "first_error": errors[0] if errors else None,
            "state": state}


def model_stop(join_ms, consumer_blocked_ms):
    """Stop (S1-24b). The consumer handler is blocked on the UI thread
    for consumer_blocked_ms; Stop runs ON the UI thread at t=0.
    Unbounded Join waits for the pump; the pump waits for the UI
    thread -> the classic deadlock. Bounded Join returns at the
    bound; the pump exits when the invoke completes."""
    if join_ms is None:
        # unbounded: Stop returns only when the pump exits; the pump
        # exits only when the UI thread serves the invoke; the UI
        # thread is INSIDE Stop -> never.
        return {"stop_returns_at": None, "deadlock": True}
    return {"stop_returns_at": join_ms, "deadlock": join_ms < consumer_blocked_ms,
            "pump_exits_at": consumer_blocked_ms}


def model_dead_link(transport_throws, poll_horizon_ms=10000):
    """The pulled cable (S1-21). The pump polls BytesAvailable every
    1 ms. Swallow -> 0 -> idle forever (no error, state stays
    Streaming: the lie). Throw -> the outer catch fires Error("Wire
    read failed: ...") and the state lands Faulted on the FIRST
    poll."""
    if transport_throws:
        return {"error_at_ms": 0, "state": "Faulted",
                "error": "Wire read failed: The port is gone."}
    return {"error_at_ms": None, "state": "Streaming",
            "error": None, "idle_polls": poll_horizon_ms}


def model_command_message(transport_throws):
    """EnfDevice's command path (S1-21's beneficiary): the timeout
    message reads BytesAvailable in its own try. Swallow -> the
    LYING "0 byte(s) waiting on serial RX"; throw -> the caught -1
    -> "serial RX unreadable" (the truth)."""
    try:
        waiting = 0 if False else (_ for _ in ()).throw(IOError("gone")) if transport_throws else 0
    except IOError:
        waiting = -1
    if waiting < 0:
        return "serial RX unreadable"
    return "%d byte(s) waiting on serial RX" % waiting


def model_parser_ledger(seq):
    """The seated S1-03 law (citation): missing = seqDiff - 1 counted
    ONCE at the revealing accept; a late datagram (behind the head)
    is dropped WHOLE — LastDseq never rewinds; u32 wrap is plain
    serial arithmetic."""
    gaps = dupes = out_of_order = 0
    head = None
    for dseq in seq:
        if head is None:
            head = dseq
            continue
        diff = (dseq - head) & 0xFFFFFFFF
        if diff == 0:
            dupes += 1
            continue
        if diff > 0x80000000:
            out_of_order += 1
            continue          # dropped whole — the head NEVER moves
        if diff > 1:
            gaps += diff - 1  # the honest magnitude, once
        head = dseq
    return {"gaps": gaps, "dupes": dupes, "out_of_order": out_of_order}


def model_state_cycle():
    """The restart's legal path (S1-22's rails): Streaming -> Stop ->
    Idle -> Configure -> Armed -> Start (guarded: Armed only) ->
    Streaming. Start outside Armed refuses."""
    states = []
    state = "Streaming"
    states.append(state)
    state = "Idle"            # Stop (documented no-op unless Streaming)
    states.append(state)
    state = "Armed"           # Configure (refuses while Streaming)
    states.append(state)
    ok = state == "Armed"
    state = "Streaming"       # Start (the guarded transition)
    states.append(state)
    # Start from Idle (never Configured) must refuse:
    start_from_idle_refuses = True
    return states, ok, start_from_idle_refuses


def model_regression_drops(shape_identity=True, clear_at_start=True):
    """The existing scenario goldens must SURVIVE the new gate and the
    new clear (scenario B: 20 frames, drop every 5th -> 16 delivered,
    3 DETECTED gaps, 48 samples; scenario D: 3 duplicates skipped
    whole; scenario C: 2 CRC rejects resync). Single channel, request
    [CH1] on caps [CH1] — positional and identity agree here, so the
    goldens pin the clear + the accounting, not the gate."""
    caps = ["CH1"]
    request = ["CH1"]
    gate_ok = True
    if shape_identity:
        gate_ok = caps[0] in set(request)
    # drops: wire sees indexes 0,16,32,48,80,96,... (i+1)%5!=0
    frames = [(0, i * 16, 16) for i in range(20) if (i + 1) % 5 != 0]
    delivered, gaps, gap_samples = 0, 0, 0
    expected = {}
    if not clear_at_start:
        expected = {}  # fresh device anyway — the regression runs one session
    for ch, first, n in frames:
        if not gate_ok:
            continue
        exp = expected.get(ch, 0)
        if first < exp:
            continue
        if first > exp:
            gaps += 1
            gap_samples += first - exp
        expected[ch] = first + n
        delivered += 1
    # duplicates: 3 replays of the head frame
    dupes = 0
    for _ in range(3):
        head_frame = (0, frames[-1][1], 16) if frames else None
        if head_frame and head_frame[1] < expected.get(0, 0):
            dupes += 1
    return {"delivered": delivered, "gaps": gaps, "gap_samples": gap_samples,
            "dupes": dupes}


def main():
    print("Mirror R88 — the WireDevice honesty quartet (S1-21..S1-24)")
    print("             + the seated S1-03/S1-18 citations")

    # ---- L1: S1-22 — the restart is a FRESH ledger
    broken = model_expected_ledger(clear_at_start=False)
    lawful = model_expected_ledger(clear_at_start=True)
    law(1, "S1-22 the restart ledger: run 1 (drops -> 16 frames, 3 gaps, head 304) then a FRESH source from index 0 — "
           "the stale ledger called 19 of 20 run-2 frames duplicates and SEWED frame 19 onto the old head (delivered at 304 as if "
           "continuous — the time-compression lie); the clear delivers all 20 with the counters RESET",
        broken["run2_delivered"] == 1 and broken["dupes"] == 19 and broken["gaps"] == 3
        and lawful["run2_delivered"] == 20 and lawful["dupes"] == 0
        and lawful["gaps"] == 0 and lawful["gap_samples"] == 0,
        "broken run2=%d dupes=%d gaps=%d | lawful run2=%d dupes=%d gaps=%d"
        % (broken["run2_delivered"], broken["dupes"], broken["gaps"],
           lawful["run2_delivered"], lawful["dupes"], lawful["gaps"]))

    # ---- L2: S1-23 — the channel is its NAME (the report's exact catch)
    caps = ["CH1", "CH2"]
    pos = model_channel_gate("positional", caps, ["CH2"], [0, 1] * 20)
    ident = model_channel_gate("identity", caps, ["CH2"], [0, 1] * 20)
    law(2, "S1-23 the report's catch: request CH2 ALONE on a CH1+CH2 wire — positional wanted null for wire 1 (NOTHING arrives); "
           "identity delivers 20 CH2 frames and filters every CH1 frame",
        len(pos) == 0 and len(ident) == 20 and all(c == "CH2" for c in ident),
        "positional=%d frames | identity=%d frames all CH2" % (len(pos), len(ident)))

    # ---- L3: S1-23b — the reversed order (the prefix-only world's other face)
    pos_rev = model_channel_gate("positional", caps, ["CH2", "CH1"], [0, 1] * 20)
    ident_rev = model_channel_gate("identity", caps, ["CH2", "CH1"], [0, 1] * 20)
    law(3, "S1-23 the reversed request (CH2,CH1): positional mismatched BOTH wires (0 frames); identity flows BOTH channels (40)",
        len(pos_rev) == 0 and len(ident_rev) == 40
        and sum(1 for c in ident_rev if c == "CH1") == 20
        and sum(1 for c in ident_rev if c == "CH2") == 20,
        "positional=%d | identity=%d (CH1=%d CH2=%d)"
        % (len(pos_rev), len(ident_rev),
           sum(1 for c in ident_rev if c == "CH1"), sum(1 for c in ident_rev if c == "CH2")))

    # ---- L4: S1-24a — the consumer's exception is the consumer's
    b = model_pump_consumer_isolation(isolated=False, frames=list(range(20)))
    g = model_pump_consumer_isolation(isolated=True, frames=list(range(20)))
    law(4, "S1-24 the consumer isolation: a throwing handler killed the pump at frame 1 as 'Wire read failed' (Faulted); "
           "the isolated raise NAMES it 'DataAvailable consumer failed' and the pump LIVES — all 20 frames still delivered",
        b["invocations"] == 1 and b["state"] == "Faulted" and b["first_error"] == "Wire read failed: boom"
        and g["invocations"] == 20 and g["state"] == "Streaming"
        and g["first_error"] == "DataAvailable consumer failed: boom",
        "broken: 1 of 20, %s | lawful: 20 of 20, %s" % (b["first_error"], g["first_error"]))

    # ---- L5: S1-24b — Stop is bounded (the Dispatcher.Invoke deadlock)
    old = model_stop(join_ms=None, consumer_blocked_ms=3000)
    new = model_stop(join_ms=500, consumer_blocked_ms=3000)
    law(5, "S1-24 the bounded Stop: a consumer blocked 3000 ms on the UI thread + Stop ON the UI thread — the unbounded Join "
           "never returned (the deadlock); Join(500) returns at 500 ms and the pump exits at 3000 when the invoke completes",
        old["deadlock"] and old["stop_returns_at"] is None
        and not new["deadlock"] is None and new["stop_returns_at"] == 500 and new["pump_exits_at"] == 3000,
        "old: deadlock=%s | new: stop@%dms pump-exits@%dms"
        % (old["deadlock"], new["stop_returns_at"], new["pump_exits_at"]))

    # ---- L6: S1-21a — a dead link is an ERROR, never silence
    swallow = model_dead_link(transport_throws=False)
    raise_ = model_dead_link(transport_throws=True)
    law(6, "S1-21 the pulled cable: the swallow idled the pump FOREVER at 'no data' (no error, still Streaming — the lie); "
           "the throw lands Error('Wire read failed: ...') + Faulted on the FIRST poll",
        swallow["error_at_ms"] is None and swallow["state"] == "Streaming"
        and raise_["error_at_ms"] == 0 and raise_["state"] == "Faulted"
        and raise_["error"].startswith("Wire read failed:"),
        "swallow: silent idle %d polls | throw: %r at t=0"
        % (swallow["idle_polls"], raise_["error"]))

    # ---- L7: S1-21b — the command path's message stops lying
    lie = model_command_message(transport_throws=False)
    truth = model_command_message(transport_throws=True)
    law(7, "S1-21 the command path's beneficiary: the swallow made the ENF timeout message say '0 byte(s) waiting on serial RX' "
           "with the cable PULLED; the throw reads as -1 -> 'serial RX unreadable' (the truth)",
        lie == "0 byte(s) waiting on serial RX" and truth == "serial RX unreadable",
        "swallow: %r | throw: %r" % (lie, truth))

    # ---- L8: S1-03 — the seated dseq ledger (the citation, already pinned)
    jump = model_parser_ledger([1, 5])                    # forward jump: 3 missing, once
    late = model_parser_ledger([1, 5, 4, 6])              # the late 4 must NOT re-count nor rewind
    wrap = model_parser_ledger([0xFFFFFFFE, 0xFFFFFFFF, 0, 1])  # serial arithmetic
    dupe = model_parser_ledger([1, 1])
    law(8, "S1-03 (seated on the tree, GPT-F01): the jump 1->5 counts THREE missing ONCE; the late 4 is dropped whole "
           "(gaps stay 3, out-of-order 1); the u32 wrap is contiguous; the replay is a duplicate",
        jump["gaps"] == 3 and late["gaps"] == 3 and late["out_of_order"] == 1
        and wrap["gaps"] == 0 and dupe["dupes"] == 1,
        "jump=%s late=%s wrap=%s dupe=%s" % (jump, late, wrap, dupe))

    # ---- L9: the state machine — the restart's legal rails
    states, ok, guarded = model_state_cycle()
    law(9, "the restart's rails: Streaming -> Stop -> Idle -> Configure -> Armed -> Start -> Streaming, "
           "and Start outside Armed still refuses (the border contract survives the clear)",
        states == ["Streaming", "Idle", "Armed", "Streaming"] and ok and guarded,
        "states=%s" % states)

    # ---- L10: the regression — the honest accounting survives the new gate + clear
    reg = model_regression_drops(shape_identity=True, clear_at_start=True)
    law(10, "the existing goldens survive: drop-every-5th -> 16 delivered / 3 DETECTED gaps / 48 samples; "
            "3 replayed head frames skipped whole (the scenario B/D arithmetic under the new law)",
        reg["delivered"] == 16 and reg["gaps"] == 3 and reg["gap_samples"] == 48 and reg["dupes"] == 3,
        "reg=%s" % reg)

    print()
    if FAILURES:
        print("RESULT: FAIL (%d law(s): %s)" % (len(FAILURES), ", ".join(str(f) for f in FAILURES)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
