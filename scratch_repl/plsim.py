"""Numpy replica of the PowerLab engine laws (RG/SW/DIA failure triage).
Conventions ported verbatim from PowerLabSimulationEngine.cs:
  Row form: G.V = b, b[i] = current injected INTO node i.
  StampG(a,b,g): g diag at a,b; -g off-diag.
  Norton a->b: I_ab = g*(Va-Vb) + J  -> StampG(a,b,g); inj(a,J); inj(b,-J)
  Thevenin hold x toward vtgt via g to ref: inj(x, g*(vtgt-Vref_prev)).
  Engine stamps use PREVIOUS-solve values (companion discipline).
"""
import numpy as np

GMIN = 1e-11
VT = 0.02585  # 300K approx (engine uses temp-dependent; 25C ~ 25.85mV)


class Sim:
    def __init__(self):
        self.n = 1           # node 0 = datum
        self.key2node = {}
        self.devices = []    # each: dict with 'stamp'(fn a,b,x,h)->None, 'commit'(fn x,h)->None
        self.G = None
        self.b = None
        self.x = np.zeros(1)
        self.t = 0.0
        self.h = 1e-6
        # Engine march discipline (PowerLabSimulationEngine.cs ~3844):
        # sheets containing junction-class devices (_qs/_ds/_ms/_gs/_ts/
        # _xs/_ops) re-stamp from the fresh solve up to 14 passes with
        # delta<1e-7; plain R/C/L/reg sheets are SINGLE-SHOT (one solve
        # per sub-step, stamps linearize from the previous solve).
        self.march = False
        self.march_iters = 14
        self.march_thresh = 1e-7

    def node(self, key):
        if key not in self.key2node:
            self.key2node[key] = self.n
            self.n += 1
            self.x = np.append(self.x, 0.0)
        return self.key2node[key]

    def V(self, key):
        return self.x[self.key2node[key]] if key in self.key2node else 0.0

    def add(self, dev):
        if isinstance(dev, list):
            self.devices.extend(dev)
        else:
            self.devices.append(dev)

    # ---- stamps ----
    def stamp_g(self, G, i, j, g):
        G[i, i] += g; G[j, j] += g
        G[i, j] -= g; G[j, i] -= g

    def assemble(self, x):
        N = self.n
        G = np.zeros((N, N)); b = np.zeros(N)
        for i in range(1, N):
            G[i, i] += GMIN
        for d in self.devices:
            st = d['stamp'] if isinstance(d, dict) else d.stamp
            st(self, G, b, x, self.h)
        return G, b

    def substep(self, h):
        self.h = h
        x = self.x.copy()
        passes = self.march_iters if self.march else 1
        for it in range(passes):
            G, b = self.assemble(x)
            # datum row: node 0 held at 0 (engine stamps identity on datum)
            G[0, :] = 0.0; G[0, 0] = 1.0; b[0] = 0.0
            try:
                xn = np.linalg.solve(G, b)
            except np.linalg.LinAlgError:
                xn = np.linalg.lstsq(G, b, rcond=None)[0]
            if not np.all(np.isfinite(xn)):
                xn = np.nan_to_num(xn, nan=0.0, posinf=0.0, neginf=0.0)
            delta = np.max(np.abs(xn - x)) if x.size else 0.0
            x = xn
            if self.march and delta < self.march_thresh:
                break
        self.x = x
        for d in self.devices:
            cm = d.get('commit') if isinstance(d, dict) else getattr(d, 'commit', None)
            if cm is not None:
                cm(self, x, h)
        self.t += h

    def step(self, dt, substeps=None):
        if substeps is None:
            substeps = max(1, int(np.ceil(dt / self.hmax)))
        h = dt / substeps
        for _ in range(substeps):
            self.substep(h)


# ---------------- devices ----------------

def resistor(sim, a, b, ohm):
    g = 1.0 / ohm if ohm > 0 else 1e12
    i, j = sim.node(a), sim.node(b)
    return {'stamp': lambda s, G, bb, x, h: s.stamp_g(G, i, j, g)}


def cap(sim, a, b, C, v0=0.0):
    i, j = sim.node(a), sim.node(b)
    st = {'vprev': v0}
    def stamp(s, G, bb, x, h):
        if C <= 0 or h <= 0: return
        g = C / h
        s.stamp_g(G, i, j, g)
        inj = g * st['vprev']
        bb[i] += inj; bb[j] -= inj
    def commit(s, x, h):
        st['vprev'] = x[i] - x[j]
    return {'stamp': stamp, 'commit': commit}


def inductor(sim, a, b, L, dcr=0.0, i0=0.0):
    i, j = sim.node(a), sim.node(b)
    st = {'iprev': i0}
    def stamp(s, G, bb, x, h):
        if L <= 0 or h <= 0: return
        # BE with series DCR: I = (h*v + L*Iprev)/(L + h*dcr)
        g = h / (L + h * dcr)
        k = L / (L + h * dcr)
        s.stamp_g(G, i, j, g)
        J = k * st['iprev']
        bb[i] -= J; bb[j] += J
    def commit(s, x, h):
        dcr2 = dcr
        v = x[i] - x[j]
        st['iprev'] = (h * v + L * st['iprev']) / (L + h * dcr2)
    return {'stamp': stamp, 'commit': commit, 'state': st}


