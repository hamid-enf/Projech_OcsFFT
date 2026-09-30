/*
 * enf_stm32_port.c — STM32H743 (EWB-STM32H743-NANO FULL V6.0) + lwIP adapter.
 *
 * THE ONLY FILE that includes HAL/lwIP headers (static check #95). The
 * library above it is pure portable C — this is where ENF's handles land:
 *
 *   - UART1 (the CP2104): command plane, RECEIVE-ONLY (two-wire: PC-TX →
 *     PA10 + GND). RX runs on his Cube-configured DMA1_Stream0 CIRCULAR
 *     channel; we just poll the DMA counter — no IRQ, no callbacks.
 *   - UDP: the stream plane, device → PC only. One bound socket
 *     (0.0.0.0:50001), udp_sendto to the configured destination. The
 *     socket NEVER receives — there is no back-channel (HW_PROTOCOLS §2).
 *   - µs clock: DWT cycle counter (wrap-safe, polled every ENF_Poll). The
 *     divisor is c_k = SYSCLK >> D1CPRE, decoded once from the RCC
 *     registers — NEVER SystemCoreClock / HAL_RCC_GetHCLKFreq(), which on
 *     the H7 carry the BUS clock (c_k >> HPRE): using the bus value ran
 *     the µs clock at exactly 2.00x wall (bench-measured 2026-09-29).
 *
 * Runtime config law: the device's own IP is set HERE at runtime (never a
 * Cube edit). Default bench: device 192.168.137.2 → PC 192.168.137.1.
 */

#include "enf_stm32_port.h"
#include "enf_internal.h"
#include "stm32h7xx_hal.h"
#include "usart.h"               /* huart1 (Cube-generated) */
#include "lwip.h"                /* the Cube lwIP app header */
#include "lwip/netif.h"          /* netif_default / netif_list / netif_set_addr */
#include "lwip/udp.h"
#include "lwip/pbuf.h"

/* The bench defaults. Change here if the PC side lives on another subnet;
 * the destination is runtime via SET_NET but must have a sane default so
 * PING/GET_INFO answers reach the PC BEFORE any SET_NET (the stub tests
 * caught this: it used to be 0.0.0.0). */
#define ENF_STM32_DEVICE_IP        "192.168.137.2"
#define ENF_STM32_DEVICE_MASK      "255.255.255.0"
#define ENF_STM32_DEFAULT_DEST_IP  "192.168.137.1"
#define ENF_STM32_DEFAULT_DEST_PORT 50000u

ENF_Device ENF_DeviceInstance;

/* ---- UART RX: circular DMA, polled -------------------------------------- */

/* The ring lives in ordinary .bss (AXI SRAM, 0x24000000) — CACHEABLE with
 * the D-cache on. The DMA writes new bytes straight to memory; without an
 * invalidate the CPU keeps reading its STALE cache lines (all zeros) and
 * no command is EVER seen — network green, bench dead. The R243h lesson:
 * EVERY buffer a DMA writes must either be invalidated before CPU reads
 * or live in a non-cacheable region. Buffer is 32-byte aligned and its
 * size a multiple of the line size, so the invalidate touches nothing
 * else. */
/* R243k: 4096 bytes = 41 ms of headroom at 1 Mbaud — the send path may
 * legitimately block a few ms per datagram on a slow wire (wire time of a
 * full frame), and the command plane must survive it (512 B = 5 ms did
 * not). The invalidate only runs when the DMA counter MOVED (no new bytes
 * → the cache view is still valid → no cost in the idle fast path). */
#define UART_RX_BUF 4096                   /* power of two (mask wrap) */
static uint8_t uart_rx_buf[UART_RX_BUF] __attribute__((aligned(32)));
static uint16_t uart_rd;
static uint16_t uart_last_ndtr;
static uint8_t  uart_started;

