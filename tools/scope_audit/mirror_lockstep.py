"""Faithful mirror of DeviceStreamSource + the lockstep drain gate.

Source of every rule is cited by file:line in the comments; nothing here is
invented. Purpose: find the path by which a lockstep skew becomes PERMANENT
(the user's bench: one trace walks behind by a half cycle and keeps walking).
"""
from collections import deque

# ---------------------------------------------------------------- the tap
class DeviceStreamSource:
    """OcsFFT.Core/Devices/DeviceStreamSource.cs"""
    def __init__(self, name, capacity):
        self.name = name
        self._ring = [0.0] * capacity          # values are irrelevant to timing
        self._appended = 0                     # local append index
        self._drained = 0                      # local read index
        self._emitWire = 0                     # line 92/425/670-674
        self._emitWireArmed = False
        self._wireCursorLocal = 0
        self._segLocal = deque()               # R282ac hole ledger
        self._segWire = deque()
        self._nextIndex = 0
        self._sawIndex = False
        self.capacity = capacity
        self.overflowDropped = 0
        self.overflowEvents = 0
        self.gapCount = 0
        self.rearmJumps = 0
        self.rearmNoop = 0

    @property
    def EmitWireIndex(self):
        return self._emitWire if self._emitWireArmed else 0

    @property
    def BufferedCount(self):
        return self._appended - self._drained

    def _AdvanceWire(self, toLocal):
        """DeviceStreamSource.AdvanceWire (line ~663)"""
        if not self._emitWireArmed:
            return
        while self._segLocal and self._segLocal[0] <= toLocal:
            bLocal = self._segLocal.popleft()
            bWire = self._segWire.popleft()
            self._emitWire += bLocal - self._wireCursorLocal
            self._emitWire = bWire
            self._wireCursorLocal = bLocal
        self._emitWire += toLocal - self._wireCursorLocal
        self._wireCursorLocal = toLocal

    def OnFrame(self, first, total, jump_on_empty):
        """DeviceStreamSource.OnFrame (line ~340-441)"""
        if self._sawIndex:
            if first > self._nextIndex:
                self.gapCount += 1
                if self._appended > self._drained:
                    self._segLocal.append(self._appended)
                    self._segWire.append(first)
            elif first < self._nextIndex:
                return                      # duplicate: skipped whole
        n = total
        start = 0
        if n > self.capacity:
            start = n - self.capacity
            self.overflowDropped += start
            n = self.capacity
        if start > 0 and self._appended > self._drained:
            self._segLocal.append(self._appended)
            self._segWire.append(first + start)
        buffered = self._appended - self._drained
        if buffered + n > self.capacity:
            drop = buffered + n - self.capacity
            self._drained += drop
            self.overflowDropped += drop
            self.overflowEvents += 1
            self._AdvanceWire(self._drained)
        # ---- the re-arm (line 417-425) : THE SUSPECT
        if self._appended == self._drained:
            self._emitWireArmed = True
            if jump_on_empty:
                if self._emitWireArmed and self._emitWire == first + start:
                    self.rearmNoop += 1
                else:
                    self.rearmJumps += 1
                self._emitWire = first + start
            else:
                self._emitWire += n          # idea 2: continuous advance
            self._wireCursorLocal = self._drained
        self._appended += n
        self._nextIndex = first + total
        self._sawIndex = True

    def GenerateIntoSegments(self, maxCount):
        """DeviceStreamSource.GenerateIntoSegments (line ~577)"""
        buffered = self._appended - self._drained
        if buffered <= 0 or not self._emitWireArmed:
            return 0, 0
        cap = buffered
        if self._segLocal:
            b = self._segLocal[0]
            if b > self._drained and b - self._drained < cap:
                cap = b - self._drained
        n = min(maxCount, cap)
        if n <= 0:
            return 0, 0
        wireStart = self._emitWire
        self._drained += n
        self._AdvanceWire(self._drained)
        return n, wireStart


