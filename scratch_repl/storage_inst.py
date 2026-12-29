import math
vt = 1.380649e-23*298.15/1.602176634e-19

# 2N3904 params
isat, bf, va, ikf = 6.5e-15, 200.0, 74.0, 0.15
rbQ, rcQ, reQ = 40.0, 0.7, 0.15
cje, cjc, tauF, tauR = 4.5e-12, 3.9e-12, 3e-10, 6e-10
bv = 40.0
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
                fp10=gmF+gOA, fp11=-(0.5*gmR+gOA), vceI=vce,
                icf=icf, icr=icr, gmF=gmF, gmR=gmR)

def jcharge(v, cj0):
    if cj0 <= 0: return 0.0, 0.0
    phi, m, fc = 0.75, 0.5, 0.95
    if v < fc*phi:
        z = 1.0 - v/phi
        if z < 0.05: z = 0.05
        return cj0*phi/(1.0-m)*(1.0-z**(1.0-m)), cj0*z**(-m)
    cfc = cj0*(1.0-fc)**(-m)
    qfc = cj0*phi/(1.0-m)*(1.0-(1.0-fc)**(1.0-m))
    dv = v - fc*phi
    slope = cj0*m/phi*(1.0-fc)**(-1.0-m)
    return qfc + cfc*dv + 0.5*slope*dv*dv, max(0.0, cfc+slope*dv)

def stamp(xB, xC, qst, h):
    vbef, vbcf = xB, xB-xC
    vbeI, vbcI = qst['vbe'], qst['vbc']
    lim = False
    for inn in range(32):
        vbex = pnjlim(qst['vbe'], vbeI); vbcx = pnjlim(qst['vbc'], vbcI)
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
    qst['vbe'] = vbex if vbex < vcap else vcap
    qst['vbc'] = vbcx if vbcx < vcap else vcap
    if innerOk:
        fp = (p['fp00'], p['fp01'], p['fp10'], p['fp11'])
        n00 = 1.0 + fp[0]*r00 + fp[1]*r10
        n01 = fp[0]*r01 + fp[1]*r11
        n10 = fp[2]*r00 + fp[3]*r10
        n11 = 1.0 + fp[2]*r01 + fp[3]*r11
        dJ = n00*n11 - n01*n10
        j00 = (n11*fp[0]-n01*fp[2])/dJ; j01 = (n11*fp[1]-n01*fp[3])/dJ
        j10 = (-n10*fp[0]+n00*fp[2])/dJ; j11 = (-n10*fp[1]+n00*fp[3])/dJ
        vt1 = vbex + r00*p['ib'] + r01*p['ic']
        vt2 = vbcx + r10*p['ib'] + r11*p['ic']
    else:
        j00, j01, j10, j11 = p['fp00'], p['fp01'], p['fp10'], p['fp11']
        vt1, vt2 = vbex, vbcx
    nb0 = p['ib'] - (j00*vt1 + j01*vt2)
    nc0 = p['ic'] - (j10*vt1 + j11*vt2)
    A = [[0.0]*2, [0.0]*2]; b = [0.0, 0.0]
    # BJT rows (E datum)
    A[0][0] += j00+j01; A[0][1] -= j01; b[0] -= nb0
    A[1][0] += j10+j11; A[1][1] -= j11; b[1] -= nc0
    # avalanche
    if bv > 0 and p['vceI'] > bv:
        t = (p['vceI']-bv)/4.0
        sm = 1.0 if t > 8.0 else 1.0/(1.0+math.exp(-t))
        A[1][1] += 0.1*sm
    # externals
    A[0][0] += 1.0/4700.0; b[0] += 5.0/4700.0
    A[1][1] += 1.0/100.0;  b[1] += 5.0/100.0
    # charge companions
    vq1 = max(vbef-2.0, min(vt1, vbef+2.0))
    vq2 = max(vbcf-2.0, min(vt2, vbcf+2.0))
    charges = []
    if cje > 0:
        q0, c0 = jcharge(vbex, cje)
        charges.append((0, 0, vq1, q0, c0, qst['Qje']))
    if cjc > 0:
        q0, c0 = jcharge(vbcx, cjc)
        charges.append((0, 1, vq2, q0, c0, qst['Qjc']))
    if tauF > 0:
        charges.append((0, 0, vq1, tauF*p['icf'], tauF*p['gmF'], qst['Qf']))
    if tauR > 0:
        charges.append((0, 1, vq2, tauR*p['icr'], tauR*p['gmR'], qst['Qr']))
    for (x, y, v0eq, q0, c0, qprev) in charges:
        g = c0/h
        hist = g*v0eq - (q0-qprev)/h
        if y == 0:   # E = ground datum (B-E companions)
            A[x][x] += g; b[x] += hist
        else:        # B-C companions
            A[x][x] += g; A[y][y] += g
            A[x][y] -= g; A[y][x] -= g
            b[x] += hist; b[y] -= hist
    return A, b, lim, p, innerOk, (vq1, vq2, charges)

def solve2(A, b):
    det = A[0][0]*A[1][1]-A[0][1]*A[1][0]
    return ((b[0]*A[1][1]-b[1]*A[0][1])/det,
            (b[1]*A[0][0]-b[0]*A[1][0])/det)

qst = dict(vbe=0.0, vbc=0.0, Qje=0.0, Qjc=0.0, Qf=0.0, Qr=0.0)
xB = xC = 0.0
h = 1e-9
outcome = {}
for step in range(1000):
    for n in range(14):
        A, b, lim, p, ok, expq = stamp(xB, xC, qst, h)
        nxB, nxC = solve2(A, b)
        delta = max(abs(nxB-xB), abs(nxC-xC))
        xB, xC = nxB, nxC
        if delta < 1e-5 and not lim: break
    vq1, vq2, ch = expq
    qst['Qje'] = ch[0][3]; qst['Qjc'] = ch[1][3]
    qst['Qf'] = ch[2][3];  qst['Qr'] = ch[3][3]
    outcome[n+1 if n < 13 else 14] = outcome.get(n+1 if n < 13 else 14, 0) + 1
    if (step + 1) % 100 == 0:
        print(f"t={((step+1)*1e9):6.0f} ns  Ic={p['ic']*1000:8.3f} mA  "
              f"vbe={xB:.5f}")
print("march outcomes (passes->count):", dict(sorted(outcome.items())))
icOn = p['ic']
print(f"Ic_on @1us = {icOn*1000:.3f} mA (vbe={xB:.5f} vbc={xC:.5f}) "
      f"[engine: 37.55, DC point: 48.44]")
# continue to 12 us to see the settled point
for step in range(11000):
    for n in range(14):
        A, b, lim, p, ok, expq = stamp(xB, xC, qst, h)
        nxB, nxC = solve2(A, b)
        delta = max(abs(nxB-xB), abs(nxC-xC))
        xB, xC = nxB, nxC
        if delta < 1e-5 and not lim: break
    vq1, vq2, ch = expq
    qst['Qje'] = ch[0][3]; qst['Qjc'] = ch[1][3]
    qst['Qf'] = ch[2][3];  qst['Qr'] = ch[3][3]
print(f"Ic @12us  = {p['ic']*1000:.3f} mA (vbe={xB:.5f})")