def diode(sim, a, k, Is=1e-12, n=1.0, rs=0.0, cj0=0.0, vj0=0.75, mexp=0.33,
          bv=0.0, rdyn=5.0, leak_a=0.0, vrrm=0.0):
    """Engine StampDiode replica (PowerLabSimulationEngine.cs ~6989).
    Pure Shockley tangent companion at vlin = min(vd, ln(1e6/Is)*nv),
    generation leak folded in before the intercept, breakdown as a
    piecewise-linear clamp, Cj as a BE capacitor. Series bulk rs becomes
    an INTERNAL node behind the junction (engine netlist: comp.Id + ".d")
    — never an in-stamp Newton, whose Gauss-Seidel map diverges once
    g*rs > 1 (the old replica's poisoning bug)."""
    ia0, ik0 = sim.node(a), sim.node(k)
    nv = n * VT
    if rs > 1e-6:
        ij = sim.node(k + '.d')
        ka, kk = ia0, ij
        gr = 1.0 / rs
        def rstamp(s, G, bb, x, h):
            s.stamp_g(G, ij, ik0, gr)
    else:
        ka, kk = ia0, ik0
        rstamp = None
    gleak = leak_a / vrrm if (leak_a > 0.0 and vrrm > 1e-9) else 0.0
    st = {'vprev': 0.0}
    def stamp(s, G, bb, x, h):
        vd = x[ka] - x[kk]
        xcap = max(40.0, min(np.log(1e6 / Is), 90.0))
        vcap = xcap * nv
        gj = 0.0
        ichist = 0.0
        if cj0 > 0.0 and h > 0.0:
            vmag = -vd if vd < 0.0 else 0.0
            cj = cj0 / (1.0 + vmag / vj0) ** mexp
            gj = cj / h
            ichist = gj * st['vprev']
        if bv <= 0.0 or vd >= -bv:
            vlin = vd if vd <= vcap else vcap
            e = np.exp(vlin / nv)
            i = Is * (e - 1.0)
            g = Is * e / nv
            if gleak > 0.0:
                g += gleak
                i += gleak * vlin
            ieq = i - g * vlin
        else:
            vlin = vd
            i = -Is + (vd + bv) / rdyn
            g = 1.0 / rdyn
            ieq = i - g * vlin
        s.stamp_g(G, ka, kk, g + gj)
        bb[ka] += -ieq + ichist
        bb[kk] += ieq - ichist
    def commit(s, x, h):
        st['vprev'] = x[ka] - x[kk]
    devs = [{'stamp': stamp, 'commit': commit}]
    if rstamp is not None:
        devs.append({'stamp': rstamp})
    return devs[0] if len(devs) == 1 else devs


def vsource_dc(sim, a, b, val, rs=0.0):
    ia, ib = sim.node(a), sim.node(b)
    g = 1e9 if rs == 0 else 1.0 / rs
    return {'stamp': lambda s, G, bb, x, h: (
        s.stamp_g(G, ia, ib, g), bb.__setitem__(ia, bb[ia] + g * val),
        bb.__setitem__(ib, bb[ib] - g * val))}


def vsource_sine(sim, a, b, offset, amp, freq):
    ia, ib = sim.node(a), sim.node(b)
    g = 1e9
    st = {'v': offset}
    def stamp(s, G, bb, x, h):
        st['v'] = offset + amp * np.sin(2 * np.pi * freq * s.t)
        s.stamp_g(G, ia, ib, g)
        bb[ia] += g * st['v']; bb[ib] -= g * st['v']
    return {'stamp': stamp}


