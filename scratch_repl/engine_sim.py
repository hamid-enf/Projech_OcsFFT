"""Mechanical transcription of PowerLabSimulationEngine.cs for the SW-O
fixture (SyncTestSheet: mp1584 + 47u/0.05 + 220u + 220r + 3k/1k + vm).

Every law here is transcribed from the C# regions read line-by-line in
the R82.7 triage (see DEBUG_R82_LOG.md). Purpose: reproduce the owner's
SW-O collapse (vout 0.169 / vsw -9.0079 / duty 0.07513 / gin 1.25E-06)
with the R82.6 pin-equality SwL lookup, and prove the net-aware lookup
(R82.7) regulates — BEFORE trusting the C# patch.

Netlist topology facts (from the engine source):
- Label nets join through probe buses; EACH label contributes a
  ResistanceOhm(10mm, 10mil, 25C) lead ~= 19.4 mOhm (CopperResistivity
  1.724e-8, thickness 1.378 mil). Pins on one label net are DISTINCT
  vertices — the R82.6 `cand.A == r.Out` test could never match.
- The voltmeter emits nothing (open); it only reads.
- The vsource is an MNA branch row with Rs = Rp+Rn = 4 mOhm.
- Caps: TR companion (DC source -> fMax=0), ESR 0.05 / ESL 1n defaults.
- Commit order per substep: CommitHistory (L first), AdvanceThermal,
  AdvanceComponentThermals (caps), CommitOpamps, CommitReg, CommitOpto.
- Stamp order: _rs ... _regs, _optos, _cs, _ls (no cross-state reads
  inside one stamp pass; only the noise draw, skipped here: 2.36 uA
  sigma -> 3.7 mV at the SW node through g_L — verified negligible).
"""
import numpy as np

K_B = 1.380649e-23
MIL = 25.4e-6
THK = 1.378


def lead_r(T=25.0):
    a = 10.0 * THK * MIL * MIL
    rho = 1.724e-8 * (1.0 + 0.00393 * (T - 20.0))
    return rho * 0.01 / a


LEAD = lead_r()
print(f"label lead R = {LEAD*1e3:.2f} mOhm")


class Sheet:
    def __init__(self):
        self.vkey = {}          # cell -> vertex id
        self.vname = {}
        self.n = 0
        self.labels = []        # (text, cell)

    def vertex(self, cell, name):
        if cell not in self.vkey:
            self.vkey[cell] = self.n
            self.vname[self.n] = name
            self.n += 1
        return self.vkey[cell]

    def label(self, text, cell):
        self.labels.append((text, cell))
        return self.vertex(cell, f"label:{text}@{cell}")


sh = Sheet()
# -- component pin vertices (cells from the part offsets) --
vp = sh.vertex((0, -3), "v1.p")          # vsource +   (label INP)
vn = sh.vertex((0, 3), "v1.n")           # vsource -   (label GND)
cinA = sh.vertex((9, -5), "cin.top")     # cap-pol (9,-2) rot90
cinB = sh.vertex((9, 1), "cin.bot")
rIn = sh.vertex((15, -16), "u.in")
rAdj = sh.vertex((15, -14), "u.fb")
rGnd = sh.vertex((15, -12), "u.gnd")
rOut = sh.vertex((21, -14), "u.sw")
lA = sh.vertex((24, -14), "l1.left")
lB = sh.vertex((30, -14), "l1.right")
coA = sh.vertex((33, -14), "cout.left")
coB = sh.vertex((39, -14), "cout.right")
rlA = sh.vertex((42, -14), "rl.left")
rlB = sh.vertex((48, -14), "rl.right")
rtA = sh.vertex((48, -20), "rt.left")
rtB = sh.vertex((54, -20), "rt.right")
rbA = sh.vertex((48, -8), "rb.left")
rbB = sh.vertex((54, -8), "rb.right")
gndV = sh.vertex((0, 14), "gnd.sym")     # the ground symbol -> datum

# -- labels (SyncTestSheet, verbatim order) --
for t, c in [("INP", (0, -3)), ("GND", (0, 3)), ("INP", (9, -5)),
             ("GND", (9, 1)), ("INP", (15, -16)), ("FB", (15, -14)),
             ("GND", (15, -12)), ("SW", (21, -14)), ("SW", (24, -14)),
             ("OUT", (30, -14)), ("OUT", (33, -14)), ("GND", (39, -14)),
             ("OUT", (42, -14)), ("GND", (48, -14)), ("OUT", (48, -20)),
             ("FB", (54, -20)), ("FB", (48, -8)), ("GND", (54, -8)),
             ("GND", (0, 14))]:
    sh.label(t, c)

