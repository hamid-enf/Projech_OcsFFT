#!/bin/sh
set -eu
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
fw=$(CDPATH= cd -- "$here/.." && pwd)
bin=$(mktemp "${TMPDIR:-/tmp}/enf-v2-lwip.XXXXXXXX")
trap 'rm -f "$bin"' EXIT HUP INT TERM
cc -std=c99 -Wall -Wextra -Werror -g -fsanitize=address,undefined -fno-omit-frame-pointer -no-pie \
 -I"$here/v2_lwip_stubs" -I"$fw" "$fw/enf_frame_v2.c" "$fw/enf_frame_v2_tx.c" "$fw/enf_frame_v2_negotiation.c" \
 "$fw/enf_frame_v2_session.c" "$fw/enf_frame_v2_lwip.c" "$here/test_frame_v2_lwip.c" -o "$bin"
"$bin" "$@"
