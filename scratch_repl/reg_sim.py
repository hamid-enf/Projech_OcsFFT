"""Micro-simulator: EXACT transcription of CommitSwReg's state machine
(PI / soft-start / burst / fold / fault / hiccup) + a physical DCM/CCM
power stage (volt-second laws, no MNA). Purpose: find which law
combination reproduces the owner's R82.7 SW-O signature at t=20ms:
  vout=1.529949530079489  duty=0.1101  IswAvg=1.4818mA  burst=1
  fscale=1  hic=0  trip=False  lsI=0  sw=0  gin=1.25e-6 (DCM rest)
Laws transcribed from PowerLabSimulationEngine.cs (R82.7 head 14821b3).
"""
import math

# ---- part row (mp1584, SchematicSheet.cs:1063) ----
VSAT = 0.35; VSATLS = 0.18; ILIM = 3.8; VFB = 0.8; FSW = 1.4e6
IQ = 2e-3; IQOP = 4e-3; KIMULT = 8.0; UVLO = 2.7; UVLOHYS = 0.33
SOFTMS_ROW = 2.0; BURSTDUTY = 0.02; VDMAX = 28.0
VIN = 12.0; VSAT0 = 0.56 * VSAT          # 0.196
RSLOPE = max(0.44 * VSAT / 3.0, 1e-4)    # 0.05133
V0LS = 0.1 * VSATLS                      # 0.018
RLS = max(0.9 * VSATLS / 3.0, 1e-4)      # 0.054
GLS = 1.0 / RLS
L = 47e-6; DCRL = 0.05
COUT = 220e-6
CIN = 470e-6
ILOAD = lambda vout: vout / 220.0 + vout / 4000.0   # 220r + 3k/1k divider
GLEAK = 1.25e-6