# ---- switching buck regulator (class 2) ----
class SwReg:
    def __init__(self, sim, vin_n, fb_n, sw_n, gnd_n, p):
        self.In, self.Adj, self.Out, self.Gnd = (sim.node(vin_n), sim.node(fb_n),
                                                 sim.node(sw_n), sim.node(gnd_n))
        self.p = p   # dict of row params
        self.Duty = 0.0; self.Integ = 0.0; self.FreqScale = 1.0
        self.IswPeak = 0.0; self.IswAvg = 0.0; self.IswLast = 0.0
        self.SwOn = False; self.SwInit = False; self.SoftT = 0.0
        self.UvloOn = False; self.BurstOn = True; self.FaultT = 0.0
        self.LsI = 0.0            # solved LS freewheel current (into SW)
        self._hs_stamped = False; self._ls_stamped = False
        # R82.6: the ZCD latch keys on the SW-Net INDUCTOR's own
        # committed current (exact series current). Keying on the LS
        # branch current (LsI) carries the IN-leakage shift
        # (LsI = iL - I_leak ~ 15-26 uA) and opens the latch ~26 uA
        # BEFORE the true zero — the positive residual then dives the
        # SW node through the same leakage at -(iL/gLeak) = -9 V,
        # decaying over ~20 substeps (the owner's snapshot).
        self._swL = p.get('swL_state', None)
        self.HiccupT = 0.0; self.Phase = 0.0; self.CycTrip = False
        self.Tripped = False; self.Tj = 25.0
        self.IinLast = 0.0; self.IoutLast = 0.0; self.PLast = 0.0
        self.State = 0.0; self.Burned = False
        self.g_stamp = 0.0; self.hist = 0.0; self.gin = 0.0
        self._tripN = 0; self._cycN = 0; self.TripFrac = 0.0

    def vsat(self):
        p = self.p
        vs = p['vsat'] if p['vsat'] > 0 else 1.16
        if p.get('tclass') == 3:
            v0 = 0.1 * vs; rs = 0.9 * vs / 3.0
        else:
            v0 = 0.56 * vs; rs = 0.44 * vs / 3.0
        return v0, max(rs, 1e-4)

    def stamp(self, s, G, bb, x, h):
        if self.Burned:
            self.g_stamp = self.hist = self.gin = 0.0
            return
        p = self.p
        vin = x[self.In]; vsw = x[self.Out]; vgnd = x[self.Gnd]
        vinG = vin - vgnd
        v0, rs = self.vsat()
        g = 1.0 / rs
        on = self.SwOn and not self.Tripped and self.HiccupT <= 0.0
        if on:
            self.g_stamp = g; self.hist = g * (vin - v0); self.gin = g
            self._ls_stamped = False
            self._hs_stamped = True
            self.LsI = 1.0        # arm the freewheel for the off-slot
            s.stamp_g(G, self.In, self.Out, g)
            bb[self.Out] += -g * v0
        else:
            # SW-O FIX R82.3: the LS FET diode-emulates. The bidirectional
            # Norton sinks the output once the freewheel current reverses
            # (vout sagged to 0.65 V), while fully removing it lets the
            # floating SW node dive and crash the rail through the
            # inductor (vout sagged to 2.77 V). The honest law: conduct
            # ONLY while the solved LS current flows INTO the SW node
            # (freewheel direction); at iL = 0 the FET opens and the
            # output holds — exactly the silicon's diode emulation.
            self._ls_stamped = False
            self._hs_stamped = False
            if p.get('sync') and not self.Tripped and self.HiccupT <= 0.0:
                vLs = p.get('vsatls', 0.18)
                rLs = max(0.9 * vLs / 3.0, 1e-4)
                gls = 1.0 / rLs
                il_ok = (self._swL['iprev'] > 0.0 if self._swL is not None
                         else self.LsI > 0.0)
                if (not p.get('swo_fix', False)) or il_ok:
                    self._ls_stamped = True
                    self.g_stamp = gls; self.hist = gls * (0.1 * vLs)
                    self.gin = 0.0
                    s.stamp_g(G, self.Out, self.Gnd, gls)
                    bb[self.Out] += gls * 0.1 * vLs
                else:
                    # R82.6: latched open (pure). The true-iL latch
                    # opens exactly at the magnetizing zero — the BE L
                    # flip lands the residual NEGATIVE (the L then
                    # injects into SW), so the node floats to ~vOUT
                    # through the L companion (DCM) and no dive occurs.
                    # (An exp-diode companion here is fragile in
                    # single-shot: its reverse linearization is ~1 nS,
                    # so the first dive sub-step runs wild.)
                    self.g_stamp = self.hist = 0.0; self.gin = 1.25e-6
                    s.stamp_g(G, self.In, self.Out, 1.25e-6)
            else:
                self.g_stamp = self.hist = 0.0; self.gin = 1.25e-6
                s.stamp_g(G, self.In, self.Out, 1.25e-6)
        iq = p['iq']
        if not self.BurstOn and p.get('burstDuty', 0) > 0: iq *= 0.3
        if iq > 0:
            gq = iq / max(abs(vinG), 0.5)
            s.stamp_g(G, self.In, self.Gnd, gq)
        s.stamp_g(G, self.Adj, self.Gnd, 1e-8)

    def commit(self, s, x, h):
        p = self.p
        vin = x[self.In]; vsw = x[self.Out]; vgnd = x[self.Gnd]
        vinG = vin - vgnd
        vfb = x[self.Adj]
        v0, rs = self.vsat()
        isw = 0.0
        if self.SwOn and not self.Tripped:
            isw = max(((vin - v0) - vsw) / rs, 0.0)
        self.IswLast = isw
        if isw > self.IswPeak: self.IswPeak = isw
        fsw0 = p['fsw']
        fsEff = min(max(self.FreqScale, 0.05), 1.0)
        alpha = min(h * fsw0 * fsEff * 0.25, 1.0)
        self.IswAvg += (isw - self.IswAvg) * alpha
        iqOp = p.get('iqop', 0.0175)
        self.IinLast = self.IswAvg + iqOp
        self.IoutLast = self.IswAvg
        # R82.5: the arm written by the HS stamp must SURVIVE the HS
        # commit — wiping it (the R82.4 bug) meant the LS never gated
        # in after a pulse, the freewheel dove the SW node, the next
        # HS read a huge isw, and the fixture spiralled into repeated
        # hiccups (owner vout 0.156, duty reseeded to 0.056). HS -> the
        # arm lives until the off-slot uses it; a conducting LS commit
        # writes the solved current; a latched-open LS commit writes 0.
        if self._ls_stamped:
            vswN = x[self.Out] - x[self.Gnd]
            self.LsI = self.hist - self.g_stamp * vswN
        elif self._hs_stamped:
            pass   # keep the arm
        else:
            self.LsI = 0.0
        pCond = isw * (v0 + isw * rs) if (self.SwOn and not self.Tripped) else 0.0
        pLs = 0.0
        if p.get('sync') and not self.Tripped and vinG > 0.5:
            vLs = p.get('vsatls', 0.18)
            rLs = max(0.9 * vLs / 3.0, 1e-4)
            iLest = self.IswAvg / max(self.Duty, 0.05)
            pLs = (1.0 - self.Duty) * (0.1 * vLs * iLest + rLs * iLest * iLest)
        self.PLast = pCond + pLs + max(vinG, 0.0) * iqOp
        ilim = p['ilim']
        if isw > ilim:
            self.CycTrip = True
        if self.CycTrip: self._tripN += 1
        self._cycN += 1
        adjSw = p.get('adjSw', False)
        satOverload = (self.Duty >= 0.98 and self.TripFrac > 0.001)
        if self.CycTrip and self.IswPeak > ilim:
            if p.get('swc_fix'):
                # SW-C FIX: the cycle-by-cycle trip CLAMPS IswPeak at
                # ilim, so sevP ~= 1.0 forever and the sevV/sevP law
                # can never engage from the current side alone (sevV
                # needs the output already collapsed — chicken-and-
                # egg), and once tripped the fold must not undo
                # itself. The honest overload measure is HOW MUCH OF
                # THE CYCLE the regulator spends current-limited; the
                # fold target follows it monotonically and only ever
                # pulls DOWN while the overload persists. A 1-ohm load
                # trips on a large fraction of the substeps; a soft
                # load never trips and never folds.
                tFold = max(0.07, 1.0 - 1.2 * self.TripFrac)
                if satOverload:
                    # R82.3: the loop is saturated AND the switch is
                    # current-limited — the part cannot reach its rail
                    # (SW-C's 1-ohm load grazes ilim at duty=1). Fold to
                    # the floor like the hard-short case: the trip then
                    # caps the on-time and the effective duty falls with
                    # the period.
                    tFold = 0.07
                if tFold < self.FreqScale:
                    pull = min(h * fsw0 * fsEff * 2.0, 1.0)
                    self.FreqScale += (tFold - self.FreqScale) * pull
            else:
                vSenseOut = vfb * 4.0 if adjSw else vfb * (p['vout'] / p['vfb'])
                vTgt = max(vSenseOut, 0.5) if adjSw else p['vout']
                sevV = vTgt / max(vSenseOut, 0.05)
                sevP = self.IswPeak / ilim
                sev = max(sevV, sevP)
                target = max(1.0 / (1.0 + 0.8 * (sev - 1.0)), 0.07)
                pull = min(h * fsw0 * fsEff * 2.0, 1.0)
                self.FreqScale += (target - self.FreqScale) * pull
        else:
            rec = min(h * fsw0 * fsEff * 0.5, 1.0)
            if p.get('swc_fix') and self.TripFrac > 0.1:
                pass   # SW-C FIX: still current-limited from the last
                       # cycle — honest recovery must not climb while
                       # the trip keeps firing; hold the fold.
            elif self.FreqScale < 1.0:
                self.FreqScale += (1.0 - self.FreqScale) * rec
        vfbEff = vfb if adjSw else vfb * (p['vfb'] / p['vout'])
        uvloB = p.get('uvlo', 3.5)
        if vinG >= uvloB: self.UvloOn = True
        elif vinG < uvloB - p.get('uvloHys', 0.3): self.UvloOn = False
        faultNow = self.FreqScale <= 0.08 or (self.Duty >= 0.98 and vfbEff < 0.5 * p['vfb'])
        if self.HiccupT > 0.0:
            self.HiccupT = max(0.0, self.HiccupT - h)
        if p.get('hiccupMs', 0) > 0 and faultNow and self.UvloOn and not self.Tripped:
            self.FaultT += h
            if self.FaultT > 0.010 and self.HiccupT <= 0.0:
                self.HiccupT = p['hiccupMs'] * 1e-3
                self.FaultT = 0.0; self.SoftT = 0.0; self.SwInit = False
        else:
            self.FaultT = max(0.0, self.FaultT - h * 0.5)
        alive = (self.UvloOn and not self.Tripped and not self.Burned
                 and self.HiccupT <= 0.0)
        softF = 1.0
        if p.get('softms', 0) > 0:
            self.SoftT = self.SoftT + h if alive else 0.0
            softF = min(max(self.SoftT / (p['softms'] * 1e-3), 0.0), 1.0)
        err = p['vfb'] * softF - vfbEff
        if not self.SwInit:
            if adjSw:
                ff = 4.0 * max(vfb, 0.0) / max(vinG, 0.5)
            else:
                ff = p['vout'] / max(vinG, 0.5)
            ff *= softF
            self.Integ = 0.0 if ff < 0 else min(ff, 0.95)
            self.SwInit = True
        if alive:
            kiM = p.get('kiMult', 1.0) if p.get('kiMult', 0) > 0 else 1.0
            ki = 1600.0 * kiM / max(vinG, 2.0)
            self.Integ += ki * err * h
            self.Integ = min(max(self.Integ, 0.0), 1.05)
        duty = self.Integ + 0.05 * err
        duty = min(max(duty, 0.0), 1.0)
        if p.get('burstDuty', 0) > 0 and alive:
            lightLoad = self.IswAvg < p['burstDuty'] * ilim
            if not lightLoad:
                self.BurstOn = True
            elif self.BurstOn and vfbEff >= p['vfb'] * 1.002:
                self.BurstOn = False
            elif (not self.BurstOn) and vfbEff <= p['vfb'] * 0.99:
                self.BurstOn = True
                ffB = (4.0 * max(vfb, 0.0) / max(vinG, 0.5)) if adjSw \
                    else p['vout'] / max(vinG, 0.5)
                self.Integ = 0.0 if ffB < 0 else min(ffB, 0.95)
                duty = min(max(self.Integ + 0.05 * err, 0.0), 1.0)
            if not self.BurstOn:
                duty = 0.0
        self.Duty = duty
        fEff = fsw0 * fsEff
        self.Phase += h * fEff
        if self.Phase >= 1.0:
            self.Phase -= np.floor(self.Phase)
            self.TripFrac = self._tripN / max(self._cycN, 1)
            self._tripN = 0; self._cycN = 0
            self.CycTrip = False
            self.IswPeak = 0.0
        self.SwOn = alive and not self.CycTrip and self.Phase < duty
        # thermal
        rth = p.get('rth', 50.0); tau = p.get('tau', 8.0)
        target = 25.0 + self.PLast * rth
        self.Tj += (target - self.Tj) * min(h / tau, 1.0)
        tshut = p.get('tshut', 150.0)
        if not self.Tripped and self.Tj >= tshut: self.Tripped = True
        elif self.Tripped and self.Tj <= tshut - 20.0: self.Tripped = False