static uint16_t port_uart_rx(void *ctx, uint8_t *out, uint16_t cap)
{
    uint16_t wr, ndtr, n = 0;
    (void)ctx;
    if (!uart_started) {
        if (HAL_UART_Receive_DMA(&huart1, uart_rx_buf, UART_RX_BUF) != HAL_OK) {
            return 0;
        }
        uart_started = 1;
        uart_last_ndtr = UART_RX_BUF;
    }
    ndtr = (uint16_t)__HAL_DMA_GET_COUNTER(huart1.hdmarx);
    if (ndtr != uart_last_ndtr) {
        /* coherence: drop the CPU's stale view of what the DMA wrote */
        SCB_InvalidateDCache_by_Addr((uint32_t *)uart_rx_buf, UART_RX_BUF);
        uart_last_ndtr = ndtr;
    }
    wr = (uint16_t)((UART_RX_BUF - ndtr) & (UART_RX_BUF - 1));
    while (uart_rd != wr && n < cap) {
        out[n++] = uart_rx_buf[uart_rd];
        uart_rd = (uint16_t)((uart_rd + 1) & (UART_RX_BUF - 1));
    }
    return n;
}

/* ---- the device address: runtime, never a Cube edit --------------------- */

/* The netif is found through lwIP's OWN registry (netif_default, else the
 * first on netif_list) — never through a Cube-generated symbol such as
 * gnetif (that global lives inside Cube's .c files and is not declared in
 * any header; referencing it was the R243a build break). If lwIP is not up
 * yet when ENF_STM32_Init runs, the address is applied lazily on the first
 * stream send. */
static int addr_pending;

static void apply_device_addr(void)
{
    struct netif *nf = (netif_default != NULL) ? netif_default : netif_list;
    if (nf != NULL) {
        ip4_addr_t ip, nm, gw;
        if (ip4addr_aton(ENF_STM32_DEVICE_IP, &ip) &&
            ip4addr_aton(ENF_STM32_DEVICE_MASK, &nm)) {
            ip4_addr_set_zero(&gw);
            netif_set_addr(nf, &ip, &nm, &gw);
        }
        addr_pending = 0;
    }
}

/* ---- PHY hardware reset: the board's LAN8720A nRST = PB10 ---------------- */

/*
 * THE proven bring-up (T2_TestLwIP — ENF's own working Ethernet exercise on
 * this exact board, read line-by-line in R243b): the PHY needs a clean
 * hardware reset BEFORE MX_LWIP_Init() (MDIO/REF_CLK are dead while nRST is
 * asserted), then ~2 s to boot its 25 MHz oscillator/PLL and finish
 * auto-negotiation. The template configures PB10 as an output but never
 * drives the sequence — the PHY never left reset, which is why the RJ45
 * link LEDs stayed dark and nothing answered.
 *
 * Timing constants are the proven ones — do not "optimize" them:
 *   500 ms reset hold, 2000 ms boot/auto-neg wait after release.
 *
 * Requires (template v0.1 has both, no Cube edit): PB10 = GPIO output
 * "ETH_RST". Call BEFORE MX_LWIP_Init() — see README.md for the exact
 * bring-up order (the MX_LWIP_Init call moves into USER CODE 2, the way
 * the working project does it).
 */
#define ENF_PHY_RST_GPIO     GPIOB
#define ENF_PHY_RST_PIN      GPIO_PIN_10
#define ENF_PHY_RST_HOLD_MS  500u
#define ENF_PHY_RST_BOOT_MS  2000u

int ENF_STM32_PhyReset(void)
{
    HAL_GPIO_WritePin(ENF_PHY_RST_GPIO, ENF_PHY_RST_PIN, GPIO_PIN_RESET);
    HAL_Delay(ENF_PHY_RST_HOLD_MS);
    HAL_GPIO_WritePin(ENF_PHY_RST_GPIO, ENF_PHY_RST_PIN, GPIO_PIN_SET);
    HAL_Delay(ENF_PHY_RST_BOOT_MS);
    return 0;
}


/* ---- UDP: send-only socket ---------------------------------------------- */

static struct udp_pcb *tx_pcb;
static uint32_t cur_dest_ip;               /* network order (ip4 .addr) */
static uint16_t cur_dest_port;             /* set in ENF_STM32_Init */

