#!/bin/sh
# Measure the real memory cost of FFT_lib. Regenerates every number in
# docs/MEMORY.md. Run from the repository root:
#
#     sh libs/FFT_lib/tools/measure_memory.sh
#
# Nothing here is an estimate. If a number in MEMORY.md disagrees with
# this script's output, the script is right and the document is stale.
set -e
LIB=libs/FFT_lib
INC=$LIB/include
OUT=${TMPDIR:-/tmp}/ffta_mem.$$
mkdir -p "$OUT"
trap 'rm -rf "$OUT"' EXIT

echo "=============================================================="
echo " FFT_lib memory measurement   $(date -u +%Y-%m-%dT%H:%MZ)"
echo " compiler: $(gcc -dumpversion)"
echo "=============================================================="
echo

echo "--- 1. CODE SIZE per translation unit (-Os, host x86-64) -------"
echo "    Treat as RELATIVE weight. Absolute ARM Thumb-2 figures will"
echo "    differ and have never been measured (UNFINISHED.md U-1)."
echo
( cd "$OUT" && gcc -std=c99 -Os -I"$OLDPWD/$INC" -c "$OLDPWD"/$LIB/src/*.c 2>/dev/null )
size -t "$OUT"/*.o | grep -v "^ *text" | sort -rn | \
  awk '{n=split($6,a,"/"); printf "  %-30s %8s\n", a[n], $1}' | head -20
echo "  ... (41 translation units; full list from the script)"
echo
echo "--- 2. STATIC DATA and BSS ------------------------------------"
echo "    bss MUST be 0. A non-zero bss means someone added a mutable"
echo "    global and broke the core structural law."
size -t "$OUT"/*.o | tail -1 | \
  awk '{print "  text "$1" B   data "$2" B   bss "$3" B"}'
echo
echo "  The ~1.5 KB of 'data' is const tables whose members include"
echo "  pointers (window names). Under PIC the linker puts those in"
echo "  .data.rel.ro and nm reports them as 'd', which looks like a"
echo "  mutable global and is not. Proof:"
gcc -std=c99 -O2 -fno-pic -I"$INC" -c $LIB/src/ffta_window.c -o "$OUT"/w.o
echo "    with -fno-pic: $(nm "$OUT"/w.o | grep -i window_info)"
echo "    'r' = read-only. On a bare-metal ARM build this is .rodata."
echo

echo "--- 3. WORST-CASE STACK per function --------------------------"
( cd "$OUT" && gcc -std=c99 -O2 -I"$OLDPWD/$INC" -fstack-usage \
     -c "$OLDPWD"/$LIB/src/*.c 2>/dev/null )
cat "$OUT"/*.su | sort -t"	" -k2 -rn | head -15 | \
  awk -F"	" '{n=split($1,a,":"); printf "  %-34s %6s B  %s\n", a[n], $2, $3}'
echo
# Read the deepest frame out of the measurement instead of printing a
# number from memory. The hardcoded "768 B" that used to live here went
# stale the moment FFTA_IirDesign grew, and a tool that reports a stale
# number is worse than one that reports none.
DEEPEST=$(cat "$OUT"/*.su | sort -t"	" -k2 -rn | head -1 | \
          awk -F"	" '{n=split($1,a,":"); printf "%s at %s B", a[n], $2}')
echo "  Rule of thumb: budget 1 KB of stack for any FFTA call. The"
echo "  deepest single frame is $DEEPEST."
echo "  FFTA_IirDesign also calls split_roots for band types, so its"
echo "  PATH total is larger than its frame -- see docs/MEMORY.md §3."
echo

echo "--- 4. CALLER-OWNED BUFFERS (the ones that actually matter) ---"
cat > "$OUT"/m.c <<'EOF'
#include <stdio.h>
#include "ffta_easy.h"
#include "ffta_fft2.h"
#include "ffta_tone.h"
int main(void){
  unsigned ns[]={256,512,1024,2048,4096,8192};
  printf("  %-7s %12s %14s %16s\n","N","Easy arena","2-D NxN image","Zoom(N,512) work");
  for(int i=0;i<6;++i){ unsigned n=ns[i];
    printf("  %-7u %10zu B %11.1f KiB %13.1f KiB\n", n,
      FFTA_EasyRequiredBytes(n),
      (double)FFTA_Fft2Bytes(n,n)/1024.0,
      (double)FFTA_ZoomWorkComplex(n,512)*8.0/1024.0); }
  return 0; }
EOF
gcc -std=gnu99 -O2 -I"$INC" "$OUT"/m.c $LIB/src/*.c -lm -o "$OUT"/m
"$OUT"/m
echo
echo "--- 5. PUBLIC STRUCT SIZES (top 12) ---------------------------"
python3 $LIB/tools/sizeof_structs.py "$INC"
echo
echo "--- 6. HEAP: must report nothing -------------------------------"
if grep -rnE "\b(malloc|calloc|realloc|free)\s*\(" $LIB/src/ 2>/dev/null; then
  echo "  *** HEAP USE FOUND - the no-heap law is broken ***"
else
  echo "  clean: no malloc/calloc/realloc/free anywhere in src/"
fi
echo
echo "done."