# ---- TL431 (class 7) ----
class Tl431:
    def __init__(self, sim, k_n, ref_n, a_n, k_fix=False):
        self.In, self.Adj, self.Out = sim.node(k_n), sim.node(ref_n), sim.node(a_n)
        self.gK = 4.0; self.v0 = 0.0; self.starved = True
        self.IoutLast = 0.0; self.Burned = False; self.State = 0.0
        self.k_fix = k_fix
    def stamp(self, s, G, bb, x, h):
        if self.Burned: return
        vkPrev = x[self.In] - x[self.Out]
        vrefPrev = x[self.Adj] - x[self.Out]
        if vkPrev < 2.0:
            self.starved = True; self.gK = 1e-6; self.v0 = 0.0
            s.stamp_g(G, self.In, self.Out, 1e-6)
            return
        self.starved = False
        gK = 4.0
        err = vrefPrev - 2.495
        ikDes = 0.4e-3 + 0.5 * err
        ikDes = min(max(ikDes, 0.0), 0.10)
        v0eq = vkPrev - ikDes / gK
        self.gK = gK; self.v0 = v0eq
        s.stamp_g(G, self.In, self.Out, gK)
        bb[self.Out] += -gK * v0eq           # A side of the Norton
        if self.k_fix:
            bb[self.In] += gK * v0eq         # FIX: K-side withdrawal
        s.stamp_g(G, self.Adj, self.Out, 2e-6)
    def commit(self, s, x, h):
        vk = x[self.In] - x[self.Out]
        ik = self.gK * vk - (self.gK * self.v0 if not self.starved else 0.0)
        self.IoutLast = max(ik, 0.0)
        if vk > 37.0:
            self.State += h
            if self.State > 0.010: self.Burned = True


