import math

# TIP120 params (SchematicSheet.cs:665)
vt   = 1.380649e-23*298.15/1.602176634e-19
isat = 1e-23
bf, va, ikf = 1000.0, 100.0, 2.0
rbQ, rcQ, reQ = 5.0, 0.05, 0.02
r00, r01, r10, r11 = rbQ+reQ, reQ, rbQ, -rcQ
xcap = max(40.0, min(90.0, math.log(1e6/isat)))
vcap = xcap*vt
vcrit = vt*math.log(vt/(1.41421356*isat))
print(f"vt={vt:.5f} vcap={vcap:.4f} vcrit={vcrit:.4f}")

def pnjlim(vold, vnew):
    if vnew > vcrit and abs(vnew-vold) > 2.0*vt:
        if vold > 0.0:
            arg = 1.0 + (vnew-vold)/vt
            if arg > 0.0: return vold + vt*math.log(arg)
            return vold - vt*math.log(1.0+(vold-vnew)/vt)
        if vnew <= 0.0: return vnew
        return vt*math.log(vnew/vt)
    return vnew

def bjt_point(vbex, vbcx):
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
                fp10=gmF+gOA, fp11=-(0.5*gmR+gOA),
                icf=icf, icr=icr, gmF=gmF, gmR=gmR, vceI=vce)

def stamp(xB, xC, q):
    # q = [VbeLin, VbcLin] persistent device state
    s = 1.0
    vbef = s*(xB-0.0); vbcf = s*(xB-xC)
    vbeI, vbcI = q[0], q[1]
    lim = False
    for inn in range(4):
        vbex = pnjlim(q[0], vbeI); vbcx = pnjlim(q[1], vbcI)
        if vbex > vcap: vbex = vcap; lim = True
        if vbcx > vcap: vbcx = vcap; lim = True
        p = bjt_point(vbex, vbcx)
        ic, ib = p['ic'], p['ib']
        g1 = vbeI + r00*ib + r01*ic - vbef
        g2 = vbcI + r10*ib + r11*ic - vbcf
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
    vt1 = vbex + r00*ib + r01*ic
    vt2 = vbcx + r10*ib + r11*ic
    nb0 = ib - (j00*vt1 + j01*vt2)
    nc0 = ic - (j10*vt1 + j11*vt2)
    # avalanche: bv=60, vceI
    gav = 0.0
    bv = 60.0
    if p["vceI"] > bv:
        t = (p["vceI"]-bv)/4.0
        sm = 1.0 if t > 8.0 else 1.0/(1.0+math.exp(-t))
        gav = 0.1*sm
    a = [[1.0/536000.0 + j00+j01, -j01],
         [j10+j11, 1.0/100.0 - j11 + gav]]
    b = [12.0/536000.0 - nb0, 12.0/100.0 - nc0]
    return a, b, lim, p, vbex, vbcx, vt1, vt2, nb0, nc0, j00, j01

def solve2(a, b):
    det = a[0][0]*a[1][1] - a[0][1]*a[1][0]
    return ((b[0]*a[1][1]-b[1]*a[0][1])/det, (b[1]*a[0][0]-b[0]*a[1][0])/det)

xB, xC = 0.0, 0.0
q = [0.0, 0.0]
for step in range(40):
    for n in range(14):
        a, b, lim, p, vbex, vbcx, vt1, vt2, nb0, nc0, j00, j01 = stamp(xB, xC, q)
        nxB, nxC = solve2(a, b)
        delta = max(abs(nxB-xB), abs(nxC-xC))
        xB, xC = nxB, nxC
        if delta < 1e-5 and not lim: break
    if step in (0, 1, 2, 5, 10, 39):
        print(f"step {step}: Vbe={xB:.6g} Vc={xC:.6g} iters={n+1} "
              f"ib={p['ib']:.3g} ic={p['ic']:.3g} vbex={vbex:.4g} "
              f"VbeLin={q[0]:.4g} j00={j00:.3g} j01={j01:.3g} vt1={vt1:.3g}")
print(f"FINAL: Vbe={xB!r}")
