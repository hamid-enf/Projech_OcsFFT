/* =====================================================================
 * ENF OcsFFT — Experimental Native Scalar Acquisition Fold Kernel
 * Builds Enf.AcqKernel.dll on Windows x64 (MSVC / Clang) or libEnf.AcqKernel.so on Linux.
 * Intended to match SimdEnvelopePyramid's 64-sample L0 contract; not wired into ingestion yet.
 * ===================================================================== */

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#define ENF_EXPORT __declspec(dllexport)
#else
#define ENF_EXPORT __attribute__((visibility("default")))
#endif

#if defined(__AVX2__)
#include <immintrin.h>
#endif

ENF_EXPORT int enf_acq_abi_version(void)
{
    return 1;
}

ENF_EXPORT int enf_acq_fold_i8_blocks64(
    const int8_t *src,
    int32_t srcOffset,
    int32_t blockCount,
    int16_t *outMin,
    int16_t *outMax,
    int64_t *outSum,
    uint64_t *outSumSq,
    int32_t dstOffset)
{
    /* The caller must supply arrays large enough for the requested ranges.
       Reject signed offset and destination-index overflow before pointer math. */
    if (!src || !outMin || !outMax || !outSum || !outSumSq || blockCount < 0
        || srcOffset < 0 || dstOffset < 0
        || (blockCount > 0 && dstOffset > INT32_MAX - (blockCount - 1)))
        return -1;

    const int8_t *p = src + srcOffset;
    for (int32_t b = 0; b < blockCount; b++)
    {
        const int8_t *blk = p + ((size_t)b << 6);
        int16_t mn = 127;
        int16_t mx = -128;
        int64_t sum = 0;
        uint64_t sumSq = 0;
        for (int i = 0; i < 64; i++)
        {
            int16_t v = (int16_t)blk[i];
            if (v < mn) mn = v;
            if (v > mx) mx = v;
            sum += v;
            sumSq += (uint64_t)((int32_t)v * (int32_t)v);
        }
        int32_t d = dstOffset + b;
        outMin[d] = mn;
        outMax[d] = mx;
        outSum[d] = sum;
        outSumSq[d] = sumSq;
    }
    return 0;
}

ENF_EXPORT int enf_acq_fold_i16_blocks64(
    const int16_t *src,
    int32_t srcOffset,
    int32_t blockCount,
    int16_t *outMin,
    int16_t *outMax,
    int64_t *outSum,
    uint64_t *outSumSq,
    int32_t dstOffset)
{
    /* The caller must supply arrays large enough for the requested ranges.
       Reject signed offset and destination-index overflow before pointer math. */
    if (!src || !outMin || !outMax || !outSum || !outSumSq || blockCount < 0
        || srcOffset < 0 || dstOffset < 0
        || (blockCount > 0 && dstOffset > INT32_MAX - (blockCount - 1)))
        return -1;

    const int16_t *p = src + srcOffset;
    for (int32_t b = 0; b < blockCount; b++)
    {
        const int16_t *blk = p + ((size_t)b << 6);
        int16_t mn = 32767;
        int16_t mx = -32768;
        int64_t sum = 0;
        uint64_t sumSq = 0;
        for (int i = 0; i < 64; i++)
        {
            int32_t v = (int32_t)blk[i];
            if ((int16_t)v < mn) mn = (int16_t)v;
            if ((int16_t)v > mx) mx = (int16_t)v;
            sum += v;
            sumSq += (uint64_t)((int64_t)v * (int64_t)v);
        }
        int32_t d = dstOffset + b;
        outMin[d] = mn;
        outMax[d] = mx;
        outSum[d] = sum;
        outSumSq[d] = sumSq;
    }
    return 0;
}