# ---- B0505S (class 8) ----
class IsoDcDc:
    def __init__(self, sim, in_n, gnd_n, out_n, ognd_n, adj_fix=False):
        self.In, self.Gnd, self.Out, self.Adj = (sim.node(in_n), sim.node(gnd_n),
                                                 sim.node(out_n), sim.node(ognd_n))
        self.g = 1.25; self.hist = 0.0
        self.IoutLast = 0.0; self.IinLast = 0.0; self.Burned = False
        self.State = 0.0
        self.adj_fix = adj_fix
    def stamp(self, s, G, bb, x, h):
        if self.Burned: return
        vin = x[self.In]; vgnd = x[self.Gnd]
        vog = x[self.Adj]; voPrev = x[self.Out]
        vinG = vin - vgnd
        if vinG < 4.0:
            self.g = self.hist = 0.0
            s.stamp_g(G, self.In, self.Gnd, 1e-6)
            return
        g = 1.0 / 0.8
        vtgt = vog + 5.0
        iHist = g * vtgt
        ilim = 0.25
        if iHist - g * voPrev > ilim:
            iHist = ilim + g * voPrev
        self.g = g; self.hist = iHist
        s.stamp_g(G, self.Out, self.Adj, g)
        bb[self.Out] += iHist - g * vog      # Out side of the Norton
        if self.adj_fix:
            bb[self.Adj] += -(iHist - g * vog)   # FIX: Adj withdrawal
        gq = 0.02 / max(abs(vinG), 0.5)
        s.stamp_g(G, self.In, self.Gnd, gq)
    def commit(self, s, x, h):
        vinG = x[self.In] - x[self.Gnd]
        vout = x[self.Out]
        iout = self.hist - self.g * vout
        self.IoutLast = iout
        iin = 0.02
        if vinG > 0.5:
            iin += max(iout, 0.0) * 5.0 / (vinG * 0.8)
        self.IinLast = iin
        if vinG > 9.0:
            self.State += h
            if self.State > 0.010: self.Burned = True


