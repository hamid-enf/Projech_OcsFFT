"""Case runners: reproduce each failing self-test with the numpy replica,
then evaluate the proposed fix. Run: python3 cases.py <case>
"""
import sys
import numpy as np
from plsim import (Sim, resistor, cap, inductor, diode, vsource_dc,
                    vsource_sine, SwReg, Tl431, IsoDcDc, FlyModule, Opto,
                    LinReg, flyback_xfmr)

PR = 3.4e-3  # probe lead resistance per label (10mm/10mil copper)


def bus(sim, names, label):
    """Join nodes via a probe-bus vertex with lead resistors."""
    probe = sim.node('probe:' + label)
    for nm in names:
        n = sim.node(nm)
        sim.add(resistor(sim, nm, 'probe:' + label, PR))
    return probe


# --------------------------------------------------------------- SW-A
def sw_a(fix):
    """LM2596-5.0 12->5 @5ohm + SW voltmeter. Meter aliasing check."""
    s = Sim()
    s.hmax = 1.0 / (24 * 150e3)
    src = vsource_dc(s, 'V+', 'GND', 12.0); s.add(src)
    cin = cap(s, 'INP', 'GND', 470e-6); s.add(cin)
    u = SwReg(s, 'INP', 'FB', 'SW', 'GND', dict(
        ilim=4.5, vfb=1.23, vout=5.0, fsw=150e3, vsat=1.16, iq=5e-3,
        iqop=17.5e-3, adjSw=False))
    s.add(u)
    d = diode(s, 'CGA', 'SW', Is=5.912e-6, n=1.0, rs=0.0618)  # catch: A=GND K=SW
    s.add(d)
    s.add(resistor(s, 'CGA', 'GND', 1e-9))  # tie the catch anode to GND net
    s.add(inductor(s, 'SW', 'OUTL', 47e-6, dcr=0.05))
    s.add(cap(s, 'OUTL', 'GND', 220e-6))
    rl = s.add(resistor(s, 'OUTL', 'GND', 5.0))
    # label nets
    bus(s, ['V+', 'INP'], 'INP')
    bus(s, ['FB', 'OUTL'], 'FBOUT')          # fixed part: fb tied to OUT
    bus(s, ['GND', 'CGA'], 'GNDNET')
    s.add(resistor(s, 'GND', 'zz_datum', 1e-9))  # gnd symbol anchors GND
    vm = s.node('vm1'); s.key2node['vm.1'] = vm
    s.key2node.setdefault('vm.2', 0)
    # vm: SW .. GND
    readings = []
    for i in range(12):
        s.step(0.001)
        if i >= 3:
            readings.append(s.x[s.key2node['INP_probe_or']if False else 0])
    # sample the meter: node SW-net voltage minus GND
    sw_node = s.key2node['SW']
    gnd_node = s.key2node['GND']
    return s, u


# --------------------------------------------------------------- SW-O
def sw_o(burst_fix=False):
    """MP1584 sync buck, 220 ohm, PFM burst. Expect ~3.2V + sawBurst."""
    s = Sim()
    s.hmax = 1.0 / (24 * 1.4e6)
    s.add(vsource_dc(s, 'V+', 'GND', 12.0))
    s.add(cap(s, 'INP', 'GND', 470e-6))
    u = SwReg(s, 'INP', 'FB', 'SW', 'GND', dict(
        ilim=3.8, vfb=0.8, vout=3.2, fsw=1.4e6, vsat=0.35, iq=2e-3,
        iqop=4e-3, adjSw=True, sync=True, vsatls=0.18, burstDuty=0.02,
        kiMult=8.0, uvlo=2.7, uvloHys=0.33, softms=2.0))
    s.add(u)
    s.add(inductor(s, 'SW', 'OUTL', 47e-6, dcr=0.05))
    s.add(cap(s, 'OUTL', 'GND', 220e-6))
    s.add(resistor(s, 'OUTL', 'GND', 220.0))
    s.add(resistor(s, 'OUTL', 'FBM', 3000.0))
    s.add(resistor(s, 'FBM', 'GND', 1000.0))
    bus(s, ['V+', 'INP'], 'INP')
    bus(s, ['FBM', 'FB'], 'FB')
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    sawBurst = False
    v = 0.0
    for i in range(200):
        s.step(0.0001)
        v = s.V('OUTL') - s.V('GND')
        if not u.BurstOn:
            sawBurst = True
    return dict(v=v, sawBurst=sawBurst, duty=u.Duty, burst=u.BurstOn,
                iswAvg=u.IswAvg, fscale=u.FreqScale)


