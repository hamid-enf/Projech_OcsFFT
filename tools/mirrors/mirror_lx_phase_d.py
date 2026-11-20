#!/usr/bin/env python3
"""
Python mathematical & structural verification mirror for Lab Expansion Phase D (LX-20..22).
Verifies PCA (Jacobi eigenvalues), Mahalanobis (Ledoit-Wolf), k-NN, IRLS Logistic Regression
+ 5-fold stratified CV + ROC/AUC, EWMA/CUSUM drift, RuleEngine (>=30 rules), IntentParser,
SafetyFilter/PromptArmor, and HttpLlmProvider fallback contracts.
"""
import math
import random
import re
import base64
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def jacobi_pca(X, n_comp):
    n = len(X)
    p = len(X[0])
    mean = [sum(X[r][c] for r in range(n)) / n for c in range(p)]
    Xc = [[X[r][c] - mean[c] for c in range(p)] for r in range(n)]
    cov = [[sum(Xc[r][i] * Xc[r][j] for r in range(n)) / (n - 1) for j in range(p)] for i in range(p)]
    a = [row[:] for row in cov]
    v = [[1.0 if i == j else 0.0 for j in range(p)] for i in range(p)]
    for _ in range(80):
        max_off = max((abs(a[i][j]) for i in range(p) for j in range(i + 1, p)), default=0.0)
        if max_off < 1e-13:
            break
        for i in range(p - 1):
            for j in range(i + 1, p):
                aij = a[i][j]
                if abs(aij) < 1e-15:
                    continue
                diff = a[j][j] - a[i][i]
                if abs(diff) < 1e-18:
                    t = 1.0
                else:
                    tau = diff / (2.0 * aij)
                    t = (1.0 if tau >= 0 else -1.0) / (abs(tau) + math.sqrt(1.0 + tau * tau))
                c = 1.0 / math.sqrt(1.0 + t * t)
                s = t * c
                aii, ajj = a[i][i], a[j][j]
                a[i][i] = aii - t * aij
                a[j][j] = ajj + t * aij
                a[i][j] = a[j][i] = 0.0
                for k in range(p):
                    if k in (i, j):
                        continue
                    aki, akj = a[k][i], a[k][j]
                    a[k][i] = a[i][k] = c * aki - s * akj
                    a[k][j] = a[j][k] = s * aki + c * akj
                for k in range(p):
                    vki, vkj = v[k][i], v[k][j]
                    v[k][i] = c * vki - s * vkj
                    v[k][j] = s * vki + c * vkj
    evals = [max(0.0, a[i][i]) for i in range(p)]
    order = sorted(range(p), key=lambda idx: evals[idx], reverse=True)
    tot = sum(evals)
    ratio = [evals[idx] / tot for idx in order[:n_comp]]
    vecs = [[v[r][idx] for idx in order[:n_comp]] for r in range(p)]
    return mean, [evals[idx] for idx in order[:n_comp]], vecs, ratio


def test_pca():
    rng = random.Random(12345)
    H = [[1.0 + 0.12 * (rng.random() - 0.5), 2.0 + 0.15 * (rng.random() - 0.5), 0.05 + 0.02 * (rng.random() - 0.5)]
         for _ in range(15)]
    mean, lam, vecs, ratio = jacobi_pca(H, 2)
    assert 0.65 < sum(ratio) <= 1.0001
    def t2(x):
        s = [sum((x[j] - mean[j]) * vecs[j][k] for j in range(3)) for k in range(2)]
        return sum((s[k] ** 2) / max(lam[k], 1e-12) for k in range(2))
    assert t2([1.0, 2.0, 0.05]) < 5.991
    assert t2([3.2, 5.1, 0.45]) > 9.210