# ------------------------------------------------------ the lockstep gate
class Drain:
    """OscilloscopeWindow.xaml.cs fair pass (12497) + round pass (12604)"""
    def __init__(self, taps, slice_len, drain_per_tick, budget_per_tick):
        self.taps = taps
        self.slice_len = slice_len
        self.drain_per_tick = drain_per_tick     # how many samples the UI can pull/tick
        self.budget_per_tick = budget_per_tick   # per-channel budget

    def SharedGridAllowance(self, wireCursor, leastWireCursor, slice, sibling_can):
        """OcsFFT.Core/Signals/StreamDrain.cs:SharedGridAllowance"""
        if not sibling_can or wireCursor <= leastWireCursor:
            return slice
        lead = wireCursor - leastWireCursor
        return 0 if lead >= slice else slice - lead

    def tick(self, clamp_to_min=0, ):
        """one UI tick: fair pass then round pass, bounded by drain_per_tick"""
        budget = {i: self.budget_per_tick for i in range(len(self.taps))}
        pulled = 0
        def minwire():
            return min(self.taps[i].EmitWireIndex for i in range(len(self.taps)))
        def sibling_can(i):
            for c in range(len(self.taps)):
                if c != i and self.taps[c].BufferedCount >= self.slice_len:
                    return True
            return False
        # idea 1 + 3: clamp an absurd lead back onto the least cursor
        if clamp_to_min > 0:
            m = minwire()
            for t in self.taps:
                if t.EmitWireIndex - m > clamp_to_min:
                    t._emitWire = m          # re-anchor: the grid is ONE grid
        fairLockMin = minwire()
        for i in range(len(self.taps)):
            if pulled >= self.drain_per_tick:
                break
            if budget[i] < self.slice_len:
                continue
            want = self.slice_len
            cur = self.taps[i].EmitWireIndex
            if cur > fairLockMin:
                want = self.SharedGridAllowance(cur, fairLockMin, want, sibling_can(i))
                if want == 0:
                    continue
            want = min(want, budget[i], self.drain_per_tick - pulled)
            if want <= 0 or self.taps[i].BufferedCount < want:
                continue
            got, _ = self.taps[i].GenerateIntoSegments(want)
            if got <= 0:
                continue
            budget[i] -= got
            pulled += got
        return pulled


def run(rate_wire, ui_drain, ticks, hole_every, capacity, slice_len,
        jump_on_empty=True, clamp=0, label=""):
    """rate_wire: samples/tick arriving per channel (can differ per channel)"""
    taps = [DeviceStreamSource("CH1", capacity), DeviceStreamSource("CH2", capacity)]
    d = Drain(taps, slice_len, ui_drain, ui_drain * 2)
    wire_pos = [0, 0]
    t = 0
    worst = 0
    first_bad = None
    for tick in range(ticks):
        for i in range(2):
            # CH2 gets a hole burst occasionally (the saturated wire)
            if hole_every and i == 1 and tick % hole_every == 0 and tick:
                wire_pos[i] += rate_wire      # a dropped burst = a wire hole
            taps[i].OnFrame(wire_pos[i], rate_wire, jump_on_empty)
            wire_pos[i] += rate_wire
        d.tick(clamp_to_min=clamp)
        lead = taps[0].EmitWireIndex - taps[1].EmitWireIndex
        worst = max(worst, abs(lead))
        if first_bad is None and abs(lead) >= slice_len:
            first_bad = tick
        t += 1
    return dict(label=label, worst=worst, first_bad=first_bad,
                final=taps[0].EmitWireIndex - taps[1].EmitWireIndex,
                rearm=[ta.rearmJumps for ta in taps],
                noop=[ta.rearmNoop for ta in taps],
                gaps=[ta.gapCount for ta in taps],
                ovf=[ta.overflowEvents for ta in taps])

print("=" * 78)
print("A. 1 MS/s class: the UI drains faster than the wire fills")
print("=" * 78)
r = run(rate_wire=400, ui_drain=2000, ticks=200, hole_every=0,
        capacity=20000, slice_len=512, label="below saturation, no holes")
print(r)

print()
print("=" * 78)
print("B. 5-6 MS/s class: the wire outruns the UI, plus wire holes")
print("=" * 78)
for label, cap, jump, clamp in [
    ("as-is (jump, no clamp)",     20000, True,  0),
    ("idea 2 only (no jump)",      20000, False, 0),
    ("idea 1+3 only (clamp)",      20000, True,  4096),
    ("all three",                  20000, False, 4096),
]:
    r = run(rate_wire=4000, ui_drain=2000, ticks=400, hole_every=37,
            capacity=cap, slice_len=512, jump_on_empty=jump, clamp=clamp, label=label)
    print(f"{label:28s} worst={r['worst']:>9} final={r['final']:>9} "
          f"1st>=slice@{r['first_bad']} rearm={r['rearm']}")