static int port_stream_send(void *ctx, const uint8_t *dgram, uint16_t len)
{
    struct pbuf *p;
    ip_addr_t dst;
    err_t rc;
    (void)ctx;
    if (!tx_pcb) {
        return -1;
    }
    if (addr_pending) {
        apply_device_addr();             /* lwIP came up after ENF_STM32_Init */
    }
    p = pbuf_alloc(PBUF_TRANSPORT, len, PBUF_RAM);
    if (!p) {
        return -1;
    }
    memcpy(p->payload, dgram, len);
    /* ip_be is the network-order word (the SET_NET payload verbatim); IP_ADDR4
     * builds the address portably for IPv4-only AND dual-stack lwIP. */
    IP_ADDR4(&dst,
             (cur_dest_ip) & 0xFFu, ((cur_dest_ip) >> 8) & 0xFFu,
             ((cur_dest_ip) >> 16) & 0xFFu, ((cur_dest_ip) >> 24) & 0xFFu);
    rc = udp_sendto(tx_pcb, p, &dst, cur_dest_port);
    pbuf_free(p);
    return (rc == ERR_OK) ? 0 : -1;
}

static void port_set_dest(void *ctx, uint32_t ip_be, uint16_t port)
{
    (void)ctx;
    cur_dest_ip = ip_be;
    cur_dest_port = port;
}

/* ---- µs clock: DWT, wrap-safe --------------------------------------------
 *
 * DWT CYCCNT counts c_ck — the CM7 CPU clock. On the H7 that is
 * SYSCLK >> D1CPRE, and the AHB bus clock (HCLK) is c_ck >> HPRE — a
 * DIFFERENT, slower thing (240 MHz in the standard 480 MHz CubeMX config).
 * Neither SystemCoreClock nor HAL_RCC_GetHCLKFreq() may be used as the
 * divisor: the H7 HAL's GetHCLKFreq() RETURNS THE BUS CLOCK (SystemD2Clock
 * = c_ck >> HPRE) even though it side-effects SystemCoreClock = c_ck, and
 * older HAL/CMSIS pairs can equally leave the SystemCoreClock VARIABLE at
 * the bus value. The 2026-09-29 bench measured the consequences: now_us
 * ran at EXACTLY 2.00x wall (PING probe: Δuptime 8.24 s vs Δwall 4.12 s;
 * steady delivery 405 kS/s at a configured 200 kHz) — the signature of a
 * 480 MHz core divided by a 240 MHz bus value. The divisor is therefore
 * computed ONCE from the registers themselves — the SYSCLK decode
 * (HAL_RCC_GetSysClockFreq, register-based in every HAL generation) >> the
 * D1CPRE field — and cached; nothing any later code does to a variable can
 * distort it. Wrap window: 2^32 / c_ck (8.9 s at 480 MHz) — ENF_Poll polls
 * far more often than that.
 */

static uint32_t cyc_last;
static uint64_t cyc_base;
static uint32_t cyc_per_us;               /* cached at ENF_STM32_Init */

/* RM0433 D1CPRE encoding (the CMSIS D1CorePrescTable, copied so the port
 * never depends on the project's CMSIS generation):
 * 0..3 = /1, 4..7 = /2../16, 8..11 = /2../16, 12..15 = /64../512 */
static uint32_t d1cpre_shift(void)
{
    static const uint8_t tbl[16] = {0, 0, 0, 0, 1, 2, 3, 4,
                                    1, 2, 3, 4, 6, 7, 8, 9};
    return tbl[(RCC->D1CFGR & RCC_D1CFGR_D1CPRE) >> RCC_D1CFGR_D1CPRE_Pos];
}

static void dwt_start(void)
{
    CoreDebug->DEMCR |= CoreDebug_DEMCR_TRCENA_Msk;
    DWT->LAR = 0xC5ACCE55;                 /* unlock (H7) */
    DWT->CYCCNT = 0;
    DWT->CTRL |= DWT_CTRL_CYCCNTENA_Msk;
    cyc_last = DWT->CYCCNT;
}

static uint64_t port_now_us(void *ctx)
{
    uint32_t c = DWT->CYCCNT;
    uint32_t delta = c - cyc_last;         /* u32 wrap-safe */
    (void)ctx;
    cyc_base += delta;
    cyc_last = c;
    return cyc_base / cyc_per_us;
}

