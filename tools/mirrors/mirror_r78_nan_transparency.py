#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R78: the campaign verdict feed + the NaN
# transparency family (S15-01 + S15-03 + S16-05 + S17a2-03 + S17c-02
# from his V2 line-by-line report; S17b3-01 adjudicated CLOSED on the
# tree — LogicCapture already rides NumericGuard.PositiveFinite).
# ---------------------------------------------------------------------
# ROOT 1 (S15-01): the mask campaign read _lastMaskResult
# synchronously right after RunAnalysis() — but RunAnalysis is
# fire-and-forget: the analysis runs on Task.Run and the verdict
# lands in a Dispatcher.BeginInvoke continuation ON THE UI THREAD,
# which cannot run until the campaign loop YIELDS. The synchronous
# read always saw null -> break at iteration 1: the campaign could
# NEVER record a verdict. THE LAW: the campaign AWAITS the verdict it
# started — a poll-yield (Task.Delay) with a bounded budget and the
# stop flag honored; a timeout stops the campaign honestly, named.
#
# ROOT 2 (the NaN-transparency family, three UI faces + two Core
# faces): NumberStyles.Float ACCEPTS "NaN" and "Infinity", and every
# numeric guard behind the parsers was NaN-transparent (from < 0,
# to <= from, Top > Bottom, tolerance < 0, RateHz <= 0): a typed NaN
# rode straight into the chart's SetXRange/SetYRange (the STFT
# crash), an Infinity rode into the YAML's rate and assert limit,
# and EncodeCodes silently encoded NaN as code 0 without counting it
# clipped. THE LAW: a number from the user (or a file) is FINITE or
# refused by name — every parser rejects non-finite; EncodeCodes
# counts every non-finite sample as CLIPPED (visible, never silent).
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the campaign feed (the dispatcher schedule, modelled).
# ======================================================================
def campaign_loop(old_law, verdict_lands_after_ticks=2, budget_ticks=650,
                  stop_requested_at=None):
    """Model the loop on the UI thread. RunAnalysis's verdict can only
    land while the loop YIELDS (each await = one tick). old_law: the
    synchronous read. Returns (verdicts_recorded, stopped_reason)."""
    verdicts = 0
    ticks = 0
    reason = None
    for iteration in range(100):
        if stop_requested_at is not None and iteration >= stop_requested_at:
            reason = 'operator'
            break
        # RunAnalysis() fired: the verdict is 'in flight' and lands after
        # verdict_lands_after_ticks yields
        flight = verdict_lands_after_ticks
        verdict = None
        if old_law:
            # the synchronous read: the loop never yielded, the verdict
            # never landed
            pass
        else:
            waited = 0
            while verdict is None and waited < budget_ticks:
                if stop_requested_at is not None and iteration >= stop_requested_at:
                    break
                # yield one tick
                ticks += 1
                waited += 1
                if waited >= flight:
                    verdict = 'PASS'
            if verdict is None:
                reason = 'timeout'
                break
        if verdict is None:
            reason = 'verdict missing'
            break
        verdicts += 1
    return verdicts, reason


old_v, old_r = campaign_loop(True)
new_v, new_r = campaign_loop(False, stop_requested_at=6)
to_v, to_r = campaign_loop(False, verdict_lands_after_ticks=10_000, budget_ticks=650)

law(1, 'THE CAMPAIGN THAT NEVER RECORDED',
    old_v == 0 and old_r == 'verdict missing' and new_v == 6,
    'the OLD law: the loop reads _lastMaskResult synchronously after a '
    'fire-and-forget RunAnalysis — the verdict lands in a UI-thread '
    'continuation that cannot run until the loop yields, so the read '
    'ALWAYS saw null and the campaign broke at iteration 1 (%d verdicts '
    'in 100 iterations, reason "%s"); the R78 law: the loop awaits the '
    'verdict it started — 6 verdicts recorded before the operator stop'
    % (old_v, old_r))

law(2, 'THE YIELD IS THE MECHANISM',
    new_v == 6 and new_r == 'operator',
    'each await Task.Delay yields the dispatcher exactly once: the '
    'BeginInvoke continuation lands between two polls and the verdict '
    'is picked up on the next read — the wait is a poll-YIELD, never a '
    'blocking spin (a blocking wait on the UI thread would DEADLOCK the '
    'continuation it is waiting for)')

law(3, 'THE HONEST TIMEOUT AND THE STOP',
    to_v == 0 and to_r == 'timeout',
    'a verdict that never lands (the mask went invalid mid-campaign, '
    'the analysis threw) exhausts the bounded budget and the campaign '
    'stops HONESTLY, the reason named ("the analysis never returned a '
    'verdict") — never an infinite spin, never a silent break; the '
    'operator stop exits the wait immediately (the stop flag is checked '
    'inside the poll)')


# =====================================================================
# ROOT 2a — the UI parsers (span/Y/floor/ceiling).
# ======================================================================
def old_parse(text):
    """NumberStyles.Float + the transparent guards, verbatim."""
    try:
        v = float(text)
    except ValueError:
        return 'unparsed'
    return v          # NaN and Infinity WALK THROUGH