# -- probe buses (engine section 3b) --
groups = {}
for t, c in sh.labels:
    groups.setdefault(t, set()).add(sh.vkey[c])
nets = {}   # vertex -> bus id
bus_of = {}
for t, members in groups.items():
    if len(members) < 2:
        continue
    bus = sh.vertex(("bus", t), f"bus:{t}")
    bus_of[t] = bus
    for m in members:
        nets[m] = bus
    nets[bus] = bus
print("probe buses:", {t: len(m) for t, m in groups.items()})


# -- elements --
class R:
    def __init__(self, a, b, ohm, tag=""):
        self.a, self.b, self.ohm, self.tag = a, b, ohm, tag

    def stamp(self, G, b, x, h):
        g = 1.0 / self.ohm
        G[self.a, self.a] += g; G[self.b, self.b] += g
        G[self.a, self.b] -= g; G[self.b, self.a] -= g


class Cap:  # TR companion (fMax=0 for a DC source), ESR/ESL defaults
    def __init__(self, a, b, C, esr=0.05, esl=1e-9):
        self.a, self.b, self.C, self.esr, self.esl = a, b, C, esr, esl
        self.Vprev = 0.0; self.Iprev = 0.0

    def stamp(self, G, b, x, h):
        lh = self.esl / h
        g = 1.0 / (self.esr + lh + h / (2.0 * self.C))
        hist = self.Vprev + (h / (2.0 * self.C)) * self.Iprev - lh * self.Iprev
        inject = g * hist
        G[self.a, self.a] += g; G[self.b, self.b] += g
        G[self.a, self.b] -= g; G[self.b, self.a] -= g
        b[self.a] += inject; b[self.b] -= inject

    def commit(self, x, h):
        vab = x[self.a] - x[self.b]
        lh = self.esl / h
        g = 1.0 / (self.esr + lh + h / (2.0 * self.C))
        hist = self.Vprev + (h / (2.0 * self.C)) * self.Iprev - lh * self.Iprev
        cur = g * (vab - hist)
        self.Vprev += (h / (2.0 * self.C)) * (cur + self.Iprev)
        self.Iprev = cur


class Coil:
    def __init__(self, a, b, L, dcr):
        self.a, self.b, self.L, self.dcr = a, b, L, dcr
        self.Iprev = 0.0

    def stamp(self, G, b, x, h):
        g = 1.0 / (self.dcr + self.L / h)
        k = 1.0 - g * self.dcr
        G[self.a, self.a] += g; G[self.b, self.b] += g
        G[self.a, self.b] -= g; G[self.b, self.a] -= g
        b[self.a] -= k * self.Iprev
        b[self.b] += k * self.Iprev

    def commit(self, x, h):
        g = 1.0 / (self.dcr + self.L / h)
        k = 1.0 - g * self.dcr
        self.Iprev = g * (x[self.a] - x[self.b]) + k * self.Iprev


class Vsrc:
    def __init__(self, a, b, e, rs=0.004):
        self.a, self.b, self.e, self.rs = a, b, e, rs

    def stamp(self, G, b, x, h, row):
        # branch current i > 0 = the source delivers into node a
        G[self.a, row] += 1.0; G[row, self.a] += 1.0
        G[self.b, row] -= 1.0; G[row, self.b] -= 1.0
        G[row, row] -= self.rs
        b[row] += self.e


