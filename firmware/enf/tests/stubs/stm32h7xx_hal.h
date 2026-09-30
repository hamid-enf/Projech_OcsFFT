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
 * mirrors the enable bit the port's conflict guards check */
typedef struct { volatile uint32_t CR, NDTR; } DMA_Stream_TypeDef;
typedef struct {
    uint32_t Request, Direction, PeriphInc, MemInc, PeriphDataAlignment,
             MemDataAlignment, Mode, Priority, FIFOMode;
} DMA_InitTypeDef;
typedef struct {
    DMA_Stream_TypeDef *Instance;
    DMA_InitTypeDef     Init;      /* P1: the ADC engine configures DMA itself */
    void               *Parent;
} DMA_HandleTypeDef;
typedef struct { DMA_HandleTypeDef *hdmarx; } UART_HandleTypeDef;

HAL_StatusTypeDef HAL_UART_Receive_DMA(UART_HandleTypeDef *huart,
                                       uint8_t *pData, uint16_t Size);

#define __HAL_DMA_GET_COUNTER(__HANDLE__) ((uint32_t)((__HANDLE__)->Instance->NDTR))

/* GPIO (the shapes the PHY-reset path uses) */
typedef struct { volatile uint32_t MODER, OTYPER, OSPEEDR, PUPDR, IDR, ODR; } GPIO_TypeDef;
extern GPIO_TypeDef stub_gpioa, stub_gpiob, stub_gpioc;
#define GPIOA (&stub_gpioa)
#define GPIOB (&stub_gpiob)
#define GPIOC (&stub_gpioc)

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
#define DWT                        (&stub_dwt)
#define CoreDebug_DEMCR_TRCENA_Msk (1UL << 24)
#define DWT_CTRL_CYCCNTENA_Msk     (1UL << 0)

extern uint32_t SystemCoreClock;   /* the test sets this (e.g. 480 MHz) */

/* ---- P1: the ADC engine shapes (R246) -----------------------------------
 * Signatures mirror the real H7 HAL; the behaviours are faked in
 * stub_impl.c. The HOST build redirects the port's DMA ring to a real
 * host array (the real ring lives at a fixed D2-SRAM address the host
 * cannot map) — the port's #ifndef guards honour these overrides. */
extern uint16_t stub_adc_ring[16384];    /* MUST equal ENF_ADC_RING */
#define ENF_ADC_RING       16384u        /* the port's #ifndef keeps this */
#define ENF_ADC_RING_PTR   ((volatile uint16_t *)stub_adc_ring)

typedef struct { volatile uint32_t DR; } ADC_TypeDef;
extern ADC_TypeDef stub_adc1;
#define ADC1               (&stub_adc1)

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

#define ADC_CLOCK_SYNC_PCLK_DIV4      0x1u
#define ADC_RESOLUTION_16B            0x0u
#define ADC_SCAN_DISABLE              0x0u
#define ADC_EOC_SINGLE_CONV           0x1u
#define ADC_EXTERNALTRIG_T6_TRGO      0x9u
#define ADC_EXTERNALTRIGCONVEDGE_RISING 0x1u
#define ADC_CONVERSIONDATA_DMA_CIRCULAR 0x3u
#define ADC_OVR_DATA_OVERWRITTEN      0x1u
#define ADC_LEFTBITSHIFT_NONE         0x0u
#define ADC_CHANNEL_15                0xFu
#define ADC_REGULAR_RANK_1            0x1u
#define ADC_SAMPLETIME_8CYCLES_5      0x2u   /* real H7 list: 1.5/2.5/8.5/16.5/... — NO 6.5 */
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

extern DMA_Stream_TypeDef stub_dma1_stream1, stub_dma1_stream2, stub_dma1_stream3;
#define DMA1_Stream1        (&stub_dma1_stream1)
#define DMA1_Stream2        (&stub_dma1_stream2)
#define DMA1_Stream3        (&stub_dma1_stream3)
#define DMA_REQUEST_ADC1       9u    /* real DMAMUX1 request IDs (hal_dma.h) */
#define DMA_REQUEST_DAC1_CH1   67u
#define DMA_REQUEST_DAC1_CH2   68u
#define DMA_PERIPH_TO_MEMORY   0x0u
#define DMA_MEMORY_TO_PERIPH   0x1u
#define DMA_PINC_DISABLE       0x0u
#define DMA_MINC_ENABLE        0x1u
#define DMA_PDATAALIGN_HALFWORD 0x1u
#define DMA_MDATAALIGN_HALFWORD 0x1u
#define DMA_CIRCULAR           0x2u
#define DMA_PRIORITY_HIGH      0x2u
#define DMA_FIFOMODE_DISABLE   0x0u
HAL_StatusTypeDef HAL_DMA_Init(DMA_HandleTypeDef *hdma);
HAL_StatusTypeDef HAL_DMA_Start(DMA_HandleTypeDef *hdma, uint32_t SrcAddress,
                                uint32_t DstAddress, uint32_t DataLength);
