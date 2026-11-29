/*
 * stm32h7xx_hal.h — HOST-TEST STUB, not the real HAL.
 *
 * Part of the R243a lesson: enf_stm32_port.c used a Cube-generated global
 * (gnetif) that no header declares — and nothing caught it until ENF's
 * ARM build. The adapter is now type-checked on the host too, against
 * these stubs (tests/run.sh -> test_port_stub). Signatures mirror the
 * real STM32H7 HAL / CMSIS shapes so the check is meaningful; the
 * behaviours are faked in stub_impl.c.
 *
 * The REAL HAL is used only on the board — this file never leaves
 * tests/stubs/ and is exempt from static check #95 (which still bans
 * HAL/lwIP includes everywhere else in firmware/enf).
 */
#ifndef STUB_STM32H7XX_HAL_H
#define STUB_STM32H7XX_HAL_H

#include <stdint.h>

typedef enum {
    HAL_OK      = 0x00u,
    HAL_ERROR   = 0x01u,
    HAL_BUSY    = 0x02u,
    HAL_TIMEOUT = 0x03u
} HAL_StatusTypeDef;

/* the real macro reads the stream's counter register (H7 DMA: NDTR); CR
 * mirrors the enable + double-buffer target bits the port's guards check */
typedef struct { volatile uint32_t CR, NDTR, PAR, M0AR, M1AR; } DMA_Stream_TypeDef;
typedef struct {
    uint32_t Request, Direction, PeriphInc, MemInc, PeriphDataAlignment,
             MemDataAlignment, Mode, Priority, FIFOMode, FIFOThreshold,
             MemBurst, PeriphBurst;
} DMA_InitTypeDef;
typedef struct {
    DMA_Stream_TypeDef *Instance;
    DMA_InitTypeDef     Init;      /* P1: the ADC engine configures DMA itself */
    void               *Parent;
    uint32_t            ErrorCode;
} DMA_HandleTypeDef;
typedef struct { DMA_HandleTypeDef *hdmarx; } UART_HandleTypeDef;

HAL_StatusTypeDef HAL_UART_Receive_DMA(UART_HandleTypeDef *huart,
                                       uint8_t *pData, uint16_t Size);

#define __HAL_DMA_GET_COUNTER(__HANDLE__) ((uint32_t)((__HANDLE__)->Instance->NDTR))

/* GPIO (the shapes the PHY-reset path uses) */
typedef struct { volatile uint32_t MODER, OTYPER, OSPEEDR, PUPDR, IDR, ODR; } GPIO_TypeDef;
extern GPIO_TypeDef stub_gpioa, stub_gpiob, stub_gpioc, stub_gpiof, stub_gpioh;
extern GPIO_TypeDef stub_gpiod;   /* R161 */
#define GPIOA (&stub_gpioa)
#define GPIOB (&stub_gpiob)
#define GPIOC (&stub_gpioc)
#define GPIOF (&stub_gpiof)
#define GPIOH (&stub_gpioh)
#define GPIOD (&stub_gpiod)   /* R161: the second capture group */

#define GPIO_PIN_0  ((uint16_t)0x0001u)
#define GPIO_PIN_1  ((uint16_t)0x0002u)
#define GPIO_PIN_2  ((uint16_t)0x0004u)
#define GPIO_PIN_3  ((uint16_t)0x0008u)
#define GPIO_PIN_4  ((uint16_t)0x0010u)
#define GPIO_PIN_5  ((uint16_t)0x0020u)
#define GPIO_PIN_6  ((uint16_t)0x0040u)
#define GPIO_PIN_7  ((uint16_t)0x0080u)
#define GPIO_PIN_8  ((uint16_t)0x0100u)
#define GPIO_PIN_9  ((uint16_t)0x0200u)
#define GPIO_PIN_10 ((uint16_t)0x0400u)
#define GPIO_PIN_11 ((uint16_t)0x0800u)
#define GPIO_PIN_12 ((uint16_t)0x1000u)
#define GPIO_PIN_13 ((uint16_t)0x2000u)
#define GPIO_PIN_14 ((uint16_t)0x4000u)
#define GPIO_PIN_15 ((uint16_t)0x8000u)

typedef enum {
    GPIO_PIN_RESET = 0u,
    GPIO_PIN_SET   = 1u
} GPIO_PinState;

void     HAL_GPIO_WritePin(GPIO_TypeDef *port, uint16_t pin, GPIO_PinState state);
void     HAL_Delay(uint32_t Delay);
uint32_t HAL_GetTick(void);

/* CMSIS cache maintenance (the R243h coherence law: invalidate before the
 * CPU reads anything a DMA wrote) */
void SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize);
/* R282m: the AWG's TX-side cache law — the CPU writes the table, the
 * CLEAN pushes the bytes to SRAM before the DMA reads them (the RX side
 * invalidates; this side cleans — one buffer, two directions, two laws) */
void SCB_CleanDCache_by_Addr(uint32_t *addr, int32_t dsize);
/* R166: the R166 probe writes three words into the SDRAM pool and reads them
 * back — clean (push them out) then invalidate (drop the lines so the
 * read-back is the chip's answer, not the cache's) is one CMSIS call */
void SCB_CleanInvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize);
extern int32_t   stub_cleaninvalidate_calls;
extern int32_t   stub_clean_calls;
extern uint32_t *stub_clean_addr;
extern int32_t   stub_clean_size;

