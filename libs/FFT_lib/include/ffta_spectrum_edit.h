#ifndef FFTA_SPECTRUM_EDIT_H
#define FFTA_SPECTRUM_EDIT_H

#include "ffta_status.h"
#include "ffta_mask.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_DeleteBinsF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                               const uint32_t* bins, uint32_t binCount, uint32_t widthBins);
FFTA_Status FFTA_ExtractBinsF32(const FFTA_Complex32* input, FFTA_Complex32* output,
                                uint32_t spectrumLength, const uint32_t* bins,
                                uint32_t binCount, uint32_t widthBins);
FFTA_Status FFTA_ChangeBinAmplitudeF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                                       uint32_t binIndex, float gain);
FFTA_Status FFTA_ChangeBinPhaseF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                                   uint32_t binIndex, float phaseRad);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_SPECTRUM_EDIT_H */
