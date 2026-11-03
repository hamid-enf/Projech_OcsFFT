# R519 — static false-positive regressions

The immutable R516 run (`203f5c9`) reported **3 failures in 538**, not a
pass: the type mashup, mean-local and historical B31 lexical checks. The
first was a real `System.IO.InvalidDataException`, the second used an online
mean, the third found the English word `unsafe` in XML documentation. R519
changes the checks, not the underlying feature or the historical crash
conclusions. No crash investigation is requested or performed here.

```
python3 tools/StaticRegression518Probe/test_guards.py
```

14 source-overlay controls include absent/commented namespace import, another
repo-type mashup, raw sum, false online expression, extra undivided +=,
commented update, legacy final division, prose/string/escaped identifier,
and actual C# unsafe keyword. The original checks produce 10/14 controls;
current checks produce 14/14. Historical Capture guard controls are 9/9.

The mean guard recognizes a syntactic online update only; it cannot establish
a correct sample count, input distribution, precision or numerical result.
The mashup guard remains a heuristic rather than a compiler/name resolver and
uses a set-order-dependent early choice of matching names: a blend may escape
or produce different diagnostic names across hash seeds. This known limitation
is not silently called fixed by an allowlist. The real `unsafe` check is
lexical and not a substitute for a Windows build. Any full static/battery
result must be reported from its own unmodified snapshot and observed exit;
no targeted pass converts R516's failed suite into a full pass.
