import math

# --- netlist (RG-D fixture: labels-only wiring) ---
# rows: 0 inp_v1, 1 inp_bus, 2 inp_u, 3 out_u, 4 out_bus, 5 out_r1,
#       6 out_rl, 7 adj_u, 8 adj_bus, 9 adj_r1, 10 adj_r2,
#       11 gnd_v1, 12 gnd_r2, 13 gnd_rl   (gnd datum = 0)
LEAD = 50.574             # label-lead conductance (19.77 mOhm, fbNet)
GTIE = 1000.0              # 1 mOhm ground-name ties
N = 14

def solve(M, b):
    n = len(M)
    A = [row[:] + [b[i]] for i, row in enumerate(M)]
    for c in range(n):
        piv = max(range(c, n), key=lambda r: abs(A[r][c]))
        A[c], A[piv] = A[piv], A[c]
        pv = A[c][c]
        if abs(pv) < 1e-300: pv = A[c][c] = 1e-300
        for r in range(n):
            if r == c: continue
            f = A[r][c]/pv
            for k in range(c, n+1): A[r][k] -= f*A[c][k]
    return [A[i][n]/A[i][i] for i in range(n)]

def base_matrix():
    M = [[0.0]*N for _ in range(N)]
    b = [0.0]*N
    def g(x, y, gv):
        M[x][x] += gv; M[y][y] += gv
        M[x][y] -= gv; M[y][x] -= gv
    # source: ideal 15 V at inp_v1 (stiff Norton)
    M[0][0] += 1e4; b[0] += 1e4*15.0
    # label leads
    g(0,1,LEAD); g(1,2,LEAD)          # INP
    g(3,4,LEAD); g(4,5,LEAD); g(4,6,LEAD)   # OUT
    g(7,8,LEAD); g(8,9,LEAD); g(8,10,LEAD)  # ADJ
    # ground ties
    for k in (11, 12, 13):
        M[k][k] += GTIE
    # resistors
    g(5, 9, 1.0/240.0)     # r1 OUT<->ADJ
    g(10, 12, 1.0/1500.0)  # r2 ADJ<->GND
    g(6, 13, 1.0/100.0)    # rl OUT<->GND
    return M, b

def stamp_reg(x, IoutLast, tripped):
    M, b = base_matrix()
    vin = x[2]; voutPrev = x[3]; vadj = x[7]
    gndV = vadj
    def gst(x_, y_, gv):
        M[x_][x_] += gv; M[y_][y_] += gv
        M[x_][y_] -= gv; M[y_][x_] -= gv
    def rhs(k, v):
        b[k] += v
    if tripped:
        gst(2, 3, 1e-6)
        gq = 5e-3*0.1/max(abs(vin-gndV), 0.5)
        gst(2, 3, gq)
        return M, b, 0.0, 0.0
    vd = vin - voutPrev
    if vd > 42.0:   # RegVdmaxV 40 + 2
        gst(2, 3, 1e-6)
        return M, b, 0.0, 0.0
    vtarget = vadj + 1.25
    iload = max(0.0, IoutLast)
    ilim = 2.2
    vdrop = 1.9 + iload*0.35
    vceil = vin - vdrop
    vrefRail = vtarget
    if voutPrev - vin > 0.7:   # deep reverse -> off
        gst(2, 3, 1e-6)
        gq = 5e-3*0.1/max(abs(vin-gndV), 0.5)
        gst(2, 3, gq)
        back = voutPrev - vin
        xcapB = max(40.0, min(90.0, math.log(1e6/1e-12)))
        vlinB = back if back < xcapB*0.02585 else xcapB*0.02585
        iOpB = 1e-12*(math.exp(vlinB/0.02585)-1.0)
        gB = iOpB/0.02585 + 1e-9
        vdOpB = vlinB - iOpB/gB
        gst(2, 3, gB)
        rhs(3, gB*vdOpB); rhs(2, -gB*vdOpB)
        return M, b, 0.0, 0.0
    if iload < 3.5e-3:
        excess = 3.5e-3 - iload
        vrefRail = vtarget + excess*250.0
        if vrefRail > vceil: vrefRail = vceil
    vtgt = vrefRail
    if vtgt > vceil: vtgt = vceil
    vfloor = vadj - 0.7
    if vtgt < vfloor: vtgt = vfloor
    rout = 0.013
    gOut = 1.0/rout
    iHist = gOut*vtgt
    # R82.16 i_pred law: the crop answers the LOAD's demand at the
    # target, predicted from the committed operating point.
    vRef = voutPrev if voutPrev > 0.1 else 0.1
    iAtTgt = iload * vtgt / vRef if iload > 0.0 else 0.0
    crop = False
    if iAtTgt > ilim and voutPrev <= vtgt:
        gOut = min(gOut, 1e-3)
        iHist = ilim + gOut*voutPrev
        crop = True
    back = voutPrev - vin
    if back > 0.7:
        gr = 0.02*math.exp((back-0.7)*4.0)
        if gr > 5.0: gr = 5.0
        gOut += gr
        iHist += gr*(vin+0.7)
    M[3][3] += gOut          # the engine stamps the Norton diag directly
    rhs(3, iHist)
    gq = 5e-3/max(abs(vin-gndV), 0.5)
    gst(2, 3, gq)            # Iq In->Out (class 1)
    dvo = abs(voutPrev - vadj)
    ga = min(5e-5/max(dvo, 0.1), 0.01)
    gst(7, 3, ga)            # Iadj bias Adj->Out
    return M, b, gOut, iHist, crop

x = [0.0]*N
IoutLast = 0.0
tripped = False
nodeMx = 0.0
for step in range(40):
    res = stamp_reg(x, IoutLast, tripped)
    if step == 0:
        Mr, br = res[0], res[1]
        for i in range(N):
            print(f"  row{i}: " + " ".join(
                f"{Mr[i][j]:.4g}" for j in range(N))
                + f" | b={br[i]:.4g}")
    M, b, gOut, iHist = res[0], res[1], res[2], res[3]
    crop = res[4] if len(res) > 4 else False
    xn = solve(M, b)
    x = xn
    for k in range(N):
        if x[k] > nodeMx: nodeMx = x[k]
    iout = iHist - gOut*x[3]
    IoutLast = iout
    if step >= 30:
        print(f"s{step}: vout_u={x[3]:.6g} vout_bus={x[4]:.6g} "
              f"vadj_u={x[7]:.6g} iout={iout:.6g} vin_u={x[2]:.6g} "
              f"crop={crop}")
print(f"nodeMx={nodeMx:.6g}  (engine witness: 185.3)")
print(f"Vload(rl)={(x[6]-x[13]):.6g}  (engine: 9.775; band 8.8-9.5)")
