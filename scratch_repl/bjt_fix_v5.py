import math, sys
vt = 1.380649e-23*298.15/1.602176634e-19

def mk(isat, bf, va, ikf, rbQ, rcQ, reQ, store_eval=False, latch=True,
       inn_budget=32):
    r00, r01, r10, r11 = rbQ+reQ, reQ, rbQ, -rcQ
    xcap = max(40.0, min(90.0, math.log(1e6/isat)))
    vcap = xcap*vt
    vcrit = vt*math.log(vt/(1.41421356*isat))
    def pnjlim(vold, vnew):
        if vnew > vcrit and abs(vnew-vold) > 2.0*vt:
            if vold > 0.0:
                arg = 1.0 + (vnew-vold)/vt
                if arg > 0.0: return vold + vt*math.log(arg)
                return vold - vt*math.log(1.0+(vold-vnew)/vt)
            if vnew <= 0.0: return vnew
            return vt*math.log(vnew/vt)
        return vnew
    def point(vbex, vbcx):
        ef = math.exp(vbex/vt); er = math.exp(vbcx/vt)
        vce = vbex-vbcx
        efac = 1.0+vce/va
        efac = 0.2 if efac < 0.2 else (5.0 if efac > 5.0 else efac)
        gOA = isat*(ef-1.0)/va
        gOA = 0.0 if gOA < 0.0 else (1.0 if gOA > 1.0 else gOA)
        gmF = isat*ef*efac/vt; gmR = isat*er/vt
        icf = isat*(ef-1.0)*efac; icr = isat*(er-1.0)
        ic = icf - 0.5*isat*(er-1.0)
        phi, dphi = 1.0, 0.0
        if ikf > 0.0:
            picf = icf if icf < 50.0*ikf else 50.0*ikf
            phi = 1.0+picf/ikf
            dphi = gmF/ikf if icf < 50.0*ikf else 0.0
        ib = (isat/bf)*(ef-1.0)*phi + isat*(er-1.0)
        gBE = (isat/bf)*((ef/vt)*phi+(ef-1.0)*dphi)
        return dict(ic=ic, ib=ib, fp00=gBE, fp01=isat*er/vt,
                    fp10=gmF+gOA, fp11=-(0.5*gmR+gOA), vceI=vce)
    def stamp(xB, xC, q):
        vbef = xB; vbcf = xB-xC
        vbeI, vbcI = q[0], q[1]
        lim = False
        for inn in range(inn_budget):
            vbex = pnjlim(q[0], vbeI); vbcx = pnjlim(q[1], vbcI)
            if vbex > vcap: vbex = vcap; lim = True
            if vbcx > vcap: vbcx = vcap; lim = True
            p = point(vbex, vbcx)
            g1 = vbeI + r00*p['ib'] + r01*p['ic'] - vbef
            g2 = vbcI + r10*p['ib'] + r11*p['ic'] - vbcf
            if abs(g1) < 1e-11 and abs(g2) < 1e-11: break
            m00 = 1.0 + r00*p['fp00'] + r01*p['fp10']
            m01 = r00*p['fp01'] + r01*p['fp11']
            m10 = r10*p['fp00'] + r11*p['fp10']
            m11 = 1.0 + r10*p['fp01'] + r11*p['fp11']
            det = m00*m11 - m01*m10
            if abs(det) < 1e-300: break
            vbeI += (-g1*m11 + g2*m01)/det
            vbcI += (g1*m10 - g2*m00)/det
        innerOk = abs(g1) < 1e-6 and abs(g2) < 1e-6
        if innerOk or not latch: lim = lim
        else: lim = True          # inconsistent stamp is never a witness
        if store_eval:
            q[0] = vbex if vbex < vcap else vcap
            q[1] = vbcx if vbcx < vcap else vcap
        else:
            q[0] = vbeI if vbeI < vcap else vcap
            q[1] = vbcI if vbcI < vcap else vcap
        if innerOk:
            fp00,fp01,fp10,fp11 = p['fp00'],p['fp01'],p['fp10'],p['fp11']
            n00 = 1.0 + fp00*r00 + fp01*r10
            n01 = fp00*r01 + fp01*r11
            n10 = fp10*r00 + fp11*r10
            n11 = 1.0 + fp10*r01 + fp11*r11
            detJ = n00*n11 - n01*n10
            if abs(detJ) < 1e-300: detJ = 1e-300
            j00 = (n11*fp00 - n01*fp10)/detJ
            j01 = (n11*fp01 - n01*fp11)/detJ
            j10 = (-n10*fp00 + n00*fp10)/detJ
            j11 = (-n10*fp01 + n00*fp11)/detJ
            vt1 = vbex + r00*p['ib'] + r01*p['ic']
            vt2 = vbcx + r10*p['ib'] + r11*p['ic']
        else:
            j00, j01, j10, j11 = p['fp00'], p['fp01'], p['fp10'], p['fp11']
            vt1, vt2 = vbex, vbcx
        nb0 = p['ib'] - (j00*vt1 + j01*vt2)
        nc0 = p['ic'] - (j10*vt1 + j11*vt2)
        A = [[1.0/gRb + j00+j01, -j01],
             [j10+j11, 1.0/gRc - j11]]
        b = [gVcc/gRb - nb0, gVcc/gRc - nc0]
        return A, b, lim, p, innerOk
    return stamp

