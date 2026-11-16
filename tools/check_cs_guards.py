#!/usr/bin/env python3
"""check_cs_guards.py - fast whole-solution C# compiler-shape guard runner.

Runs the full set of static C# compiler guards in tools/static_checks.py
(CS1061 member existence, CS0117/CS0200 object initializers, CS0136/CS1912
local shadowing & duplicate initializers, CS0426 qualified siblings,
CS1729 constructor arity, CS0104 bare type ambiguity, net472/net10 API
conditionals, and stray block detection) without waiting on unrelated C/doc
checks, plus a synthetic regression probe verifying that indexed member
typos like `AcquisitionRequest.Channels[0].SampleRateHz` are caught.
"""
import os
import sys
import time

TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

import cs_member_model
import static_checks as sc

GUARDS = (
    ("CS1061 member existence (cs_member_model)", sc.check_r167_member_exists),
    ("CS0117/CS0200 object initializers", sc.check_r183a_object_initializer_guard),
    ("CS0136/CS1912 local scope & duplicate init", sc.check_r282b_compiler_shapes),
    ("CS0426 qualified sibling type", sc.check_gpt_cs0426_qualified_sibling),
    ("CS1729 constructor arity/visibility", sc.check_gpt_cs1729_ctor_arity),
    ("CS0104 bare type ambiguity", sc.check_r682a_no_bare_type_name_is_ambiguous),
    ("CS1501/net472-vs-net10 API #if guards", sc.check_r682a_one_framework_apis_are_conditional),
    ("Type-level stray block syntax", sc.check_r682b_no_free_floating_block_at_type_level),
)


def check_indexed_member_regression_probe():
    """Control probe: prove cs_member_model catches `request.Channels[0].SampleRateHz`."""
    root = os.path.dirname(TOOLS_DIR)
    dev_model_path = os.path.join(root, "OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceModel.cs")
    synth_path = os.path.join(root, "OcsFFT_Solution/src/OcsFFT.Transport/__Probe__.cs")
    files = {
        dev_model_path: open(dev_model_path, encoding="utf-8", errors="replace").read(),
        synth_path: (
            "namespace Enf.OcsFFT.Transport {\n"
            "  class Probe {\n"
            "    void F(Enf.OcsFFT.Core.Devices.AcquisitionRequest request) {\n"
            "      var x = request.Channels[0].SampleRateHz;\n"
            "    }\n"
            "  }\n"
            "}\n"
        ),
    }
    probs = cs_member_model.member_access_problems(files)
    hit = any(p[0] == synth_path and p[2] == "ChannelRequest" and p[3] == "SampleRateHz"
              for p in probs)
    if not hit:
        return ["control probe failed: ChannelRequest.SampleRateHz was NOT flagged"]
    return []


def main():
    failed = 0
    t_start = time.time()

    t0 = time.time()
    probe_res = check_indexed_member_regression_probe()
    if probe_res:
        failed += 1
        print("[FAIL] CS1061 indexed-member regression probe (%.2fs)" % (time.time() - t0))
        for item in probe_res:
            print("  -", item)
    else:
        print("[PASS] CS1061 indexed-member regression probe (%.2fs)" % (time.time() - t0))

    for label, fn in GUARDS:
        t0 = time.time()
        res = fn()
        dt = time.time() - t0
        if res:
            failed += 1
            print("[FAIL] %s (%.2fs)" % (label, dt))
            for item in res[:10]:
                print("  -", item)
        else:
            print("[PASS] %s (%.2fs)" % (label, dt))

    print("check_cs_guards: %d/%d passed (%.2fs total)"
          % (len(GUARDS) + 1 - failed, len(GUARDS) + 1, time.time() - t_start))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
