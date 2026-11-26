#!/bin/sh
# Fake transport only; no network stack or hardware is exercised.
set -eu
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
root=$(CDPATH= cd -- "$here/.." && pwd)
bin=$(mktemp "${TMPDIR:-/tmp}/enf-v2-tx.XXXXXXXX")
trap 'rm -f "$bin"' EXIT HUP INT TERM
cc -std=c99 -Wall -Wextra -Werror -g -fsanitize=address,undefined -fno-omit-frame-pointer -no-pie \
    "$root/enf_frame_v2.c" "$root/enf_frame_v2_tx.c" "$here/test_frame_v2_tx.c" -o "$bin"
"$bin" "$@"
python3 "$here/check_v2_tx_mutations.py"
