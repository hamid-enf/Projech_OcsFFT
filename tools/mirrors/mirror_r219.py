# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r219.py
# ---------------------------------------------------------------------------

# THE MIRROR CONTRACT for R219: CHANNEL-B FULL PARITY + THE OUTPUT
# ASSIGNMENT. The Core model already carries the parity (SignalRecipe's
# nested ChannelB is a FULL recipe — any kind; CreatePair builds both
# sides through the same factory). R219's change is the LAB: the one
# definition editor serves BOTH channels (an editing selector; the
# off-side stashed), COPY clones A's whole definition into B, and the
# per-DAC OUTPUT ASSIGNMENT becomes an explicit, recorded choice.
#
# This mirror pins the invariants that assembly must preserve, as a
# python twin written from the spec alone (the doctrine: agreement
# between two independent implementations is evidence, not tautology):
#   * both stashes survive switches — any kind, every option;
#   * the shared sample-rate box governs BOTH channels (coherence);
#   * a copy is a DEEP copy — B never aliases A's object graph;
#   * disabling B yields an honest single-channel recipe;
#   * TRACK still needs Tones on BOTH sides (the model's one real
#     restriction) and refuses loudly otherwise;
#   * the output assignment is a PURE choice per DAC (A / B / sum /
#     off) — the contract the transport epoch (Phase 7) will execute;
#     nothing sends today, and the model says so.
# =====================================================================

# ── the recipe twin (the fields the assembly touches) ──────────────────

def tones(freq=1000.0, amp=1.0):
    return {"kind": "Tones", "fs": 48000.0, "tones": [(freq, amp)]}


def sweep(start=100.0, end=2000.0):
    return {"kind": "Sweep", "fs": 48000.0, "sweep_start": start, "sweep_end": end}


def deep_copy(recipe):
    """The CloneRecipe twin: ToDict/FromDict round-trip — an equal graph,
    never the same objects."""
    out = dict(recipe)
    if "tones" in out:
        out["tones"] = [(f, g) for f, g in out["tones"]]   # fresh tuples
    if "channel_b" in out and out["channel_b"] is not None:
        out["channel_b"] = deep_copy(out["channel_b"])
    return out


# ── the pair assembly twin (the lab's BuildRecipe) ─────────────────────

class PairEditor:
    """The lab's editing model: ONE panel set, TWO stashes, a shared
    sample-rate box, and the pair-level knobs."""

    def __init__(self):
        self.stash_a = tones()
        self.stash_b = tones(300.0, 0.5)   # the classic default pair tone
        self.b_enabled = True
        self.editing_b = False
        self.track_ratio = 0.0
        self.mutual_am = 0.0
        self.sum_enabled = False
        self.fs_box = 48000.0

    def load_panels(self, recipe):
        """The editor's panels hold ONE channel's definition; the shared
        fs box is whatever the panels say."""
        self.fs_box = recipe["fs"]

    def build_pair(self, panels_recipe):
        """BuildRecipe: the panels are the EDITED channel; the other side
        comes from its stash; the box's fs governs both."""
        self.fs_box = panels_recipe["fs"]
        if self.editing_b:
            assert self.b_enabled, "editing B while B is disabled must refuse"
            assert self.stash_a is not None, "A must have a definition"
            self.stash_b = panels_recipe
            pair = dict(self.stash_a)
        else:
            self.stash_a = panels_recipe
            pair = dict(panels_recipe)
        if self.b_enabled:
            pair["fs"] = self.fs_box
            b = dict(self.stash_b)
            b["fs"] = self.fs_box            # the coherence rule
            pair["channel_b"] = b
            pair["track_ratio"] = self.track_ratio
            pair["mutual_am"] = self.mutual_am
            pair["sum_enabled"] = self.sum_enabled
        else:
            pair["channel_b"] = None         # the honest single-channel recipe
        return pair

    def validate(self, pair):
        """The model's one real restriction: TRACK couples the two Tones
        engines — any other kind pair is legal at full parity."""
        if pair.get("track_ratio", 0) > 0:
            if pair["kind"] != "Tones" or pair["channel_b"]["kind"] != "Tones":
                return "track needs Tones on BOTH channels"
        if pair["channel_b"] is not None and pair["channel_b"]["fs"] != pair["fs"]:
            return "channels must share one sample rate"
        return None