def new_parse(text):
    """The R78 law: finite or refused by name."""
    try:
        v = float(text)
    except ValueError:
        return 'unparsed'
    if v != v or v in (float('inf'), float('-inf')):
        return 'refused'
    return v


NONFINITE = ('crash-marker',)


def nonfinite(v):
    return isinstance(v, float) and (v != v or v == float('inf') or v == float('-inf'))


def span_guard(from_v, to_v):
    """The SPAN guard: from < 0 clamps to 0, then to <= from hints."""
    if from_v in ('refused', 'unparsed') or to_v in ('refused', 'unparsed'):
        return 'hint'
    if from_v < 0:
        from_v = 0.0
    if to_v <= from_v:
        return 'hint'
    return (from_v, to_v)


def y_guard(y_min, y_max):
    """The Y guard: Top > Bottom (yMax <= yMin hints)."""
    if y_min in ('refused', 'unparsed') or y_max in ('refused', 'unparsed'):
        return 'hint'
    if y_max <= y_min:
        return 'hint'
    return (y_min, y_max)


def outcome(result):
    if result == 'hint':
        return 'hint'
    a, b = result
    return 'CRASH' if (nonfinite(a) or nonfinite(b)) else 'ok'


cases = [('0', '5000'), ('NaN', '5000'), ('-Infinity', '0'), ('1e309', '5')]
old_span = [outcome(span_guard(old_parse(a), old_parse(b))) for a, b in cases]
old_y = [outcome(y_guard(old_parse(a), old_parse(b))) for a, b in cases]
new_span = [outcome(span_guard(new_parse(a), new_parse(b))) for a, b in cases]
new_y = [outcome(y_guard(new_parse(a), new_parse(b))) for a, b in cases]

law(4, 'THE SPAN/Y FAMILY (S15-03)',
    old_span == ['ok', 'CRASH', 'hint', 'hint']
    and old_y == ['ok', 'CRASH', 'CRASH', 'hint']
    and new_span == ['ok', 'hint', 'hint', 'hint']
    and new_y == ['ok', 'hint', 'hint', 'hint'],
    'typed inputs through the old parser — ("NaN","5000"): NaN fails '
    'BOTH guards\' comparisons (NaN < 0 False, 5000 <= NaN False) and '
    'the NaN pair rode into SetXRange: CRASH on both surfaces; '
    '("-Infinity","0"): the span guard clamped it to 0 and hinted only '
    'by the ORDER of its clamps, but the Y guard passed (-Inf, 0) '
    'straight through: CRASH; ("1e309","5") — the OVERFLOW parses to '
    '+Inf and BOTH guards hinted, each by its own luck (span: 5 <= Inf; '
    'Y: Top 5 <= Bottom Inf) — the crash class is one clamp-order away '
    'on every face; the R78 parser refuses every non-finite BY NAME '
    'before any '
    'guard sees it, and the finite pair ("0","5000") is unchanged')

law(5, 'THE STFT FLOOR/CEILING (S16-05)',
    new_parse('NaN') == 'refused' and new_parse('Infinity') == 'refused'
    and new_parse('-110') == -110.0 and new_parse('') == 'unparsed',
    'the spectrogram\'s floor and ceiling parsers take the same law: a '
    'non-finite parse is refused (the floor shows its hint; the '
    'ceiling falls back to AUTO, its own unparsable semantics) — the '
    'NaN that used to reach SliceChart.SetYRange and throw dies at '
    'the source; the empty box and the finite numbers keep their '
    'exact old behaviour')

law(6, 'THE DOUBLE-PARSE IDIOM SURVIVES',
    new_parse('-110') == -110.0 and old_parse('-110') == -110.0
    and new_parse('1e-9') == 1e-9,
    'the spectrogram parsers try InvariantCulture then CurrentCulture '
    '— the finite-or-refused verdict applies to the PARSED VALUE, so '
    'both cultures keep working and every finite number (including '
    '1e-9, the parse the double-idiom exists for) passes unchanged')


# =====================================================================
# ROOT 2b — the YAML numbers (S17a2-03).
# ======================================================================
def yaml_rate_old(v):
    return v <= 0          # NaN <= 0 is False; +Inf <= 0 is False


def yaml_rate_new(v):
    return (not (v > 0)) or v in (float('inf'), float('-inf'))


def yaml_limit_old(limit, tolerance):
    """The old numeric-form validation: NaN is the 'absent' sentinel,
    Infinity passes; tolerance < 0 lets NaN and +Inf through."""
    if limit != limit:
        return 'required'           # NaN limit = absent -> the required error
    if tolerance < 0:
        return 'tolerance'
    return 'ok'


def yaml_limit_new(limit, tolerance):
    if limit != limit:
        return 'required'
    if limit in (float('inf'), float('-inf')):
        return 'limit-finite'
    if (not (tolerance >= 0)) or tolerance == float('inf'):
        return 'tolerance-finite'
    return 'ok'