/* ---- P1: the ADC engine — ADC1 on PA3 (INP15), TIM6-paced, DMA ring -----
 *
 * SELF-CONTAINED by the runtime-config law (the UDP socket is built the
 * same way): no CubeMX objects, no Cube-generated handles — the engine
 * configures its own GPIO/ADC/TIM/DMA at runtime, so the Cube project
 * needs NOTHING but this folder. Facts (HARDWARE_EPOCH, RM0433, datasheet):
 *
 *   - PA3 = ADC1_INP15, genuinely free on this board.
 *   - ADC kernel clock: ADC_CLOCK_SYNC_PCLK_DIV4 -> PCLK2 120 MHz / 4 =
 *     30 MHz (the <= 36 MHz law; the async 75 MHz Cube default is NOT
 *     used — sync mode needs no RCC clock-source surgery).
 *   - 16-bit conversion 8.5 + 6.5 (sample) = 15 cycles = 500 ns ->
 *     a 2.0 MHz hard ceiling; ENF_ADC_RATE_MAX keeps 25% margin. The
 *     36 MHz boost + the 3.6M+ ladder rungs are P2.
 *   - TIM6 (basic, APB1, 240 MHz timer clock) TRGO paces one conversion
 *     per update: ARR = 240 MHz / rate - 1 (exact for the ladder rates).
 *   - DMA1_Stream1 (Stream0 is the UART command plane), DMAMUX request
 *     ADC1, PERIPH->MEMORY circular, halfwords, into the ring below.
 *   - The ring lives in D2 SRAM (DMA1 cannot reach DTCM/.bss) at a fixed
 *     address PAST the lwIP descriptors (0x30000000) and the heap pool
 *     (0x30006000 + 16 KiB): 0x3000C000..0x30013FFF. If the Cube memory
 *     map ever moves, move ENF_ADC_RING_BASE with it.
 *   - The ring spans 16384 samples = 32 KiB: at 1 MHz that is 16.4 ms of
 *     buffer — the NDTR cursor math is exact only while the poll cadence
 *     stays under one lap, and the send path may legitimately block a few
 *     ms per datagram (R243k), so the headroom is deliberate. LAW: the
 *     main loop must poll faster than ring_time/2.
 *   - D-cache: the CPU never writes the ring, so invalidate-before-read
 *     is ALWAYS line-safe (R243h); invalidation is gated on NDTR movement
 *     and covers only the newly written span.
 */

#ifndef ENF_ADC_RING
#define ENF_ADC_RING 16384u                 /* samples = 8x the poll budget */
#endif
/* the ring's fixed home in D2 SRAM (see the block comment above); the
 * HOST stub overrides this to its own array before we get here */
#ifndef ENF_ADC_RING_PTR
#define ENF_ADC_RING_PTR  ((volatile uint16_t *)0x3000C000u)
#endif
#define ENF_ADC_RATE_MAX  1600000u

static ADC_HandleTypeDef hadc1;             /* ours, not Cube's */
static DMA_HandleTypeDef hdma_adc1;
static TIM_HandleTypeDef htim6;
static volatile uint16_t *const adc_ring = ENF_ADC_RING_PTR;
static uint32_t adc_w;                      /* absolute samples since START */
static uint32_t adc_prev_pos;               /* ring position at last status */
static uint8_t  adc_running;

static void adc_invalidate_span(uint32_t from, uint32_t to)
{
    if (from == to) {
        return;
    }
    if (to > from) {
        SCB_InvalidateDCache_by_Addr((uint32_t *)(adc_ring + from),
                                     (int32_t)(2u * (to - from)));
    } else {                                /* wrapped: [from,RING) + [0,to) */
        SCB_InvalidateDCache_by_Addr((uint32_t *)(adc_ring + from),
                                     (int32_t)(2u * (ENF_ADC_RING - from)));
        if (to != 0u) {
            SCB_InvalidateDCache_by_Addr((uint32_t *)adc_ring,
                                         (int32_t)(2u * to));
        }
    }
}

