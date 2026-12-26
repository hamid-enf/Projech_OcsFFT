import numpy as np, engine_sim as E, sys

def run_hic(net_aware, ms=25):
    u = E.MP1584Fixed(E.rIn, E.rAdj, E.rOut, E.rGnd)
    E.u = u
    x = np.zeros(E.sh.n)
    hmax = 1.0 / (24 * 1.4e6)
    dt = 1e-4
    sub = int(np.ceil(dt / hmax)); h = dt / sub
    steps = int(ms * 1e-3 / dt)
    fired = False
    minvsw = 1e9; dives = 0; prev_vsw = 0.0
    hic_done = False
    for st in range(steps):
        t = st * dt
        if not fired and t >= 5e-3:
            u.HiccupT = 16e-3; u.FaultT = 0.011; u.SwInit = False
            fired = True
            print(f"[t={t*1e3:.1f}ms] forced hiccup injected (HiccupT=16ms, SwInit=False)")
        for _ in range(sub):
            x = E.solve_step2(h, net_aware, x)
            E.coil.commit(x, h); E.cin.commit(x, h); E.cout.commit(x, h); u.commit(x, h)
            vsw = x[E.rOut] - x[E.rGnd]
            if vsw < minvsw: minvsw = vsw
        if u.HiccupT <= 0 and fired and not hic_done:
            hic_done = True
            print(f"[t={t*1e3:.1f}ms] hiccup expired -> DCM wake phase begins (vout={x[E.rlA]-x[E.rlB]:.3f})")
        if vsw < -0.05 and prev_vsw >= -0.05:
            dives += 1
            print(f"[t={t*1e3:.2f}ms] DIVE vsw={vsw:.2f} (iL={E.coil.Iprev*1e6:.1f}uA) duty={u.Duty:.4f} fs={u.FreqScale:.3f}")
        prev_vsw = vsw
        if st % 25 == 24:
            print(f"t={t*1e3:6.1f}ms vout={x[E.rlA]-x[E.rlB]:7.3f} vsw={vsw:9.3f} duty={u.Duty:.4f}"
                  f" fs={u.FreqScale:.3f} burst={int(u.BurstOn)} hic={u.HiccupT*1e3:5.1f}ms"
                  f" minvsw={minvsw:10.3f} iL={E.coil.Iprev*1e3:7.4f}mA swL={int(u.SwL is not None)} sign={u.SwLSign}")
    print(f"RESULT: vout_end={x[E.rlA]-x[E.rlB]:.4f} minvsw={minvsw:.3f} dive_events={dives} fs_end={u.FreqScale:.3f}")

which = sys.argv[1]
print(f"--- case ({which}): net_aware={which=='b'} ---")
run_hic(which == 'b')