rs_res = [R(vp, bus_of["INP"], LEAD, "lead:vp"),
          R(cinA, bus_of["INP"], LEAD, "lead:cin"),
          R(rIn, bus_of["INP"], LEAD, "lead:u.in"),
          R(vn, bus_of["GND"], LEAD, "lead:vn"),
          R(cinB, bus_of["GND"], LEAD, "lead:cinB"),
          R(rGnd, bus_of["GND"], LEAD, "lead:u.gnd"),
          R(coB, bus_of["GND"], LEAD, "lead:coutB"),
          R(rlB, bus_of["GND"], LEAD, "lead:rlB"),
          R(rbB, bus_of["GND"], LEAD, "lead:rbB"),
          R(gndV, bus_of["GND"], LEAD, "lead:gnd"),
          R(rOut, bus_of["SW"], LEAD, "lead:u.sw"),
          R(lA, bus_of["SW"], LEAD, "lead:l1A"),
          R(lB, bus_of["OUT"], LEAD, "lead:l1B"),
          R(coA, bus_of["OUT"], LEAD, "lead:coutA"),
          R(rlA, bus_of["OUT"], LEAD, "lead:rlA"),
          R(rtA, bus_of["OUT"], LEAD, "lead:rtA"),
          R(rtB, bus_of["FB"], LEAD, "lead:rtB"),
          R(rbA, bus_of["FB"], LEAD, "lead:rbA"),
          R(rAdj, bus_of["FB"], LEAD, "lead:u.fb"),
          R(rlA, rlB, 220.0, "rl"),
          R(rtA, rtB, 3000.0, "rt"),
          R(rbA, rbB, 1000.0, "rb")]
cin = Cap(cinA, cinB, 470e-6)
cout = Cap(coA, coB, 220e-6)
coil = Coil(lA, lB, 47e-6, 0.05)
src = Vsrc(vp, vn, 12.0)


class MP1584:  # transcribed StampSwReg/CommitSwReg (current engine text)
    def __init__(self, In, Adj, Out, Gnd):
        self.In, self.Adj, self.Out, self.Gnd = In, Adj, Out, Gnd
        self.Duty = 0.0; self.Integ = 0.0; self.FreqScale = 1.0
        self.IswPeak = 0.0; self.IswAvg = 0.0; self.IswLast = 0.0
        self.SwOn = False; self.SwInit = False; self.SoftT = 0.0
        self.UvloOn = False; self.BurstOn = True; self.FaultT = 0.0
        self.HiccupT = 0.0; self.Phase = 0.0
        self.CycTrip = False; self.TripN = 0; self.CycN = 0
        self.TripFrac = 0.0
        self.LsI = 0.0; self.LsStamped = False; self.HsStamped = False
        self.SwL = None; self.SwLChecked = False; self.SwLSign = 0
        self.StampGin = 0.0; self.Tripped = False
        # part row (SchematicSheet "mp1584")
        self.vsat = 0.35; self.vsatls = 0.18; self.ilim = 3.8
        self.vfb = 0.8; self.fsw = 1.4e6; self.iq = 2e-3; self.iqop = 4e-3
        self.kiMult = 8.0; self.uvlo = 2.7; self.uvloHys = 0.33
        self.softms = 2.0; self.burstDuty = 0.02; self.vout = 3.2

    def vsatmodel(self):
        vs = self.vsat
        return 0.56 * vs, max(0.44 * vs / 3.0, 1e-4)

    def net_of(self, v):
        return nets.get(v, 0)

    def resolve_swL(self, net_aware):
        if self.SwL is not None or self.SwLChecked:
            return
        self.SwLChecked = True
        netO = self.net_of(self.Out) if net_aware else 0
        # the coil is the only ElL on this sheet
        if (lA == self.Out or lB == self.Out
                or (netO != 0 and (self.net_of(lA) == netO
                                   or self.net_of(lB) == netO))):
            self.SwL = coil

    def stamp(self, G, b, x, h, net_aware):
        vin = x[self.In] if x is not None else 0.0
        vsw = x[self.Out] if x is not None else 0.0
        vgnd = x[self.Gnd] if x is not None else 0.0
        vinG = vin - vgnd
        sdOff = False
        vSat0, rSlope = self.vsatmodel()
        self.resolve_swL(net_aware)
        if (not self.SwOn) or self.Tripped or sdOff or self.HiccupT > 0.0:
            self.LsStamped = False
            self.HsStamped = False
            ilFree = (self.SwL.Iprev * self.SwLSign > 0.0
                      if self.SwL is not None and self.SwLSign != 0
                      else self.LsI > 0.0)
            if (not self.Tripped) and self.HiccupT <= 0.0 and ilFree:
                vLs = self.vsatls
                rLs = max(0.9 * vLs / 3.0, 1e-4)
                v0Ls = 0.1 * vLs
                gls = 1.0 / rLs
                self.LsStamped = True
                G[self.Out, self.Out] += gls
                G[self.Gnd, self.Gnd] += gls
                G[self.Out, self.Gnd] -= gls
                G[self.Gnd, self.Out] -= gls
                b[self.Out] += gls * v0Ls
                self.StampGin = 0.0
            else:
                # off-open: IN leakage 1.25 uS
                g = 1.25e-6
                G[self.In, self.In] += g; G[self.Out, self.Out] += g
                G[self.In, self.Out] -= g; G[self.Out, self.In] -= g
                self.StampGin = 1.25e-6
        else:
            g = 1.0 / rSlope
            self.HsStamped = True
            self.LsStamped = False
            self.LsI = 1.0   # arm the freewheel
            G[self.In, self.In] += g; G[self.Out, self.Out] += g
            G[self.In, self.Out] -= g; G[self.Out, self.In] -= g
            b[self.Out] -= g * vSat0
            self.StampGin = g
        iq = self.iq
        if (not self.BurstOn) and self.burstDuty > 0.0:
            iq *= 0.3
        if iq > 0.0:
            gq = iq / max(abs(vinG), 0.5)
            G[self.In, self.In] += gq; G[self.Gnd, self.Gnd] += gq
            G[self.In, self.Gnd] -= gq; G[self.Gnd, self.In] -= gq
        g8 = 1e-8
        G[self.Adj, self.Adj] += g8; G[self.Gnd, self.Gnd] += g8
        G[self.Adj, self.Gnd] -= g8; G[self.Gnd, self.Adj] -= g8

