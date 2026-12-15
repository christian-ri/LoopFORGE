"""Independent scalar reference for the two-pipe fixture. No LoopFORGE imports."""
import json
from math import log10, pi
from pathlib import Path
import sys


def zero(fun, lo, hi):
    if not fun(lo) <= 0 <= fun(hi):
        raise ValueError("Reference bracket invalid")
    for _ in range(50):
        mid = (lo + hi) / 2
        if fun(mid) < 0:
            lo = mid
        else:
            hi = mid
    return (lo + hi) / 2


def pipe(q, length, bore):
    speed = q / (pi * (bore / 2) ** 2)
    reynolds = 2e6 * speed * bore
    if reynolds < 4000:
        raise ValueError("Reference restricted to turbulent regime")
    # Solve the implicit equation directly in f by bracketing.
    def colebrook(f):
        return -(f ** -0.5 + 2 * log10(1e-5 / (3.7 * bore) + 2.51 / reynolds / f ** 0.5))
    factor = zero(colebrook, 0.001, 0.15)
    return 500 * speed**2 * (factor * length / bore + 1)


def branch(q, index):
    length, bore, resistance, kv = [(6, 0.014, 2e12, 0.32925), (8.5, 0.012, 3e12, 0.21625)][index]
    return 2 * pipe(q, length, bore) + (3600 * q / kv)**2 * 1e5 + resistance * q**2


def split(head):
    a = zero(lambda q: branch(q, 0) - head, 2.8e-5, 3.2e-5)
    b = zero(lambda q: branch(q, 1) - head, 1.9e-5, 2.2e-5)
    return a, b


def mismatch(head):
    total = sum(split(head))
    return head + 2 * pipe(total, 6, 0.02) + 1e12 * total**2 - 16000


def verify(file):
    head = zero(mismatch, 12500, 14000)
    a, b = split(head)
    report = json.loads(Path(file).read_text(encoding="utf-8"))
    study = report["hydraulic"]
    values = {e["id"]: e for e in study["result"]["links"]}
    for key, expected in [("E-11", a), ("E-12", b), ("P-01", a + b)]:
        actual = values[key]["flowM3S"]
        if abs(actual - expected) > 1e-12:
            raise ValueError(f"{key} expected {expected}, found {actual}")
    print(f"Reference: {a*3.6e6:.6f} + {b*3.6e6:.6f} L/h at {head:.6f} Pa")


if __name__ == "__main__":
    verify(sys.argv[1])
