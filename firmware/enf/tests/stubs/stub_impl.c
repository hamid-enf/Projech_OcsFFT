/*
 * stub_impl.c — the fake HAL/lwIP behaviours for the host adapter test.
 * The globals below are the test's control panel: the test pokes them,
 * calls the adapter through its port vtable, and asserts what the stubs
 * observed. No real hardware — LAW-T.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "stm32h7xx_hal.h"
#include "usart.h"
#include "lwip.h"
#include "lwip/tcp.h"
#include "../../enf.h"   /* shared diagnostic stage identifiers for injection */

/* ---- P1f: the 3-engine ADC fakes (R250) — the shapes
 * stm32h7xx_hal.h declares; the test panel records what the
 * port did. Per-engine arrays are indexed 0/1/2 = ADC1/ADC2/ADC3. */

static int adc_index(ADC_TypeDef *adc)
{
    if (adc == ADC1) { return 0; }
    if (adc == ADC2) { return 1; }
    return 2;
}

ADC_TypeDef        stub_adc1, stub_adc2, stub_adc3;
ADC_Common_TypeDef stub_adc3_common;
volatile uint16_t  stub_vrefint_cal = 24075u; /* 1.212 V @ 3.300 V, 16-bit */
uint16_t           stub_vrefint_raw = 24075u;
int                stub_vref_poll_calls = 0;
int                stub_adc_res_corrupt = 0;   /* R265: the readback test hook */
uint32_t           stub_hal_revision = REV_ID_Y;
/* Stage/engine failure injection is inactive outside the diagnostic matrix. */
int                stub_adc_fail_stage = 0;
int                stub_adc_fail_engine = -1;  /* 0/1/2 */

uint32_t HAL_GetREVID(void) { return stub_hal_revision; }
DMA_Stream_TypeDef stub_dma1_stream1, stub_dma1_stream2, stub_dma1_stream3,
                   stub_dma1_stream4, stub_dma1_stream5;
DMA_Stream_TypeDef stub_dma2_stream0, stub_dma2_stream1,
                   stub_dma2_stream2, stub_dma2_stream3;   /* R151 */
DMA_Stream_TypeDef stub_dma2_stream4;                     /* R160: logic */
DMA_Stream_TypeDef stub_dma2_stream5;                     /* R161: group D */
DMA_Stream_TypeDef stub_dma2_stream6;                     /* R-DAC: DAC1_CH1 tones */
DMA_Stream_TypeDef stub_dma2_stream7;                     /* R-DAC: DAC1_CH2 tones / AWG */
TIM_TypeDef        stub_tim2, stub_tim3, stub_tim5, stub_tim6, stub_tim7,
                   stub_tim8;
TIM_TypeDef        stub_tim1, stub_tim12, stub_tim16, stub_tim17;  /* R148 */
TIM_TypeDef        stub_tim4;                                     /* R160: logic */
GPIO_TypeDef       stub_gpiod;                                    /* R161 */
DAC_TypeDef        stub_dac1;
uint16_t           stub_adc_ring[3][16384];
uint32_t           stub_rcc_enables;
int                stub_gpio_init_calls;
GPIO_TypeDef      *stub_gpio_init_port;
uint16_t           stub_gpio_init_pin;
uint32_t           stub_gpio_init_mode;
uint32_t           stub_gpio_init_alt;
int                stub_adc_init_calls, stub_adc_cal_calls;
int                stub_adc_init_calls_by[3], stub_adc_cal_calls_by[3];
int                stub_adc_startdma_by[3], stub_adc_startdma_calls;
int                stub_adc_stopdma_calls;
int                stub_adc_stopdma_fail_once;
int                stub_tim_stop_fail_once;
uint32_t           stub_adc_chan, stub_adc_dma_len;
uint32_t           stub_adc_chan_by[3], stub_adc_dma_len_by[3];
uint32_t           stub_adc_smpr_by[3];   /* R278: the SMPR ask per ADC */
ADC_InitTypeDef    stub_adc_init;
ADC_InitTypeDef    stub_adc_init_by[3];
DMA_HandleTypeDef *stub_last_dma;
int                stub_tim_init_calls, stub_tim_start_calls, stub_tim_stop_calls;
uint32_t           stub_tim_period, stub_tim_psc, stub_tim_trgo;
int                stub_pwm_start_calls, stub_pwm_stop_calls;
uint32_t           stub_pwm_oc_mode, stub_pwm_pulse, stub_pwm_polarity;
uint32_t           stub_pwm_npolarity, stub_pwm_channel;  /* R148 */
int                stub_bdtr_calls;
uint32_t           stub_bdtr_dtg, stub_bdtr_osr;

uint32_t stub_gpioa_modes[16];        /* last Mode written per PAx pin */
uint32_t stub_gpiof_modes[16], stub_gpioh_modes[16];
uint32_t stub_gpiob_modes[16];        /* R148: the PWM pins live on B */

static void record_pin(GPIO_TypeDef *port, uint16_t pin, uint32_t mode)
{
    uint32_t *modes = NULL;
    int i;
    if (port == GPIOA) {
        modes = stub_gpioa_modes;
    } else if (port == GPIOB) {
        modes = stub_gpiob_modes;
    } else if (port == GPIOF) {
        modes = stub_gpiof_modes;
    } else if (port == GPIOH) {
        modes = stub_gpioh_modes;
    }
    if (modes != NULL) {
        for (i = 0; i < 16; i++) {
            if (pin & (1u << i)) {
                modes[i] = mode;
            }
        }
    }
}

