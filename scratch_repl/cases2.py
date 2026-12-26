"""Case runners v2: reproduce each failing self-test with the numpy replica.
Run: python3 cases2.py <case|all>
"""
import sys
import numpy as np
from plsim import (Sim, resistor, cap, inductor, diode, vsource_dc,
                    vsource_sine, SwReg, Tl431, IsoDcDc, FlyModule, Opto,
                    LinReg, flyback_xfmr)

PR = 3.4e-3  # probe lead resistance (10mm / 10mil copper)


def net(sim, members):
    """members: list of node keys sharing one label net -> probe bus node."""
    probe = sim.node('net:' + members[0] + str(len(sim.key2node)))
    for nm in members:
        sim.add(resistor(sim, nm, None, PR)) if False else None
    return probe


def join(sim, label, members, r=PR):
    """Create/reuse a probe node for `label` and tie each member node to it."""
    key = 'probe:' + label
    probe = sim.node(key)
    g = 1.0 / r
    for nm in members:
        i = sim.node(nm)
        def mk(i=i, probe=probe, g=g):
            def stamp(s, G, bb, x, h):
                G[i, i] += g; G[probe, probe] += g
                G[i, probe] -= g; G[probe, i] -= g
            return {'stamp': stamp}
        sim.add(mk())
    return probe


def anchor_gnd(sim, gnd_members):
    """The gnd symbol: tie the GND net to the datum (engine grounds
    stamp probe:GND against node 0 — a dangling 1e9 shunt on the probe
    alone leaves the whole ground net floating vs the datum)."""
    p = join(sim, 'GND', gnd_members)
    i = sim.key2node[p] if isinstance(p, str) else p
    probe = sim.key2node['probe:GND']
    g = 1e9
    def stamp(s, G, bb, x, h):
        s.stamp_g(G, probe, 0, g)
    sim.add({'stamp': stamp})
    return probe


# --------------------------------------------------------------- SW-A
def sw_a(hdt=1.0):
    s = Sim()
    s.hmax = hdt / (24 * 150e3)
    s.march = True   # catch diode joins the engine's march gate
    s.add(vsource_dc(s, 'VP', 'GN', 12.0))
    s.add(cap(s, 'INP', 'GN2', 470e-6))
    u = SwReg(s, 'INP', 'FB', 'SWN', 'GN3', dict(
        ilim=4.5, vfb=1.23, vout=5.0, fsw=150e3, vsat=1.16, iq=5e-3,
        iqop=17.5e-3, adjSw=False))
    s.add(u)
    s.add(diode(s, 'CGA', 'SWN', Is=5.912e-6, n=1.0, rs=0.0618,
            cj0=377e-12, vj0=0.7, mexp=0.333, bv=40.0, rdyn=2.0,
            leak_a=2e-3, vrrm=40.0))
    s.add(inductor(s, 'SWN', 'OUTL', 47e-6, dcr=0.05))
    s.add(cap(s, 'OUTL', 'GN4', 220e-6))
    s.add(resistor(s, 'OUTL', 'GN5', 5.0))
    join(s, 'INP', ['VP', 'INP'], r=1e-7)
    join(s, 'FBOUT', ['FB', 'OUTL'], r=1e-7)  # fixed part: FB tied to OUT
    g = anchor_gnd(s, ['GN', 'GN2', 'GN3', 'GN4', 'GN5', 'CGA'])
    vmax, vmin = -1e9, 1e9
    v = 0.0
    for i in range(12):
        s.step(0.001)
        v = s.x[s.key2node['OUTL']] - s.x[s.key2node['GN4']]
        if i >= 3:
            sw = s.x[s.key2node['SWN']] - s.x[s.key2node['GN3']]
            vmax = max(vmax, sw); vmin = min(vmin, sw)
    # fine scan: 2us steps to de-alias the meter sampling
    vmaxf, vminf = -1e9, 1e9
    s.hmax = 2e-6
    for i in range(300):
        s.step(0.000002)
        sw = s.x[s.key2node['SWN']] - s.x[s.key2node['GN3']]
        vmaxf = max(vmaxf, sw); vminf = min(vminf, sw)
    return dict(v=v, coarse=(round(vmin, 3), round(vmax, 3)),
                fine=(round(vminf, 3), round(vmaxf, 3)), duty=u.Duty)


