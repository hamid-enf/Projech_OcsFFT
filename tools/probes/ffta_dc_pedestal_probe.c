/* ffta_dc_pedestal_probe.c -- R709, the re-measurement of audit v2-5's C1.
 *
 * The board's own FFT config, copied line for line from
 * firmware/enf/enf_fft_engine.c:155-207 (N=4096, fs from cfg.rate,
 * FFTA_BACKEND_NATIVE_FAST, amplitudeUnit PEAK, metrics/peak/interp/harmonic/
 * noise on, exclusionBins = ceil(ENBW)+4 after the first Init), fed the signal
 * the wire's volts law produces: a tone sitting on the vref/2 pedestal
 * (enf_fft_engine.c:110 maps 0 V to 1.65 V at vref = 3.3 V).
 *
 * Shipped defaults are window = HANN (enf_device.c:37), size = 4096 (:38),
 * remove_dc = 0 (:39), and the app's RemoveDcCheck carries no IsChecked
 * (FftAnalyzerWindow.xaml:225), so "DC kept" is what the board runs.
 *
 * Build and run:
 *   gcc -std=gnu99 -O2 -I libs/FFT_lib/include libs/FFT_lib/src/*.c \
 *       tools/probes/ffta_dc_pedestal_probe.c -o /tmp/dc_probe -lm && /tmp/dc_probe
 *
 * Expected (docs/AUDIT_V2_ADJUDICATION.md section 5.2): case A is bin-centred
 * and only FlatTop/Blackman-Harris/Blackman fail; case B is 5 Hz off bin and
 * Hann joins them with f0 = 5.859 Hz, A1 = 1.8563 V, ENOB = -1.04; case D
 * shows FlatTop still failing with a tone 1.5x the pedestal. A window marked
 * "<<< WRONG" reported the DC pedestal as the fundamental.
 */
#include <stdio.h>
#include <string.h>
#include <math.h>
#include "fft_analyzer.h"
#define N 4096u
#define FSHZ 48000.0f
#define MAXB (N/2u+1u)
static float t_[N], w_[N], mg_[MAXB], ph_[MAXB];
static FFTA_Complex32 sp_[MAXB];
static void run(const char*lab, FFTA_WindowType win, float tone_v, float hz, float dc)
{
    FFTA_Config fc; FFTA_WorkBuffersF32 work; FFTA_Context ctx; FFTA_Result rr; unsigned i;
    fc = FFTA_DefaultConfig(N, FSHZ);
    fc.backend = FFTA_BACKEND_NATIVE_FAST; fc.window.type = win; fc.enableDcRemoval = 0;
    fc.amplitudeUnit = FFTA_AMPLITUDE_PEAK; fc.enableMetrics=1; fc.enablePeakDetection=1;
    fc.enablePeakInterpolation=1; fc.enableHarmonicExtraction=1; fc.enableNoiseFloor=1;
    memset(&work,0,sizeof work);
    work.time=t_; work.timeLength=N; work.window=w_; work.windowLength=N;
    work.spectrum=sp_; work.spectrumLength=MAXB; work.magnitude=mg_; work.magnitudeLength=MAXB;
    work.phase=ph_; work.phaseLength=MAXB;
    if (FFTA_InitF32(&ctx,&fc,&work)!=FFTA_OK){puts("init fail");return;}
    {   /* enf_fft_engine.c:195-205, verbatim */
        float enbw = ctx.enbwBins;
        if (enbw > 0.0f && enbw < 64.0f) {
            unsigned guard = (unsigned)(enbw + 0.999f) + 4u;
            if (guard > 63u) guard = 63u;
            fc.metrics.exclusionBins = guard;
            FFTA_InitF32(&ctx, &fc, &work);
        }
    }
    for (i=0;i<N;i++) t_[i]= tone_v*sinf(2.0f*3.14159265358979f*hz*(float)i/FSHZ)+dc;
    if (FFTA_ProcessF32(&ctx,t_,N,&rr)!=FFTA_OK){puts("proc fail");return;}
    printf("%-15s tone=%.2fV@%8.2fHz dc=%.2f -> f0=%9.3f A1=%8.4f ENOB=%7.2f THD=%9.2f%% peakbin=%u  %s\n",
      lab,(double)tone_v,(double)hz,(double)dc,(double)rr.FundamentalFrequency,
      (double)rr.FundamentalAmplitude,(double)rr.ENOB,(double)rr.THDPercent,
      (unsigned)(rr.PeakCount?rr.Peaks[0].binIndex:0u),
      (rr.FundamentalFrequency < hz*0.9f) ? "<<< WRONG" : "ok");
}
int main(void){
  struct { const char*n; FFTA_WindowType w; } W[] = {
    {"Hann",FFTA_WINDOW_HANN},{"FlatTop",FFTA_WINDOW_FLATTOP},
    {"BlackmanHarris",FFTA_WINDOW_BLACKMAN_HARRIS},{"Hamming",FFTA_WINDOW_HAMMING},
    {"Blackman",FFTA_WINDOW_BLACKMAN},{"Rect",FFTA_WINDOW_RECTANGULAR}};
  int i;
  puts("== A) bin-centred 750 Hz (bin 64.0), 1.00 V tone on the 1.65 V pedestal ==");
  for(i=0;i<6;i++) run(W[i].n,W[i].w,1.0f,750.0f,1.65f);
  puts("== B) OFF-bin 755 Hz (bin 64.43), same ==");
  for(i=0;i<6;i++) run(W[i].n,W[i].w,1.0f,755.0f,1.65f);
  puts("== C) the app's own comment scenario: 1.42 V tone, 1.93 V offset, off-bin ==");
  for(i=0;i<6;i++) run(W[i].n,W[i].w,1.42f,755.0f,1.93f);
  puts("== D) tone ABOVE the pedestal: 2.50 V tone on 1.65 V, off-bin ==");
  for(i=0;i<6;i++) run(W[i].n,W[i].w,2.50f,755.0f,1.65f);
  return 0;
}