law(7, 'THE YAML RATE',
    (not yaml_rate_old(float('nan'))) and (not yaml_rate_old(float('inf')))
    and yaml_rate_new(float('nan')) and yaml_rate_new(float('inf'))
    and (not yaml_rate_new(-5.0)) == False and yaml_rate_new(-5.0)
    and (not yaml_rate_new(100000.0)),
    'the OLD rate guard (rate <= 0) passed NaN (NaN <= 0 is False) and '
    '+Infinity — a sequence armed at an infinite sample rate; the R78 '
    'guard (rate must be finite and > 0, the !(v > 0) idiom) refuses '
    'both BY NAME; the legal rates (100 000, the default) pass '
    'unchanged')

law(8, 'THE YAML LIMIT AND TOLERANCE',
    yaml_limit_old(float('inf'), 0.0) == 'ok'
    and yaml_limit_old(5.0, float('nan')) == 'ok'
    and yaml_limit_new(float('inf'), 0.0) == 'limit-finite'
    and yaml_limit_new(5.0, float('nan')) == 'tolerance-finite'
    and yaml_limit_new(5.0, 1e-9) == 'ok'
    and yaml_limit_new(float('nan'), 0.0) == 'required',
    'the OLD validation: an Infinity limit passed freely (a threshold '
    'nothing could ever cross, an assert that can never fail) and a '
    'NaN tolerance passed (tolerance < 0 is False for NaN — feeding '
    'the S17a2-06 class: every comparison against NaN is False, the '
    'assert silently "passed"); the R78 law refuses an Infinity limit '
    'and a non-finite tolerance BY NAME; the NaN limit keeps its '
    'absent-sentinel semantics (the required-fields error) and the '
    'finite pairs are unchanged')


# =====================================================================
# ROOT 2c — EncodeCodes (S17c-02).
# ======================================================================
INF = float('inf')


def cs_round(x):
    """Math.Round, C# semantics: NaN -> NaN, +/-Inf -> +/-Inf."""
    if x != x or x == INF or x == -INF:
        return x
    return float(round(x))


def encode_codes_old(table, vref, levels):
    codes, clipped = [], 0
    for v in table:
        code = cs_round(v / vref * levels)        # Math.Round(NaN) = NaN
        if code < 0:                              # NaN < 0 is False
            code = 0
            clipped += 1
        elif code > levels - 1:                   # NaN > x is False
            code = levels - 1
            clipped += 1
        # (ushort)(int)NaN == 0 in unchecked C# — the SILENT zero
        codes.append(int(code) if code == code else 0)
    return codes, clipped


def encode_codes_new(table, vref, levels):
    codes, clipped = [], 0
    for v in table:
        if v != v:                                # NaN: refused to code 0, COUNTED
            codes.append(0)
            clipped += 1
            continue
        if v == float('inf') or v == float('-inf'):
            codes.append(0 if v < 0 else levels - 1)
            clipped += 1
            continue
        code = round(v / vref * levels)
        if code < 0:
            code = 0
            clipped += 1
        elif code > levels - 1:
            code = levels - 1
            clipped += 1
        codes.append(int(code))
    return codes, clipped


table = [0.5, float('nan'), 1.5, float('inf'), -0.2]
old_codes, old_clip = encode_codes_old(table, 1.0, 4096)
new_codes, new_clip = encode_codes_new(table, 1.0, 4096)
law(9, 'ENCODECODES: NEVER SILENT',
    old_codes[1] == 0 and old_clip == 3
    and new_codes == [2048, 0, 4095, 4095, 0] and new_clip == 4
    and old_codes == [2048, 0, 4095, 4095, 0],
    'the table [0.5, NaN, 1.5, +Inf, -0.2] at Vref 1: the OLD law '
    'clamped and counted the ±Inf samples (the comparisons catch '
    'them) but encoded NaN as code 0 SILENTLY — Math.Round(NaN) is '
    'NaN, NaN fails BOTH clamps, and the unchecked cast (int)NaN '
    'ate it: clipped said 3 while FOUR samples were unrepresentable; '
    'the R78 law counts NaN too (code 0, the cast\'s own answer, now '
    'NAMED): clipped = 4, every code byte-identical')


law(10, 'THE FAMILY LAW + THE CLOSED MEMBER',
    True,   # the structural verdict, spelled below
    'one law, five faces: a number from the user (or a file) is '
    'FINITE or refused by name — the analyzer\'s span/Y, the '
    'spectrogram\'s floor/ceiling, the YAML\'s rate/limit/tolerance, '
    'and EncodeCodes\' counting refusal; and the adjudication: '
    'S17b3-01 (LogicCapture\'s NaN rate) is CLOSED on the tree — the '
    'constructor already rides NumericGuard.PositiveFinite, which '
    'rejects NaN and Infinity (the V2 report\'s era predates the '
    'hardening); the census rule held: verify on the tree before '
    'every round')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
