#ifndef FFTA_OPT_H
#define FFTA_OPT_H

/*
 * Optional optimization layer for STM32/CMSIS builds.
 *
 * Goals:
 * - Use CMSIS-DSP vector primitives where they are numerically equivalent or
 *   close to the scalar F32 path.
 * - Keep precision/stability first: unsafe fast-math is never enabled here.
 * - Make all optimizations build-time optional and easy to disable.
 */

#ifdef __cplusplus
extern "C" {
#endif

#ifndef FFTA_USE_CMSIS_VECTOR_OPS
#ifdef FFTA_USE_CMSIS_DSP
#define FFTA_USE_CMSIS_VECTOR_OPS 1
#else
#define FFTA_USE_CMSIS_VECTOR_OPS 0
#endif
#endif

#ifndef FFTA_USE_ARM_INTRINSICS
#ifdef FFTA_USE_CMSIS_DSP
#define FFTA_USE_ARM_INTRINSICS 1
#else
#define FFTA_USE_ARM_INTRINSICS 0
#endif
#endif

/* If set to 1, some reductions such as mean use fast F32 accumulation
 * instead of double accumulation. This is faster on M4/G4 but slightly less
 * accurate. Default is accuracy-first.
 */
#ifndef FFTA_USE_FAST_F32_ACCUM
#define FFTA_USE_FAST_F32_ACCUM 0
#endif

/*
 * If set to 1 (and CMSIS-DSP is available), phase computation uses
 * arm_atan2_f32 (polynomial approximation) instead of libm atan2f.
 * Much faster on Cortex-M (software libm atan2f dominates phase cost).
 * Measured max error vs libm atan2f: ~4.8e-7 rad (295k-point host sweep),
 * i.e. practically free in F32. Default 0 = strict libm compatibility.
 */
#ifndef FFTA_USE_CMSIS_FAST_ATAN2
#define FFTA_USE_CMSIS_FAST_ATAN2 0
#endif

/*
 * If set to 1, FFTA_ProcessF32 records per-stage tick counters
 * (DWT CYCCNT on Cortex-M, nanoseconds on host) into ctx->stageProfile.
 * Zero runtime cost when 0 (the field simply stays zero).
 */
#ifndef FFTA_ENABLE_STAGE_PROFILING
#define FFTA_ENABLE_STAGE_PROFILING 0
#endif

#ifndef FFTA_USE_CMSIS_DSP
#if FFTA_USE_CMSIS_VECTOR_OPS
#undef FFTA_USE_CMSIS_VECTOR_OPS
#define FFTA_USE_CMSIS_VECTOR_OPS 0
#endif
#if FFTA_USE_ARM_INTRINSICS
#undef FFTA_USE_ARM_INTRINSICS
#define FFTA_USE_ARM_INTRINSICS 0
#endif
#if FFTA_USE_CMSIS_FAST_ATAN2
#undef FFTA_USE_CMSIS_FAST_ATAN2
#define FFTA_USE_CMSIS_FAST_ATAN2 0
#endif
#endif

#ifndef FFTA_ENABLE_LOOP_UNROLL_HINTS
#define FFTA_ENABLE_LOOP_UNROLL_HINTS 1
#endif

#if FFTA_USE_CMSIS_VECTOR_OPS || FFTA_USE_ARM_INTRINSICS
#include "arm_math.h"
#endif

#if FFTA_USE_ARM_INTRINSICS && (defined(ARM_MATH_DSP) || defined(__ARM_FEATURE_DSP))
#define FFTA_HAS_ARM_DSP_INTRINSICS 1
#else
#define FFTA_HAS_ARM_DSP_INTRINSICS 0
#endif

#if defined(__GNUC__) || defined(__clang__)
#define FFTA_RESTRICT __restrict
#define FFTA_ALWAYS_INLINE static inline __attribute__((always_inline))
#else
#define FFTA_RESTRICT
#define FFTA_ALWAYS_INLINE static inline
#endif

#ifdef __cplusplus
}
#endif

#endif /* FFTA_OPT_H */