void HAL_GPIO_Init(GPIO_TypeDef *port, GPIO_InitTypeDef *g)
{
    stub_gpio_init_calls++;
    stub_gpio_init_port = port;
    stub_gpio_init_pin = g->Pin;
    stub_gpio_init_mode = g->Mode;
    stub_gpio_init_alt = g->Alternate;
    record_pin(port, g->Pin, g->Mode);
}

HAL_StatusTypeDef HAL_ADC_Init(ADC_HandleTypeDef *hadc)
{
    int i = adc_index(hadc->Instance);
    stub_adc_init_calls++;
    stub_adc_init_calls_by[i]++;
    stub_adc_init = hadc->Init;
    stub_adc_init_by[i] = hadc->Init;
    if (stub_adc_fail_stage == ENF_ADC_START_ADC_INIT && stub_adc_fail_engine == i)
        return HAL_BUSY;
    /* R265: the real HAL_ADC_Init lands Init.Resolution in the CFGR RES
     * field (MODIFY_REG with the in-place constant); the stub mirrors it
     * so the port's register READBACK exercises the same arithmetic on
     * the host. The corrupt hook lets a test simulate a write that did
     * not stick — the readback must then refuse to arm. */
    {
        uint32_t field = hadc->Init.Resolution;
        /* Match the STM32H743 HAL_ADC_Init shipped in Cube v0.21:
         * after Rev.Y, the 8-bit physical RES field is 111, while the
         * stable public ADC_RESOLUTION_8B constant remains 100. */
        if (stub_hal_revision > REV_ID_Y && field == ADC_RESOLUTION_8B) {
            field |= ADC_CFGR_RES_1 | ADC_CFGR_RES_0;
        }
        hadc->Instance->CFGR = (hadc->Instance->CFGR & ~ADC_CFGR_RES)
                             | (field & ADC_CFGR_RES);
    }
    if (stub_adc_res_corrupt) {
        hadc->Instance->CFGR ^= ADC_CFGR_RES;   /* the field lies now */
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_ConfigChannel(ADC_HandleTypeDef *hadc,
                                        ADC_ChannelConfTypeDef *sConfig)
{
    int i = adc_index(hadc->Instance);
    stub_adc_chan = sConfig->Channel;
    stub_adc_chan_by[i] = sConfig->Channel;
    stub_adc_smpr_by[i] = sConfig->SamplingTime;   /* R278 */
    if (stub_adc_fail_stage == ENF_ADC_START_CHANNEL && stub_adc_fail_engine == i)
        return HAL_BUSY;
    return HAL_OK;
}

uint32_t stub_adc_cal_mode = 0xFFFFu;  /* the CalibrationMode argument */
uint32_t stub_adc_cal_cycle_advance; /* simulated calibration delay; zero in ordinary tests */

HAL_StatusTypeDef HAL_ADCEx_Calibration_Start(ADC_HandleTypeDef *hadc,
                                              uint32_t CalibrationMode,
                                              uint32_t SingleDiff)
{
    int i = adc_index(hadc->Instance);
    (void)SingleDiff;
    stub_adc_cal_mode = CalibrationMode;
    stub_dwt.CYCCNT += stub_adc_cal_cycle_advance;
    stub_adc_cal_calls++;
    stub_adc_cal_calls_by[i]++;
    if (stub_adc_fail_stage == ENF_ADC_START_CALIBRATION && stub_adc_fail_engine == i)
        return HAL_BUSY;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_Start_DMA(ADC_HandleTypeDef *hadc, uint32_t *pData,
                                    uint32_t Length)
{
    int i = adc_index(hadc->Instance);
    (void)pData;
    stub_adc_startdma_calls++;
    stub_adc_startdma_by[i]++;
    stub_adc_dma_len = Length;
    stub_adc_dma_len_by[i] = Length;
    if (stub_adc_fail_stage == ENF_ADC_START_ADC_DMA && stub_adc_fail_engine == i)
        return HAL_BUSY;
    if (hadc->DMA_Handle != NULL) {
        ((DMA_HandleTypeDef *)hadc->DMA_Handle)->Instance->NDTR = Length;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_Stop_DMA(ADC_HandleTypeDef *hadc)
{
    (void)hadc;
    stub_adc_stopdma_calls++;
    if (stub_adc_stopdma_fail_once) {
        stub_adc_stopdma_fail_once = 0;
        return HAL_ERROR;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_Start(ADC_HandleTypeDef *hadc)
{
    if (hadc != NULL && hadc->Instance != NULL) {
        hadc->Instance->DR = stub_vrefint_raw;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_PollForConversion(ADC_HandleTypeDef *hadc,
                                            uint32_t Timeout)
{
    (void)hadc;
    (void)Timeout;
    stub_vref_poll_calls++;
    return HAL_OK;
}

uint32_t HAL_ADC_GetValue(ADC_HandleTypeDef *hadc)
{
    return (hadc != NULL && hadc->Instance != NULL) ? hadc->Instance->DR : 0u;
}

HAL_StatusTypeDef HAL_ADC_Stop(ADC_HandleTypeDef *hadc)
{
    (void)hadc;
    return HAL_OK;
}

int      stub_dma_init_calls;
uint32_t stub_dma_req[16];             /* DMAMUX request per stream index */
uint32_t stub_dma_mode[16], stub_dma_dir[16];  /* Init.Mode / Init.Direction */
uint32_t stub_dma_src[16], stub_dma_dst[16];
uint32_t stub_dma_m1[16], stub_dma_len[16];
int      stub_dma_started[16];         /* HAL_DMA_Start count per stream */
int      stub_dma_multibuf_started[16];/* HAL_DMAEx_MultiBufferStart count per stream */
int      stub_dma_aborts;              /* HAL_DMA_Abort count (any stream) */

static int dma_stream_index(DMA_Stream_TypeDef *s)
{
    if (s == &stub_dma1_stream1) { return 1; }
    if (s == &stub_dma1_stream2) { return 2; }
    if (s == &stub_dma1_stream3) { return 3; }
    if (s == &stub_dma1_stream4) { return 4; }
    if (s == &stub_dma1_stream5) { return 5; }
    if (s == &stub_dma2_stream0) { return 8; }    /* R151: the pattern pool */
    if (s == &stub_dma2_stream1) { return 9; }
    if (s == &stub_dma2_stream2) { return 10; }
    if (s == &stub_dma2_stream3) { return 11; }
    if (s == &stub_dma2_stream4) { return 12; }   /* R160: the logic capture */
    if (s == &stub_dma2_stream5) { return 13; }   /* R161: its second group */
    if (s == &stub_dma2_stream6) { return 14; }   /* R-DAC: the DAC test tones */
    if (s == &stub_dma2_stream7) { return 15; }   /* R-DAC: their second channel */
    return 0;
}

/* R171.2: the port DeInits a stream before it Inits it (a half-owned stream
 * makes HAL_DMA_Init answer HAL_ERROR). The stub counts the calls so the host
 * battery can pin the order: DeInit BEFORE Init, both streams. */
int stub_dma_deinit_calls = 0;

/* R171.2: the ORDER, not just the count — a kind/stream pair per call, so the
 * battery can prove DeInit comes immediately before Init on the SAME stream. */
int stub_dma_op_kind[64];      /* 1 = DeInit, 2 = Init */
int stub_dma_op_stream[64];    /* dma_stream_index of the call */
int stub_dma_op_n = 0;

/* R171.2: a stream that REFUSES Init (his bench's ENABLED-stream symptom),
 * indexed like stub_dma_started — the ARM must skip it, not die on it. */
int stub_dma_init_refuse[16];

static void dma_note(int kind, int i)
{
    if (stub_dma_op_n < 64) {
        stub_dma_op_kind[stub_dma_op_n] = kind;
        stub_dma_op_stream[stub_dma_op_n] = i;
        stub_dma_op_n++;
    }
}

HAL_StatusTypeDef HAL_DMA_DeInit(DMA_HandleTypeDef *hdma)
{
    stub_dma_deinit_calls++;
    dma_note(1, (hdma != NULL) ? dma_stream_index(hdma->Instance) : 0);
    if (hdma != NULL && hdma->Instance != NULL) {
        hdma->Instance->CR = 0u;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_DMA_Init(DMA_HandleTypeDef *hdma)
{
    int i = dma_stream_index(hdma->Instance);
    stub_last_dma = hdma;
    stub_dma_init_calls++;
    dma_note(2, i);
    if (i > 0 && stub_dma_init_refuse[i] != 0) {
        return HAL_ERROR;              /* the stream another owner left armed */
    }
    if (i > 0) {
        stub_dma_req[i] = hdma->Init.Request;
        stub_dma_mode[i] = hdma->Init.Mode;
        stub_dma_dir[i] = hdma->Init.Direction;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_DMA_Start(DMA_HandleTypeDef *hdma, uint32_t SrcAddress,
                                uint32_t DstAddress, uint32_t DataLength)
{
    int i = dma_stream_index(hdma->Instance);
    if (i > 0) {
        stub_dma_src[i] = SrcAddress;
        stub_dma_dst[i] = DstAddress;
        stub_dma_len[i] = DataLength;
        stub_dma_started[i]++;
        hdma->Instance->PAR = SrcAddress;
        hdma->Instance->M0AR = DstAddress;
        hdma->Instance->NDTR = DataLength;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_DMAEx_MultiBufferStart(DMA_HandleTypeDef *hdma,
                                             uint32_t SrcAddress,
                                             uint32_t DstAddress,
                                             uint32_t SecondMemAddress,
                                             uint32_t DataLength)
{
    int i = dma_stream_index(hdma->Instance);
    if (i > 0) {
        stub_dma_src[i] = SrcAddress;
        stub_dma_dst[i] = DstAddress;
        stub_dma_m1[i] = SecondMemAddress;
        stub_dma_len[i] = DataLength;
        stub_dma_started[i]++;
        stub_dma_multibuf_started[i]++;
        hdma->Instance->CR = (hdma->Instance->CR & ~DMA_SxCR_CT) | DMA_SxCR_DBM;
        hdma->Instance->PAR = SrcAddress;
        hdma->Instance->M0AR = DstAddress;
        hdma->Instance->M1AR = SecondMemAddress;
        hdma->Instance->NDTR = DataLength;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_DMA_Abort(DMA_HandleTypeDef *hdma)
{
    (void)hdma;
    stub_dma_aborts++;
    return HAL_OK;
}

extern int stub_la_tim_start_fail;
extern int stub_la_tim_init_fail;

static int adc_timer_index(TIM_TypeDef *tim)
{
    if (tim == TIM6) return 0;
    if (tim == TIM8) return 1;
    if (tim == TIM3) return 2;
    return -1;
}

HAL_StatusTypeDef HAL_TIM_Base_Init(TIM_HandleTypeDef *htim)
{
    stub_tim_init_calls++;
    if (stub_la_tim_init_fail && htim->Instance == TIM4) return HAL_ERROR;
    if (stub_adc_fail_stage == ENF_ADC_START_TIMER_INIT &&
        stub_adc_fail_engine == adc_timer_index(htim->Instance)) return HAL_BUSY;
    stub_tim_period = htim->Init.Period;
    stub_tim_psc = htim->Init.Prescaler;
    /* the registers hold the PER-TIMER truth (three engines + PWM share
     * the panel's last-call globals — the registers disambiguate) */
    htim->Instance->PSC = htim->Init.Prescaler;
    htim->Instance->ARR = htim->Init.Period;
    return HAL_OK;
}

/* R671 (B08): the LA pacing timer's own failure knob. adc_timer_index()
 * answers -1 for TIM4, so the ADC stages above can never model a TIM4
 * failure -- and the one arm path that starts DMA BEFORE the timer was
 * therefore untestable. A mock with no failure knob cannot prove a
 * failure path. */
int stub_la_tim_start_fail;
int stub_la_tim_init_fail;

HAL_StatusTypeDef HAL_TIM_Base_Start(TIM_HandleTypeDef *htim)
{
    stub_tim_start_calls++;
    if (stub_la_tim_start_fail && htim->Instance == TIM4) return HAL_ERROR;
    if ((stub_adc_fail_stage == ENF_ADC_START_TIMER_START ||
         stub_adc_fail_stage == ENF_ADC_START_SHARED_START) &&
        stub_adc_fail_engine == adc_timer_index(htim->Instance)) return HAL_BUSY;
    htim->Instance->CR1 |= TIM_CR1_CEN;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_Base_Stop(TIM_HandleTypeDef *htim)
{
    stub_tim_stop_calls++;
    if (stub_tim_stop_fail_once) {
        stub_tim_stop_fail_once = 0;
        return HAL_ERROR;
    }
    htim->Instance->CR1 &= ~TIM_CR1_CEN;
    return HAL_OK;
}

/* ---- P1f: the PWM fakes (TIM5_CH1 / PH10) ------------------------------- */

HAL_StatusTypeDef HAL_TIM_PWM_Init(TIM_HandleTypeDef *htim)
{
    return HAL_TIM_Base_Init(htim);
}

HAL_StatusTypeDef HAL_TIM_PWM_ConfigChannel(TIM_HandleTypeDef *htim,
                                            TIM_OC_InitTypeDef *sConfig,
                                            uint32_t Channel)
{
    /* R148: route the pulse to the CHANNEL's compare register, the way
     * silicon does (the pre-R148 fake always wrote CCR1 — the port only
     * ever asked for channel 1 then). */
    stub_pwm_oc_mode = sConfig->OCMode;
    stub_pwm_pulse = sConfig->Pulse;
    stub_pwm_polarity = sConfig->OCPolarity;
    stub_pwm_npolarity = sConfig->OCNPolarity;
    stub_pwm_channel = Channel;
    switch (Channel) {
    case TIM_CHANNEL_2: htim->Instance->CCR2 = sConfig->Pulse; break;
    case TIM_CHANNEL_3: htim->Instance->CCR3 = sConfig->Pulse; break;
    case TIM_CHANNEL_4: htim->Instance->CCR4 = sConfig->Pulse; break;
    default:            htim->Instance->CCR1 = sConfig->Pulse; break;
    }
    return HAL_OK;
}

/* R148: the BDTR fake lands the fields at their real bit positions
 * (DTG[7:0], OSSR/OSSI, AOE) so a test reading BDTR reads the truth,
 * and preserves MOE (the real HAL writes the register field-wise —
 * enabling/disabling the output stage is the Start/CCER path's job). */
HAL_StatusTypeDef HAL_TIMEx_ConfigBreakDeadTime(
    TIM_HandleTypeDef *htim, TIM_BreakDeadTimeConfigTypeDef *cfg)
{
    stub_bdtr_calls++;
    stub_bdtr_dtg = cfg->DeadTime;
    stub_bdtr_osr = cfg->OffStateRunMode | cfg->OffStateIDLEMode;
    htim->Instance->BDTR = (htim->Instance->BDTR & TIM_BDTR_MOE)
        | (cfg->DeadTime & 0xFFu) | cfg->OffStateRunMode
        | cfg->OffStateIDLEMode | cfg->AutomaticOutput;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_PWM_Start(TIM_HandleTypeDef *htim, uint32_t Channel)
{
    (void)Channel;
    stub_pwm_start_calls++;
    htim->Instance->CCER |= TIM_CCER_CC1E;
    htim->Instance->CR1 |= TIM_CR1_CEN;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_PWM_Stop(TIM_HandleTypeDef *htim, uint32_t Channel)
{
    (void)Channel;
    stub_pwm_stop_calls++;
    htim->Instance->CCER &= ~TIM_CCER_CC1E;
    htim->Instance->CR1 &= ~TIM_CR1_CEN;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIMEx_MasterConfigSynchronization(
    TIM_HandleTypeDef *htim, TIM_MasterConfigTypeDef *sMasterConfig)
{
    stub_tim_trgo = sMasterConfig->MasterOutputTrigger;
    if (stub_adc_fail_stage == ENF_ADC_START_TIMER_CONFIG &&
        stub_adc_fail_engine == adc_timer_index(htim->Instance)) return HAL_BUSY;
    return HAL_OK;
}


/* ---- CMSIS / HAL globals ------------------------------------------------- */

CoreDebug_Type stub_coredebug;
DWT_Type       stub_dwt;
RCC_TypeDef    stub_rcc;                   /* D1CFGR: the CPU prescaler */
uint32_t       SystemCoreClock = 240000000u;  /* the BUS value — as measured */
uint32_t       stub_hclk_freq = 240000000u;   /* what the H7 HAL's GetHCLK returns */
uint32_t       stub_sysclk_freq = 480000000u; /* SYSCLK: the standard 480 MHz config */

/* The real one decodes SYSCLK from the RCC registers (PLL1 M/N/P) — the
 * c_k basis. The fake reads the panel. */
uint32_t HAL_RCC_GetSysClockFreq(void)
{
    return stub_sysclk_freq;
}

/* The real H7 implementation computes common = SYSCLK >> D1CPRE (that IS
 * c_k, written into SystemCoreClock as a side effect) but RETURNS
 * SystemD2Clock = c_k >> HPRE — the BUS clock. The fake is faithful to
 * the RETURN (the trap), not the side effect. */
uint32_t HAL_RCC_GetHCLKFreq(void)
{
    return stub_hclk_freq;
}

/* ---- UART: record what HAL_UART_Receive_DMA armed ------------------------ */

UART_HandleTypeDef huart1;
static DMA_Stream_TypeDef dma_stream;
static DMA_HandleTypeDef  dma_handle = { .Instance = &dma_stream };

uint8_t  *stub_uart_buf;          /* the DMA destination buffer */
uint16_t  stub_uart_buf_size;
int       stub_uart_armed;        /* HAL_UART_Receive_DMA call count */

HAL_StatusTypeDef HAL_UART_Receive_DMA(UART_HandleTypeDef *huart,
                                       uint8_t *pData, uint16_t Size)
{
    if (huart == NULL || pData == NULL || Size == 0) {
        return HAL_ERROR;
    }
    huart->hdmarx = &dma_handle;
    stub_uart_buf = pData;
    stub_uart_buf_size = Size;
    stub_uart_armed++;
    dma_stream.NDTR = Size;       /* the counter starts full */
    return HAL_OK;
}

/* ---- cache maintenance: observe the invalidates --------------------------- */

int32_t   stub_invalidate_calls;
uint32_t *stub_invalidate_addr;
int32_t   stub_invalidate_size;
uint32_t *stub_invalidate_hist[8];
/* R670 (A-FW-01, B01): the alignment sentinel.
 *
 * The Cortex-M7 invalidates whole 32-byte cache lines. Handed an
 * unaligned address, the hardware discards the ENTIRE line containing
 * it -- including the bytes BEFORE it, which belong to the previous
 * chunk the CPU has already read and may still hold dirty. That is why
 * la_dcache_invalidate_span() exists: it masks the address down to a
 * line boundary and extends the span to cover both partial ends.
 *
 * Six call sites performed the raw unaligned invalidate FIRST and then
 * called the aligning helper, so the hazard happened and was then
 * papered over by a correct second call. Every test passed, because the
 * DATA ends up right; what is lost is a neighbouring line, visible only
 * under cache pressure on real silicon.
 *
 * A fake HAL can see what a data check cannot: this counts any
 * invalidate that is not line-aligned in both address and length. It is
 * zero for the whole suite, so a reintroduced raw call fails loudly
 * wherever it appears. */
int32_t   stub_invalidate_unaligned;

/* R716 (audit v2-1 C-1): the free-running DMA, modelled at the only
 * moment a PC can model it. The port calls this invalidate once per
 * copied span -- i.e. exactly where the real DMA keeps writing while the
 * reader copies. Setting this makes the write cursor advance by the
 * requested number of samples DURING the copy, so a reader that proved
 * its barrier once at the top of the call gets lapped mid-flight. */
int32_t   stub_la_lap_samples;
uint32_t  stub_la_lap_bank;
/* R717: a copy takes TIME on the board, and the battery otherwise charges
 * none, so any law about what the clock says during a copy is untestable.
 * This advances the cycle counter per copied span, the same hook and the
 * same instant as the lap above. */
uint32_t  stub_la_copy_cycles;

void SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize)
{
    stub_invalidate_hist[(uint32_t)stub_invalidate_calls & 7u] = addr;
    stub_invalidate_calls++;
    stub_dwt.CYCCNT += stub_la_copy_cycles;
    if (stub_la_lap_samples > 0 && stub_la_lap_bank > 0u) {
        uint32_t bank = stub_la_lap_bank;
        uint32_t ndtr = stub_dma2_stream4.NDTR % bank;
        uint32_t adv = (uint32_t)stub_la_lap_samples;
        uint32_t pos = (bank - ndtr) + adv;         /* walk the cursor on */
        if (((pos / bank) & 1u) != 0u) {
            stub_dma2_stream4.CR ^= DMA_SxCR_CT;    /* it crossed a bank */
        }
        stub_dma2_stream4.NDTR = bank - (pos % bank);
    }
    stub_invalidate_addr = addr;
    stub_invalidate_size = dsize;
    if ((((uintptr_t)addr) & 31u) != 0u || (dsize & 31) != 0) {
        stub_invalidate_unaligned++;
    }
}

/* R282m: the AWG table's clean (memory -> peripheral DMA: the CPU wrote
 * the bytes, the clean makes SRAM hold them before NDTR starts walking) */
int32_t   stub_clean_calls;
uint32_t *stub_clean_addr;
int32_t   stub_clean_size;

void SCB_CleanDCache_by_Addr(uint32_t *addr, int32_t dsize)
{
    stub_clean_calls++;
    stub_clean_addr = addr;
    stub_clean_size = dsize;
}

/* R166: the SDRAM probe's both-ways call (clean + invalidate in one) */
int32_t stub_cleaninvalidate_calls;

void SCB_CleanInvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize)
{
    (void)addr;
    (void)dsize;
    stub_cleaninvalidate_calls++;
}

/* ---- GPIO + tick: observe the PHY reset sequence -------------------------- */

GPIO_TypeDef stub_gpioa, stub_gpiob, stub_gpioc, stub_gpiof, stub_gpioh;

uint32_t     stub_tick;
uint32_t     stub_tick_at_write[8];      /* HAL_GetTick() at each write */
GPIO_TypeDef *stub_gpio_port_at_write[8];
uint16_t     stub_gpio_pin_at_write[8];
GPIO_PinState stub_gpio_state_at_write[8];
int          stub_gpio_writes;

void HAL_GPIO_WritePin(GPIO_TypeDef *port, uint16_t pin, GPIO_PinState state)
{
    if (stub_gpio_writes < 8) {
        stub_tick_at_write[stub_gpio_writes] = stub_tick;
        stub_gpio_port_at_write[stub_gpio_writes] = port;
        stub_gpio_pin_at_write[stub_gpio_writes] = pin;
        stub_gpio_state_at_write[stub_gpio_writes] = state;
    }
    stub_gpio_writes++;
}

void HAL_Delay(uint32_t Delay)
{
    stub_tick += Delay;               /* fake time, no real sleep */
}

uint32_t HAL_GetTick(void)
{
    return stub_tick;
}

/* ---- lwIP: capture what the adapter sent ---------------------------------- */

const ip_addr_t ip_addr_any;

struct netif *netif_list;
struct netif *netif_default;
struct netif  stub_netif;

int        stub_netif_set_addr_calls;
ip4_addr_t stub_netif_ip, stub_netif_nm, stub_netif_gw;

int        stub_alloc_fail;       /* test: make pbuf_alloc fail */
int        stub_send_result = ERR_OK;   /* test: make udp_sendto fail */

uint16_t   stub_bind_port;
int        stub_bind_calls;

uint8_t    stub_sent_bytes[2048];
uint16_t   stub_sent_len;
ip4_addr_t stub_sent_ip;
u8_t       stub_sent_ip_type;     /* must be IPADDR_TYPE_V4 (dual-stack law) */
uint16_t   stub_sent_port;
int        stub_send_calls;

/* R817: raw-TCP server/send controls, separate from the legacy UDP capture. */
static struct tcp_pcb stub_tcp_server_pcb, stub_tcp_accepted_pcb;
struct tcp_pcb *stub_tcp_listener;
struct tcp_pcb *stub_tcp_peer;
int stub_tcp_bind_calls;
u16_t stub_tcp_bind_port;
int stub_tcp_listen_calls;
int stub_tcp_accept_calls;
int stub_tcp_write_calls;
int stub_tcp_output_calls;
int stub_tcp_send_result = ERR_OK;
int stub_tcp_output_result = ERR_OK;
u16_t stub_tcp_sndbuf_bytes = 65535u;
u8_t stub_tcp_sent_bytes[2048];
u16_t stub_tcp_sent_len;

int ip4addr_aton(const char *cp, ip4_addr_t *addr)
{
    unsigned a, b, c, d;
    if (cp == NULL || addr == NULL) {
        return 0;
    }
    if (sscanf(cp, "%u.%u.%u.%u", &a, &b, &c, &d) != 4) {
        return 0;
    }
    if (a > 255u || b > 255u || c > 255u || d > 255u) {
        return 0;
    }
    IP4_ADDR(addr, a, b, c, d);   /* network order, like the real one */
    return 1;
}

void netif_set_addr(struct netif *netif, const ip4_addr_t *ipaddr,
                    const ip4_addr_t *netmask, const ip4_addr_t *gw)
{
    (void)netif;
    stub_netif_set_addr_calls++;
    stub_netif_ip = *ipaddr;
    stub_netif_nm = *netmask;
    stub_netif_gw = *gw;
}

struct pbuf *pbuf_alloc(pbuf_layer layer, u16_t length, pbuf_type type)
{
    struct pbuf *p;
    (void)layer; (void)type;
    if (stub_alloc_fail) {
        return NULL;
    }
    p = (struct pbuf *)malloc(sizeof(struct pbuf) + length);
    if (p == NULL) {
        return NULL;
    }
    p->next = NULL;
    p->payload = (uint8_t *)p + sizeof(struct pbuf);
    p->len = length;
    p->tot_len = length;
    p->ref = 1u;
    p->type = (u8_t)type;
    return p;
}

void pbuf_ref(struct pbuf *p)
{
    if (p != NULL) {
        p->ref++;
    }
}

u8_t pbuf_free(struct pbuf *p)
{
    u8_t count = 0u;
    while (p != NULL) {
        struct pbuf *q = p->next;
        if (p->ref == 0u) {
            break;
        }
        p->ref--;
        if (p->ref == 0u) {
            free(p);
            count++;
            p = q;
        } else {
            break;
        }
    }
    return count;
}

struct udp_pcb *udp_new(void)
{
    static struct udp_pcb pcb;    /* one socket — enough for the adapter */
    return &pcb;
}

err_t udp_bind(struct udp_pcb *pcb, const ip_addr_t *ipaddr, u16_t port)
{
    (void)ipaddr;
    pcb->local_port = port;
    stub_bind_calls++;
    stub_bind_port = port;
    return ERR_OK;
}

err_t udp_sendto(struct udp_pcb *pcb, struct pbuf *p,
                 const ip_addr_t *dst_ip, u16_t dst_port)
{
    struct netif *nf;
    (void)pcb;
    stub_send_calls++;
    if (p->len <= sizeof(stub_sent_bytes)) {
        memcpy(stub_sent_bytes, p->payload, p->len);
        stub_sent_len = p->len;
    }
    /* dual-stack strictness: the adapter MUST have built a V4 address */
    stub_sent_ip_type = dst_ip->type;
    stub_sent_ip = dst_ip->u_addr.ip4;
    stub_sent_port = dst_port;
    if (stub_send_result != ERR_OK) {
        return (err_t)stub_send_result;
    }
    nf = (netif_default != NULL) ? netif_default : netif_list;
    if (nf != NULL && nf->linkoutput != NULL) {
        return nf->linkoutput(nf, p);
    }
    return ERR_OK;
}

struct tcp_pcb *tcp_new(void)
{
    memset(&stub_tcp_server_pcb, 0, sizeof(stub_tcp_server_pcb));
    stub_tcp_server_pcb.snd_buf = stub_tcp_sndbuf_bytes;
    return &stub_tcp_server_pcb;
}

err_t tcp_bind(struct tcp_pcb *pcb, const ip_addr_t *ipaddr, u16_t port)
{
    (void)ipaddr;
    stub_tcp_bind_calls++;
    stub_tcp_bind_port = port;
    pcb->local_port = port;
    return ERR_OK;
}

struct tcp_pcb *tcp_listen(struct tcp_pcb *pcb)
{
    stub_tcp_listen_calls++;
    pcb->is_listen = 1u;
    stub_tcp_listener = pcb;
    return pcb;
}

void tcp_accept(struct tcp_pcb *pcb, tcp_accept_fn accept)
{
    pcb->accept = accept;
}

void tcp_arg(struct tcp_pcb *pcb, void *arg)
{
    pcb->callback_arg = arg;
}

void tcp_recv(struct tcp_pcb *pcb, tcp_recv_fn recv)
{
    pcb->recv = recv;
}

void tcp_err(struct tcp_pcb *pcb, tcp_err_fn err)
{
    pcb->err = err;
}

void tcp_poll(struct tcp_pcb *pcb, tcp_poll_fn poll, u8_t interval)
{
    pcb->poll = poll;
    pcb->poll_interval = interval;
}

void tcp_nagle_disable(struct tcp_pcb *pcb)
{
    (void)pcb;
}

u16_t tcp_sndbuf(const struct tcp_pcb *pcb)
{
    return pcb == NULL ? 0u : pcb->snd_buf;
}

err_t tcp_write(struct tcp_pcb *pcb, const void *data, u16_t len, u8_t apiflags)
{
    stub_tcp_write_calls++;
    if (stub_tcp_send_result != ERR_OK) return (err_t)stub_tcp_send_result;
    if (pcb == NULL || data == NULL || pcb->snd_buf < len
        || len > sizeof(stub_tcp_sent_bytes)) return ERR_MEM;
    if (apiflags != TCP_WRITE_FLAG_COPY) return ERR_VAL;
    memcpy(stub_tcp_sent_bytes, data, len);
    stub_tcp_sent_len = len;
    pcb->snd_buf = (u16_t)(pcb->snd_buf - len);
    return ERR_OK;
}

err_t tcp_output(struct tcp_pcb *pcb)
{
    (void)pcb;
    stub_tcp_output_calls++;
    return (err_t)stub_tcp_output_result;
}

void tcp_recved(struct tcp_pcb *pcb, u16_t len)
{
    if (pcb != NULL && (uint32_t)pcb->snd_buf + len <= 65535u)
        pcb->snd_buf = (u16_t)(pcb->snd_buf + len);
}

err_t tcp_close(struct tcp_pcb *pcb)
{
    if (pcb == stub_tcp_peer) stub_tcp_peer = NULL;
    if (pcb == stub_tcp_listener) stub_tcp_listener = NULL;
    return ERR_OK;
}

void tcp_abort(struct tcp_pcb *pcb)
{
    if (pcb == stub_tcp_peer) stub_tcp_peer = NULL;
    if (pcb == stub_tcp_listener) stub_tcp_listener = NULL;
}

int stub_tcp_accept_client(void)
{
    err_t rc;
    if (stub_tcp_listener == NULL || stub_tcp_listener->accept == NULL)
        return ERR_VAL;
    memset(&stub_tcp_accepted_pcb, 0, sizeof(stub_tcp_accepted_pcb));
    stub_tcp_accepted_pcb.snd_buf = stub_tcp_sndbuf_bytes;
    stub_tcp_peer = &stub_tcp_accepted_pcb;
    stub_tcp_accept_calls++;
    rc = stub_tcp_listener->accept(stub_tcp_listener->callback_arg,
                                   stub_tcp_peer, ERR_OK);
    if (rc != ERR_OK && rc != ERR_ABRT) stub_tcp_peer = NULL;
    return (int)rc;
}

/* ---- STM32H7 HAL ETH async TX stub (mirrors v1.11.5 / v1.12.1) --------- */

ETH_TypeDef        stub_eth;
ETH_HandleTypeDef  heth;
ETH_DMADescTypeDef stub_eth_tx_descs[ETH_TX_DESC_CNT];
int                stub_eth_txfree_enabled = 1;
int                stub_eth_transmit_it_calls;
int                stub_eth_release_calls;
uint32_t           stub_eth_last_tx_attrs;
uint32_t           stub_eth_last_tx_csum;
uint32_t           stub_eth_last_tx_len;

void HAL_ETH_TxFreeCallback(uint32_t *buff)
{
    if (stub_eth_txfree_enabled && buff != NULL) {
        pbuf_free((struct pbuf *)(void *)buff);
    }
}

HAL_StatusTypeDef HAL_ETH_Transmit_IT(ETH_HandleTypeDef *heth_ptr,
                                      ETH_TxPacketConfigTypeDef *pTxConfig)
{
    ETH_BufferTypeDef *buf;
    uint32_t idx;
    uint32_t segs = 0u;
    if (heth_ptr == NULL || pTxConfig == NULL || pTxConfig->TxBuffer == NULL
        || heth_ptr->Init.TxDesc == NULL) {
        return HAL_ERROR;
    }
    if (heth_ptr->gState != HAL_ETH_STATE_STARTED) {
        return HAL_ERROR;
    }
    for (buf = pTxConfig->TxBuffer; buf != NULL; buf = buf->next) {
        segs++;
    }
    if (segs == 0u || segs > 2u) {
        /* Real H7 ETH descriptor supports at most 2 buffers per descriptor;
         * >2 would span multiple descriptors and expose the HAL release quirk
         * on non-LD descriptors. Enforce <=2 segments explicitly in the stub. */
        heth_ptr->ErrorCode |= HAL_ETH_ERROR_PARAM;
        return HAL_ERROR;
    }
    idx = heth_ptr->TxDescList.CurTxDesc % ETH_TX_DESC_CNT;
    if (heth_ptr->TxDescList.BuffersInUse >= ETH_TX_DESC_CNT
        || (heth_ptr->Init.TxDesc[idx].DESC3 & ETH_DMATXNDESCRF_OWN) != 0u
        || heth_ptr->TxDescList.PacketAddress[idx] != NULL) {
        heth_ptr->ErrorCode |= HAL_ETH_ERROR_BUSY;
        return HAL_ERROR;
    }
    heth_ptr->Init.TxDesc[idx].DESC0 = (uint32_t)(uintptr_t)pTxConfig->TxBuffer->buffer;
    heth_ptr->Init.TxDesc[idx].DESC1 = (pTxConfig->TxBuffer->next != NULL)
        ? (uint32_t)(uintptr_t)pTxConfig->TxBuffer->next->buffer : 0u;
    heth_ptr->Init.TxDesc[idx].DESC2 = pTxConfig->Length;
    heth_ptr->Init.TxDesc[idx].DESC3 = ETH_DMATXNDESCRF_OWN | ETH_DMATXNDESCRF_FD
                                     | ETH_DMATXNDESCRF_LD;
    heth_ptr->TxDescList.PacketAddress[idx] = (uint32_t *)pTxConfig->pData;
    heth_ptr->TxDescList.CurrentPacketAddress = (uint32_t *)pTxConfig->pData;
    heth_ptr->TxDescList.BuffersInUse++;
    heth_ptr->TxDescList.CurTxDesc = (idx + 1u) % ETH_TX_DESC_CNT;
    stub_eth_transmit_it_calls++;
    stub_eth_last_tx_attrs = pTxConfig->Attributes;
    stub_eth_last_tx_csum = pTxConfig->ChecksumCtrl;
    stub_eth_last_tx_len = pTxConfig->Length;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ETH_ReleaseTxPacket(ETH_HandleTypeDef *heth_ptr)
{
    uint32_t idx;
    if (heth_ptr == NULL || heth_ptr->Init.TxDesc == NULL) {
        return HAL_ERROR;
    }
    stub_eth_release_calls++;
    idx = heth_ptr->TxDescList.releaseIndex % ETH_TX_DESC_CNT;
    while (heth_ptr->TxDescList.BuffersInUse > 0u) {
        if ((heth_ptr->Init.TxDesc[idx].DESC3 & ETH_DMATXNDESCRF_OWN) != 0u) {
            break;
        }
        if (heth_ptr->TxDescList.PacketAddress[idx] == NULL) {
            break;
        }
        HAL_ETH_TxFreeCallback(heth_ptr->TxDescList.PacketAddress[idx]);
        heth_ptr->TxDescList.PacketAddress[idx] = NULL;
        heth_ptr->TxDescList.BuffersInUse--;
        idx = (idx + 1u) % ETH_TX_DESC_CNT;
        heth_ptr->TxDescList.releaseIndex = idx;
    }
    return HAL_OK;
}

void stub_eth_complete_one_tx(void)
{
    uint32_t i;
    if (heth.Init.TxDesc == NULL) {
        return;
    }
    for (i = 0u; i < ETH_TX_DESC_CNT; i++) {
        uint32_t idx = (heth.TxDescList.releaseIndex + i) % ETH_TX_DESC_CNT;
        if ((heth.Init.TxDesc[idx].DESC3 & ETH_DMATXNDESCRF_OWN) != 0u) {
            heth.Init.TxDesc[idx].DESC3 &= ~ETH_DMATXNDESCRF_OWN;
            return;
        }
    }
}

void stub_eth_complete_all_tx(void)
{
    uint32_t i;
    if (heth.Init.TxDesc == NULL) {
        return;
    }
    for (i = 0u; i < ETH_TX_DESC_CNT; i++) {
        heth.Init.TxDesc[i].DESC3 &= ~ETH_DMATXNDESCRF_OWN;
    }
}

/* The stub battery does not link enf_ctl.c (the ENF command plane), where
 * the stop-reason counters live. Mirror the definitions here so
 * enf_stream.c can reference them; this battery never asserts their
 * values (the host C battery does). */
#include "../enf_internal.h"
volatile uint8_t  g_enf_last_stop_reason;
volatile uint32_t g_enf_stop_reason_counts[6];
