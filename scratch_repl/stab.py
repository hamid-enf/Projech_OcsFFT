"""Steady-harness validation: fixes must hold under finer dt and the
full 25xStep(1ms) engine window; regression sweep of all RG fixes.
Run: python3 stab.py
"""
import numpy as np
import cases2 as C

def ok(name, cond):
    print(("  PASS " if cond else "  FAIL ") + name)

print("== regression sweep (fixes, steady dt) ==")
m = C.rg_m(k_fix=True, fix_fixture=True)
ok(f"RG-M  vk={m['vk']} ik={m['ik']}", 5.0 < m['vk'] < 5.15 and 0.005 < m['ik'] < 0.008)
t = C.rg_t(a_fix=True)
ok(f"RG-T  vce={t['vce']}", 0.10 < t['vce'] < 0.20)
o = C.rg_o(adj_fix=True)
ok(f"RG-O  v={o['v']}", 4.6 < o['v'] < 5.1)
q = C.rg_q(adj_fix=True)
ok(f"RG-Q  v={q['v']}", 11.0 < q['v'] < 12.0)
h = C.rg_h2(bf_fix=True)
ok(f"RG-H2 v={h['v']}", -12.5 < h['v'] < -10.0)

print("== SW-A fix @dt/2 (assert (4.7,5.3), vmax>9.5, vmin<0.3) ==")
a = C.sw_a(hdt=0.5)
print(a)
ok(f"SW-A  v={a['v']}", 4.7 <= a['v'] <= 5.3)
ok(f"SW-A  vmax={a['fine'][1]}", a['fine'][1] > 9.5)
ok(f"SW-A  vmin={a['fine'][0]}", a['fine'][0] < 0.3)

print("== SW-C 25x1ms as-is (expect fail: v>3.6) ==")
c0 = C.sw_c(hdt=1.0, steps=25)
print(c0)
ok("SW-C as-is fails on v window", not (0.2 <= c0['v'] <= 3.6))

print("== SW-C 25x1ms fix @dt/2 (assert (0.2,3.6), fscale=0, no burn) ==")
c1 = C.sw_c(swc_fix=True, hdt=0.5, steps=25)
print(c1)
ok(f"SW-C  v={c1['v']}", 0.2 <= c1['v'] <= 3.6)
ok(f"SW-C  fscale={c1['fscale']} <1", c1['fscale'] < 1.0)
ok(f"SW-C  no burn tj={c1['tj']}", c1['tj'] < 150.0)

print("== SW-O fix @dt/2 (assert (2.6,3.8) + sawBurst) ==")
w = C.sw_o(swo_fix=True, hdt=0.5)
print(w)
ok(f"SW-O  v={w['v']}", 2.6 <= w['v'] <= 3.8)
ok("SW-O  sawBurst", w['sawBurst'])
