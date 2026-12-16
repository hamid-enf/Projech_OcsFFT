#!/usr/bin/env python3
"""Count the pointer and instrument-motion increment against its independent baseline.

This is a source-accounting tool, not a compiler or behavioral test. Counts
exclude blank, comment-only and brace-only lines. New untracked C# sources
are included so the report is useful before a commit. Historical deliverables
and generated directories are not part of this increment.
"""
import json
import pathlib
import re
import subprocess
import sys

BASELINE = "566f5a56957d5333b5085f0867e799e9c7704aa6"
ROOT = pathlib.Path(__file__).resolve().parents[1]


def git(*arguments):
    return subprocess.check_output(["git", *arguments], cwd=ROOT, text=True)


def useful(line):
    value = line.strip().lstrip("\ufeff")
    if not value or value.startswith(("//", "/*", "*")):
        return False
    return value not in ("{", "}", "};")


def main():
    tracked = git("diff", "--name-only", BASELINE, "--", "OcsFFT_Solution/src").splitlines()
    untracked = git("ls-files", "--others", "--exclude-standard", "--", "OcsFFT_Solution/src").splitlines()
    rows = []
    for name in sorted(set(tracked + untracked)):
        if not name.endswith(".cs"):
            continue
        path = ROOT / name
        if not path.is_file():
            continue
        existed = subprocess.run(
            ["git", "cat-file", "-e", BASELINE + ":" + name],
            cwd=ROOT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            check=False,
        ).returncode == 0
        if existed:
            patch = git("diff", "--unified=0", BASELINE, "--", name).splitlines()
            additions = [line[1:] for line in patch if line.startswith("+") and not line.startswith("+++")]
            removals = [line[1:] for line in patch if line.startswith("-") and not line.startswith("---")]
        else:
            additions = path.read_text(encoding="utf-8-sig").splitlines()
            removals = []
        rows.append({
            "file": name,
            "category": "regression" if "/SelfTest/" in name else "production",
            "raw_additions": len(additions),
            "raw_removals": len(removals),
            "useful_additions": sum(map(useful, additions)),
            "useful_removals": sum(map(useful, removals)),
        })
    report = {
        "baseline": BASELINE,
        "scope": "Changed/new C# source only; comments, blanks and brace-only additions excluded",
        "validation": "Source accounting only; not compilation or test execution",
        "files": rows,
        "file_count": len(rows),
        "useful_additions": sum(row["useful_additions"] for row in rows),
        "useful_removals": sum(row["useful_removals"] for row in rows),
        "raw_additions": sum(row["raw_additions"] for row in rows),
        "raw_removals": sum(row["raw_removals"] for row in rows),
        "production_additions": sum(row["useful_additions"] for row in rows if row["category"] == "production"),
        "regression_additions": sum(row["useful_additions"] for row in rows if row["category"] == "regression"),
    }
    print(json.dumps(report, indent=2))
    return 0 if report["useful_additions"] >= 3000 else 1


if __name__ == "__main__":
    sys.exit(main())