# --------------------------------------------------------------- SW-C
def sw_c():
    """LM2596-5.0 into 1 ohm: expect foldback (fscale floor)."""
    s = Sim()
    s.hmax = 1.0 / (24 * 150e3)
    s.add(vsource_dc(s, 'V+', 'GND', 12.0))
    s.add(cap(s, 'INP', 'GND', 470e-6))
    u = SwReg(s, 'INP', 'FB', 'SW', 'GND', dict(
        ilim=4.5, vfb=1.23, vout=5.0, fsw=150e3, vsat=1.16, iq=5e-3,
        iqop=17.5e-3, adjSw=False))
    s.add(u)
    s.add(diode(s, 'CGA', 'SW', Is=5.912e-6, n=1.0, rs=0.0618))
    s.add(resistor(s, 'CGA', 'GND', 1e-9))
    s.add(inductor(s, 'SW', 'OUTL', 47e-6, dcr=0.05))
    s.add(cap(s, 'OUTL', 'GND', 220e-6))
    s.add(resistor(s, 'OUTL', 'GND', 1.0))
    bus(s, ['V+', 'INP'], 'INP')
    bus(s, ['FB', 'OUTL'], 'FBOUT')
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    for i in range(12):
        s.step(0.001)
    return dict(v=s.V('OUTL') - s.V('GND'), fscale=u.FreqScale,
                iswAvg=u.IswAvg, iswLast=u.IswLast, duty=u.Duty,
                cyc=u.CycTrip)


# --------------------------------------------------------------- RG-Q
def rg_q(cap_uf=0.0, adj_fix=False):
    """acdc-flyback-12 on SINE 325/50 + 12ohm + 10M bleed."""
    s = Sim()
    s.hmax = 1e-4 if cap_uf == 0 else 1 / (200 * 50)
    s.add(vsource_sine(s, 'VL', 'GN', 0.0, 325.0, 50.0))
    u = FlyModule(s, 'FL', 'FN', 'FO', 'FG')
    s.add(u)
    s.add(resistor(s, 'FO', 'FGX', 12.0))
    s.add(resistor(s, 'FGX', 'GNX', 10e6))
    if cap_uf > 0:
        s.add(cap(s, 'FO', 'FGX', cap_uf * 1e-6))
    bus(s, ['VL', 'FL'], 'L')
    bus(s, ['GN', 'FN', 'GNX'], 'GND')
    bus(s, ['FO', 'FGX'], 'OUT') if False else bus(s, ['FO'], 'OUTB')
    s.add(resistor(s, 'FGX', 'OGNDB', 1e-9))
    s.add(resistor(s, 'GN', 'zz', 1e-9))
    for i in range(20):
        s.step(0.005)
    return dict(v=s.x[s.key2node['FO']] - s.x[s.key2node['FGX']],
                vin_abs=s.x[s.key2node['FL']], iin=u.IinLast,
                vac_peak=u.VacPeak, softF=u.SoftT / 30e-3)


