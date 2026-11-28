<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# Verification Map

What proves this product works, and how to run each part.

## 1. The gates

| Gate | Command | Size |
|---|---|---|
| Static battery | `python3 tools/static_checks.py` | 742 checks |
| Mirror corpus | `python3 tools/mirrors/<name>.py` | 450 files |
| Mirror census | `python3 tools/mirror_coverage.py` | runs the unwired ones too |
| Mirror integrity | `python3 tools/mirror_integrity.py` | hunts checks that cannot fail |
| Firmware batteries | `sh firmware/enf/tests/run.sh` | 16 files |
| In-product self-test | runs inside the built app | SelfTestCases.cs |

> `tools/static_checks.py --help` **times out**. Import it instead:
> `sys.path.insert(0, 'tools')` then load it with `importlib`.

## 2. Mirror corpus

- files on disk: **450**
- named somewhere in `tools/static_checks.py`: **383**
- named by nothing in it: **67**

That split is a **textual** measure taken by this generator. The
authoritative one - wired / unwired / retired, and which of the wired
ones are failing on purpose - comes from running the census:

```sh
python3 tools/mirror_coverage.py     # 4-22 minutes; run it in the background
```

An unwired mirror still asserts whatever the code looked like the day it
was written, and nothing ever says so. That is why the census exists.

## 3. In-product self-test

- file: `OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs` (48,639 lines)
- test classes: **170**, entry points (`Run()`): **166**, assertions (`Check(...)`): **3,218**

This is the only gate that runs on the **real build**, with the real
framework, against golden captures.

## 4. Firmware batteries

- `firmware/enf/tests/run.sh`
- `firmware/enf/tests/run_frame_v2_lwip.sh`
- `firmware/enf/tests/run_frame_v2_negotiation.sh`
- `firmware/enf/tests/run_frame_v2_session.sh`
- `firmware/enf/tests/run_frame_v2_tx.sh`
- `firmware/enf/tests/run_mdma_host.sh`
- `firmware/enf/tests/stubs/stub_impl.c`
- `firmware/enf/tests/stubs/test_port_stub.c`
- `firmware/enf/tests/test_ffta_parity.c`
- `firmware/enf/tests/test_frame_v2.c`
- `firmware/enf/tests/test_frame_v2_lwip.c`
- `firmware/enf/tests/test_frame_v2_negotiation.c`
- `firmware/enf/tests/test_frame_v2_session.c`
- `firmware/enf/tests/test_frame_v2_tx.c`
- `firmware/enf/tests/test_host.c`
- `firmware/enf/tests/test_mdma_host.c`

Host builds need `-std=gnu99` (plain `-std=c99` fails on `M_PI`); the
batteries themselves build with `-std=c99 -Wall -Wextra -Werror`.

## 5. Standalone probe projects

64 C# probe projects live under `tools/`. They are built and run
individually, not by the battery.

## 6. Python tooling

610 scripts outside `tools/mirrors/`:

- `tools/bench_triage.py`
- `tools/build_brand_assets.py`
- `tools/build_project_graph.py`
- `tools/check_cs_guards.py`
- `tools/cs_definite_assignment.py`
- `tools/cs_member_model.py`
- `tools/cs_namespace_root.py`
- `tools/cs_type_exists.py`
- `tools/cs_void_in_value.py`
- `tools/cs_window_safe_warnings.py`
- `tools/dead_constants.py`
- `tools/device_defaults_check.py`
- `tools/ffta_stack_budget.py`
- `tools/firmware_host_battery.py`
- `tools/generate_r701_frontend_schematics.py`
- `tools/la_rate_evidence_gate.py`
- `tools/ledger_check.py`
- `tools/ledger_rows.py`
- `tools/lint_linker_script.py`
- `tools/mirror_coverage.py`
- `tools/mirror_integrity.py`
- `tools/mirror_r256_ac.py`
- `tools/native_dead_surface.py`
- `tools/net472_compile_probe.py`
- `tools/persian_bidi_lint.py`
- `tools/r24_heavy_probe.py`
- `tools/raw_adc_phase_probe.py`
- `tools/render_ui_preview.py`
- `tools/static_checks.py`
- `tools/struct_scan.py`
- `tools/test_instrument_studio_brand.py`
- `tools/test_la_rate_evidence_gate.py`
- `tools/test_native_mso_measurement_wiring.py`
- `tools/test_r162a_math_receiver.py`
- `tools/test_raw_adc_phase_probe.py`
- `tools/test_type_using_safety.py`
- `tools/test_verification_safety.py`
- `tools/transport_integrity_smoke.py`
- `tools/triage_log.py`
- `tools/unreachable_code.py`
- ... and 6 more
