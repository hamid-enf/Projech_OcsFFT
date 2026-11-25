#ifndef FFTA_FIXED_POINT_H
#define FFTA_FIXED_POINT_H

#include <stdint.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

#define FFTA_Q15_MAX ((int16_t)0x7FFF)
#define FFTA_Q15_MIN ((int16_t)0x8000)
#define FFTA_Q31_MAX ((int32_t)0x7FFFFFFF)
#define FFTA_Q31_MIN ((int32_t)0x80000000)

int16_t FFTA_F32ToQ15(float x);
float FFTA_Q15ToF32(int16_t x);
int32_t FFTA_F32ToQ31(float x);
float FFTA_Q31ToF32(int32_t x);

int16_t FFTA_Q15Mul(int16_t a, int16_t b);
int32_t FFTA_Q31Mul(int32_t a, int32_t b);
int16_t FFTA_Q15Shift(int16_t x, int8_t shift);
int32_t FFTA_Q31Shift(int32_t x, int8_t shift);

/* Dot products for future fixed-point FFT/filter paths.
 * Q15 result is accumulated in Q30 format.
 * Q31 result is accumulated as full 64-bit products; caller defines scaling.
 */
FFTA_Status FFTA_Q15DotProductQ30(const int16_t* a,
                                  const int16_t* b,
                                  uint32_t length,
                                  int64_t* resultQ30);

FFTA_Status FFTA_Q31DotProductQ62(const int32_t* a,
                                  const int32_t* b,
                                  uint32_t length,
                                  int64_t* resultQ62);

FFTA_Status FFTA_F32ArrayToQ15(const float* input, int16_t* output, uint32_t length);
FFTA_Status FFTA_Q15ArrayToF32(const int16_t* input, float* output, uint32_t length);
FFTA_Status FFTA_F32ArrayToQ31(const float* input, int32_t* output, uint32_t length);
FFTA_Status FFTA_Q31ArrayToF32(const int32_t* input, float* output, uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FIXED_POINT_H */