/* CMSIS debug shapes (DWT cycle counter + CoreDebug enable) */
typedef struct { volatile uint32_t DEMCR; } CoreDebug_Type;
typedef struct {
    volatile uint32_t CTRL;
    volatile uint32_t CYCCNT;
    volatile uint32_t LAR;
} DWT_Type;

extern CoreDebug_Type stub_coredebug;
extern DWT_Type       stub_dwt;
#define CoreDebug                  (&stub_coredebug)
#if defined(ENF_TEST_DWT_AUTO)
DWT_Type *stub_mdma_get_dwt(void);
#define DWT                        (stub_mdma_get_dwt())
#else
#define DWT                        (&stub_dwt)
#endif
#define CoreDebug_DEMCR_TRCENA_Msk (1UL << 24)
#define DWT_CTRL_CYCCNTENA_Msk     (1UL << 0)

extern uint32_t SystemCoreClock;   /* the test sets this (e.g. 480 MHz) */

/* ---- P1f: the 3-engine ADC shapes (R250) ---------------------------------
 * Signatures mirror the real H7 HAL; the behaviours are faked in
 * stub_impl.c. The HOST build redirects the port's three DMA rings to
 * real host arrays (the real rings live at fixed D2-SRAM addresses the
 * host cannot map) — the port's #ifndef guards honour these overrides. */
extern uint16_t stub_adc_ring[3][16384];   /* [engine 0/1/2][sample] */
#define ENF_ADC_RING       16384u          /* the port's #ifndef keeps this */
#define ENF_ADC_RING_PTR1  ((volatile uint16_t *)stub_adc_ring[0])
#define ENF_ADC_RING_PTR2  ((volatile uint16_t *)stub_adc_ring[1])
#define ENF_ADC_RING_PTR3  ((volatile uint16_t *)stub_adc_ring[2])

/* R265: CFGR joins the stub's ADC map — the port's register READBACK
 * reads the CFGR RES field after HAL_ADC_Init (the real ADC_TypeDef has
 * it; the stub only models the words the port touches). */
typedef struct { volatile uint32_t CFGR, DR, ISR; } ADC_TypeDef;
typedef struct { volatile uint32_t CCR; } ADC_Common_TypeDef;
extern ADC_TypeDef stub_adc1, stub_adc2, stub_adc3;
extern ADC_Common_TypeDef stub_adc3_common;
extern volatile uint16_t stub_vrefint_cal;
extern uint16_t stub_vrefint_raw;
extern int stub_vref_poll_calls;
#define ADC1               (&stub_adc1)
#define ADC2               (&stub_adc2)
#define ADC3               (&stub_adc3)
#define ADC3_COMMON        (&stub_adc3_common)
#define ADC_CCR_VREFEN     0x00400000u
#define ENF_VREFINT_CAL_PTR (&stub_vrefint_cal)

typedef struct {
    uint32_t ClockPrescaler, Resolution, ScanConvMode, EOCSelection,
             LowPowerAutoWait, ContinuousConvMode, NbrOfConversion,
             DiscontinuousConvMode, ExternalTrigConv, ExternalTrigConvEdge,
             ConversionDataManagement, Overrun, LeftBitShift, OversamplingMode;
} ADC_InitTypeDef;
typedef struct {
    uint32_t Channel, Rank, SamplingTime, SingleDiff, OffsetNumber;
    int32_t  Offset;
} ADC_ChannelConfTypeDef;
typedef struct { ADC_TypeDef *Instance; ADC_InitTypeDef Init; void *DMA_Handle; } ADC_HandleTypeDef;
/* Model the HAL's write-one-to-clear OVR semantics in host memory. */
#define RESET 0u
#define ADC_FLAG_OVR (1u << 4)
#define __HAL_ADC_GET_FLAG(h, flag) (((h)->Instance->ISR & (flag)) == (flag))
#define __HAL_ADC_CLEAR_FLAG(h, flag) ((h)->Instance->ISR &= ~(flag))

/* the async kernel divider (the helper v0.2 tree: PLL2 -> 36 MHz) */
#define ADC_CLOCK_ASYNC_DIV1          0x0u
#define ADC_CLOCK_SYNC_PCLK_DIV4      0x1u
/* R265: the CFGR RES field, CMSIS style. The position below is the
 * stub's STAND-IN — the real stm32h7xx.h supplies the real one on the
 * board build; the port references the MACROS only (the -p1a law), so
 * both builds read the same field either way. */
/* STM32H743 / ADC_VER_V5_X as in the project Cube headers. */
#define ADC_VER_V5_X                  1
#define REV_ID_Y                      0x1003u
uint32_t HAL_GetREVID(void);

#define ADC_CFGR_RES_Pos              2u
#define ADC_CFGR_RES                  (0x7u << ADC_CFGR_RES_Pos)
#define ADC_CFGR_RES_0                (0x1u << ADC_CFGR_RES_Pos)
#define ADC_CFGR_RES_1                (0x2u << ADC_CFGR_RES_Pos)
#define ADC_CFGR_RES_2                (0x4u << ADC_CFGR_RES_Pos)
/* R265: the resolution constants now mirror the REAL stm32h7xx_hal_adc.h
 * convention — the LL/HAL defines them as the IN-PLACE CFGR RES field
 * values (16B = 0x0, 14B = RES_0, 12B = RES_1, 10B = RES_1|RES_0,
 * 8B = RES_2), which is exactly why the port's readback can compare the
 * register field against the constant. The stub's old 0x0..0x4
 * placeholders were position-blind stand-ins. */
