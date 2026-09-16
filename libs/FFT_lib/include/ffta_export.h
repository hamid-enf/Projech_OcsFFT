#ifndef FFTA_EXPORT_H
#define FFTA_EXPORT_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef FFTA_Status (*FFTA_WriteCallback)(const char* data, uint32_t length, void* user);

FFTA_Status FFTA_ExportResultJson(const FFTA_Result* result, FFTA_WriteCallback write, void* user);
FFTA_Status FFTA_ExportMagnitudeCsv(const float* frequencyHz,
                                    const float* magnitude,
                                    const float* phase,
                                    uint32_t length,
                                    FFTA_WriteCallback write,
                                    void* user);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_EXPORT_H */
