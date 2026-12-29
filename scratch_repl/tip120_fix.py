import math

vt   = 1.380649e-23*298.15/1.602176634e-19

def mk(isat, bf, va, ikf, rbQ, rcQ, reQ):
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
    def stamp(xB, xC, q, iters):
        vbef = xB; vbcf = xB-xC
        vbeI, vbcI = q[0], q[1]
        lim = False
        for inn in range(iters):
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
        q[0] = vbeI if vbeI < vcap else vcap
        q[1] = vbcI if vbcI < vcap else vcap
        n00 = 1.0 + p['fp00']*r00 + p['fp01']*r10
        n01 = p['fp00']*r01 + p['fp01']*r11
        n10 = p['fp10']*r00 + p['fp11']*r10
        n11 = 1.0 + p['fp10']*r01 + p['fp11']*r11
        detJ = n00*n11 - n01*n10
        if abs(detJ) < 1e-300: detJ = 1e-300
        j00 = (n11*p['fp00'] - n01*p['fp10'])/detJ
        j01 = (n11*p['fp01'] - n01*p['fp11'])/detJ
        j10 = (-n10*p['fp00'] + n00*p['fp10'])/detJ
        j11 = (-n10*p['fp01'] + n00*p['fp11'])/detJ
        vt1 = vbex + r00*p['ib'] + r01*p['ic']
        vt2 = vbcx + r10*p['ib'] + r11*p['ic']
        nb0 = p['ib'] - (j00*vt1 + j01*vt2)
        nc0 = p['ic'] - (j10*vt1 + j11*vt2)
        gav = 0.0
        a = [[1.0/gRb + j00+j01, -j01],
             [j10+j11, 1.0/gRc - j11 + gav]]
        b = [gVcc/gRb - nb0, gVcc/gRc - nc0]
        return a, b, lim, p, j00
    return stamp, vcap, vcrit

def march(stamp, steps, iters, x0=(0.0, 0.0)):
    xB, xC = x0
    q = [0.0, 0.0]
    its_hist = []
    for stp in range(steps):
        for n in range(14):
            a, b, lim, p, j00 = stamp(xB, xC, q, iters)
            det = a[0][0]*a[1][1] - a[0][1]*a[1][0]
            nxB = (b[0]*a[1][1]-b[1]*a[0][1])/det
            nxC = (b[1]*a[0][0]-b[0]*a[1][0])/det
            delta = max(abs(nxB-xB), abs(nxC-xC))
            xB, xC = nxB, nxC
            if delta < 1e-5 and not lim: break
        its_hist.append(n+1)
    return xB, xC, p, q, its_hist

# ---- TIP120 fixture ----
gVcc, gRb, gRc = 12.0, 536000.0, 100.0
for iters in (4, 32, 48):
    stamp, vcap, vcrit = mk(1e-23, 1000.0, 100.0, 2.0, 5.0, 0.05, 0.02)
    xB, xC, p, q, hist = march(stamp, 40, iters)
    print(f"TIP120 iters={iters}: Vbe={xB:.6g} Vc={xC:.6g} "
          f"Ib={p['ib']:.4g} Ic={p['ic']:.4g} (want Vbe~1.26, Ic~0.022) "
          f"last-iters={hist[-3:]}")

# ---- 2N3904 storage fixture (DC on-point) ----
gVcc, gRb, gRc = 5.0, 4700.0, 100.0
for iters in (4, 32):
    stamp, vcap, vcrit = mk(6.5e-15, 200.0, 74.0, 0.15, 40.0, 0.7, 0.15)
    xB, xC, p, q, hist = march(stamp, 60, iters)
    print(f"2N3904sat iters={iters}: Vbe={xB:.6g} Vc={xC:.6g} "
          f"Ib={p['ib']:.4g} Ic={p['ic']:.4g} (want Ic~0.045-0.05)")