def run(name, prm, gRb, gRc, gVcc, steps, want, trace=False, **kw):
    stamp = mk(**kw, **prm)
    xB, xC = 0.0, 0.0
    q = [0.0, 0.0]
    for stp in range(steps):
        for n in range(14):
            A, b, lim, p, ok = stamp(xB, xC, q)
            det = A[0][0]*A[1][1] - A[0][1]*A[1][0]
            nxB = (b[0]*A[1][1]-b[1]*A[0][1])/det
            nxC = (b[1]*A[0][0]-b[0]*A[1][0])/det
            delta = max(abs(nxB-xB), abs(nxC-xC))
            xB, xC = nxB, nxC
            if delta < 1e-5 and not lim: break
        if trace and stp % 5 == 0:
            print(f"  s{stp}: Vb={xB:.5g} Vc={xC:.5g} q0={q[0]:.5g} "
                  f"ok={ok}")
    verdict = "OK " if (abs(xB) < 100 and abs(xC) < 100) else "BAD"
    print(f"{verdict} {name:9s}[{kw.get('store_eval',False)!r:^5s},"
          f"latch={kw.get('latch',True)!r:^5s},N={kw.get('inn_budget',32)}]: "
          f"Vb={xB:.6g} Vc={xC:.6g} Ib={p['ib']:.4g} Ic={p['ic']:.4g}  {want}")

cases = [
 ("TIP120", dict(isat=1e-23, bf=1000.0, va=100.0, ikf=2.0, rbQ=5.0, rcQ=0.05, reQ=0.02),
   536000.0, 100.0, 12.0, 40, "want Vb~1.261 Vc~9.82 Ic~0.0218"),
 ("2N3904", dict(isat=6.5e-15, bf=200.0, va=74.0, ikf=0.15, rbQ=40.0, rcQ=0.7, reQ=0.15),
   4700.0, 100.0, 5.0, 60, "want Vb~0.805 Vc~0.156 Ic~0.048"),
 ("BCB", dict(isat=1.6e-14, bf=250.0, va=50.0, ikf=0.05, rbQ=25.0, rcQ=0.5, reQ=0.1),
   5000.0, 470.0, 12.0, 300, "want Vb~5.7 Vc~7.29 Ic~0.010"),
]
for name, prm, gRb, gRc, gVcc, steps, want in cases:
    globals()['gRb','gRc'] = None
    for store_eval in (False, True):
        for latch in (True,):
            run(name, prm, gRb, gRc, gVcc, steps, want,
                store_eval=store_eval, latch=latch)
