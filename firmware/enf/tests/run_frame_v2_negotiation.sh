#!/bin/sh
# Exercises portable handshake codec, not lwIP or the actual board.
set -eu
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
root=$(CDPATH= cd -- "$here/.." && pwd)
bin=$(mktemp "${TMPDIR:-/tmp}/enf-v2-neg.XXXXXXXX")
trap 'rm -f "$bin"' EXIT HUP INT TERM
cc -std=c99 -Wall -Wextra -Werror -g -fsanitize=address,undefined -fno-omit-frame-pointer -no-pie \
    "$root/enf_frame_v2_negotiation.c" "$here/test_frame_v2_negotiation.c" -o "$bin"
"$bin" "$@"
