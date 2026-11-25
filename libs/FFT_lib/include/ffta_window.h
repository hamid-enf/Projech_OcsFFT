#ifndef FFTA_WINDOW_H
#define FFTA_WINDOW_H

#include <stdint.h>
#include "ffta_config.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* What the measurement is FOR. FFTA_RecommendWindow() turns the goal
 * into a window so a caller never has to memorise the trade-offs. */
typedef enum {
    FFTA_WINDOW_GOAL_GENERAL = 0,      /* balanced          -> Hann      */
    FFTA_WINDOW_GOAL_AMPLITUDE_ACCURACY,/* ripple, cal      -> HFT95     */
    FFTA_WINDOW_GOAL_DYNAMIC_RANGE,    /* small spurs       -> BH92      */
    FFTA_WINDOW_GOAL_EXTREME_DYNAMIC,  /* -200 dB spurs     -> HFT248D   */
    FFTA_WINDOW_GOAL_FREQ_RESOLUTION,  /* two close tones   -> Hann      */
    FFTA_WINDOW_GOAL_NOISE_PSD,        /* noise density     -> Hann      */
    FFTA_WINDOW_GOAL_TRANSIENT         /* impulse/burst     -> Rect      */
} FFTA_WindowGoal;

FFTA_Status FFTA_CreateWindowF32(const FFTA_WindowConfig* cfg,
                                 float* window,
                                 uint32_t length,
                                 float* coherentGain,
                                 float* enbwBins);

/* Published figures of merit for any catalogue window (NULL if the type
 * is out of range). No allocation - points into static storage. */
const FFTA_WindowInfo* FFTA_WindowInfoOf(FFTA_WindowType type);
const char* FFTA_WindowName(FFTA_WindowType type);
float FFTA_WindowEnbwBins(FFTA_WindowType type);
FFTA_WindowType FFTA_RecommendWindow(FFTA_WindowGoal goal);

FFTA_Status FFTA_ApplyWindowF32(float* samples,
                                const float* window,
                                uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_WINDOW_H */
