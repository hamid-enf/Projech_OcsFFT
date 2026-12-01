/* Standalone parity and range tests: gcc -O2 acq_kernel.c test_acq_kernel.c -o test_acq && ./test_acq */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <limits.h>

int enf_acq_abi_version(void);
int enf_acq_fold_i8_blocks64(const int8_t *, int32_t, int32_t, int16_t *, int16_t *, int64_t *, uint64_t *, int32_t);
int enf_acq_fold_i16_blocks64(const int16_t *, int32_t, int32_t, int16_t *, int16_t *, int64_t *, uint64_t *, int32_t);

#define BLOCKS 17
#define OFFSET 13
#define DEST 2
#define REQUIRE(x) do { if (!(x)) { fprintf(stderr, "FAIL line %d: %s\n", __LINE__, #x); return 1; } } while (0)

int main(void)
{
    int8_t a8[OFFSET + BLOCKS * 64];
    int16_t a16[OFFSET + BLOCKS * 64];
    int16_t mins[BLOCKS + DEST + 1], maxs[BLOCKS + DEST + 1];
    int64_t sums[BLOCKS + DEST + 1];
    uint64_t squares[BLOCKS + DEST + 1];
    uint32_t state = 0x12345678u;
    REQUIRE(enf_acq_abi_version() == 1);
    for (int i = 0; i < OFFSET + BLOCKS * 64; ++i) {
        state = state * 1664525u + 1013904223u;
        a8[i] = (int8_t)((int)(state % 256u) - 128);
        state = state * 1664525u + 1013904223u;
        a16[i] = (int16_t)((int)(state % 65536u) - 32768);
    }
    a8[OFFSET] = INT8_MIN; a8[OFFSET + 1] = INT8_MAX;
    a16[OFFSET] = INT16_MIN; a16[OFFSET + 1] = INT16_MAX;
    for (int mode = 0; mode < 2; ++mode) {
        for (int i = 0; i < BLOCKS + DEST + 1; ++i) {
            mins[i] = 1234; maxs[i] = -1234; sums[i] = 777; squares[i] = 888;
        }
        int rc = mode == 0
            ? enf_acq_fold_i8_blocks64(a8, OFFSET, BLOCKS, mins, maxs, sums, squares, DEST)
            : enf_acq_fold_i16_blocks64(a16, OFFSET, BLOCKS, mins, maxs, sums, squares, DEST);
        REQUIRE(rc == 0);
        REQUIRE(mins[0] == 1234 && sums[1] == 777 && maxs[BLOCKS + DEST] == -1234);
        for (int b = 0; b < BLOCKS; ++b) {
            int mn = INT_MAX, mx = INT_MIN; int64_t sum = 0; uint64_t sq = 0;
            for (int i = 0; i < 64; ++i) {
                int v = mode == 0 ? a8[OFFSET + b * 64 + i] : a16[OFFSET + b * 64 + i];
                if (v < mn) mn = v;
                if (v > mx) mx = v;
                sum += v; sq += (uint64_t)((int64_t)v * v);
            }
            REQUIRE(mins[DEST + b] == mn && maxs[DEST + b] == mx);
            REQUIRE(sums[DEST + b] == sum && squares[DEST + b] == sq);
        }
    }
    REQUIRE(enf_acq_fold_i8_blocks64(a8, -1, 1, mins, maxs, sums, squares, 0) == -1);
    REQUIRE(enf_acq_fold_i16_blocks64(a16, 0, 1, mins, maxs, sums, squares, -1) == -1);
    REQUIRE(enf_acq_fold_i8_blocks64(a8, 0, 2, mins, maxs, sums, squares, INT32_MAX) == -1);
    REQUIRE(enf_acq_fold_i16_blocks64(NULL, 0, 1, mins, maxs, sums, squares, 0) == -1);
    puts("acq kernel scalar parity and invalid-range checks passed");
    return 0;
}