#define ADC_RESOLUTION_16B            0x00000000u
#define ADC_RESOLUTION_14B            (ADC_CFGR_RES_0)
#define ADC_RESOLUTION_12B            (ADC_CFGR_RES_1)
#define ADC_RESOLUTION_10B            (ADC_CFGR_RES_1 | ADC_CFGR_RES_0)
#define ADC_RESOLUTION_8B             (ADC_CFGR_RES_2)
#define ADC_SCAN_DISABLE              0x0u
#define ADC_EOC_SINGLE_CONV           0x1u
/* distinct STAND-IN encodings — the REAL values come from the project's
 * stm32h7xx_hal_adc.h on the board build (the port references the MACROS,
 * never literals — the -p1a law). T6=0xD matches the register-level ST
 * example (EXTSEL 13 = TIM6_TRGO). */
#define ADC_EXTERNALTRIG_T6_TRGO      0xDu
#define ADC_EXTERNALTRIG_T8_TRGO      0x8u
#define ADC_EXTERNALTRIG_T3_TRGO      0x3u
#define ADC_SOFTWARE_START            0x0u
#define ADC_EXTERNALTRIGCONVEDGE_NONE 0x0u
#define ADC_EXTERNALTRIGCONVEDGE_RISING 0x1u
#define ADC_CONVERSIONDATA_DR         0x0u
#define ADC_CONVERSIONDATA_DMA_CIRCULAR 0x3u
#define ADC_OVR_DATA_OVERWRITTEN      0x1u
#define ADC_LEFTBITSHIFT_NONE         0x0u
#define ADC_CHANNEL_3                 0x3u   /* PA6 = ADC12_INP3, PF7 = ADC3_INP3 */
#define ADC_CHANNEL_15                0xFu   /* PA3 = ADC1_INP15 */
#define ADC_CHANNEL_VREFINT           0x13u  /* ADC3_INP19 = internal 1.212 V bandgap */
#define ADC_REGULAR_RANK_1            0x1u
/* R278: the H7's full SMPR ladder (AN2834 Table 2, the STM32H7 column) —
 * the field values ARE the SMP code 0..7. 8.5 cycles was the P1 hardcode. */
#define ADC_SAMPLETIME_1CYCLE_5      0x0u
#define ADC_SAMPLETIME_2CYCLES_5     0x1u
#define ADC_SAMPLETIME_8CYCLES_5     0x2u   /* real H7 list: 1.5/2.5/8.5/16.5/... — NO 6.5 */
#define ADC_SAMPLETIME_16CYCLES_5    0x3u
#define ADC_SAMPLETIME_32CYCLES_5    0x4u
#define ADC_SAMPLETIME_64CYCLES_5    0x5u
#define ADC_SAMPLETIME_387CYCLES_5   0x6u
#define ADC_SAMPLETIME_810CYCLES_5   0x7u
#define ADC_SINGLE_ENDED              0x0u
#define ADC_OFFSET_NONE               0x0u
#define DISABLE                       0u

HAL_StatusTypeDef HAL_ADC_Init(ADC_HandleTypeDef *hadc);
HAL_StatusTypeDef HAL_ADC_ConfigChannel(ADC_HandleTypeDef *hadc,
                                        ADC_ChannelConfTypeDef *sConfig);
HAL_StatusTypeDef HAL_ADCEx_Calibration_Start(ADC_HandleTypeDef *hadc,
                                              uint32_t CalibrationMode,
                                              uint32_t SingleDiff);
#define ADC_CALIB_OFFSET           0x0u   /* real adc_ex.h values */
#define ADC_CALIB_OFFSET_LINEARITY 0x1u
HAL_StatusTypeDef HAL_ADC_Start_DMA(ADC_HandleTypeDef *hadc, uint32_t *pData,
                                    uint32_t Length);
HAL_StatusTypeDef HAL_ADC_Stop_DMA(ADC_HandleTypeDef *hadc);
HAL_StatusTypeDef HAL_ADC_Start(ADC_HandleTypeDef *hadc);
HAL_StatusTypeDef HAL_ADC_PollForConversion(ADC_HandleTypeDef *hadc,
                                            uint32_t Timeout);
uint32_t          HAL_ADC_GetValue(ADC_HandleTypeDef *hadc);
HAL_StatusTypeDef HAL_ADC_Stop(ADC_HandleTypeDef *hadc);

extern DMA_Stream_TypeDef stub_dma1_stream1, stub_dma1_stream2, stub_dma1_stream3,
                          stub_dma1_stream4, stub_dma1_stream5;
#define DMA1_Stream1        (&stub_dma1_stream1)
#define DMA1_Stream2        (&stub_dma1_stream2)
#define DMA1_Stream3        (&stub_dma1_stream3)
#define DMA1_Stream4        (&stub_dma1_stream4)
#define DMA1_Stream5        (&stub_dma1_stream5)
extern DMA_Stream_TypeDef stub_dma2_stream0, stub_dma2_stream1,
                          stub_dma2_stream2, stub_dma2_stream3;  /* R151 */
