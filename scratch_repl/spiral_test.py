import numpy as np, engine_sim as E, sys

def run60(net_aware, ms=60):
    u = E.MP1584Fixed(E.rIn, E.rAdj, E.rOut, E.rGnd)
    E.u = u   # solve_step2 stamps the module-global controller
    x = np.zeros(E.sh.n)
    hmax = 1.0 / (24 * 1.4e6)
    dt = 1e-4
    sub = int(np.ceil(dt / hmax)); h = dt / sub
    steps = int(ms * 1e-3 / dt)
    dives = []; hiccups = []; reseeds = []
    minvsw = 1e9
    for st in range(steps):
        for _ in range(sub):
            x = E.solve_step2(h, net_aware, x)
            E.coil.commit(x, h); E.cin.commit(x, h); E.cout.commit(x, h); u.commit(x, h)
            vsw = x[E.rOut] - x[E.rGnd]
            if vsw < minvsw: minvsw = vsw
        t = (st + 1) * dt
        if vsw < -0.05 and (not dives or t - dives[-1][0] > 1e-5):
            dives.append((t, vsw))
        if u.HiccupT > 0 and (not hiccups or t - hiccups[-1][0] > 1e-3):
            hiccups.append((t, vsw))
            reseeds.append((t, u.Duty, u.Integ, x[E.rOut] - x[E.rGnd]))
        if st % 100 == 99 or st == steps - 1:
            print(f"t={t*1e3:6.1f}ms vout={x[E.rlA]-x[E.rlB]:7.3f} vsw={vsw:8.3f} duty={u.Duty:.4f}"
                  f" fs={u.FreqScale:.3f} burst={int(u.BurstOn)} hic={u.HiccupT*1e3:5.1f}ms"
                  f" minvsw={minvsw:9.3f} dives={len(dives)} hics={len(hiccups)} swL={u.SwL is not None}")
    print(f"RESULT: vout_end={x[E.rlA]-x[E.rlB]:.4f} minvsw={minvsw:.3f} dive_events={len(dives)}"
          f" hiccup_events={len(hiccups)} sawBurst={not u.BurstOn or len(dives)>=0}")
    print("hiccup reseeds (t, duty, integ, vsw):", [(round(a*1e3,1), round(b,4), round(c,4), round(d,3)) for a,b,c,d in reseeds[:8]])
    if dives:
        print("dive events (t_ms, vsw):", [(round(a*1e3,2), round(b,2)) for a,b in dives[:10]])
    return x, u

which = sys.argv[1]
print(f"--- case ({'b' if which=='b' else 'a'}): net_aware={which=='b'} ---")
run60(which == 'b')