HAL_StatusTypeDef HAL_DMA_Abort(DMA_HandleTypeDef *hdma);
#define DMA_SxCR_EN  0x1u                 /* real: stream CR bit 0 */
#define DMA_PRIORITY_LOW 0x0u             /* real: priority encodings 0..3 */
#define __HAL_LINKDMA(__HANDLE__, __PPP_DMA_FIELD__, __DMA_HANDLE__)          \
    do {                                                                      \
        (__HANDLE__)->__PPP_DMA_FIELD__ = &(__DMA_HANDLE__);                  \
        (__DMA_HANDLE__).Parent = (__HANDLE__);                               \
    } while (0)

typedef struct { volatile uint32_t CR1, CR2, SMCR, DIER, SR, EGR, CNT, PSC, ARR, RCR; } TIM_TypeDef;
extern TIM_TypeDef stub_tim6, stub_tim7;
#define TIM6                 (&stub_tim6)
#define TIM7                 (&stub_tim7)
typedef struct {
    uint32_t Prescaler, CounterMode, Period, ClockDivision, RepetitionCounter,
             AutoReloadPreload;
} TIM_Base_InitTypeDef;
typedef struct { TIM_TypeDef *Instance; TIM_Base_InitTypeDef Init; } TIM_HandleTypeDef;
typedef struct { uint32_t MasterOutputTrigger, MasterSlaveMode; } TIM_MasterConfigTypeDef;
#define TIM_COUNTERMODE_UP          0x0u
#define TIM_CLOCKDIVISION_DIV1      0x0u
#define TIM_AUTORELOAD_PRELOAD_DISABLE 0x0u
#define TIM_TRGO_UPDATE             0x0u
#define TIM_MASTERSLAVEMODE_DISABLE 0x0u
HAL_StatusTypeDef HAL_TIM_Base_Init(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIM_Base_Start(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIM_Base_Stop(TIM_HandleTypeDef *htim);
HAL_StatusTypeDef HAL_TIMEx_MasterConfigSynchronization(
    TIM_HandleTypeDef *htim, TIM_MasterConfigTypeDef *sMasterConfig);

extern uint32_t stub_rcc_enables;      /* bit0 GPIOA | bit2 DMA1 | bit3 TIM6 | bit4 TIM7
                                          (the ADC clock is poked via RCC->AHB1ENR — see below) */
#define __HAL_RCC_GPIOA_CLK_ENABLE()   (stub_rcc_enables |= 1u)
#define __HAL_RCC_DMA1_CLK_ENABLE()    (stub_rcc_enables |= 4u)
#define __HAL_RCC_TIM6_CLK_ENABLE()    (stub_rcc_enables |= 8u)
#define __HAL_RCC_TIM7_CLK_ENABLE()    (stub_rcc_enables |= 16u)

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
#define DAC_CR_DMAEN1       0x1000u   /* bit 12 */

/* GPIO init (the PA3-analog path) */
typedef struct { uint16_t Pin; uint32_t Mode, Pull; } GPIO_InitTypeDef;
#define GPIO_MODE_ANALOG     0x3u
#define GPIO_NOPULL          0x0u
void HAL_GPIO_Init(GPIO_TypeDef *port, GPIO_InitTypeDef *g);
extern int          stub_gpio_init_calls;
extern GPIO_TypeDef *stub_gpio_init_port;
extern uint16_t      stub_gpio_init_pin;
extern uint32_t      stub_gpio_init_mode;

/* the engine test panel (what the fakes observed) */
extern int          stub_adc_init_calls, stub_adc_cal_calls;
extern uint32_t     stub_adc_cal_mode;         /* P1b: the 3rd argument */
extern uint32_t     stub_gpioa_modes[16];      /* P1b: per-pin GPIO modes */
extern int          stub_dma_init_calls;       /* P1b: the DAC-tone streams */
extern uint32_t     stub_dma_req[8], stub_dma_src[8], stub_dma_dst[8];
extern uint32_t     stub_dma_mode[8], stub_dma_dir[8];
extern int          stub_dma_started[8];
extern int          stub_dma_aborts;
extern int          stub_adc_startdma_calls, stub_adc_stopdma_calls;
extern uint32_t     stub_adc_chan, stub_adc_dma_len;
extern ADC_InitTypeDef stub_adc_init;
extern DMA_HandleTypeDef *stub_last_dma;
extern int          stub_tim_init_calls, stub_tim_start_calls, stub_tim_stop_calls;
extern uint32_t     stub_tim_period, stub_tim_psc, stub_tim_trgo;

/* RCC — the real device header (stm32h743xx.h) declares the full RCC
 * block; the port only touches D1CFGR's D1CPRE field (the CPU prescaler).
 * Positions mirror the real CMSIS defines. */
typedef struct { volatile uint32_t D1CFGR, AHB1ENR, APB1LENR; } RCC_TypeDef;
extern RCC_TypeDef stub_rcc;
#define RCC                        (&stub_rcc)
#define RCC_AHB1ENR_ADC12EN        (0x1u << 4)    /* real: ADC1/2 bus clock, AHB1 */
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

#endif /* STUB_STM32H7XX_HAL_H */