class Sim:
    def __init__(self, softms=2.0, hiccup_ms=16.0, dt=1e-4, steps=200,
                 hmax_frac=24.0, leak_shift=False):
        self.softms = softms; self.hiccup_ms = hiccup_ms
        self.dt = dt; self.steps = steps
        self.h = dt / math.ceil(dt / (1.0 / (hmax_frac * FSW)))
        # reg state (ElReg defaults)
        self.Duty = 0.0; self.Integ = 0.0; self.FreqScale = 1.0
        self.IswPeak = 0.0; self.IswAvg = 0.0; self.IswLast = 0.0
        self.SwOn = False; self.SwInit = False; self.SoftT = 0.0
        self.UvloOn = False; self.BurstOn = True; self.FaultT = 0.0
        self.HiccupT = 0.0; self.Phase = 0.0
        self.CycTrip = False; self.TripN = 0; self.CycN = 0
        self.TripFrac = 0.0
        self.LsI = 0.0; self.LsStamped = False; self.HsStamped = False
        self.Tripped = False
        # power stage
        self.iL = 0.0; self.vout = 0.0
        self.nsub = 0
        self.hist = []   # per-step samples

    def step_all(self):
        h = self.h
        for st in range(self.steps):
            for _ in range(int(round(self.dt / h))):
                self.substep(h)
            self.hist.append((st * self.dt, self.vout, self.Duty,
                              self.Integ, self.IswAvg, self.FreqScale,
                              self.HiccupT, self.SoftT, self.BurstOn))

    def substep(self, h):
        # ---- STAMP: choose the branch from committed state ----
        hs_on = self.SwOn and not self.Tripped and self.HiccupT <= 0.0
        if hs_on:
            # HS Norton: conductance 1/rslope IN->SW, offset -vsat0
            # coil: diL/dt = (vsw - vout - iL*(dcrl))/L ; the HS branch
            # enforces vsw = vin - vsat0 - isw*rslope with isw = iL_new
            # quasi-static solve: (vin-vsat0-vsw)/rslope = iL_new and
            # iL_new = iL + h/L*(vsw - vout - iL*dcrl)
            A = 1.0 / RSLOPE
            # iL_new = iL + h/L*(vin - vsat0 - iL_new*rslope - vout - iL_new*dcrl)
            k = h / L
            iL_new = (self.iL + k * (VIN - VSAT0 - self.vout)) / \
                     (1.0 + k * (RSLOPE + DCRL))
            vsw = VIN - VSAT0 - iL_new * RSLOPE
            isw = iL_new
            self.LsI = 1.0            # arm (R82.4/5)
            self.LsStamped = False; self.HsStamped = True
        else:
            freewheel_ok = self.iL > 0.0 and not self.Tripped \
                and self.HiccupT <= 0.0
            if freewheel_ok:
                # LS Norton: vsw = -(v0ls + iL*rls) quasi-static
                k = h / L
                # diL/dt = (vsw - vout - iL*dcrl)/L, vsw = -(v0ls + iL*rls)
                iL_new = (self.iL + k * (-V0LS - self.vout)) / \
                         (1.0 + k * (RLS + DCRL))
                if iL_new <= 0.0:
                    # ZCD opens the FET mid-substep: linear fall to 0
                    # then DCM rest for the remainder (small h: just clamp)
                    iL_new = min(iL_new, 0.0)
                vsw = -(V0LS + max(iL_new, 0.0) * RLS)
                isw = 0.0
                self.LsStamped = True; self.HsStamped = False
                self.LsI = GLS * V0LS - GLS * vsw   # readback (unused w/ SwL)
            else:
                # off-open: leak IN->SW; coil sees only the leak path
                k = h / L
                # leak current into SW: gleak*(vin - vsw); coil:
                # iL_new = iL + h/L*(vsw - vout - iL*dcrl); KCL at SW:
                # gleak*(vin-vsw) = iL_new  (vsw free)
                # => iL_new = iL + k*(vsw - vout - iL*dcrl)
                #    vsw = vin - iL_new/gleak
                # substitute: iL_new = iL + k*(vin - iL_new/gleak - vout - iL*dcrl)
                iL_new = (self.iL + k * (VIN - self.vout)) / \
                         (1.0 + k / GLEAK + k * DCRL)
                vsw = VIN - iL_new / GLEAK
                isw = 0.0
                self.LsStamped = False; self.HsStamped = False
                self.LsI = 0.0
        # advance the output node
        iload = ILOAD(self.vout)
        # the coil delivers iL into OUT; the leak also feeds OUT via coil;
        # in the off-open state the leak current IS iL_new (KCL above)
        delivered = max(iL_new, 0.0) if not hs_on else iL_new
        # reverse coil current pulls FROM out (freewheel source is gnd side)
        self.vout += h * (delivered - iload) / COUT
        # clamp: the output node cannot go negative through the coil
        if self.vout < 0.0:
            self.vout = 0.0
        self.iL = iL_new
        self.vsw_last = vsw
        self.isw_last = isw
        # ---- COMMIT (exact CommitSwReg transcription) ----
        self.commit(h)

    def commit(self, h):
        vinG = VIN
        vfb = self.vout / 4.0
        isw = self.isw_last if (self.SwOn and not self.Tripped) else 0.0
        if isw < 0.0: isw = 0.0
        self.IswLast = isw
        if isw > self.IswPeak: self.IswPeak = isw
        self.LsI = self.LsStamped  and self.LsI or \
            (self.HsStamped and 1.0 or 0.0) if False else self.LsI
        # (readback already set in substep; SwL found -> gate uses true iL)
        fsw0 = FSW
        fsEff = min(max(self.FreqScale, 0.05), 1.0)
        alpha = min(h * fsw0 * fsEff * 0.25, 1.0)
        self.IswAvg += (isw - self.IswAvg) * alpha
        ilim = ILIM
        if isw > ilim:
            self.CycTrip = True; self.TripN += 1
        self.CycN += 1
        satOverload = self.Duty >= 0.98 and self.TripFrac > 0.001
        if (self.CycTrip and self.IswPeak > ilim) or satOverload:
            tFold = 1.0 - 1.2 * self.TripFrac
            if satOverload: tFold = 0.07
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
            if self.FreqScale > 1.0: self.FreqScale = 1.0
        vfbEff = vfb
        if vinG >= UVLO: self.UvloOn = True
        elif vinG < UVLO - UVLOHYS: self.UvloOn = False
        faultNow = self.FreqScale <= 0.08 or \
            (self.Duty >= 0.98 and vfbEff < 0.5 * VFB)
        if self.HiccupT > 0.0:
            self.HiccupT = max(0.0, self.HiccupT - h)
        if self.hiccup_ms > 0.0 and faultNow and self.UvloOn \
                and not self.Tripped:
            self.FaultT += h
            if self.FaultT > 0.010 and self.HiccupT <= 0.0:
                self.HiccupT = self.hiccup_ms * 1e-3
                self.FaultT = 0.0
                self.SoftT = 0.0
                self.SwInit = False
        else:
            self.FaultT = max(0.0, self.FaultT - h * 0.5)
        alive = self.UvloOn and not self.Tripped and self.HiccupT <= 0.0
        softF = 1.0
        if self.softms > 0.0:
            if alive: self.SoftT += h
            else: self.SoftT = 0.0
            softF = min(max(self.SoftT / (self.softms * 1e-3), 0.0), 1.0)
        err = VFB * softF - vfbEff
        if not self.SwInit:
            ff = 4.0 * max(vfb, 0.0) / max(vinG, 0.5)
            ff *= softF
            self.Integ = 0.0 if ff < 0.0 else min(ff, 0.95)
            self.SwInit = True
        if alive:
            ki = 1600.0 * KIMULT / max(vinG, 2.0)
            self.Integ += ki * err * h
            self.Integ = min(max(self.Integ, 0.0), 1.05)
        duty = self.Integ + 0.05 * err
        duty = min(max(duty, 0.0), 1.0)
        if BURSTDUTY > 0.0 and alive:
            lightLoad = self.IswAvg < BURSTDUTY * ilim
            if not lightLoad:
                self.BurstOn = True
            elif self.BurstOn and vfbEff >= VFB * 1.002:
                self.BurstOn = False
            elif (not self.BurstOn) and vfbEff <= VFB * 0.99:
                self.BurstOn = True
                ffB = 4.0 * max(vfb, 0.0) / max(vinG, 0.5)
                self.Integ = 0.0 if ffB < 0.0 else min(ffB, 0.95)
                duty = min(max(self.Integ + 0.05 * err, 0.0), 1.0)
            if not self.BurstOn:
                duty = 0.0
        self.Duty = duty
        fEff = fsw0 * fsEff
        self.Phase += h * fEff
        if self.Phase >= 1.0:
            self.Phase -= math.floor(self.Phase)
            self.TripFrac = self.TripN / max(self.CycN, 1)
            self.TripN = 0; self.CycN = 0
            self.CycTrip = False
            self.IswPeak = 0.0
        self.SwOn = alive and not self.CycTrip and self.Phase < duty


