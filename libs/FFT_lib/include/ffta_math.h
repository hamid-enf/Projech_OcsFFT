#ifndef FFTA_MATH_H
#define FFTA_MATH_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_types.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifndef FFTA_PI_F
#define FFTA_PI_F 3.14159265358979323846f
#endif

bool FFTA_IsPowerOfTwo(uint32_t n);
float FFTA_BesselI0F32(float x);
float FFTA_ComplexMagF32(FFTA_Complex32 x);
float FFTA_ComplexPhaseF32(FFTA_Complex32 x);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_MATH_H */