class MP1584Fixed(MP1584):
    def commit(self, x, h):
        vin = x[self.In]; vsw = x[self.Out]; vgnd = x[self.Gnd]
        vinG = vin - vgnd
        vfb = x[self.Adj]
        vSat0, rSlope = self.vsatmodel()
        isw = 0.0
        if self.SwOn and not self.Tripped:
            isw = ((vin - vSat0) - vsw) / rSlope
            if isw < 0.0:
                isw = 0.0
        self.IswLast = isw
        if isw > self.IswPeak:
            self.IswPeak = isw
        # R82.3/82.5: the solved LS branch readback; the arm survives HS.
        gls = 1.0 / max(0.9 * self.vsatls / 3.0, 1e-4)
        if self.LsStamped:
            if self.SwL is not None and self.SwLSign != 0:
                # true-iL latch: opens at the coil's real zero crossing
                self.LsI = self.SwL.Iprev * self.SwLSign
            else:
                # leak-shifted ZCD (pre-fix engine state): the LS branch
                # carries iL + i_leak (IN->SW leak inflow); the controller's
                # readback subtracts the leak share on BOTH ends, so the
                # latch opens while the coil still carries ~+i_leak.
                iBr = gls * (vsw - 0.1 * self.vsatls)
                iLeak = 1.25e-6 * max(vinG - vsw, 0.0)
                self.LsI = iBr - 2.0 * iLeak
        elif self.HsStamped:
            pass  # keep the arm (1.0)
        else:
            self.LsI = 0.0
        # R82.6: learn the freewheel direction from the first HS pulse
        if self.HsStamped and self.SwL is not None and self.SwLSign == 0 \
                and self.SwL.Iprev != 0.0:
            self.SwLSign = 1 if self.SwL.Iprev > 0.0 else -1
        fsw0 = self.fsw
        fsEff = min(max(self.FreqScale, 0.05), 1.0)
        alpha = min(h * fsw0 * fsEff * 0.25, 1.0)
        self.IswAvg += (isw - self.IswAvg) * alpha
        iqOp = self.iqop
        self.IinLast = self.IswAvg + iqOp
        ilim = self.ilim
        if isw > ilim:
            self.CycTrip = True
            self.TripN += 1
        self.CycN += 1
        adjSw = True
        satOverload = self.Duty >= 0.98 and self.TripFrac > 0.001
        if (self.CycTrip and self.IswPeak > ilim) or satOverload:
            tFold = 1.0 - 1.2 * self.TripFrac
            if satOverload:
                tFold = 0.07
            tFold = max(tFold, 0.07)
            if tFold < self.FreqScale:
                pull = min(h * fsw0 * fsEff * 2.0, 1.0)
                self.FreqScale += (tFold - self.FreqScale) * pull
        else:
            rec = min(h * fsw0 * fsEff * 0.5, 1.0)
            if self.TripFrac > 0.1:
                pass
            elif self.FreqScale < 1.0:
                self.FreqScale += (1.0 - self.FreqScale) * rec
            if self.FreqScale > 1.0:
                self.FreqScale = 1.0
        vfbEff = vfb  # adjSw
        uvloB = self.uvlo
        if vinG >= uvloB:
            self.UvloOn = True
        elif vinG < uvloB - self.uvloHys:
            self.UvloOn = False
        faultNow = self.FreqScale <= 0.08 or \
            (self.Duty >= 0.98 and vfbEff < 0.5 * self.vfb)
        if self.HiccupT > 0.0:
            self.HiccupT = max(0.0, self.HiccupT - h)
        if 16.0 > 0.0 and faultNow and self.UvloOn and not self.Tripped:
            self.FaultT += h
            if self.FaultT > 0.010 and self.HiccupT <= 0.0:
                self.HiccupT = 16.0 * 1e-3
                self.FaultT = 0.0
                self.SoftT = 0.0
                self.SwInit = False
        else:
            self.FaultT = max(0.0, self.FaultT - h * 0.5)
        alive = self.UvloOn and not self.Tripped and not self.HiccupT > 0.0
        softF = 1.0
        if self.softms > 0.0:
            if alive:
                self.SoftT += h
            else:
                self.SoftT = 0.0
            softF = min(max(self.SoftT / (self.softms * 1e-3), 0.0), 1.0)
        err = self.vfb * softF - vfbEff
        if not self.SwInit:
            ff = 4.0 * max(vfb, 0.0) / max(vinG, 0.5)
            ff *= softF
            self.Integ = 0.0 if ff < 0.0 else min(ff, 0.95)
            self.SwInit = True
        if alive:
            ki = 1600.0 * self.kiMult / max(vinG, 2.0)
            self.Integ += ki * err * h
            self.Integ = min(max(self.Integ, 0.0), 1.05)
        duty = self.Integ + 0.05 * err
        duty = min(max(duty, 0.0), 1.0)
        if self.burstDuty > 0.0 and alive:
            lightLoad = self.IswAvg < self.burstDuty * ilim
            if not lightLoad:
                self.BurstOn = True
            elif self.BurstOn and vfbEff >= self.vfb * 1.002:
                self.BurstOn = False
            elif (not self.BurstOn) and vfbEff <= self.vfb * 0.99:
                self.BurstOn = True
                ffB = 4.0 * max(vfb, 0.0) / max(vinG, 0.5)
                self.Integ = 0.0 if ffB < 0 else min(ffB, 0.95)
                duty = min(max(self.Integ + 0.05 * err, 0.0), 1.0)
            if not self.BurstOn:
                duty = 0.0
        self.Duty = duty
        fEff = fsw0 * fsEff
        self.Phase += h * fEff
        if self.Phase >= 1.0:
            self.Phase -= np.floor(self.Phase)
            self.TripFrac = self.TripN / max(self.CycN, 1)
            self.TripN = 0; self.CycN = 0
            self.CycTrip = False
            self.IswPeak = 0.0
        self.SwOn = alive and not self.CycTrip and self.Phase < duty