static int port_engine_start(void *ctx, uint32_t rate)
{
    GPIO_InitTypeDef gpio;
    ADC_ChannelConfTypeDef ch;
    TIM_MasterConfigTypeDef mc;

    (void)ctx;
    if (rate == 0u || rate > ENF_ADC_RATE_MAX) {
        return -1;                          /* real silicon, not a wish */
    }

    __HAL_RCC_GPIOA_CLK_ENABLE();
    __HAL_RCC_ADC_CLK_ENABLE();
    __HAL_RCC_DMA1_CLK_ENABLE();
    __HAL_RCC_TIM6_CLK_ENABLE();

    /* PA3 -> analog (ADC1_INP15) */
    gpio.Pin = GPIO_PIN_3;
    gpio.Mode = GPIO_MODE_ANALOG;
    gpio.Pull = GPIO_NOPULL;
    HAL_GPIO_Init(GPIOA, &gpio);

    /* the DMA: Stream1 (Stream0 = the UART command plane), circular */
    memset(&hdma_adc1, 0, sizeof(hdma_adc1));
    hdma_adc1.Instance = DMA1_Stream1;
    hdma_adc1.Init.Request = DMA_REQUEST_ADC1;
    hdma_adc1.Init.Direction = DMA_PERIPH_TO_MEMORY;
    hdma_adc1.Init.PeriphInc = DMA_PINC_DISABLE;
    hdma_adc1.Init.MemInc = DMA_MINC_ENABLE;
    hdma_adc1.Init.PeriphDataAlignment = DMA_PDATAALIGN_HALFWORD;
    hdma_adc1.Init.MemDataAlignment = DMA_MDATAALIGN_HALFWORD;
    hdma_adc1.Init.Mode = DMA_CIRCULAR;
    hdma_adc1.Init.Priority = DMA_PRIORITY_HIGH;
    hdma_adc1.Init.FIFOMode = DMA_FIFOMODE_DISABLE;
    if (HAL_DMA_Init(&hdma_adc1) != HAL_OK) {
        return -1;
    }

    /* the ADC: 16-bit, single channel, TIM6-TRGO paced, DMA circular,
     * overrun-tolerant (a stalled reader must not wedge the converter) */
    memset(&hadc1, 0, sizeof(hadc1));
    hadc1.Instance = ADC1;
    hadc1.Init.ClockPrescaler = ADC_CLOCK_SYNC_PCLK_DIV4;
    hadc1.Init.Resolution = ADC_RESOLUTION_16B;
    hadc1.Init.ScanConvMode = ADC_SCAN_DISABLE;
    hadc1.Init.EOCSelection = ADC_EOC_SINGLE_CONV;
    hadc1.Init.LowPowerAutoWait = DISABLE;
    hadc1.Init.ContinuousConvMode = DISABLE;
    hadc1.Init.NbrOfConversion = 1;
    hadc1.Init.DiscontinuousConvMode = DISABLE;
    hadc1.Init.ExternalTrigConv = ADC_EXTERNALTRIG_T6_TRGO;
    hadc1.Init.ExternalTrigConvEdge = ADC_EXTERNALTRIGCONVEDGE_RISING;
    hadc1.Init.ConversionDataManagement = ADC_CONVERSIONDATA_DMA_CIRCULAR;
    hadc1.Init.Overrun = ADC_OVR_DATA_OVERWRITTEN;
    hadc1.Init.LeftBitShift = ADC_LEFTBITSHIFT_NONE;
    hadc1.Init.OversamplingMode = DISABLE;
    if (HAL_ADC_Init(&hadc1) != HAL_OK) {
        return -1;
    }
    __HAL_LINKDMA(&hadc1, DMA_Handle, hdma_adc1);

    ch.Channel = ADC_CHANNEL_15;            /* PA3 = ADC1_INP15 */
    ch.Rank = ADC_REGULAR_RANK_1;
    ch.SamplingTime = ADC_SAMPLETIME_6CYCLES_5;
    ch.SingleDiff = ADC_SINGLE_ENDED;
    ch.OffsetNumber = ADC_OFFSET_NONE;
    ch.Offset = 0;
    if (HAL_ADC_ConfigChannel(&hadc1, &ch) != HAL_OK) {
        return -1;
    }
    if (HAL_ADCEx_Calibration_Start(&hadc1, ADC_SINGLE_ENDED) != HAL_OK) {
        return -1;
    }

    /* TIM6: one TRGO per sample period (APB1 timer clock = 240 MHz) */
    memset(&htim6, 0, sizeof(htim6));
    htim6.Instance = TIM6;
    htim6.Init.Prescaler = 0;
    htim6.Init.CounterMode = TIM_COUNTERMODE_UP;
    htim6.Init.Period = (ENF_TIM_CLK / rate) - 1u;
    htim6.Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    htim6.Init.RepetitionCounter = 0;
    htim6.Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    if (HAL_TIM_Base_Init(&htim6) != HAL_OK) {
        return -1;
    }
    mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
    mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
    if (HAL_TIMEx_MasterConfigSynchronization(&htim6, &mc) != HAL_OK) {
        return -1;
    }

    adc_w = 0;
    adc_prev_pos = 0;
    if (HAL_ADC_Start_DMA(&hadc1, (uint32_t *)(uintptr_t)adc_ring,
                          ENF_ADC_RING) != HAL_OK) {
        return -1;
    }
    if (HAL_TIM_Base_Start(&htim6) != HAL_OK) {
        return -1;
    }
    adc_running = 1;
    return 0;
}