# --------------------------------------------------------------- SW-O
def sw_o(swo_fix=False, hdt=1.0):
    s = Sim()
    s.hmax = hdt / (24 * 1.4e6)
    s.add(vsource_dc(s, 'VP', 'GN', 12.0))
    s.add(cap(s, 'INP', 'GN2', 470e-6))
    u = SwReg(s, 'INP', 'FB', 'SWN', 'GN3', dict(
        ilim=3.8, vfb=0.8, vout=3.2, fsw=1.4e6, vsat=0.35, iq=2e-3,
        iqop=4e-3, adjSw=True, sync=True, vsatls=0.18, burstDuty=0.02,
        kiMult=8.0, uvlo=2.7, uvloHys=0.33, softms=2.0, swo_fix=swo_fix))
    ind = inductor(s, 'SWN', 'OUTL', 47e-6, dcr=0.05)
    u.p['swL_state'] = ind['state']   # R82.6: true-iL ZCD latch
    s.add(u)
    s.add(ind)
    s.add(cap(s, 'OUTL', 'GN4', 220e-6))
    s.add(resistor(s, 'OUTL', 'GN5', 220.0))
    s.add(resistor(s, 'OUTL', 'FBM', 3000.0))
    s.add(resistor(s, 'FBM', 'GN6', 1000.0))
    join(s, 'INP', ['VP', 'INP'], r=1e-7)
    join(s, 'FB', ['FBM', 'FB'], r=1e-7)
    anchor_gnd(s, ['GN', 'GN2', 'GN3', 'GN4', 'GN5', 'GN6'])
    sawBurst = False; v = 0.0
    for i in range(200):
        s.step(0.0001)
        v = s.x[s.key2node['OUTL']] - s.x[s.key2node['GN4']]
        if not u.BurstOn:
            sawBurst = True
    return dict(v=round(v, 4), sawBurst=sawBurst, duty=round(u.Duty, 4),
                burst=u.BurstOn, iswAvg=round(u.IswAvg, 4),
                fscale=round(u.FreqScale, 3), integ=round(u.Integ, 4))


# --------------------------------------------------------------- SW-C
def sw_c(swc_fix=False, hdt=1.0, steps=12):
    s = Sim()
    s.hmax = hdt / (24 * 150e3)
    s.march = True   # catch diode joins the engine's march gate
    s.add(vsource_dc(s, 'VP', 'GN', 12.0))
    s.add(cap(s, 'INP', 'GN2', 470e-6))
    u = SwReg(s, 'INP', 'FB', 'SWN', 'GN3', dict(
        ilim=4.5, vfb=1.23, vout=5.0, fsw=150e3, vsat=1.16, iq=5e-3,
        iqop=17.5e-3, adjSw=False, swc_fix=swc_fix))
    s.add(u)
    s.add(diode(s, 'CGA', 'SWN', Is=5.912e-6, n=1.0, rs=0.0618,
            cj0=377e-12, vj0=0.7, mexp=0.333, bv=40.0, rdyn=2.0,
            leak_a=2e-3, vrrm=40.0))
    s.add(inductor(s, 'SWN', 'OUTL', 47e-6, dcr=0.05))
    s.add(cap(s, 'OUTL', 'GN4', 220e-6))
    s.add(resistor(s, 'OUTL', 'GN5', 1.0))
    join(s, 'INP', ['VP', 'INP'], r=1e-7)
    join(s, 'FBOUT', ['FB', 'OUTL'], r=1e-7)
    anchor_gnd(s, ['GN', 'GN2', 'GN3', 'GN4', 'GN5', 'CGA'])
    vmin = 1e9; vmax = -1e9
    for i in range(steps):
        s.step(0.001)
        v = s.x[s.key2node['OUTL']] - s.x[s.key2node['GN4']]
        vmin = min(vmin, v); vmax = max(vmax, v)
    return dict(v=round(v, 4), vmin=round(vmin, 3), vmax=round(vmax, 3),
                fscale=round(u.FreqScale, 4), iswAvg=round(u.IswAvg, 3),
                iswLast=round(u.IswLast, 3), duty=round(u.Duty, 4),
                cyc=u.CycTrip, tj=round(u.Tj, 1))