u = MP1584Fixed(rIn, rAdj, rOut, rGnd)

# -- solver --
datum = gndV
nodes = [v for v in range(sh.n) if v != datum]
idx = {v: i for i, v in enumerate(nodes)}
NB = len(nodes)


def solve_step(h, net_aware):
    N = NB + 1
    G = np.zeros((N, N)); b = np.zeros(N)
    for r in rs_res:
        ra = idx[r.a] if r.a != datum else None
        rb = idx[r.b] if r.b != datum else None
        g = 1.0 / r.ohm
        if ra is not None:
            G[ra, ra] += g; b[ra] += 0
        if rb is not None:
            G[rb, rb] += g
        if ra is not None and rb is not None:
            G[ra, rb] -= g; G[rb, ra] -= g
        elif ra is not None:
            G[ra, N - 1] -= g; G[N - 1, ra] -= g; G[N - 1, N - 1] += g
        elif rb is not None:
            G[rb, N - 1] -= g; G[N - 1, rb] -= g; G[N - 1, N - 1] += g
    for c in (cin, cout):
        ca = idx[c.a]; cb = idx[c.b]
        lh = c.esl / h
        g = 1.0 / (c.esr + lh + h / (2.0 * c.C))
        hist = c.Vprev + (h / (2.0 * c.C)) * c.Iprev - lh * c.Iprev
        inject = g * hist
        G[ca, ca] += g; G[cb, cb] += g
        G[ca, cb] -= g; G[cb, ca] -= g
        b[ca] += inject; b[cb] -= inject
    la, lb = idx[coil.a], idx[coil.b]
    g = 1.0 / (coil.dcr + coil.L / h)
    k = 1.0 - g * coil.dcr
    G[la, la] += g; G[lb, lb] += g
    G[la, lb] -= g; G[lb, la] -= g
    b[la] -= k * coil.Iprev
    b[lb] += k * coil.Iprev