# ---- acdc-flyback-12 (class 9) ----
class FlyModule:
    def __init__(self, sim, l_n, n_n, out_n, ognd_n, adj_fix=False):
        self.In, self.Gnd, self.Out, self.Adj = (sim.node(l_n), sim.node(n_n),
                                                 sim.node(out_n), sim.node(ognd_n))
        self.g = 2.0; self.hist = 0.0; self.gin = 0.0
        self.IoutLast = 0.0; self.IinLast = 0.0; self.PLast = 0.0
        self.SoftT = 0.0; self.VacPeak = 0.0; self.Tripped = False
        self.Tj = 25.0; self.Burned = False; self.State = 0.0
        self.adj_fix = adj_fix
    def stamp(self, s, G, bb, x, h):
        if self.Burned: return
        vac = x[self.In] - x[self.Gnd]
        vog = x[self.Adj]; voPrev = x[self.Out]
        aVac = abs(vac)
        softF = min(max(self.SoftT / (30e-3), 0.0), 1.0)
        g = 2.0
        vtgt = vog + 12.0 * softF
        iHist = g * vtgt
        ilim = 1.0
        if iHist - g * voPrev > ilim:
            iHist = ilim + g * voPrev
        self.g = g; self.hist = iHist; self.gin = 0.0
        if self.adj_fix and not self.Tripped:
            # FIX: output Norton stays regulated through the line
            # zero-crossings (only the mains draw rests); the Norton
            # return-side withdrawal is stamped.
            s.stamp_g(G, self.Out, self.Adj, g)
            bb[self.Out] += iHist - g * vog
            bb[self.Adj] += -(iHist - g * vog)
        elif self.adj_fix:
            self.g = self.hist = 0.0
        else:
            if aVac < 60.0 or self.Tripped:
                self.g = self.hist = 0.0; self.gin = 1e-6
                s.stamp_g(G, self.In, self.Gnd, 1e-6)
                return
            s.stamp_g(G, self.Out, self.Adj, g)
            bb[self.Out] += iHist - g * vog      # AS-IS
        pOut = 12.0 * max(self.IoutLast, 0.0)
        pIn = pOut / 0.8 + 5e-3 * aVac
        u = aVac / self.VacPeak if self.VacPeak > 1.0 else 1.0
        shape = (0.35 + 1.3 * u ** 4) / 0.84
        gin = min(pIn * shape / max(vac * vac, 1.0), 0.05)
        self.gin = gin
        s.stamp_g(G, self.In, self.Gnd, gin)
    def commit(self, s, x, h):
        vin = x[self.In]; gndV = x[self.Gnd]
        vac = vin - gndV; aVac = abs(vac)
        if aVac > self.VacPeak: self.VacPeak = aVac
        else: self.VacPeak -= (self.VacPeak - aVac) * min(1.0, h * 0.5)
        vout = x[self.Out]
        iout = self.hist - self.g * vout
        self.IoutLast = iout
        pOut = 12.0 * max(iout, 0.0)
        pIn = pOut / 0.8 + 5e-3 * aVac
        self.IinLast = pIn / aVac if aVac > 1.0 else 0.0
        self.PLast = max(0.0, pIn - pOut)
        if aVac > 60.0 and not self.Tripped and not self.Burned:
            self.SoftT += h
        if aVac > 430.0:
            self.State += h
            if self.State > 0.010: self.Burned = True
        elif self.State <= 10.0:
            self.State = max(0.0, self.State - h * 0.5)
        target = 25.0 + self.PLast * 35.0
        self.Tj += (target - self.Tj) * min(h / 3.0, 1.0)
        if not self.Tripped and self.Tj >= 150.0: self.Tripped = True
        elif self.Tripped and self.Tj <= 130.0: self.Tripped = False


