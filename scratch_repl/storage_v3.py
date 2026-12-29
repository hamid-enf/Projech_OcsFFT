import math
vt = 1.380649e-23*298.15/1.602176634e-19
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
    if not innerOk: lim = True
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
    A[0][0] += j00+j01; A[0][1] -= j01; b[0] -= nb0
    A[1][0] += j10+j11; A[1][1] -= j11; b[1] -= nc0
    if bv > 0 and p['vceI'] > bv:
        t = (p['vceI']-bv)/4.0
        sm = 1.0 if t > 8.0 else 1.0/(1.0+math.exp(-t))
        A[1][1] += 0.1*sm
    A[0][0] += 1.0/4700.0; b[0] += 5.0/4700.0
    A[1][1] += 1.0/100.0;  b[1] += 5.0/100.0
    vq1 = max(vbef-2.0, min(vt1, vbef+2.0))
    vq2 = max(vbcf-2.0, min(vt2, vbcf+2.0))
    comps = []
    if cje > 0:
        q0, c0 = jcharge(vbex, cje); comps.append((0, vq1, q0, c0, qst['Qje']))
    if cjc > 0:
        q0, c0 = jcharge(vbcx, cjc); comps.append((1, vq2, q0, c0, qst['Qjc']))
    if tauF > 0:
        comps.append((0, vq1, tauF*p['icf'], tauF*p['gmF'], qst['Qf']))
    if tauR > 0:
        comps.append((1, vq2, tauR*p['icr'], tauR*p['gmR'], qst['Qr']))
    for (which, v0eq, q0, c0, qprev) in comps:
        g = c0/h
        hist = g*v0eq - (q0-qprev)/h
        if which == 0:
            A[0][0] += g; b[0] += hist
        else:
            A[0][0] += g; A[1][1] += g
            A[0][1] -= g; A[1][0] -= g
            b[0] += hist; b[1] -= hist
    return A, b, lim, p, innerOk, (j00, j01, j10, j11, nb0, nc0)

def solve2(A, b):
    det = A[0][0]*A[1][1]-A[0][1]*A[1][0]
    return ((b[0]*A[1][1]-b[1]*A[0][1])/det,
            (b[1]*A[0][0]-b[0]*A[1][0])/det)

def commit_charges(xB, xC, lin, qst, eval_mode):
    j00, j01, j10, j11, nb0, nc0 = lin
    vbeC, vbcC = xB, xB-xC
    if eval_mode:
        vbeI = qst['vbe']; vbcI = qst['vbc']
        efv, erv = vbeI, vbcI
        ibE = nb0 + j00*vbeI + j01*vbcI
        icE = nc0 + j10*vbeI + j11*vbcI
    else:
        ibE = nb0 + j00*vbeC + j01*vbcC
        icE = nc0 + j10*vbeC + j11*vbcC
        vbeI = vbeC - rbQ*ibE - reQ*(ibE+icE)
        vbcI = vbcC - rbQ*ibE + rcQ*icE
        efv = min(vbeI, vcap); erv = min(vbcI, vcap)
    qst['Qje'] = jcharge(vbeI, cje)[0]
    qst['Qjc'] = jcharge(vbcI, cjc)[0]
    efac = 1.0
    if va > 0.0:
        efac = 1.0 + (vbeI-vbcI)/va
        efac = 0.2 if efac < 0.2 else (5.0 if efac > 5.0 else efac)
    qst['Qf'] = tauF*isat*(math.exp(efv/vt)-1.0)*efac
    qst['Qr'] = tauR*isat*(math.exp(erv/vt)-1.0)

def run(eval_mode, steps=1000):
    qst = dict(vbe=0.0, vbc=0.0, Qje=0.0, Qjc=0.0, Qf=0.0, Qr=0.0)
    x = [0.0, 0.0]
    h0 = 1e-9
    stats = dict(commits=0, retries=0, damped=0, finalcover=0)
    for step in range(steps):
        spanLeft = h0
        hStep = spanLeft
        attempts = 0
        committed = False
        retryN = 0
        p = None; lin = None
        while not committed and attempts < 12 and spanLeft > h0*1e-4:
            attempts += 1
            stepPrev = list(x)
            n = 13
            for n in range(14):
                A, b, lim, p, ok, lin = stamp(x[0], x[1], qst, hStep)
                nxB, nxC = solve2(A, b)
                delta = max(abs(nxB-x[0]), abs(nxC-x[1]))
                if delta < 1e-5 and not lim: break
            if delta < 1e-5:
                x = [nxB, nxC]
                commit_charges(x[0], x[1], lin, qst, eval_mode)
                stats['commits'] += 1
                retryN = 0
                spanLeft -= hStep
                committed = spanLeft < h0*1e-4
                hStep = spanLeft
            elif retryN < 3:
                retryN += 1
                stats['retries'] += 1
                x = list(stepPrev)
                hStep *= 0.5
            else:
                xd = [0.5*(stepPrev[0]+nxB), 0.5*(stepPrev[1]+nxC)]
                commit_charges(xd[0], xd[1], lin, qst, eval_mode)
                stats['damped'] += 1
                x = xd
                retryN = 0
                spanLeft -= hStep
                committed = spanLeft < h0*1e-4
                hStep = spanLeft
        if not committed:
            stats['finalcover'] += 1
            commit_charges(x[0], x[1], lin, qst, eval_mode)
        if (step+1) % 250 == 0:
            print(f"  t={(step+1)}ns ic={p['ic']*1000:.3f} mA {stats}")
    return p['ic']*1000, stats

for mode, name in ((False, "engine law (readback commit)"),
                   (True, "candidate fix (eval commit)")):
    ic, st = run(mode)
    print(f"{name}: ic@1us = {ic:.3f} mA  stats={st}")