def solve_step2(h, net_aware, xprev=None):
    N = sh.n + 1  # + the source branch row
    G = np.zeros((N, N)); b = np.zeros(N)
    dn = datum
    for r in rs_res:
        g = 1.0 / r.ohm
        a_, b_ = r.a, r.b
        G[a_, a_] += g; G[b_, b_] += g
        G[a_, b_] -= g; G[b_, a_] -= g
    for c in (cin, cout):
        lh = c.esl / h
        g = 1.0 / (c.esr + lh + h / (2.0 * c.C))
        hist = c.Vprev + (h / (2.0 * c.C)) * c.Iprev - lh * c.Iprev
        inject = g * hist
        G[c.a, c.a] += g; G[c.b, c.b] += g
        G[c.a, c.b] -= g; G[c.b, c.a] -= g
        b[c.a] += inject; b[c.b] -= inject
    g = 1.0 / (coil.dcr + coil.L / h)
    k = 1.0 - g * coil.dcr
    G[coil.a, coil.a] += g; G[coil.b, coil.b] += g
    G[coil.a, coil.b] -= g; G[coil.b, coil.a] -= g
    b[coil.a] -= k * coil.Iprev
    b[coil.b] += k * coil.Iprev
    # the reg (stamps via absolute vertex ids; datum row handled below)
    u.stamp(G, b, xprev, h, net_aware)
    # the source branch. i = current entering the branch at b, exiting
    # into node a (delivers e). KCL at a: passive_out - i = 0;
    # KVL through the branch: va - vb + rs*i = e.
    row = sh.n
    G[src.a, row] -= 1.0; G[src.b, row] += 1.0
    G[row, src.a] += 1.0; G[row, src.b] -= 1.0
    G[row, row] += src.rs
    b[row] += src.e
    # datum row: pin the gnd-symbol vertex at 0
    G[dn, :] = 0.0; G[dn, dn] = 1.0; b[dn] = 0.0
    x = np.linalg.solve(G, b)
    return x


def run(net_aware, steps=200, dt=1e-4, verbose=False):
    global u
    u = MP1584Fixed(rIn, rAdj, rOut, rGnd)
    x = np.zeros(sh.n)
    hmax = 1.0 / (24 * 1.4e6)
    saw_burst = False
    minvsw = 1e9
    last = {}
    for st in range(steps):
        sub = int(np.ceil(dt / hmax))
        h = dt / sub
        for _ in range(sub):
            x = solve_step2(h, net_aware, x)
            # commit order: L first (CommitHistory), caps, then the reg
            coil.commit(x, h)
            cin.commit(x, h)
            cout.commit(x, h)
            u.commit(x, h)
            vsw = x[rOut] - x[rGnd]
            minvsw = min(minvsw, vsw)
        if not u.BurstOn:
            saw_burst = True
        last = dict(k=st, vout=x[rlA] - x[rlB], vsw=vsw,
                    duty=u.Duty, isw=u.IswLast, iavg=u.IswAvg,
                    fs=u.FreqScale, burst=u.BurstOn, hic=u.HiccupT,
                    gin=u.StampGin, il=u.SwL.Iprev if u.SwL else None,
                    sign=u.SwLSign, trip=u.CycTrip)
        if verbose and st % 20 == 0:
            print({k2: (round(v2, 4) if isinstance(v2, float) else v2)
                   for k2, v2 in last.items()})
    last["sawBurst"] = saw_burst
    last["minvsw"] = round(minvsw, 3)
    last["swL"] = u.SwL is not None
    return last


if __name__ == "__main__":
    print("=== (a) R82.6 pin-equality lookup (owner state) ===")
    ra = run(net_aware=False, verbose=True)
    print({k: (round(v, 4) if isinstance(v, float) else v)
           for k, v in ra.items()})
    print("=== (b) R82.7 net-aware lookup (the fix) ===")
    rb = run(net_aware=True, verbose=True)
    print({k: (round(v, 4) if isinstance(v, float) else v)
           for k, v in rb.items()})