extern DMA_Stream_TypeDef stub_dma2_stream4;                     /* R160: logic */
extern DMA_Stream_TypeDef stub_dma2_stream5;                     /* R161: group D */
extern DMA_Stream_TypeDef stub_dma2_stream6;                     /* R-DAC: the owner's CubeMX — DAC1_CH1 */
extern DMA_Stream_TypeDef stub_dma2_stream7;                     /* R-DAC: the owner's CubeMX — DAC1_CH2 */
#define DMA2_Stream0        (&stub_dma2_stream0)
#define DMA2_Stream1        (&stub_dma2_stream1)
#define DMA2_Stream2        (&stub_dma2_stream2)
#define DMA2_Stream3        (&stub_dma2_stream3)
#define DMA2_Stream4        (&stub_dma2_stream4)   /* R160: the logic capture */
#define DMA2_Stream5        (&stub_dma2_stream5)   /* R161: its second group */
#define DMA2_Stream6        (&stub_dma2_stream6)   /* R-DAC: the owner's CubeMX — DAC1_CH1 */
#define DMA2_Stream7        (&stub_dma2_stream7)   /* R-DAC: the owner's CubeMX — DAC1_CH2 */
#define DMA_REQUEST_TIM1_UP    15u   /* R151: real DMAMUX1 timer-up IDs */
#define DMA_REQUEST_TIM5_UP    59u
#define DMA_REQUEST_TIM16_UP   110u
#define DMA_REQUEST_TIM17_UP   112u
/* R160: a STUB token, not a hardware number — the board build takes the
 * name from hal_dma.h's own enum (the R151 lesson: never hand-type a
 * DMAMUX id). The host battery only proves the code PATH. */
#define DMA_REQUEST_TIM4_UP    (0x1000u + 4u)
#define DMA_REQUEST_TIM4_CH1   (0x1000u + 5u) /* R174.12: dedicated 2nd DMAMUX request for Port D */
#define DMA_REQUEST_ADC1       9u    /* real DMAMUX1 request IDs (hal_dma.h) */
#define DMA_REQUEST_ADC2       10u
#define DMA_REQUEST_ADC3       115u
#define DMA_REQUEST_DAC1_CH1   67u
#define DMA_REQUEST_DAC1_CH2   68u
#define DMA_PERIPH_TO_MEMORY   0x0u
#define DMA_MEMORY_TO_PERIPH   0x1u
#define DMA_PINC_DISABLE       0x0u
#define DMA_MINC_ENABLE        0x1u
#define DMA_PDATAALIGN_BYTE     0x0u   /* R183: 1-byte GPIOH->IDR[15:8] DMA */
#define DMA_MDATAALIGN_BYTE     0x0u
#define DMA_PDATAALIGN_HALFWORD 0x1u
#define DMA_MDATAALIGN_HALFWORD 0x1u
#define DMA_PDATAALIGN_WORD     0x2u   /* R151 */
#define DMA_MDATAALIGN_WORD     0x2u
#define DMA_CIRCULAR           0x2u
#define DMA_NORMAL             0x1u   /* R160: one record per arm */
#define DMA_PRIORITY_HIGH      0x2u
#define DMA_PRIORITY_VERY_HIGH 0x3u
#define DMA_FIFOMODE_DISABLE   0x0u
#define DMA_FIFOMODE_ENABLE    0x4u
#define DMA_FIFO_THRESHOLD_HALFFULL 0x1u
#define DMA_MBURST_SINGLE      0x0u
#define DMA_MBURST_INC4        0x800000u
#define DMA_PBURST_SINGLE      0x0u
static inline void __DSB(void) {}
#ifndef __DMB
#define __DMB() ((void)0)
#endif
HAL_StatusTypeDef HAL_DMA_Init(DMA_HandleTypeDef *hdma);
HAL_StatusTypeDef HAL_DMA_Start(DMA_HandleTypeDef *hdma, uint32_t SrcAddress,
                                uint32_t DstAddress, uint32_t DataLength);
HAL_StatusTypeDef HAL_DMAEx_MultiBufferStart(DMA_HandleTypeDef *hdma,
                                             uint32_t SrcAddress,
                                             uint32_t DstAddress,
                                             uint32_t SecondMemAddress,
                                             uint32_t DataLength);
HAL_StatusTypeDef HAL_DMA_Abort(DMA_HandleTypeDef *hdma);
HAL_StatusTypeDef HAL_DMA_DeInit(DMA_HandleTypeDef *hdma);
#define DMA_SxCR_EN  0x1u                 /* real: stream CR bit 0 */
#define DMA_SxCR_DBM (1UL << 18)          /* real: Double Buffer Mode (CR bit 18) */
#define DMA_SxCR_CT  (1UL << 19)          /* real: Current Target 0=M0AR, 1=M1AR (CR bit 19) */
extern uint32_t stub_dma_m1[16], stub_dma_len[16];
extern int      stub_dma_multibuf_started[16];
#define DMA_PRIORITY_LOW 0x0u             /* real: priority encodings 0..3 */
#define __HAL_LINKDMA(__HANDLE__, __PPP_DMA_FIELD__, __DMA_HANDLE__)          \
    do {                                                                      \
        (__HANDLE__)->__PPP_DMA_FIELD__ = &(__DMA_HANDLE__);                  \
        (__DMA_HANDLE__).Parent = (__HANDLE__);                               \
    } while (0)

typedef struct { volatile uint32_t CR1, CR2, SMCR, DIER, SR, EGR, CNT, PSC, ARR, RCR,
                             CCMR1, CCMR2, CCER, CCR1, CCR2, CCR3, CCR4, BDTR; } TIM_TypeDef;
extern TIM_TypeDef stub_tim2, stub_tim3, stub_tim5, stub_tim6, stub_tim7,
                   stub_tim8;
