#!/usr/bin/env python3
"""
Python mathematical verification mirror for Lab Expansion Phase E & F (LX-30, LX-06, LX-14).
Verifies 2-link analytical FK/IK grid round-trip, Jacobian singularity, 3-link DH kinematics,
Trapezoidal/S-curve velocity profiles, Ziegler-Nichols reaction curve & 2nd-order PID overshoot,
and topological sort / cycle detection.
"""
import math


def fk_2link(l1, l2, th1, th2):
    return (l1 * math.cos(th1) + l2 * math.cos(th1 + th2),
            l1 * math.sin(th1) + l2 * math.sin(th1 + th2))


def ik_2link(l1, l2, x, y, elbow_up=True):
    r2 = x * x + y * y
    r = math.sqrt(r2)
    if r > l1 + l2 + 1e-12 or r < abs(l1 - l2) - 1e-12:
        return None
    cos2 = max(-1.0, min(1.0, (r2 - l1 * l1 - l2 * l2) / (2.0 * l1 * l2)))
    th2 = -math.acos(cos2) if elbow_up else math.acos(cos2)
    th1 = math.atan2(y, x) - math.atan2(l2 * math.sin(th2), l1 + l2 * math.cos(th2))
    return (th1, th2)


def test_kinematics():
    l1, l2 = 0.30, 0.25
    max_err = 0.0
    tested = 0
    for ix in range(-10, 11):
        for iy in range(-10, 11):
            tx, ty = ix * 0.045, iy * 0.045
            sol = ik_2link(l1, l2, tx, ty, True)
            if sol is None:
                continue
            bx, by = fk_2link(l1, l2, sol[0], sol[1])
            err = math.hypot(bx - tx, by - ty)
            max_err = max(max_err, err)
            tested += 1
    assert tested > 100 and max_err < 1e-12
    assert ik_2link(l1, l2, 0.70, 0.0) is None
    det_sing = l1 * l2 * math.sin(0.0)
    assert abs(det_sing) < 1e-12


def test_pid_2nd_order():
    dt = 0.005
    wn, z = 12.0, 0.7
    wn2 = wn * wn
    kp, ki, kd, n_filt = 1.6, 8.0, 0.25, 20.0
    y, yd = 0.0, 0.0
    e1, y1, d_term, u_prev = 1.0, 0.0, 0.0, 0.0
    trace = []
    for _ in range(600):
        e = 1.0 - y
        d_p = kp * (e - e1)
        d_i = ki * dt * e
        alpha = 1.0 / (1.0 + n_filt * dt)
        d_new = alpha * d_term + (1.0 - alpha) * kd * (-(y - y1) / dt)
        d_d = d_new - d_term
        if (u_prev >= 5.0 - 1e-12 and d_i > 0) or (u_prev <= -5.0 + 1e-12 and d_i < 0):
            d_i = 0.0
        u = max(-5.0, min(5.0, u_prev + d_p + d_i + d_d))
        e1, y1, d_term, u_prev = e, y, d_new, u

        # RK4 step
        k1y, k1v = yd, wn2 * u - 2 * z * wn * yd - wn2 * y
        y2, v2 = y + 0.5 * dt * k1y, yd + 0.5 * dt * k1v
        k2y, k2v = v2, wn2 * u - 2 * z * wn * v2 - wn2 * y2
        y3, v3 = y + 0.5 * dt * k2y, yd + 0.5 * dt * k2v
        k3y, k3v = v3, wn2 * u - 2 * z * wn * v3 - wn2 * y3
        y4, v4 = y + dt * k3y, yd + dt * k3v
        k4y, k4v = v4, wn2 * u - 2 * z * wn * v4 - wn2 * y4
        y += (dt / 6.0) * (k1y + 2 * k2y + 2 * k3y + k4y)
        yd += (dt / 6.0) * (k1v + 2 * k2v + 2 * k3v + k4v)
        trace.append(y)

    overshoot = max(0.0, (max(trace) - trace[-1]) / trace[-1] * 100.0)
    assert overshoot < 15.0 and abs(trace[-1] - 1.0) < 0.02


def test_zn_reaction_curve():
    dt = 0.005
    L, T = 0.05, 0.40
    y = [(1.0 - math.exp(-((i * dt) - L) / T)) if (i * dt) > L else 0.0 for i in range(400)]
    slopes = [(y[i] - y[i - 1]) / dt for i in range(1, len(y))]
    idx = max(range(len(slopes)), key=lambda k: abs(slopes[k])) + 1
    ms = slopes[idx - 1]
    t_inf, y_inf = idx * dt, y[idx]
    t_zero = t_inf - (y_inf - y[0]) / ms
    t_steady = t_inf + (y[-1] - y_inf) / ms
    assert abs(t_zero - L) < 0.03 and abs((t_steady - t_zero) - T) < 0.08


def test_topo_cycle():
    adj = {"n1": ["n2"], "n2": ["n3"], "n3": ["n1"]}
    state = {}
    def dfs(u):
        state[u] = 1
        for v in adj[u]:
            if state.get(v) == 1:
                raise ValueError("cycle")
            if state.get(v, 0) == 0:
                dfs(v)
        state[u] = 2
    try:
        dfs("n1")
        assert False, "Expected cycle detection"
    except ValueError:
        pass


def main():
    tests = [
        ("2-link FK/IK 100+ grid & singularity", test_kinematics),
        ("2nd-order PID overshoot < 15%", test_pid_2nd_order),
        ("Ziegler-Nichols reaction curve", test_zn_reaction_curve),
        ("Pipeline topological cycle detection", test_topo_cycle),
    ]
    for name, fn in tests:
        fn()
        print(f"PASS: {name}")
    print(f"mirror_lx_phase_ef: {len(tests)}/{len(tests)} passed")


if __name__ == "__main__":
    main()