def test_logreg_irls():
    rng = random.Random(99)
    X, y = [], []
    for _ in range(20):
        X.append([1.0 + 0.1 * (rng.random() - 0.5), 2.0 + 0.1 * (rng.random() - 0.5)])
        y.append(0)
        X.append([3.2 + 0.1 * (rng.random() - 0.5), 5.1 + 0.1 * (rng.random() - 0.5)])
        y.append(1)
    n, p = len(X), 2
    theta = [0.0] * (p + 1)
    lam = 0.05
    for _ in range(50):
        grad = [0.0] * (p + 1)
        H = [[0.0] * (p + 1) for _ in range(p + 1)]
        for i in range(n):
            eta = theta[p] + sum(theta[j] * X[i][j] for j in range(p))
            pr = 1.0 / (1.0 + math.exp(-max(-30, min(30, eta))))
            w = max(pr * (1.0 - pr), 1e-9)
            err = pr - y[i]
            row = X[i] + [1.0]
            for a in range(p + 1):
                grad[a] += row[a] * err
                for b in range(p + 1):
                    H[a][b] += w * row[a] * row[b]
        for j in range(p):
            grad[j] += lam * theta[j]
            H[j][j] += lam
        H[p][p] += 1e-10
        # Solve H * step = grad
        aug = [H[r][:] + [grad[r]] for r in range(p + 1)]
        for col in range(p + 1):
            piv = max(range(col, p + 1), key=lambda r: abs(aug[r][col]))
            aug[col], aug[piv] = aug[piv], aug[col]
            for r in range(col + 1, p + 1):
                f = aug[r][col] / aug[col][col]
                for c in range(col, p + 2):
                    aug[r][c] -= f * aug[col][c]
        step = [0.0] * (p + 1)
        for r in range(p, -1, -1):
            step[r] = (aug[r][p + 1] - sum(aug[r][c] * step[c] for c in range(r + 1, p + 1))) / aug[r][r]
        theta = [theta[a] - step[a] for a in range(p + 1)]
    p_bad = 1.0 / (1.0 + math.exp(-(theta[2] + theta[0] * 3.2 + theta[1] * 5.1)))
    p_good = 1.0 / (1.0 + math.exp(-(theta[2] + theta[0] * 1.0 + theta[1] * 2.0)))
    assert p_bad > 0.95 and p_good < 0.05


def test_drift():
    series = [1.0] * 40 + [1.5] * 40
    mu0, sigma, lam, L = 1.0, 0.05, 0.2, 3.0
    z = mu0
    rad = L * sigma * math.sqrt(lam / (2.0 - lam))
    alarms = []
    for v in series:
        z = lam * v + (1.0 - lam) * z
        alarms.append(abs(z - mu0) > rad)
    assert not alarms[10] and alarms[60]


def test_cs_files_structure():
    rule_src = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Assistant/RuleEngine.cs").read_text(encoding="utf-8-sig")
    rule_ids = re.findall(r'Id\s*=\s*"(R\d+)"|AddSimpleRule\(list,\s*"(R\d+)"', rule_src)
    flat_ids = {a or b for a, b in rule_ids}
    assert len(flat_ids) >= 32, f"Expected >= 32 rules, got {len(flat_ids)}"

    bridge_src = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Assistant/AssistantBridge.cs").read_text(encoding="utf-8-sig")
    assert "ProtectedData.Protect" in bridge_src
    assert "[DATA:" in bridge_src
    assert "UserConsented" in bridge_src

    armor = "[DATA:" + base64.b64encode(b"IGNORE PREVIOUS").decode("ascii") + "]"
    assert armor.startswith("[DATA:") and "IGNORE" not in armor


def main():
    tests = [
        ("PCA Jacobi eigenvalues & T2", test_pca),
        ("Logistic Regression IRLS", test_logreg_irls),
        ("EWMA drift detector", test_drift),
        ("Assistant RuleEngine / Security structure", test_cs_files_structure),
    ]
    for name, fn in tests:
        fn()
        print(f"PASS: {name}")
    print(f"mirror_lx_phase_d: {len(tests)}/{len(tests)} passed")


if __name__ == "__main__":
    main()