# ---- PC817 opto ----
class Opto:
    def __init__(self, sim, a_n, k_n, c_n, e_n, fix=False):
        self.A, self.K, self.C, self.E = (sim.node(a_n), sim.node(k_n),
                                          sim.node(c_n), sim.node(e_n))
        self.gled = 1e-9; self.v0led = 0.0
        self.go = 1e-7; self.v0o = 0.0
        self.IledLast = 0.0; self.IcolLast = 0.0
        self.State = 0.0; self.Burned = False
        self.fix = fix
    def stamp(self, s, G, bb, x, h):
        if self.Burned:
            s.stamp_g(G, self.A, self.K, 1e-9)
            s.stamp_g(G, self.C, self.E, 1e-9)
            return
        vd = x[self.A] - x[self.K]
        nv = 2 * 0.02585
        xcap = np.log(1e6 / 1e-13); vcap = xcap * nv
        if vd > -6.0:
            vlin = min(vd, vcap)
            e = np.exp(min(vlin / nv, 700))
            iled = 1e-13 * (e - 1.0)
            gled = 1e-13 * e / nv + 1e-9
            v0 = vlin - iled / gled
        else:
            bv, rdyn = 6.0, 5.0
            iled = -1e-13 + (vd + bv) / rdyn
            gled = 1.0 / rdyn
            v0 = vd - iled / gled
        self.gled = gled; self.v0led = v0
        s.stamp_g(G, self.A, self.K, gled)
        bb[self.K] += -gled * v0              # K side of the LED Norton
        if self.fix:
            bb[self.A] += gled * v0           # FIX: A-side injection
        vcePrev = x[self.C] - x[self.E]
        icolDes = 1.0 * max(self.IledLast, 0.0)
        if icolDes <= 1e-9:
            gk, v0o = 1e-7, 0.0
        elif vcePrev >= 0.3:
            gk = 1e-4; v0o = vcePrev - icolDes / gk
        else:
            gk = max(icolDes / 0.3, 1e-6); v0o = 0.0
        self.go = gk; self.v0o = v0o
        s.stamp_g(G, self.C, self.E, gk)
        bb[self.E] += -gk * v0o
        if self.fix:
            bb[self.C] += gk * v0o            # FIX: C-side withdrawal
    def commit(self, s, x, h):
        vled = x[self.A] - x[self.K]
        vce = x[self.C] - x[self.E]
        self.IledLast = self.gled * vled - self.gled * self.v0led
        self.IcolLast = self.go * vce - self.go * self.v0o
        if abs(self.IledLast) > 0.05 and not self.Burned:
            self.State += h
            if self.State > 0.010: self.Burned = True


# ---- LM7805 linear (class 0 subset used by RG-H) ----
class LinReg:
    def __init__(self, sim, in_n, adj_n, out_n, p, bf_fix=False):
        self.In, self.Adj, self.Out = sim.node(in_n), sim.node(adj_n), sim.node(out_n)
        self.p = p
        self.bf_fix = bf_fix
        self.Tripped = False; self.Tj = 25.0; self.Burned = False
        self.IoutLast = 0.0; self.State = 0.0
        self.gOut = 0.0; self.iHist = 0.0
    def stamp(self, s, G, bb, x, h):
        if self.Burned: return
        p = self.p
        vin = x[self.In]; voutPrev = x[self.Out]; gndV = x[self.Adj]
        # OFF gate: engine uses back > 2.0 — but once the body-diode
        # companion clamps Out at vin+vd (~0.87 V above vin) the gate
        # re-opens the LIVE branch, whose vtgt crop is degenerate on a
        # reversed rail (vtgt -> vfloor -> the bent Norton rockets the
        # node) and the march limit-cycles off<->live. Round-82 fix:
        # gate OFF at the diode's own threshold (back > 0.7) — the pass
        # cannot regulate while reverse-biased anyway.
        off_gate = 0.7 if self.bf_fix else 2.0
        if self.Tripped or (voutPrev - vin > off_gate):
            self.stamp_off(s, G, bb, x, h)
            return
        iload = max(self.IoutLast, 0.0)
        ilim = p['ilim']
        vdrop = p['vdrop0'] + iload * p['rseries']
        vceil = vin - vdrop
        vtgt = min(p['vout'], vceil)
        vfloor = gndV
        if vtgt < vfloor: vtgt = vfloor
        rout = max(p['rout'], 1e-4)
        gOut = 1.0 / rout
        iHist = gOut * vtgt
        iAtPrev = gOut * (vtgt - voutPrev)
        if iAtPrev > ilim and voutPrev <= vtgt:
            # R82.1 FIX: a current-limited pass cannot lift its output
            # above the dropout ceiling (the input rail caps it) — the
            # flat ilim companion only applies UNDER the ceiling; above
            # it the saturated Norton speaks. Without the gate the flat
            # 1 mS source into a light load solves to ilim/Gload ~ 11 V
            # (owner RG-J read 10.92 V, march=14 d=6.3 = crop<->live
            # flip-flop) and the march never converges.
            gOut = min(gOut, 1e-3)
            iHist = ilim + gOut * voutPrev
        back = voutPrev - vin
        if back > 0.7:
            gr = min(0.02 * np.exp((back - 0.7) * 4.0), 5.0)
            gOut += gr
            iHist += gr * (vin + 0.7)
        self.gOut = gOut; self.iHist = iHist
        G[self.Out, self.Out] += gOut
        bb[self.Out] += iHist
        iq = p.get('iq', 5e-3)
        if iq > 0:
            gq = iq / max(abs(vin - gndV), 0.5)
            s.stamp_g(G, self.In, self.Adj, gq)
    def stamp_off(self, s, G, bb, x, h):
        p = self.p
        vin = x[self.In]; voutPrev = x[self.Out]
        self.gOut = 0.0; self.iHist = 0.0   # engine: StampG=0, StampHist=0
        s.stamp_g(G, self.In, self.Out, 1e-6)
        iq = p.get('iq', 5e-3)
        gq = iq * 0.1 / max(abs(vin), 0.5)
        s.stamp_g(G, self.In, self.Gnd if False else self.Adj, gq)
        back = voutPrev - vin
        if back > 0.7:
            if self.bf_fix:
                # FIX (round-82): real exp-diode companion on the In->Out
                # backfeed pair — engine StampDiode idiom with the engine's
                # own defaults (DiodeIs=1e-12, N=1.0). The diode anchors
                # Out at vin + vd(Iload): at the 24-ohm load it carries
                # ~0.46 A -> vd ~= 0.87 V, dynamic g ~= 18 S dominating
                # the load, so Out lands at vin+0.87 ~= -11.13 (the
                # "Thevenin anchored at vin+0.8" behaviour). The old
                # exp-law gr Norton (0.02*exp((back-.7)*4) cap 5) is a
                # diode 300x too soft at the operating point -> pure
                # conductance slam to vin (as-is bug).
                vd = x[self.Out] - x[self.In]   # self-consistent via assemble loop
                Isd = 1e-12
                nv = VT
                xcap = max(40.0, min(np.log(1e6 / Isd), 90.0))
                vlin = min(vd, xcap * nv)
                i_op = Isd * (np.exp(vlin / nv) - 1.0)
                g = i_op / nv + 1e-9
                vd_op = vlin - i_op / g
                s.stamp_g(G, self.In, self.Out, g)
                bb[self.Out] += g * vd_op
                bb[self.In] -= g * vd_op
            else:
                gr = min(0.02 * np.exp((back - 0.7) * 4.0), 5.0)
                s.stamp_g(G, self.In, self.Out, gr)   # AS-IS
            self._bf = True
        else:
            self._bf = None
    def commit(self, s, x, h):
        p = self.p
        vin = x[self.In]; vout = x[self.Out]
        if self.Tripped or (self.x_prev_off if hasattr(self, 'x_prev_off') else False):
            pass
        # linear readback: iout from the Norton
        iout = self.gOut * vout - self.iHist if self.gOut > 0 else 0.0
        # engine sign: branch current INTO Out = iHist - g*vout (load current)
        iout = self.iHist - self.gOut * vout
        self.IoutLast = iout
        # thermal
        vinG = vin - x[self.Adj]
        pdiss = max(vin - vout, 0.0) * max(iout, 0.0) + vin * p.get('iq', 5e-3)
        target = 25.0 + pdiss * p.get('rth', 50.0)
        self.Tj += (target - self.Tj) * min(h / p.get('tau', 8.0), 1.0)
        tshut = p.get('tshut', 150.0)
        if not self.Tripped and self.Tj >= tshut: self.Tripped = True
        elif self.Tripped and self.Tj <= tshut - 20.0: self.Tripped = False


