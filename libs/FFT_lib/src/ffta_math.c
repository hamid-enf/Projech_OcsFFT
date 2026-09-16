#include "ffta_math.h"
#include <math.h>

bool FFTA_IsPowerOfTwo(uint32_t n)
{
    return n && ((n & (n - 1u)) == 0u);
}

float FFTA_BesselI0F32(float x)
{
    /* Numerical Recipes style approximation; enough for deterministic window generation. */
    float ax = fabsf(x);
    if (ax < 3.75f) {
        float y = x / 3.75f;
        y *= y;
        return 1.0f + y * (3.5156229f + y * (3.0899424f + y * (1.2067492f +
               y * (0.2659732f + y * (0.0360768f + y * 0.0045813f)))));
    }

    float y = 3.75f / ax;
    return (expf(ax) / sqrtf(ax)) *
           (0.39894228f + y * (0.01328592f + y * (0.00225319f +
           y * (-0.00157565f + y * (0.00916281f + y * (-0.02057706f +
           y * (0.02635537f + y * (-0.01647633f + y * 0.00392377f))))))));
}

float FFTA_ComplexMagF32(FFTA_Complex32 x)
{
    return sqrtf((x.re * x.re) + (x.im * x.im));
}

float FFTA_ComplexPhaseF32(FFTA_Complex32 x)
{
    return atan2f(x.im, x.re);
}