def run(cfg_name, **kw):
    s = Sim(**kw)
    s.step_all()
    t, vout, duty, integ, iavg, fs, hic, soft, burst = s.hist[-1]
    print(f"{cfg_name:28s} vout={vout:.6f} duty={duty:.4f} integ={integ:.4f}"
          f" iavg={iavg*1e3:6.3f}mA fs={fs:.3f} hic={hic*1e3:5.1f}ms"
          f" soft={soft*1e3:6.2f}ms burst={int(burst)}"
          f" [target vout=1.529949 duty=0.1101 iavg=1.4818 fs=1 hic=0 burst=1]")
    return s


if __name__ == "__main__":
    print("=== owner signature fit ===")
    run("softms=2 hic=16 (row)", softms=2.0, hiccup_ms=16.0)
    run("softms=2 hic=0 (no hiccup)", softms=2.0, hiccup_ms=0.0)
    run("softms=8 hic=16", softms=8.0, hiccup_ms=16.0)
    run("softms=8 hic=0", softms=8.0, hiccup_ms=0.0)
    run("softms=42 hic=0", softms=42.0, hiccup_ms=0.0)
    run("softms=41.83 hic=0", softms=41.83, hiccup_ms=0.0)
    run("softms=4 hic=16", softms=4.0, hiccup_ms=16.0)
    run("softms=1 hic=16", softms=1.0, hiccup_ms=16.0)