# --------------------------------------------------------------- RG-J
def rg_j(march=True):
    """AMS1117-5.0 dropout knee: 5.6 V in, 10-ohm load, ilim 1 A.
    Owner R82 build: vout rockets to 10.92 with march=14 d=6.318 —
    suspected crop<->live limit cycle under the extended march gate."""
    s = Sim()
    s.hmax = 0.01
    s.march = march
    s.add(vsource_dc(s, 'VP', 'GN', 5.6))
    s.add(resistor(s, 'OUTL', 'GN2', 10.0))
    u = LinReg(s, 'INP', 'GN3', 'OUTL', dict(
        vout=5.0, ilim=1.10, vdrop0=0.95, rseries=0.20, rout=0.020,
        iq=5e-3))
    s.add(u)
    join(s, 'INP', ['VP', 'INP'])
    anchor_gnd(s, ['GN', 'GN2', 'GN3'])
    for i in range(30):
        s.step(0.01)
    v = s.x[s.key2node['OUTL']] - s.x[s.key2node['GN2']]
    return dict(v=round(v, 4), iout=round(u.IoutLast, 4),
                march=s.march)


# --------------------------------------------------------------- RG-Q
def rg_q(cap_uf=0.0, adj_fix=False):
    s = Sim()
    s.hmax = 1e-4 if cap_uf == 0 else 1.0 / (200 * 50)
    s.march = bool(adj_fix)   # preview: engine march gate extended to class 9
    s.add(vsource_sine(s, 'VP', 'GN', 0.0, 325.0, 50.0))
    u = FlyModule(s, 'FL', 'FN', 'FO', 'FG', adj_fix=adj_fix)
    s.add(u)
    s.add(resistor(s, 'RLO', 'RLOG', 12.0))
    s.add(resistor(s, 'RBO', 'RBG', 10e6))
    if cap_uf > 0:
        s.add(cap(s, 'COO', 'COG', cap_uf * 1e-6))
    join(s, 'L', ['VP', 'FL'])
    join(s, 'GND', ['GN', 'FN', 'RBG'])
    join(s, 'OUT', ['FO', 'RLO', 'COO'])
    join(s, 'OGND', ['FG', 'RLOG', 'RBO', 'COG'])
    anchor_gnd(s, ['GN', 'FN', 'RBG'])
    for i in range(20):
        s.step(0.005)
    outN = s.key2node['FO']; ogN = s.key2node['FG']
    return dict(v=round(s.x[outN] - s.x[ogN], 4),
                vin_abs=round(s.x[s.key2node['FL']], 3),
                iin=round(u.IinLast, 4), vac_peak=round(u.VacPeak, 1),
                softF=round(u.SoftT / 30e-3, 2), tj=round(u.Tj, 1))


# --------------------------------------------------------------- RG-M
def rg_m(k_fix=False, fix_fixture=False):
    s = Sim()
    s.hmax = 0.01
    s.march = True   # preview of the recommended class-7 march gate
    s.add(vsource_dc(s, 'VP', 'GN', 12.0))
    s.add(resistor(s, 'RF1', 'RF2', 1000.0))
    u = Tl431(s, 'UK', 'UR', 'UA', k_fix=k_fix)
    s.add(u)
    s.add(resistor(s, 'R11', 'R12', 10000.0))
    s.add(resistor(s, 'R21', 'R22', 10000.0))
    join(s, 'INP', ['VP', 'RF1'])
    join(s, 'K', ['RF2', 'UK', 'R11'])
    join(s, 'REF', ['UR', 'R12', 'R21'])
    join(s, 'A', ['UA', 'R22'])       # fixture: r2 bottom -> A (floating anode, engine as-is)
    if fix_fixture:
        # TEST-WIRING FIX: the engine RG-M sheet leaves the A net floating
        # (labels A only on tl431.a and r2.2) — with GMIN the whole K/REF/A
        # chain floats to +12 and vkPrev<2 starves the part forever, so no
        # live-branch engine fix can ever engage. Ground the anode.
        join(s, 'GND', ['UA', 'R22'])
    anchor_gnd(s, ['GN'])
    for i in range(30):
        s.step(0.01)
    return dict(vk=round(s.x[s.key2node['UK']] - s.x[s.key2node['UA']], 9),
                ik=round(u.IoutLast, 6), starved=u.starved)