/* R148: the PWM engine's timers join the stub map */
extern TIM_TypeDef stub_tim1, stub_tim12, stub_tim16, stub_tim17;
/* R160: TIM4 paces the logic capture (one IDR read per UEV) */
extern TIM_TypeDef stub_tim4;
/* R282m: TIM2 paces the AWG's channel B (TIM7 = channel A, the proven
 * TestTones path; both APB1, both ENF_TIM_CLK) */
#define TIM1                 (&stub_tim1)
#define TIM2                 (&stub_tim2)
#define TIM3                 (&stub_tim3)
#define TIM5                 (&stub_tim5)
#define TIM6                 (&stub_tim6)
#define TIM7                 (&stub_tim7)
#define TIM8                 (&stub_tim8)
#define TIM12                (&stub_tim12)
#define TIM16                (&stub_tim16)
#define TIM17                (&stub_tim17)
#define TIM4                 (&stub_tim4)
typedef struct {
    uint32_t Prescaler, CounterMode, Period, ClockDivision, RepetitionCounter,
             AutoReloadPreload;
} TIM_Base_InitTypeDef;
typedef struct { TIM_TypeDef *Instance; TIM_Base_InitTypeDef Init; } TIM_HandleTypeDef;
typedef struct { uint32_t MasterOutputTrigger, MasterOutputTrigger2,
                          MasterSlaveMode; } TIM_MasterConfigTypeDef;
#define TIM_COUNTERMODE_UP          0x0u
#define TIM_CLOCKDIVISION_DIV1      0x0u
#define TIM_AUTORELOAD_PRELOAD_DISABLE 0x0u
#define TIM_AUTORELOAD_PRELOAD_ENABLE  0x80u   /* real: TIM_CR1_ARPE */
#define TIM_TRGO_RESET              0x0u       /* real: MMS = 000 */
#define TIM_TRGO_UPDATE             0x20u      /* real: MMS = 010 (was a 0x0
                                                * stand-in; symbolic use) */