print()
print("=" * 78)
print("C. DOES THE CLAMP MANUFACTURE SAMPLES?  (the safety question)")
print("=" * 78)
print("A re-anchor sets _emitWire = min. If the channel still HOLDS buffered")
print("samples, the next segment's wireStart = min while the data it holds")
print("begins LATER on the true grid -> the mirror draws it at the wrong x.")
print()
for label, cap, jump, clamp in [
    ("as-is",              20000, True,  0),
    ("clamp, no guard",    20000, True,  4096),
]:
    taps=[DeviceStreamSource("CH1",cap), DeviceStreamSource("CH2",cap)]
    d=Drain(taps,512,2000,4000)
    wp=[0,0]
    served=[]
    for tick in range(400):
        for i in range(2):
            if tick%37==0 and tick and i==1: wp[i]+=4000
            taps[i].OnFrame(wp[i],4000,jump)
            wp[i]+=4000
        before=[t.EmitWireIndex for t in taps]
        d.tick(clamp_to_min=clamp)
        after=[t.EmitWireIndex for t in taps]
        for i in range(2):
            if after[i] < before[i]:
                served.append((tick,i,before[i],after[i]))
    print(f"{label:20s} re-anchor events that moved a cursor BACKWARD: {len(served)}")
    if served[:3]:
        for s in served[:3]:
            print(f"   tick {s[0]} ch{s[1]+1}: {s[2]} -> {s[3]}  (delta {s[3]-s[2]})")
print()
print("A backward cursor while the ring still holds data IS a duplicated span.")
print("So the clamp needs the guard: only re-anchor when BufferedCount()==0.")


print()
print("=" * 78)
print("D. THE GUARD: re-anchor only when the tap holds NO unserved samples")
print("=" * 78)
def tick_guarded(taps, slice_len, ui_drain, clamp, is_full):
    """same as Drain.tick but the clamp requires BufferedCount()==0"""
    budget={i:ui_drain*2 for i in range(len(taps))}
    pulled=0
    def minwire(): return min(t.EmitWireIndex for t in taps)
    def sib(i):
        return any(c!=i and taps[c].BufferedCount>=slice_len for c in range(len(taps)))
    if clamp>0:
        m=minwire()
        for i,t in enumerate(taps):
            if t.EmitWireIndex - m > clamp and t.BufferedCount==0:
                t._emitWire = m          # empty tap: no data to misplace
    fairLockMin=minwire()
    for i in range(len(taps)):
        if pulled>=ui_drain: break
        if budget[i]<slice_len: continue
        want=slice_len
        cur=taps[i].EmitWireIndex
        if cur>fairLockMin:
            want=Drain.SharedGridAllowance(None,cur,fairLockMin,want,sib(i))
            if want==0: continue
        want=min(want,budget[i],ui_drain-pulled)
        if want<=0 or taps[i].BufferedCount<want: continue
        got,_=taps[i].GenerateIntoSegments(want)
        if got<=0: continue
        budget[i]-=got; pulled+=got
    return pulled

for label, clamp, guard in [
    ("as-is",                    0,   False),
    ("clamp, UNGUARDED",         4096, False),
    ("clamp, GUARDED (empty only)", 4096, True),
]:
    taps=[DeviceStreamSource("CH1",20000), DeviceStreamSource("CH2",20000)]
    wp=[0,0]; back=[]; worst=0
    for tick in range(400):
        for i in range(2):
            if tick%37==0 and tick and i==1: wp[i]+=4000
            taps[i].OnFrame(wp[i],4000,True)
            wp[i]+=4000
        before=[t.EmitWireIndex for t in taps]
        if guard:
            tick_guarded(taps,512,2000,clamp,None)
        else:
            Drain(taps,512,2000,4000).tick(clamp_to_min=clamp) if clamp else Drain(taps,512,2000,4000).tick()
        after=[t.EmitWireIndex for t in taps]
        for i in range(2):
            if after[i]<before[i]: back.append((tick,i,before[i],after[i]))
        worst=max(worst,abs(after[0]-after[1]))
    print(f"{label:30s} backward={len(back):>3}  worst_skew={worst:>8}  final={after[0]-after[1]:>8}")
