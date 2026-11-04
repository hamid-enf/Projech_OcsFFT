"""Fail if the ledger does not add up to the 162-row book, or if the table in
the docs disagrees with docs/ledger.json."""
import json, re, sys
from pathlib import Path

ledger = json.loads(Path("docs/ledger.json").read_text(encoding="utf-8"))
done = sum(s["done"] for s in ledger["streams"])
open_ = sum(s["open"] for s in ledger["streams"])
queued = sum(s["queued"] for s in ledger["streams"])
problems = []
if done + open_ + queued != 162:
    problems.append("rows do not add to 162: %d" % (done + open_ + queued))
closed = len(ledger["closed"])
baseline = ledger.get("baseline_done", 0)
if baseline + closed != done:
    problems.append("baseline %d + closed %d does not reach done %d" % (baseline, closed, done))
for name in ("docs/PROGRESS_TABLE.md", "docs/DEBUGS_V011_REFERENCE_2026-11-02.md"):
    text = Path(name).read_text(encoding="utf-8", errors="replace")
    if "**%d**" % done not in text or "**%d**" % open_ not in text:
        problems.append("%s does not show %d/%d" % (name, done, open_))
print("ledger:", done, open_, queued, "| closed rows:", closed)
print("problems:", problems if problems else "none")
sys.exit(1 if problems else 0)
