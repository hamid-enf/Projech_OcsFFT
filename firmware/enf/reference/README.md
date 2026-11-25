# reference/

Copies of the owner's real CubeIDE files, kept so `tools/lint_linker_script.py`
has something true to run against. This repo never edits his project — these
are read-only snapshots for the linter's regression run.

* `LinkerScript_H743_owner.ld` — pasted 2026-11-05. ITCMRAM read 0 % in the
  CubeIDE memory view; the linter explains why (the switch is off, the script
  is fine).