#define TIM_TRGO2_RESET             0x0u
#define TIM_MASTERSLAVEMODE_DISABLE 0x0u
HAL_StatusTypeDef HAL_TIM_Base_Init(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIM_Base_Start(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIM_Base_Stop(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIMEx_MasterConfigSynchronization(
    TIM_HandleTypeDef *htim, TIM_MasterConfigTypeDef *sMasterConfig);

/* ---- P1f: the PWM generator shapes (TIM5_CH1 on PH10) -------------------
 * R148: widened to the multi-timer output engine (complementary pins,
 * idle states, BDTR) — the bit values below are the REAL stm32h743xx.h
 * positions where the port writes registers directly (CCER/BDTR), so a
 * stub test reading them reads what silicon would hold. */
typedef struct {
    uint32_t OCMode, Pulse, OCPolarity, OCNPolarity, OCFastMode,
             OCIdleState, OCNIdleState;
} TIM_OC_InitTypeDef;
#define TIM_OCMODE_PWM1             0x0u   /* real: CCMR1 OC1M = 0b110 */
#define TIM_OCPOLARITY_HIGH         0x0u
#define TIM_OCPOLARITY_LOW          0x2u   /* real: TIM_CCER_CC1P */
#define TIM_OCNPOLARITY_HIGH        0x0u
#define TIM_OCNPOLARITY_LOW         0x8u   /* real: TIM_CCER_CC1NP */
#define TIM_OCFAST_DISABLE          0x0u
#define TIM_OCIDLESTATE_RESET       0x0u
#define TIM_OCIDLESTATE_SET         0x100u /* real: TIM_CR2_OIS1 */
#define TIM_OCNIDLESTATE_RESET      0x0u
#define TIM_OCNIDLESTATE_SET        0x200u /* real: TIM_CR2_OIS1N */
#define TIM_CHANNEL_1               0x0u   /* real HAL channel identifiers */
#define TIM_CHANNEL_2               0x4u
#define TIM_CHANNEL_3               0x8u
#define TIM_CHANNEL_4               0xCu
#define TIM_CCER_CC1E               (0x1u << 0)   /* real: CCER bit 0 */
#define TIM_CCER_CC1NE              (0x1u << 2)   /* real: CCER bit 2 */
/* the BDTR break/dead-time block (advanced timers only) */
typedef struct {
    uint32_t OffStateRunMode, OffStateIDLEMode, LockLevel, DeadTime,
             BreakState, BreakPolarity, BreakFilter, AutomaticOutput;
} TIM_BreakDeadTimeConfigTypeDef;
#define TIM_OSSR_DISABLE            0x0u
#define TIM_OSSR_ENABLE             (0x1u << 10)  /* real: BDTR OSSR */
#define TIM_OSSI_DISABLE            0x0u
#define TIM_OSSI_ENABLE             (0x1u << 11)  /* real: BDTR OSSI */
#define TIM_LOCKLEVEL_OFF           0x0u
#define TIM_BREAK_DISABLE           0x0u
#define TIM_BREAKPOLARITY_HIGH      (0x1u << 13)  /* real: BDTR BKP */
#define TIM_AUTOMATICOUTPUT_DISABLE 0x0u
#define TIM_AUTOMATICOUTPUT_ENABLE  (0x1u << 14)  /* real: BDTR AOE */
HAL_StatusTypeDef HAL_TIMEx_ConfigBreakDeadTime(
    TIM_HandleTypeDef *htim, TIM_BreakDeadTimeConfigTypeDef *sBreakDeadTimeConfig);
extern int      stub_bdtr_calls;
extern uint32_t stub_bdtr_dtg, stub_bdtr_osr;
#define TIM_BDTR_MOE               (0x1u << 15)   /* real: BDTR bit 15 (TIM5 has no BDTR — harmless) */
#define TIM_CR1_CEN                (0x1u << 0)    /* real: CR1 bit 0 */
#define TIM_EGR_UG                 (0x1u << 0)    /* real: EGR bit 0 (R282m:
                                                   * force-load PSC + CNT=0) */
#define TIM_SR_UIF                 (0x1u << 0)    /* real: SR update flag bit 0 */
HAL_StatusTypeDef HAL_TIM_PWM_Init(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIM_PWM_ConfigChannel(TIM_HandleTypeDef *htim,
                                            TIM_OC_InitTypeDef *sConfig,
                                            uint32_t Channel);
HAL_StatusTypeDef HAL_TIM_PWM_Start(TIM_HandleTypeDef *htim, uint32_t Channel);
HAL_StatusTypeDef HAL_TIM_PWM_Stop(TIM_HandleTypeDef *htim, uint32_t Channel);

extern uint32_t stub_rcc_enables;      /* bit0 GPIOA | bit1 GPIOF | bit2 DMA1 | bit3 TIM6
                                          | bit4 TIM7 | bit5 TIM8 | bit6 TIM3 | bit7 TIM5
                                          | bit8 GPIOH (the ADC clocks are poked via
                                          RCC->AHB1ENR / AHB4ENR — see below) */
#define __HAL_RCC_GPIOA_CLK_ENABLE()   (stub_rcc_enables |= (1u << 0))
#define __HAL_RCC_GPIOF_CLK_ENABLE()   (stub_rcc_enables |= (1u << 1))
#define __HAL_RCC_GPIOH_CLK_ENABLE()   (stub_rcc_enables |= (1u << 8))
#define __HAL_RCC_GPIOD_CLK_ENABLE()   (stub_rcc_enables |= (1u << 17))  /* R161 */
#define __HAL_RCC_DMA1_CLK_ENABLE()    (stub_rcc_enables |= (1u << 2))
#define __HAL_RCC_TIM6_CLK_ENABLE()    (stub_rcc_enables |= (1u << 3))
#define __HAL_RCC_TIM7_CLK_ENABLE()    (stub_rcc_enables |= (1u << 4))
#define __HAL_RCC_TIM8_CLK_ENABLE()    (stub_rcc_enables |= (1u << 5))
#define __HAL_RCC_TIM3_CLK_ENABLE()    (stub_rcc_enables |= (1u << 6))
#define __HAL_RCC_TIM5_CLK_ENABLE()    (stub_rcc_enables |= (1u << 7))
#define __HAL_RCC_TIM2_CLK_ENABLE()    (stub_rcc_enables |= (1u << 9))  /* R282m: AWG ch B */
#define __HAL_RCC_TIM1_CLK_ENABLE()    (stub_rcc_enables |= (1u << 10)) /* R148: PWM engine */
#define __HAL_RCC_TIM12_CLK_ENABLE()   (stub_rcc_enables |= (1u << 11))
#define __HAL_RCC_TIM16_CLK_ENABLE()   (stub_rcc_enables |= (1u << 12))
#define __HAL_RCC_TIM17_CLK_ENABLE()   (stub_rcc_enables |= (1u << 13))
#define __HAL_RCC_TIM4_CLK_ENABLE()    (stub_rcc_enables |= (1u << 16)) /* R160 logic */
#define __HAL_RCC_GPIOB_CLK_ENABLE()   (stub_rcc_enables |= (1u << 14))
#define __HAL_RCC_DMA2_CLK_ENABLE()    (stub_rcc_enables |= (1u << 15)) /* R151 */
/* (no __HAL_RCC_DMAMUX1_CLK_ENABLE here ON PURPOSE: H743's real HAL has
 * no such macro/bit — R151's first cut called it and only his CubeIDE
 * link caught it. Stub surface must not exceed the real HAL's.) */
#define TIM_DIER_UDE                   (1u << 8)  /* real: DIER update-DMA bit */
#define TIM_DIER_CC1DE                 (1u << 9)  /* real: DIER CC1-DMA bit (R174.12 Port D trigger) */

/* ---- P1b: the DAC test tones (R247) ------------------------------------ */
typedef struct {
    volatile uint32_t CR, SWTRIGR, DHR12R1, DHR12L1, DHR8R1, DHR12R2,
                      DHR12L2, DHR8R2, DOR1, DOR2, SR, MCR;
} DAC_TypeDef;
extern DAC_TypeDef stub_dac1;
#define DAC1                (&stub_dac1)
/* real stm32h743xx.h bit values (verified via stm32h7xx_hal_dac.h usage) */
#define DAC_CR_EN1          0x1u      /* bit 0 */
#define DAC_CR_TEN1         0x2u      /* bit 1 */
#define DAC_CR_TSEL1_0      0x4u      /* TSEL1[3:0] at bit 2: TIM7_TRGO = 0b0110 */
#define DAC_CR_TSEL1_1      0x8u
#define DAC_CR_TSEL1_2      0x10u
#define DAC_CR_TSEL1_3      0x20u      /* R122: the full 4-bit TSEL field (the silicon's TIM15 bit) */
#define DAC_CR_DMAEN1       0x1000u   /* bit 12 */
#define DAC_SR_DMAUDR1      (1UL << 13) /* bit 13: DMA underrun ch1 (rc_w1) */
#define DAC_SR_DMAUDR2      (1UL << 29) /* bit 29: DMA underrun ch2 (rc_w1) */

/* GPIO init (the analog pins + the PWM's AF pin) */
typedef struct { uint16_t Pin; uint32_t Mode, Pull, Speed, Alternate; } GPIO_InitTypeDef;
#define GPIO_MODE_ANALOG     0x3u
#define GPIO_MODE_AF_PP      0x2u   /* real: AF push-pull */
#define GPIO_NOPULL          0x0u
#define GPIO_SPEED_FREQ_VERY_HIGH 0x3u
#define GPIO_AF2_TIM5        0x2u   /* real: PH10 = TIM5_CH1 on AF2 */
#define GPIO_AF1_TIM1        0x1u   /* R148: the output engine's AF map */
#define GPIO_AF1_TIM16       0x1u
#define GPIO_AF1_TIM17       0x1u
#define GPIO_AF2_TIM12       0x2u
void HAL_GPIO_Init(GPIO_TypeDef *port, GPIO_InitTypeDef *g);
extern int          stub_gpio_init_calls;
extern GPIO_TypeDef *stub_gpio_init_port;
extern uint16_t      stub_gpio_init_pin;
extern uint32_t      stub_gpio_init_mode;

/* the engine test panel (what the fakes observed). P1f: the per-engine
 * arrays are indexed 0/1/2 = ADC1/ADC2/ADC3; the single legacy globals
 * keep the LAST call (the DAC §8 tests read them). */
extern int          stub_adc_init_calls, stub_adc_cal_calls;
extern int          stub_adc_init_calls_by[3], stub_adc_cal_calls_by[3];
extern int          stub_adc_startdma_by[3], stub_adc_startdma_calls;
extern uint32_t     stub_adc_cal_mode;         /* P1b: the 3rd argument */
extern uint32_t     stub_gpioa_modes[16];      /* per-pin GPIO modes */
extern uint32_t     stub_gpiof_modes[16], stub_gpioh_modes[16];
extern uint32_t     stub_gpiob_modes[16];   /* R148: the PWM pins live on B */
extern uint32_t     stub_gpio_init_alt;        /* the PWM pin's AF (last init) */
extern int          stub_dma_init_calls;       /* P1b: the DAC-tone streams */
extern uint32_t     stub_dma_req[16], stub_dma_src[16], stub_dma_dst[16];
extern uint32_t     stub_dma_mode[16], stub_dma_dir[16];
extern int          stub_dma_started[16];
extern int          stub_dma_aborts;
/* R171.2: DeInit/Init ORDER (1 = DeInit, 2 = Init) and the refuse hook */
extern int          stub_dma_deinit_calls;
extern int          stub_dma_op_kind[64], stub_dma_op_stream[64], stub_dma_op_n;
extern int          stub_dma_init_refuse[16];
extern int          stub_adc_stopdma_calls;
extern uint32_t     stub_adc_chan, stub_adc_dma_len;
extern uint32_t     stub_adc_chan_by[3], stub_adc_dma_len_by[3];
extern uint32_t     stub_adc_smpr_by[3];   /* R278: the SMPR ask per ADC */
extern ADC_InitTypeDef stub_adc_init;
extern ADC_InitTypeDef stub_adc_init_by[3];
/* R265: the readback test hook — when set, the stub's HAL_ADC_INIT flips
 * the CFGR RES field after the write (a register write that did not
 * stick), so a host test can prove the engine's readback REFUSES to arm. */
extern int stub_adc_res_corrupt;
extern DMA_HandleTypeDef *stub_last_dma;
extern int          stub_tim_init_calls, stub_tim_start_calls, stub_tim_stop_calls;
extern uint32_t     stub_tim_period, stub_tim_psc, stub_tim_trgo;
extern int          stub_pwm_start_calls, stub_pwm_stop_calls;
extern uint32_t     stub_pwm_oc_mode, stub_pwm_pulse, stub_pwm_polarity;
extern uint32_t     stub_pwm_npolarity, stub_pwm_channel;  /* R148 */

/* RCC — the real device header (stm32h743xx.h) declares the full RCC
 * block; the port only touches D1CFGR's D1CPRE field (the CPU prescaler).
 * Positions mirror the real CMSIS defines. */
typedef struct { volatile uint32_t D1CFGR, AHB1ENR, AHB4ENR, APB1LENR; } RCC_TypeDef;
extern RCC_TypeDef stub_rcc;
#define RCC                        (&stub_rcc)
#define RCC_AHB1ENR_ADC12EN        (0x1u << 4)    /* real: ADC1/2 bus clock, AHB1 */
#define RCC_AHB4ENR_ADC3EN         (0x1u << 24)   /* real: ADC3 bus clock, AHB4 (the D3-domain interface) */
#define RCC_APB1LENR_DAC12EN       (0x1u << 26)   /* real: the CMSIS name is DAC12EN */
#define RCC_D1CFGR_D1CPRE          0x0000000Fu
#define RCC_D1CFGR_D1CPRE_Pos      0u

/* The two clock truths, kept APART the way the real H7 HAL keeps them:
 *   - HAL_RCC_GetSysClockFreq(): decodes SYSCLK from the RCC registers —
 *     the c_k basis (c_k = SYSCLK >> D1CPRE) that DWT CYCCNT counts.
 *   - HAL_RCC_GetHCLKFreq(): on the H7 this RETURNS THE BUS CLOCK
 *     (SystemD2Clock = c_k >> HPRE — 240 MHz in the standard 480 MHz
 *     config) even though the real implementation side-effects
 *     SystemCoreClock = c_k. NEVER use it as the CYCCNT divisor — that
 *     exact mistake ran the µs clock at 2.00x wall (2026-09-29 bench). */
extern uint32_t stub_sysclk_freq;   /* the decoded SYSCLK (e.g. 480 MHz) */
extern uint32_t stub_hclk_freq;     /* the bus HCLK the HAL returns */
uint32_t HAL_RCC_GetSysClockFreq(void);
uint32_t HAL_RCC_GetHCLKFreq(void);

/* ---- ETH HAL shapes (STM32Cube FW_H7 V1.12.x async TX ring) ----------- */
#define HAL_ETH_MODULE_ENABLED
#ifndef ETH_TX_DESC_CNT
#define ETH_TX_DESC_CNT 4U
#endif

typedef struct {
    volatile uint32_t DMACTDLAR;
    volatile uint32_t DMACTDRLR;
    volatile uint32_t DMACDTPR;
    volatile uint32_t DMACCATDR;
    volatile uint32_t DMACSR;
} ETH_TypeDef;
extern ETH_TypeDef stub_eth;
#define ETH (&stub_eth)

typedef struct {
    volatile uint32_t DESC0;
    volatile uint32_t DESC1;
    volatile uint32_t DESC2;
    volatile uint32_t DESC3;
    uint32_t BackupAddr0;
    uint32_t BackupAddr1;
} ETH_DMADescTypeDef;

typedef struct __ETH_BufferTypeDef {
    uint8_t *buffer;
    uint32_t len;
    struct __ETH_BufferTypeDef *next;
} ETH_BufferTypeDef;

typedef struct {
    uint32_t  TxDesc[ETH_TX_DESC_CNT];
    uint32_t  CurTxDesc;
    uint32_t *PacketAddress[ETH_TX_DESC_CNT];
    uint32_t *CurrentPacketAddress;
    uint32_t  BuffersInUse;
    uint32_t  releaseIndex;
} ETH_TxDescListTypeDef;

typedef struct {
    uint32_t           Attributes;
    uint32_t           Length;
    ETH_BufferTypeDef *TxBuffer;
    uint32_t           SrcAddrCtrl;
    uint32_t           CRCPadCtrl;
    uint32_t           ChecksumCtrl;
    uint32_t           MaxSegmentSize;
    uint32_t           PayloadLen;
    uint32_t           TCPHeaderLen;
    uint32_t           VlanTag;
    uint32_t           VlanCtrl;
    uint32_t           InnerVlanTag;
    uint32_t           InnerVlanCtrl;
    void              *pData;
} ETH_TxPacketConfigTypeDef;

typedef struct {
    ETH_DMADescTypeDef *TxDesc;
} ETH_InitTypeDef;

typedef uint32_t HAL_ETH_StateTypeDef;
typedef struct {
    ETH_TypeDef                *Instance;
    ETH_InitTypeDef             Init;
    ETH_TxDescListTypeDef       TxDescList;
    volatile HAL_ETH_StateTypeDef gState;
    volatile uint32_t           ErrorCode;
} ETH_HandleTypeDef;

#define HAL_ETH_STATE_RESET   0x00000000U
#define HAL_ETH_STATE_READY   0x00000010U
#define HAL_ETH_STATE_BUSY    0x00000020U
#define HAL_ETH_STATE_STARTED 0x00000040U
#define HAL_ETH_STATE_ERROR   0x000000E0U

#define HAL_ETH_ERROR_NONE    0x00000000U
#define HAL_ETH_ERROR_PARAM   0x00000001U
#define HAL_ETH_ERROR_BUSY    0x00000002U

#define ETH_DMATXNDESCRF_OWN  0x80000000U
#define ETH_DMATXNDESCWBF_OWN 0x80000000U
#define ETH_DMATXNDESCRF_FD   0x20000000U
#define ETH_DMATXNDESCRF_LD   0x10000000U

#define ETH_TX_PACKETS_FEATURES_CSUM                0x00000001U
#define ETH_TX_PACKETS_FEATURES_CRCPAD              0x00000020U
#define ETH_CRC_PAD_INSERT                          0x00000000U
#define ETH_CHECKSUM_IPHDR_PAYLOAD_INSERT_PHDR_CALC 0x0C000000U

HAL_StatusTypeDef HAL_ETH_Transmit_IT(ETH_HandleTypeDef *heth_ptr,
                                      ETH_TxPacketConfigTypeDef *pTxConfig);
HAL_StatusTypeDef HAL_ETH_ReleaseTxPacket(ETH_HandleTypeDef *heth_ptr);
void              HAL_ETH_TxFreeCallback(uint32_t *buff);

/* Stub test control panel for ETH async TX simulation */
extern ETH_DMADescTypeDef stub_eth_tx_descs[ETH_TX_DESC_CNT];
extern int      stub_eth_txfree_enabled;
extern int      stub_eth_transmit_it_calls;
extern int      stub_eth_release_calls;
extern uint32_t stub_eth_last_tx_attrs;
extern uint32_t stub_eth_last_tx_csum;
extern uint32_t stub_eth_last_tx_len;
void stub_eth_complete_one_tx(void);
void stub_eth_complete_all_tx(void);

#endif /* STUB_STM32H7XX_HAL_H */