def flyback_xfmr(sim, a1, b1, a2, b2, Lm, lk1, lk2, r1, r2, ratio, msign=-1.0):
    """Coupled-winding BE companion. ratio = Ns/Np; msign sets dot polarity.
    I = W v + W (Lmat/dt) Iprev, W = (R + Lmat/dt)^-1."""
    n1, m1 = sim.node(a1), sim.node(b1)
    n2, m2 = sim.node(a2), sim.node(b2)
    L1 = Lm + lk1
    L2 = Lm * ratio * ratio + lk2
    M = msign * Lm * ratio
    Lmat = np.array([[L1, M], [M, L2]])
    R = np.array([[r1, 0.0], [0.0, r2]])
    st = {'iprev': np.zeros(2)}
    def stamp(s, G, bb, x, h):
        W = np.linalg.inv(R + Lmat / h)
        K = W @ (Lmat / h)
        J = K @ st['iprev']
        # branch1 a1->b1 carries I1 = W11 v1 + W12 v2 + J1
        # branch2 a2->b2 carries I2 = W21 v1 + W22 v2 + J2
        G[n1, n1] += W[0, 0]; G[m1, m1] += W[0, 0]
        G[n1, m1] -= W[0, 0]; G[m1, n1] -= W[0, 0]
        G[n1, n2] += W[0, 1]; G[m1, m2] += W[0, 1]
        G[n1, m2] -= W[0, 1]; G[m1, n2] -= W[0, 1]
        G[n2, n2] += W[1, 1]; G[m2, m2] += W[1, 1]
        G[n2, m2] -= W[1, 1]; G[m2, n2] -= W[1, 1]
        G[n2, n1] += W[1, 0]; G[m2, m1] += W[1, 0]
        G[n2, m1] -= W[1, 0]; G[m2, n1] -= W[1, 0]
        bb[n1] -= J[0]; bb[m1] += J[0]
        bb[n2] -= J[1]; bb[m2] += J[1]
    def commit(s, x, h):
        v1 = x[n1] - x[m1]; v2 = x[n2] - x[m2]
        W = np.linalg.inv(R + Lmat / h)
        K = W @ (Lmat / h)
        st['iprev'] = W @ np.array([v1, v2]) + K @ st['iprev']
    return {'stamp': stamp, 'commit': commit}
