#ifndef APP_FFT_ANALYZER_H
#define APP_FFT_ANALYZER_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

void AppFftAnalyzer_Init(void);
void AppFftAnalyzer_StartAdcDma(void);
void AppFftAnalyzer_Poll(void);
void AppFftAnalyzer_OnAdcHalfComplete(void);
void AppFftAnalyzer_OnAdcComplete(void);

#ifdef __cplusplus
}
#endif

#endif /* APP_FFT_ANALYZER_H */