# ── the output assignment twin (the R219 contract, not the transport) ──

AO_SOURCES = ("A", "B", "SUM", "OFF")


def assignment_sources(ao1_choice, ao2_choice):
    """The PURE choice the transport epoch will execute: which signal
    each DAC carries. A/B are the pair's channels, SUM is the summed
    view, OFF is honest silence. Nothing here sends anything."""
    assert ao1_choice in AO_SOURCES and ao2_choice in AO_SOURCES
    return {"AO1": ao1_choice, "AO2": ao2_choice}


def assignment_is_honest(choice_pair):
    """The boundary ENF set: the assignment is CONSIDERED and recorded,
    but the transport itself is a future epoch — the UI must say so."""
    ao1, ao2 = choice_pair["AO1"], choice_pair["AO2"]
    return ao1 in AO_SOURCES and ao2 in AO_SOURCES and ao1 != "SEND" and ao2 != "SEND"


# ── the pins ───────────────────────────────────────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # P1 any-kind parity: B is a FULL recipe — a Sweep is a legal B
    ed = PairEditor()
    ed.editing_b = True
    pair = ed.build_pair(sweep())
    pin("P1 any-kind B: a Sweep B builds and validates",
        pair["channel_b"]["kind"] == "Sweep" and ed.validate(pair) is None,
        str(pair["channel_b"]["kind"]))

    # P2 switches never lose a definition: A's stash survives editing B
    pin("P2 switch keeps both stashes (A intact while editing B)",
        ed.stash_a["kind"] == "Tones" and ed.stash_b["kind"] == "Sweep")

    # P3 the shared fs box governs BOTH channels (coherence)
    ed2 = PairEditor()
    ed2.editing_b = True
    pair = ed2.build_pair(dict(tones(300.0, 0.5), fs=96000.0))
    pin("P3 the box's fs governs both channels",
        pair["fs"] == 96000.0 and pair["channel_b"]["fs"] == 96000.0
        and ed2.validate(pair) is None,
        "fs=%s b.fs=%s" % (pair["fs"], pair["channel_b"]["fs"]))

    # P4 A's STALE fs refreshes from the box on the next build
    pair = ed2.build_pair(dict(tones(440.0), fs=192000.0))
    pin("P4 a stale A stash re-syncs to the box",
        pair["fs"] == 192000.0 and pair["channel_b"]["fs"] == 192000.0)

    # P5 COPY is a deep clone — B never aliases A's graph
    a = tones()
    b = deep_copy(a)
    same_object = a is b or a["tones"][0] is b["tones"][0]
    b["tones"][0] = (500.0, 0.25)
    pin("P5 copy = deep clone (mutation never leaks across)",
        not same_object and a["tones"][0] == (1000.0, 1.0)
        and b["tones"][0] == (500.0, 0.25))

    # P6 disabling B yields the honest single-channel recipe
    ed3 = PairEditor()
    ed3.b_enabled = False
    pair = ed3.build_pair(tones())
    pin("P6 B disabled = a true single-channel recipe",
        pair["channel_b"] is None and ed3.validate(pair) is None)

    # P7 TRACK still needs Tones on BOTH sides (the one restriction)
    ed4 = PairEditor()
    ed4.track_ratio = 2.0
    pair = ed4.build_pair(sweep())
    err = ed4.validate(pair)
    pin("P7 track refuses a non-Tones pair — loudly",
        err == "track needs Tones on BOTH channels", str(err))
    pair = ed4.build_pair(tones())
    pin("P7b track with Tones on both sides is legal",
        ed4.validate(pair) is None)

    # P8 the output assignment: the pure per-DAC choice
    src = assignment_sources("A", "B")
    pin("P8 the default assignment: AO1<-A, AO2<-B",
        src == {"AO1": "A", "AO2": "B"})
    src = assignment_sources("SUM", "OFF")
    pin("P8b sum and silence are legal choices",
        src == {"AO1": "SUM", "AO2": "OFF"})

    # P9 the honest boundary: the assignment records, it never pretends
    # to send (the transport is its own future epoch)
    pin("P9 the assignment is a recorded choice, not a transport",
        assignment_is_honest(assignment_sources("A", "SUM"))
        and not assignment_is_honest({"AO1": "SEND", "AO2": "B"}))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r219: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