# --------------------------------------------------------------- RG-M
def rg_m(k_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.add(vsource_dc(s, 'V+', 'GND', 12.0))
    s.add(resistor(s, 'V+', 'KX', 1000.0))
    u = Tl431(s, 'KX', 'REFX', 'AX')
    s.add(u)
    s.add(resistor(s, 'KX', 'REFX', 10000.0))
    s.add(resistor(s, 'REFX', 'AX', 10000.0))
    bus(s, ['V+', 'KX'], 'INP') if False else None
    s.add(resistor(s, 'AX', 'GND', 1e-9))   # AS-IS fixture: A net -> GND? (fixture ties A floating; engine test ties via label A)
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    for i in range(30):
        s.step(0.01)
    return dict(vk=s.x[s.key2node['KX']] - s.x[s.key2node['AX']],
                ik=u.IoutLast)


# --------------------------------------------------------------- RG-T
def rg_t(a_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.add(vsource_dc(s, 'P5', 'GND', 5.0))
    s.add(resistor(s, 'P5', 'AL', 390.0))
    u = Opto(s, 'AL', 'KG', 'CX', 'EX')
    s.add(u)
    s.add(resistor(s, 'P5', 'CX', 1000.0))
    s.add(resistor(s, 'EX', 'GND', 1e-9))
    s.add(resistor(s, 'KG', 'GND', 1e-9))
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    for i in range(30):
        s.step(0.01)
    return dict(vce=s.x[s.key2node['CX']] - s.x[s.key2node['EX']],
                vled=s.x[s.key2node['AL']] - s.x[s.key2node['KG']],
                ifled=u.IledLast, icol=u.IcolLast)


# --------------------------------------------------------------- RG-O
def rg_o(adj_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.add(vsource_dc(s, 'V+', 'GND', 5.0))
    u = IsoDcDc(s, 'VI', 'VG', 'VO', 'VGX')
    s.add(u)
    s.add(resistor(s, 'VO', 'VOX', 25.0))
    s.add(resistor(s, 'VOX', 'VIX', 10e6))
    s.add(resistor(s, 'VIX', 'VG', 1e-9))
    bus(s, ['V+', 'VI'], 'INP')
    bus(s, ['VG', 'VIX'], 'GNDI')
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    for i in range(30):
        s.step(0.01)
    return dict(v=s.x[s.key2node['VO']] - s.x[s.key2node['VOX']],
                vout_abs=s.x[s.key2node['VO']], iout=u.IoutLast)


# --------------------------------------------------------------- RG-H2
def rg_h2(bf_fix=False):
    s = Sim()
    s.hmax = 0.01
    s.add(vsource_dc(s, 'VIN', 'GND', -12.0))
    u = LinReg(s, 'VI', 'ADJG', 'VO', dict(
        vout=5.0, ilim=2.2, vdrop0=1.5, rseries=0.35, rout=0.009,
        iq=5e-3, rth=50.0, tau=8.0, tshut=150.0))
    s.add(u)
    s.add(resistor(s, 'VO', 'VL', 24.0))
    bus(s, ['VIN', 'VI'], 'INP')
    bus(s, ['ADJG', 'GND'], 'ADJ')   # adj tied to gnd (fixed part)
    s.add(resistor(s, 'GND', 'zz', 1e-9))
    for i in range(30):
        s.step(0.01)
    return dict(v=s.x[s.key2node['VO']] - s.x[s.key2node['VL']],
                tripped=u.Tripped, tj=u.Tj)


if __name__ == '__main__':
    which = sys.argv[1] if len(sys.argv) > 1 else 'all'
    if which in ('all', 'swo'):
        print('SW-O as-is :', sw_o())
    if which in ('all', 'swc'):
        print('SW-C as-is :', sw_c())
    if which in ('all', 'rgq'):
        print('RG-Q as-is :', rg_q())
        print('RG-Q +470u :', rg_q(cap_uf=470.0))
    if which in ('all', 'rgm'):
        print('RG-M as-is :', rg_m())
    if which in ('all', 'rgt'):
        print('RG-T as-is :', rg_t())
    if which in ('all', 'rgo'):
        print('RG-O as-is :', rg_o())
    if which in ('all', 'rgh2'):
        print('RG-H2 as-is:', rg_h2())
