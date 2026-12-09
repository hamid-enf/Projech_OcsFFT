#!/usr/bin/env python3
"""Regression tests for safe stale-checkout advice and triage scratch files.

Fixture writes use only private temporary directories; existing operator files are not used.
The triage integration really runs on a minimal copied source tree. The R166
firmware mirror is mocked here (its real check remains in static_checks.py).
"""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import tools.static_checks as checks  # noqa: E402


def copy_into(root, relative):
    destination = root / relative
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(ROOT / relative, destination)


class VerificationSafetyTests(unittest.TestCase):
    def test_stale_checkout_advice_preserves_work_and_branch(self):
        with tempfile.TemporaryDirectory(prefix="enf-stale-checkout-") as temp:
            run = subprocess.run([sys.executable, str(ROOT / "tools/verify_checkout.py"), "--root", temp],
                                 text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        self.assertEqual(run.returncode, 1)
        self.assertIn("VERDICT: STALE CHECKOUT", run.stdout)
        self.assertIn("git status --short --branch", run.stdout)
        self.assertNotIn("git reset --hard", run.stdout)
        self.assertNotIn("origin/arena/ffea5d39-projech-ocsfft", run.stdout)

    def test_triage_scratch_preserves_a_preexisting_fixed_name(self):
        with tempfile.TemporaryDirectory(prefix="enf-triage-collision-") as temp:
            root = Path(temp)
            # R285/R286: check_r166 now also reads the SDRAM/RAM_D1 fragments
            # R718 introduced and the ledger they are counted in. A fixture that
            # copies a FIXED list goes stale the moment a check learns one more
            # file -- that is exactly the failure this test reported (it was
            # reading the real enf.h and failing on R166's stage size, not on
            # anything the test is about). So: the named files, plus every
            # firmware/enf and docs fragment the check can reach, copied whole.
            for path in (
                "firmware/enf/enf.h", "firmware/enf/enf_stm32_port.c", "firmware/enf/enf_sdram.ld",
                "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs",
                "OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj",
                "tools/triage_log.py", "tools/cs_member_model.py",
            ):
                copy_into(root, path)
            for extra in sorted((ROOT / "firmware" / "enf").glob("*.ld")) \
                    + sorted((ROOT / "firmware" / "enf").glob("*.c")) \
                    + sorted((ROOT / "firmware" / "enf").glob("*.h")):
                copy_into(root, str(extra.relative_to(ROOT)))
            mirror = root / "tools/mirrors/mirror_r166_sdram_section.py"
            mirror.parent.mkdir(parents=True, exist_ok=True)
            mirror.write_text("# This unrelated firmware check is mocked in this focused test.\n", encoding="utf-8")
            sentinel = root / "tools/_triage_fixture.log"
            sentinel.write_bytes(b"pre-existing operator log; do not alter\n")
            original_run = subprocess.run

            def run_without_firmware_mirror(args, *positional, **keyword):
                if len(args) > 1 and str(args[1]).endswith("mirror_r166_sdram_section.py"):
                    return subprocess.CompletedProcess(args, 0, stdout="", stderr="")
                return original_run(args, *positional, **keyword)

            with mock.patch.object(checks, "ROOT", str(root)), \
                 mock.patch.object(checks, "SOLUTION", str(root / "OcsFFT_Solution")), \
                 mock.patch.object(checks.subprocess, "run", side_effect=run_without_firmware_mirror):
                problems = checks.check_r166_sdram_section()
            self.assertEqual(problems, [], "\n".join(problems))
            self.assertTrue(sentinel.is_file(), "the old fixed-name file was removed")
            self.assertEqual(sentinel.read_bytes(), b"pre-existing operator log; do not alter\n")


if __name__ == "__main__":
    unittest.main()