static void port_engine_stop(void *ctx)
{
    (void)ctx;
    adc_running = 0;                        /* status freezes here */
    (void)HAL_TIM_Base_Stop(&htim6);        /* stop the pacing first */
    (void)HAL_ADC_Stop_DMA(&hadc1);
}

static uint32_t port_engine_status(void *ctx, uint32_t read_pos,
                                   uint32_t *lost)
{
    uint32_t ndtr, pos;

    (void)ctx;
    if (lost == NULL) {
        return adc_w;
    }
    *lost = 0u;
    if (!adc_running) {
        return adc_w;                       /* frozen (post-STOP finals) */
    }
    ndtr = __HAL_DMA_GET_COUNTER(&hdma_adc1);
    pos = ENF_ADC_RING - ndtr;
    if (pos >= ENF_ADC_RING) {
        pos = 0u;                           /* the reload boundary */
    }
    if (pos != adc_prev_pos) {
        adc_invalidate_span(adc_prev_pos, pos);   /* before ANY read (R243h) */
        if (pos >= adc_prev_pos) {
            adc_w += pos - adc_prev_pos;
        } else {
            adc_w += ENF_ADC_RING - adc_prev_pos + pos;
        }
        adc_prev_pos = pos;
    }
    /* the lap law (twin parity): samples the reader never consumed */
    {
        uint32_t oldest = (adc_w > ENF_ADC_RING) ? adc_w - ENF_ADC_RING : 0u;
        if (oldest > read_pos) {
            *lost = oldest - read_pos;
        }
    }
    return adc_w;
}

static int16_t port_engine_sample(uint8_t ch, uint32_t n, uint8_t resolution)
{
    uint16_t raw = adc_ring[n & (ENF_ADC_RING - 1u)];
    int16_t v = (int16_t)((uint16_t)raw ^ 0x8000u);  /* offset binary -> signed */
    (void)ch;    /* P1: single channel (the START gate enforces mask == 0x01) */
    return (resolution == 8u) ? (int16_t)(v >> 8) : v;
}

/* ---- the port ------------------------------------------------------------ */

static const ENF_Port stm32_port = {
    NULL,
    port_stream_send,
    port_set_dest,
    port_uart_rx,
    port_now_us,
    port_engine_start,
    port_engine_stop,
    port_engine_status,
    port_engine_sample
};

const ENF_Port *ENF_STM32_Port(void)
{
    return &stm32_port;
}

int ENF_STM32_Init(void)
{
    dwt_start();

    /* the CYCCNT divisor: c_k (SYSCLK >> D1CPRE) straight from the
     * registers, cached once — clocks do not change at runtime here, and
     * no HAL/CMSIS variable can poison it afterwards (see the block
     * comment above for the 2.00x-wall story). */
    cyc_per_us = (HAL_RCC_GetSysClockFreq() >> d1cpre_shift()) / 1000000u;
    if (cyc_per_us == 0u) {
        cyc_per_us = 1u;                   /* degenerate decode: never /0 */
    }

    /* the answer destination BEFORE any SET_NET (the bench default) */
    {
        ip4_addr_t d;
        if (ip4addr_aton(ENF_STM32_DEFAULT_DEST_IP, &d)) {
            cur_dest_ip = d.addr;
        }
        cur_dest_port = ENF_STM32_DEFAULT_DEST_PORT;
    }

    /* the device's own address — runtime, never a Cube edit */
    addr_pending = 1;
    apply_device_addr();

    /* the stream plane socket: bound, send-only, never receives */
    tx_pcb = udp_new();
    if (!tx_pcb) {
        return -1;
    }
    if (udp_bind(tx_pcb, IP_ADDR_ANY, 50001) != ERR_OK) {
        return -1;
    }
    /* no udp_recv — by law there is no data-plane back-channel */

    return 0;
}