# --------------------------------------------------------------- RG-T
def rg_t(a_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.add(vsource_dc(s, 'VP', 'GN', 5.0))
    s.add(resistor(s, 'RL1', 'RL2', 390.0))
    u = Opto(s, 'OA', 'OK', 'OC', 'OE', fix=a_fix)
    s.add(u)
    s.add(resistor(s, 'RP1', 'RP2', 1000.0))
    join(s, 'P5', ['VP', 'RL1', 'RP1'])
    join(s, 'ALED', ['RL2', 'OA'])
    join(s, 'C', ['OC', 'RP2'])
    join(s, 'GND', ['GN', 'OK', 'OE'])
    anchor_gnd(s, ['GN', 'OK', 'OE'])
    for i in range(30):
        s.step(0.01)
    return dict(vce=round(s.x[s.key2node['OC']] - s.x[s.key2node['OE']], 4),
                vled=round(s.x[s.key2node['OA']] - s.x[s.key2node['OK']], 4),
                ifled=u.IledLast, icol=round(u.IcolLast, 5))


# --------------------------------------------------------------- RG-O
def rg_o(adj_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.march = bool(adj_fix)   # preview: engine march gate extended to class 8
    s.add(vsource_dc(s, 'VP', 'GN', 5.0))
    u = IsoDcDc(s, 'UI', 'UG', 'UO', 'UG2', adj_fix=adj_fix)
    s.add(u)
    s.add(resistor(s, 'RLO', 'RLOG', 25.0))
    s.add(resistor(s, 'RBO', 'RBG', 10e6))
    join(s, 'INP', ['VP', 'UI'])
    join(s, 'GND', ['GN', 'UG', 'RBG'])
    join(s, 'ISO', ['UO', 'RLO'])
    join(s, 'ISO0', ['UG2', 'RLOG', 'RBO'])
    anchor_gnd(s, ['GN', 'UG', 'RBG'])
    for i in range(30):
        s.step(0.01)
    return dict(v=round(s.x[s.key2node['UO']] - s.x[s.key2node['UG2']], 4),
                vout_abs=s.x[s.key2node['UO']], iout=round(u.IoutLast, 4))


# --------------------------------------------------------------- RG-H2
def rg_h2(bf_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.march = bool(bf_fix)   # preview: off-reg diode companion needs the march
    s.add(vsource_dc(s, 'VP', 'GN', -12.0))
    u = LinReg(s, 'UI', 'UA', 'UO', dict(
        vout=5.0, ilim=2.2, vdrop0=1.5, rseries=0.35, rout=0.009,
        iq=5e-3, rth=50.0, tau=8.0, tshut=150.0), bf_fix=bf_fix)
    s.add(u)
    s.add(resistor(s, 'RLO', 'RLOG', 24.0))
    join(s, 'INP', ['VP', 'UI'])
    join(s, 'GND', ['UA'])            # engine fixture: GND label on the part's ground pin
    join(s, 'OUTN', ['UO', 'RLO'])
    join(s, 'GND', ['GN', 'RLOG'])
    anchor_gnd(s, ['GN', 'RLOG'])
    for i in range(30):
        s.step(0.01)
    return dict(v=round(s.x[s.key2node['UO']] - s.x[s.key2node['RLOG']], 4),
                tj=round(u.Tj, 1), tripped=u.Tripped)


if __name__ == '__main__':
    which = sys.argv[1] if len(sys.argv) > 1 else 'all'
    if which in ('all', 'swa'):
        print('SW-A:', sw_a())
    if which in ('all', 'swo'):
        print('SW-O:', sw_o())
    if which in ('all', 'swc'):
        print('SW-C:', sw_c())
    if which in ('all', 'rgq'):
        print('RG-Q as-is  :', rg_q())
        print('RG-Q +220uF :', rg_q(cap_uf=220.0))
    if which in ('all', 'rgm'):
        print('RG-M:', rg_m())
    if which in ('all', 'rgt'):
        print('RG-T:', rg_t())
    if which in ('all', 'rgo'):
        print('RG-O:', rg_o())
    if which in ('all', 'rgh2'):
        print('RG-H2:', rg_h2())
