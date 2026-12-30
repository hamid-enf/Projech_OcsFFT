import math
INNER = [0]
vt = 1.380649e-23*298.15/1.602176634e-19

def mk(isat, bf, va, ikf, rbQ, rcQ, reQ, inn_budget):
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
    def stamp(xB, xC, xE, q):
        vbef = xB-xE; vbcf = xB-xC
        vbeI, vbcI = q[0], q[1]
        lim = False
        g1 = g2 = 0.0
        inner_used = 0
        for inn in range(inn_budget):
            inner_used += 1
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
        if not innerOk: lim = True
        q[0] = vbex if vbex < vcap else vcap
        q[1] = vbcx if vbcx < vcap else vcap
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
        A = [[0.0]*3 for _ in range(3)]
        b = [0.0, 0.0, 0.0]
        A[0][0] += j00+j01; A[0][2] -= j00; A[0][1] -= j01; b[0] -= nb0
        A[1][0] += j10+j11; A[1][2] -= j10; A[1][1] -= j11; b[1] -= nc0
        A[2][0] -= (j00+j01+j10+j11); A[2][2] += (j00+j10)
        A[2][1] += (j01+j11); b[2] += (nb0+nc0)
        for node, gv, v in ext:
            A[node][node] += gv; b[node] += gv*v
        INNER[0] += inner_used
        return A, b, lim, p
    return stamp

def solve3(A, b):
    M = [row[:] + [b[i]] for i, row in enumerate(A)]
    n = 3
    for c in range(n):
        piv = max(range(c, n), key=lambda r: abs(M[r][c]))
        M[c], M[piv] = M[piv], M[c]
        pv = M[c][c]
        if abs(pv) < 1e-300: pv = M[c][c] = 1e-300
        for r in range(n):
            if r == c: continue
            f = M[r][c]/pv
            for k in range(c, n+1): M[r][k] -= f*M[c][k]
    return [M[i][n]/M[i][i] for i in range(n)]

def run(stamp, steps, ext):
    x = [0.0, 0.0, 0.0]
    q = [0.0, 0.0]
    itsum = 0
    p = None
    for stp in range(steps):
        for n in range(14):
            A, b, lim, p = stamp(x[0], x[1], x[2], q)
            nx = solve3(A, b)
            delta = max(abs(nx[i]-x[i]) for i in range(3))
            x = nx
            if delta < 1e-5 and not lim: break
        itsum += n+1
    return x, p, itsum

cases = [
 ("TIP120",  dict(isat=1e-23, bf=1000.0, va=100.0, ikf=2.0, rbQ=5.0, rcQ=0.05, reQ=0.02),
   [(0, 1/536000.0, 12.0), (1, 1/100.0, 12.0), (2, 1e6, 0.0)],
   40, (1.261, 9.823, 0.0218)),
 ("2N3904",  dict(isat=6.5e-15, bf=200.0, va=74.0, ikf=0.15, rbQ=40.0, rcQ=0.7, reQ=0.15),
   [(0, 1/4700.0, 5.0), (1, 1/100.0, 5.0), (2, 1e6, 0.0)],
   60, (0.805, 0.156, 0.0484)),
 ("BCB",     dict(isat=1.6e-14, bf=250.0, va=50.0, ikf=0.05, rbQ=25.0, rcQ=0.5, reQ=0.1),
   [(0, 1/5000.0, 6.0), (1, 1/470.0, 12.0), (2, 1/1000.0, -5.0)],
   300, (5.77, 7.29, 0.0100)),
 ("BCC",     dict(isat=9e-15, bf=250.0, va=100.0, ikf=0.1, rbQ=20.0, rcQ=0.3, reQ=0.1),
   [(0, 1/6875.0, 3.75), (1, 1e6, 12.0), (2, 1/1000.0, 0.0)],
   300, (3.673, 12.0, 0.00298)),
]
for budget in (4, 6, 8, 32):
    print(f"--- inner budget {budget} (3-node harness) ---")
    for name, prm, ext, steps, want in cases:
        stamp = mk(**prm, inn_budget=budget)
        INNER[0] = 0
        x, p, itsum = run(stamp, steps, ext)
        inn_total = INNER[0]
        okB = abs(x[0] - want[0]) < 0.05
        okC = abs(x[1] - want[1]) < 0.15
        okI = abs(p['ic'] - want[2]) < 0.0015
        verdict = "OK " if (okB and okC and okI) else "BAD"
        print(f"  {verdict} {name:8s}: Vb={x[0]:.6g} Vc={x[1]:.6g} "
              f"Ve={x[2]:.6g} Ic={p['ic']:.5g} marchIters={itsum} "
              f"innerIters={inn_total}")
