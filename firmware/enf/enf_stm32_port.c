/*
 * enf_stm32_port.c — STM32H743 (EWB-STM32H743-NANO FULL V6.0) + lwIP adapter.
 *
 * THE ONLY FILE that includes HAL/lwIP headers (static check #95). The
 * library above it is pure portable C — this is where ENF's handles land:
 *
 *   - UART1 (the CP2104): command plane, RECEIVE-ONLY (two-wire: PC-TX →
 *     PA10 + GND). RX runs on his Cube-configured DMA1_Stream0 CIRCULAR
 *     channel; we just poll the DMA counter — no IRQ, no callbacks.
 *   - ENF stream plane: UDP by default (send-only PCB at 0.0.0.0:50001)
 *     or TCP with the board listening on port 50001 for a host-initiated
 *     peer. Both carry device→host ENFS packets; neither accepts host
 *     application data (HW_PROTOCOLS §§2, 2.8).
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
#include "lwip/tcp.h"
#include "lwip/pbuf.h"
#if defined(ENF_ADC_STAGE_USE_MDMA)
#include "mdma.h"               /* CubeMX-generated MDMA channel handles */
/* Board default mapping — so you don't have to touch IDE Defined symbols.
 * CubeMX generated hmdma_mdma_channel1..3_sw_0 for this .ioc; Channel0 stays reserved.
 * If you use different handle names, define the three macros yourself before this header
 * (e.g. via -D or in mdma.h User Code) and these defaults won't override. */
#ifndef ENF_ADC_MDMA_HANDLE_CH1
#define ENF_ADC_MDMA_HANDLE_CH1 hmdma_mdma_channel1_sw_0
#endif
#ifndef ENF_ADC_MDMA_HANDLE_CH2
#define ENF_ADC_MDMA_HANDLE_CH2 hmdma_mdma_channel2_sw_0
#endif
#ifndef ENF_ADC_MDMA_HANDLE_CH3
#define ENF_ADC_MDMA_HANDLE_CH3 hmdma_mdma_channel3_sw_0
#endif
#endif
#include <stdio.h>               /* the boot DBG self-report (R244g: debug
                                   * TEXT is allowed; protocol bytes never
                                   * leave this port) */

/* The bench defaults. Change here if the PC side lives on another subnet;
 * the destination is runtime via SET_NET but must have a sane default so
 * PING/GET_INFO answers reach the PC BEFORE any SET_NET (the stub tests
 * caught this: it used to be 0.0.0.0). */
#define ENF_STM32_DEVICE_IP        "192.168.137.2"
#define ENF_STM32_DEVICE_MASK      "255.255.255.0"
#define ENF_STM32_DEFAULT_DEST_IP  "192.168.137.1"
#define ENF_STM32_DEFAULT_DEST_PORT 50000u

ENF_Device ENF_DeviceInstance;

/* ---- R281: the H7 hardware CRC unit (his build defines ENF_CRC_HW) ------ */

#ifdef ENF_CRC_HW

/* The wire's CRC-16/MODBUS (poly 0x8005 reflected-in/out, init 0xFFFF)
 * on the silicon unit he enabled. THE LAW: the override must answer
 * BIT-EXACTLY with the software reference — a wrong peripheral config
 * would corrupt the whole wire — so the port self-checks at boot on two
 * known vectors (the MODBUS check value 0x4B37 and the doc PING span
 * 0xFDA9) and falls back to the software law on ANY mismatch. Never
 * trust an untested peripheral config silently. */
static CRC_HandleTypeDef hwcrc;
static int hwcrc_ok;

static void enf_crc_hw_init(void)
{
    uint32_t got;
    __HAL_RCC_CRC_CLK_ENABLE();
    hwcrc.Instance = CRC;
    /* The H7 HAL uses DEFAULT_*_DISABLE == 1, not the unrelated DISABLE
     * peripheral switch. Polynomial belongs to Init; input format belongs
     * to the handle itself (as in the Cube H743 CRC header). */
    hwcrc.Init.DefaultPolynomialUse    = DEFAULT_POLYNOMIAL_DISABLE;
    hwcrc.Init.GeneratingPolynomial    = 0x8005u;   /* MODBUS, MSB-first form */
    hwcrc.Init.CRCLength               = CRC_POLYLENGTH_16B;
    hwcrc.Init.DefaultInitValueUse     = DEFAULT_INIT_VALUE_DISABLE;
    hwcrc.Init.InitValue               = 0xFFFFu;
    hwcrc.Init.InputDataInversionMode  = CRC_INPUTDATA_INVERSION_BYTE;   /* reflected-in */
    hwcrc.Init.OutputDataInversionMode = CRC_OUTPUTDATA_INVERSION_ENABLE; /* reflected-out */
    hwcrc.InputDataFormat              = CRC_INPUTDATA_FORMAT_BYTES;
    if (HAL_CRC_Init(&hwcrc) != HAL_OK) {
        hwcrc_ok = 0;
    } else {
        /* the boot self-check: two vectors, both must match the law */
        static const uint8_t v1[] = "123456789";                 /* -> 0x4B37 */
        static const uint8_t v2[] = { 0x01,0x01,0x07,0x00,0x00 }; /* -> 0xFDA9 */
        got = HAL_CRC_Calculate(&hwcrc, (uint32_t *)(uintptr_t)v1, 9u);
        hwcrc_ok = ((uint16_t)(got & 0xFFFFu) == 0x4B37u);
        got = HAL_CRC_Calculate(&hwcrc, (uint32_t *)(uintptr_t)v2, 5u);
        hwcrc_ok = hwcrc_ok && ((uint16_t)(got & 0xFFFFu) == 0xFDA9u);
    }
    printf("DBG crc: %s\r\n",
           hwcrc_ok ? "HW unit active (self-check passed)"
                    : "HW mismatch - the software law carries the wire");
}

/* the STRONG override of the library's ENF_WEAK ENF_Crc16 (enf_crc.c);
 * bit-exact with ENF_Crc16Reference by the boot self-check above */
uint16_t ENF_Crc16(const uint8_t *p, size_t n)
{
    if (hwcrc_ok && n > 0u) {
        uint32_t got = HAL_CRC_Calculate(&hwcrc, (uint32_t *)(uintptr_t)p,
                                         (uint32_t)n);
        return (uint16_t)(got & 0xFFFFu);
    }
    return ENF_Crc16Reference(p, n);
}

#endif /* ENF_CRC_HW */

/* ---- UART RX: circular DMA, polled -------------------------------------- */

/* forward declarations: the poll-path DAC diag (defined further down in
 * the P1d section) needs the µs clock and its own throttle state, both
 * defined AFTER this function — a few lines keep the file's section
 * order intact. */
static uint64_t port_now_us(void *ctx);
static void dac_diag_line(void);
static uint64_t dac_diag_last_us;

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

/* R617 -- WHY THE DIAG LINE STANDS DOWN DURING A STREAM.
 * printf() here is Cube's _write(), a BLOCKING HAL_UART_Transmit. At
 * 115200 baud one character costs 86.8 us, and dac_diag_line() emits
 * 115-240 characters depending on which branch it takes -- 10 ms to
 * 21 ms with the core held and ENF_Poll unable to run.
 *
 * The logic raw ring tolerates (depth - 256) / rate seconds without a
 * drain; past that the port cannot prove how many laps the DMA made and
 * must discard the WHOLE ambiguous span (the est_samples >= safe_cap
 * branch in la_stream_queue_rle). For the 65536-sample ring that budget
 * is 32.6 ms at 2 MS/s, 13.1 ms at 5 MS/s, 6.5 ms at 10 MS/s.
 *
 * So from 5 MS/s upward this diagnostic ALONE overruns the ring once a
 * second, every second, and the span it destroys is reported to the host
 * as `dropped` -- a seam. It is scaffolding (see dac_diag_line) and it
 * was costing more than everything it measures. It now waits for the
 * stream to stop, which is also when its own answer is worth reading.
 * These two are tentative definitions of the file-scope statics defined
 * further down; C merges them, so no value moves. */
static uint8_t la_running;
static uint8_t la_circular_mode;
/* R618: and the two the diag line needs to state its OWN budget rather
 * than quote a number I worked out by hand. Neither is cleared on stop,
 * so after a run they still describe the run that just ended. */
static uint32_t la_depth;
static uint32_t la_actual_rate;

/* ---- R670 (A-FW-10, B07): EVERY blocking diagnostic, not just the timed one.
 *
 * R617 proved the cost and fixed one site. Its arithmetic is above:
 * printf() is Cube's _write(), a BLOCKING HAL_UART_Transmit, 86.8 us a
 * character at 115200 baud, and the raw ring tolerates only
 * (depth - 256) / rate seconds without a drain -- 32.6 ms at 2 MS/s,
 * 13.1 ms at 5 MS/s, 6.5 ms at 10 MS/s. Past that the port cannot prove
 * how many laps the DMA made and discards the whole ambiguous span.
 *
 * R617 then applied that conclusion to the ONE diagnostic that fires on
 * a timer and left every HOST-COMMANDED one untouched -- twenty-odd of
 * them, reached from the command plane: ENF_DAC_TestTones, its Stop,
 * port_dac_stop, port_dac_sync_all, ENF_PWM_Setup. Starting a test tone
 * while a capture runs is not an exotic sequence; it is the ordinary way
 * an operator drives this instrument. ENF_DAC_TestTones alone spends
 * HAL_Delay(3) plus ~115 characters -- about 13 ms -- which overruns the
 * 10 MS/s budget by itself and most of the 5 MS/s one.
 *
 * A guard installed at one of twenty-three sites is not a guard; it is
 * an example. The predicate is named ONCE here and every runtime
 * diagnostic goes through it. Boot-time reports (enf_crc_hw_init,
 * la_pool_probe) still say printf: they run from ENF_Init, before any
 * capture can exist, and their output is the only evidence the FMC bus
 * came up at all.
 *
 * SUPPRESSION IS COUNTED, NEVER SILENT. A diagnostic that vanishes
 * without trace is a worse instrument than a slow one: the operator asks
 * a question, receives nothing, and reads it as "no answer" rather than
 * "not now". dac_diag_line() reports the tally the moment the stream
 * stops -- which is also when the answers become worth reading. */
static uint32_t diag_suppressed;
static void dac_poll_recover(void);
/* Published by the DAC command/recovery path; also used to gate UART
 * diagnostics before writing hundreds of bytes into a live fast AWG. */
static uint8_t awg_on[2];
static uint32_t awg_fs_hz[2];
static uint32_t dac_rearm_failures[2];
static uint32_t dac_underruns[2];
#if !defined(ENF_PROF_DISABLE)
/* Diagnostic epoch only. Unset for independent ADC timers and failed arms. */
static uint64_t adc_profile_epoch_us;
static uint8_t adc_profile_epoch_valid;
static void adc_profile_elapsed(uint8_t site, uint64_t now_us)
{
    uint64_t ms;
    if (!adc_profile_epoch_valid || now_us < adc_profile_epoch_us) return;
    ms = (now_us - adc_profile_epoch_us) / 1000ull;
    ENF_ProfAdd(&ENF_DeviceInstance.prof, site,
                ms > UINT32_MAX ? UINT32_MAX : (uint32_t)ms);
}
#endif

static int diag_stream_live(void)
{
    /* Suppress blocking UART diagnostics during BOTH circular logic streaming
     * AND live analog ADC streaming: at 1 MSPS (16.384 ms DMA ring) a 500-byte
     * printf burst on USART1 stalls ENF_Poll long enough to wrap the ring. */
    /* A DAC-only run has no ADC/LA stream to trip the old guard. Its
     * once-per-second UART printf could block the control loop for many
     * milliseconds; above the observed 250 kS/s boundary keep that UART
     * quiet too. Counters remain live and print after STOP. This removes
     * a plausible 1-second perturbation, not proof that underruns vanish. */
    return ((la_running != 0u && la_circular_mode != 0u) ||
            ENF_DeviceInstance.streaming != 0u ||
            (awg_on[0] != 0u && awg_fs_hz[0] > 250000u) ||
            (awg_on[1] != 0u && awg_fs_hz[1] > 250000u)) ? 1 : 0;
}

static int diag_may_block(void)
{
    if (diag_stream_live()) {
        if (diag_suppressed != 0xFFFFFFFFu) {
            diag_suppressed++;
        }
        return 0;
    }
    return 1;
}

/* The tally is readable, because a suppression nobody can count is
 * indistinguishable from a diagnostic nobody wrote. */
uint32_t ENF_PortDiagSuppressed(void)
{
    return diag_suppressed;
}

/* The one spelling. A runtime diagnostic says ENF_DIAG. */
#define ENF_DIAG(...) \
    do { if (diag_may_block()) { printf(__VA_ARGS__); } } while (0)

static uint16_t port_uart_rx(void *ctx, uint8_t *out, uint16_t cap)
{
    uint16_t wr, ndtr, n = 0;
    uint64_t now;
    (void)ctx;
    /* Clear and recover any DAC DMA underrun latched at high sample rates */
    dac_poll_recover();
    /* the once-per-second DAC diag (P1d, R247c — see dac_diag_line) */
    now = port_now_us(NULL);
    if (now - dac_diag_last_us >= 1000000u) {
        dac_diag_last_us = now;
        /* R617: never while the stream is live -- see the note above. The
         * timestamp still advances, so the first line after a run lands
         * within a second and carries that run's worst poll gap.
         * R670 (A-FW-10): this used to spell the condition out HERE, at
         * the call site, which is exactly how twenty-two other
         * diagnostics came to be written without it. The condition now
         * lives inside the diagnostic itself, so it cannot be forgotten
         * by the next caller, and dac_diag_line reports what the quiet
         * period cost. */
        dac_diag_line();
    }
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


/* ---- R682 (B28/B30): the DWT bracket ------------------------------------
 *
 * ENF_PROF_BEGIN/ENF_PROF_END read CYCCNT directly. Three properties
 * make this safe to leave in a shipping build, which is the only way a
 * profile is ever there when it is needed:
 *
 *   - It reads a free-running counter the port ALREADY enables for
 *     now_us. No peripheral is configured, nothing is reserved.
 *   - The subtraction is u32 and therefore wrap-correct for any span
 *     under 2^32 cycles (8.9 s at 480 MHz). A bracketed site that
 *     exceeded that would be a hang, not a measurement.
 *   - ENF_ProfAdd is a handful of compares on a static struct: no
 *     allocation, no locking, no call into the HAL. It is safe from an
 *     ISR, which is exactly where the rows want it.
 *
 * The one thing this CANNOT do is measure itself honestly. The bracket
 * costs a few cycles and those cycles land inside the measured span, so
 * every number carries a small constant overhead. ENF_PROF_SELFTEST
 * below measures an EMPTY bracket so the host can see that constant and
 * subtract it, instead of pretending it is zero.
 */
#if !defined(ENF_PROF_DISABLE)
#define ENF_PROF_BEGIN(name)  uint32_t name = DWT->CYCCNT
#define ENF_PROF_END(name, site) \
    ENF_ProfAdd(&ENF_DeviceInstance.prof, (site), (uint32_t)(DWT->CYCCNT - (name)))
#else
#define ENF_PROF_BEGIN(name)  ((void)0)
#define ENF_PROF_END(name, site) ((void)0)
#endif

/* ---- ENF stream transport: UDP datagrams or TCP framed records -------- */

static struct udp_pcb *tx_pcb;
static struct tcp_pcb *tcp_listen_pcb;
static struct tcp_pcb *tcp_peer_pcb;
static uint32_t cur_dest_ip;               /* network order (ip4 .addr) */
static uint16_t cur_dest_port;             /* set in ENF_STM32_Init */
static uint8_t cur_stream_transport = ENF_STREAM_TRANSPORT_UDP;
static uint8_t tcp_listener_ready;
/* TCP send-buffer evidence, sampled on every stream-send attempt and on
 * GET_STATUS. High-water values are session and read/reset-window scoped. */
static uint32_t tcp_sndbuf_run_used_high_water;
static uint32_t tcp_sndbuf_window_used_high_water;
static uint8_t tcp_sndbuf_run_observed;
static uint8_t tcp_sndbuf_window_observed;

static void enf_memcpy_fast(void *dst_p, const void *src_p, size_t n)
{
    uint8_t *d = (uint8_t *)dst_p;
    const uint8_t *s = (const uint8_t *)src_p;
    while (n != 0u && (((uintptr_t)d) & 3u) != 0u) {
        *d++ = *s++;
        n--;
    }
    while (n >= 16u) {
        uint32_t w0, w1, w2, w3;
        memcpy(&w0, s, 4u);
        memcpy(&w1, s + 4u, 4u);
        memcpy(&w2, s + 8u, 4u);
        memcpy(&w3, s + 12u, 4u);
        *(uint32_t *)(void *)d         = w0;
        *(uint32_t *)(void *)(d + 4u)  = w1;
        *(uint32_t *)(void *)(d + 8u)  = w2;
        *(uint32_t *)(void *)(d + 12u) = w3;
        d += 16u;
        s += 16u;
        n -= 16u;
    }
    while (n >= 4u) {
        uint32_t w;
        memcpy(&w, s, 4u);
        *(uint32_t *)(void *)d = w;
        d += 4u;
        s += 4u;
        n -= 4u;
    }
    while (n != 0u) {
        *d++ = *s++;
        n--;
    }
}

#if defined(HAL_ETH_MODULE_ENABLED) && defined(ETH) && defined(ETH_TX_PACKETS_FEATURES_CSUM)
#define ENF_HAS_HAL_ETH_ASYNC 1
#else
#define ENF_HAS_HAL_ETH_ASYNC 0
#endif

#if ENF_HAS_HAL_ETH_ASYNC
extern ETH_HandleTypeDef heth;

static uint8_t enf_eth_async_active;
static uint8_t enf_eth_txfree_detected;
static uint8_t enf_eth_txfree_probed;
static err_t (*enf_eth_prev_linkoutput)(struct netif *netif, struct pbuf *p);
static ETH_TxPacketConfigTypeDef enf_eth_tx_cfg;
static ETH_BufferTypeDef enf_eth_tx_bufs[2];

static void enf_eth_probe_txfree(void)
{
    struct pbuf probe;
    if (enf_eth_txfree_probed != 0u) {
        return;
    }
    memset(&probe, 0, sizeof(probe));
    probe.ref = 2u;
#if defined(USE_HAL_ETH_REGISTER_CALLBACKS) && (USE_HAL_ETH_REGISTER_CALLBACKS == 1)
    if (heth.txFreeCallback != NULL) {
        heth.txFreeCallback((uint32_t *)(void *)&probe);
    } else {
        HAL_ETH_TxFreeCallback((uint32_t *)(void *)&probe);
    }
#else
    HAL_ETH_TxFreeCallback((uint32_t *)(void *)&probe);
#endif
    enf_eth_txfree_detected = (probe.ref == 1u) ? 1u : 0u;
    enf_eth_txfree_probed = 1u;
}

static void enf_eth_reap_tx(void)
{
    if (enf_eth_async_active == 0u || heth.Instance != ETH
        || heth.Init.TxDesc == NULL) {
        return;
    }
    if (enf_eth_txfree_detected != 0u) {
        if (heth.TxDescList.BuffersInUse > 0u) {
            (void)HAL_ETH_ReleaseTxPacket(&heth);
        }
        return;
    }
    {
        struct pbuf *to_free[ETH_TX_DESC_CNT];
        uint32_t n_free = 0u;
        uint32_t idx = heth.TxDescList.releaseIndex % ETH_TX_DESC_CNT;
        uint32_t rem = heth.TxDescList.BuffersInUse;
        while (rem > 0u) {
            if ((heth.Init.TxDesc[idx].DESC3 & ETH_DMATXNDESCWBF_OWN) != 0u) {
                break;
            }
            if (heth.TxDescList.PacketAddress[idx] == NULL) {
                break;
            }
            if (n_free < ETH_TX_DESC_CNT) {
                to_free[n_free++] =
                    (struct pbuf *)(void *)heth.TxDescList.PacketAddress[idx];
            }
            rem--;
            idx = (idx + 1u) % ETH_TX_DESC_CNT;
        }
        if (n_free > 0u) {
            uint32_t k;
            (void)HAL_ETH_ReleaseTxPacket(&heth);
            for (k = 0u; k < n_free; k++) {
                if (to_free[k] != NULL) {
                    (void)pbuf_free(to_free[k]);
                }
            }
        }
    }
}

static uint32_t enf_eth_tx_slots_free(void)
{
    uint32_t cur;
    if (heth.Instance != ETH || heth.gState != HAL_ETH_STATE_STARTED
        || heth.Init.TxDesc == NULL) {
        return 0u;
    }
    if (heth.TxDescList.BuffersInUse >= ETH_TX_DESC_CNT) {
        return 0u;
    }
    cur = heth.TxDescList.CurTxDesc % ETH_TX_DESC_CNT;
    if ((heth.Init.TxDesc[cur].DESC3 & ETH_DMATXNDESCWBF_OWN) != 0u
        || heth.TxDescList.PacketAddress[cur] != NULL) {
        return 0u;
    }
    return ETH_TX_DESC_CNT - heth.TxDescList.BuffersInUse;
}

static void enf_eth_dcache_clean_if_needed(const struct pbuf *q)
{
#if defined(__DCACHE_PRESENT) && (__DCACHE_PRESENT == 1U)
    uintptr_t addr = (uintptr_t)q->payload;
    /* D2 SRAM (0x30000000..0x30047FFF) is MPU non-cacheable; Flash/ITCM
     * (< 0x10000000) is read-only. Clean D-cache for anything else (RAM_D1,
     * DTCM, SDRAM) before ETH DMA reads it. */
    if ((addr >= 0x30000000u && addr < 0x30048000u)
        || (addr < 0x10000000u)) {
        return;
    }
    {
        uintptr_t start = addr & ~(uintptr_t)31u;
        uintptr_t end = (addr + (uintptr_t)q->len + 31u) & ~(uintptr_t)31u;
        if (end > start) {
            SCB_CleanDCache_by_Addr((uint32_t *)start,
                                    (int32_t)(end - start));
        }
    }
#else
    (void)q;
#endif
}

static err_t enf_eth_linkoutput(struct netif *nf, struct pbuf *p)
{
    struct pbuf *tx_p = p;
    struct pbuf *flat = NULL;
    struct pbuf *q;
    uint32_t segs = 0u;
    HAL_StatusTypeDef hal_rc;
    if (p == NULL || p->tot_len == 0u || p->tot_len > 1536u) {
        return ERR_MEM;
    }
    if (heth.Instance != ETH || heth.gState != HAL_ETH_STATE_STARTED
        || heth.Init.TxDesc == NULL) {
        return (enf_eth_prev_linkoutput != NULL)
            ? enf_eth_prev_linkoutput(nf, p) : ERR_MEM;
    }
    enf_eth_reap_tx();
    if (enf_eth_tx_slots_free() == 0u) {
        return ERR_MEM;
    }
    for (q = p; q != NULL; q = q->next) {
        if (q->len != 0u) {
            segs++;
        }
    }
    if (segs == 0u) {
        return ERR_MEM;
    }
    if (segs > 2u) {
        /* Keep <=2 segments so the entire packet occupies ONE STM32H7 TX
         * descriptor (FD+LD), avoiding HAL_ETH_ReleaseTxPacket's non-LD
         * PacketAddress == NULL stall on multi-descriptor chains. */
        uint16_t off = 0u;
        flat = pbuf_alloc(PBUF_RAW_TX, p->tot_len, PBUF_RAM);
        if (flat == NULL || flat->next != NULL || flat->len < p->tot_len) {
            if (flat != NULL) {
                (void)pbuf_free(flat);
            }
            return ERR_MEM;
        }
        for (q = p; q != NULL; q = q->next) {
            if (q->len != 0u) {
                enf_memcpy_fast((uint8_t *)flat->payload + off,
                                q->payload, q->len);
                off = (uint16_t)(off + q->len);
            }
        }
        tx_p = flat;
    }
    {
        uint32_t i = 0u;
        memset(enf_eth_tx_bufs, 0, sizeof(enf_eth_tx_bufs));
        for (q = tx_p; q != NULL && i < 2u; q = q->next) {
            if (q->len == 0u) {
                continue;
            }
            enf_eth_dcache_clean_if_needed(q);
            enf_eth_tx_bufs[i].buffer = (uint8_t *)q->payload;
            enf_eth_tx_bufs[i].len = q->len;
            enf_eth_tx_bufs[i].next = NULL;
            if (i > 0u) {
                enf_eth_tx_bufs[i - 1u].next = &enf_eth_tx_bufs[i];
            }
            i++;
        }
        if (i == 0u) {
            if (flat != NULL) {
                (void)pbuf_free(flat);
            }
            return ERR_MEM;
        }
    }
    pbuf_ref(tx_p);
    memset(&enf_eth_tx_cfg, 0, sizeof(enf_eth_tx_cfg));
    enf_eth_tx_cfg.Attributes = ETH_TX_PACKETS_FEATURES_CSUM
                              | ETH_TX_PACKETS_FEATURES_CRCPAD;
    enf_eth_tx_cfg.ChecksumCtrl = ETH_CHECKSUM_IPHDR_PAYLOAD_INSERT_PHDR_CALC;
    enf_eth_tx_cfg.CRCPadCtrl = ETH_CRC_PAD_INSERT;
    enf_eth_tx_cfg.Length = tx_p->tot_len;
    enf_eth_tx_cfg.TxBuffer = &enf_eth_tx_bufs[0];
    enf_eth_tx_cfg.pData = tx_p;
    __DMB();
    hal_rc = HAL_ETH_Transmit_IT(&heth, &enf_eth_tx_cfg);
    if (hal_rc != HAL_OK) {
        heth.ErrorCode &= ~HAL_ETH_ERROR_BUSY;
        (void)pbuf_free(tx_p);
        if (flat != NULL) {
            (void)pbuf_free(flat);
        }
        return ERR_MEM;
    }
    if (flat != NULL) {
        (void)pbuf_free(flat); /* HAL TX queue still holds 1 ref */
    }
    return ERR_OK;
}

static void enf_eth_try_attach(void)
{
    struct netif *nf;
    if (heth.Instance != ETH || heth.gState != HAL_ETH_STATE_STARTED
        || heth.Init.TxDesc == NULL) {
        enf_eth_async_active = 0u;
        return;
    }
    enf_eth_probe_txfree();
    nf = (netif_default != NULL) ? netif_default : netif_list;
    if (nf != NULL && nf->linkoutput != enf_eth_linkoutput) {
        enf_eth_prev_linkoutput = nf->linkoutput;
        nf->linkoutput = enf_eth_linkoutput;
        enf_eth_async_active = 1u;
    } else if (nf != NULL && nf->linkoutput == enf_eth_linkoutput) {
        enf_eth_async_active = 1u;
    }
}
#else
static void enf_eth_reap_tx(void) {}
static void enf_eth_try_attach(void) {}
#endif

static err_t port_tcp_recv(void *arg, struct tcp_pcb *pcb,
                           struct pbuf *p, err_t err)
{
    (void)arg;
    if (err != ERR_OK) {
        if (p != NULL) (void)pbuf_free(p);
        return err;
    }
    if (p == NULL) {                 /* orderly host close */
        if (tcp_peer_pcb == pcb) tcp_peer_pcb = NULL;
        if (tcp_close(pcb) != ERR_OK) {
            tcp_abort(pcb);
            return ERR_ABRT;
        }
        return ERR_OK;
    }
    /* The TCP stream is device->host only at the application layer. Drain
     * any unexpected host payload so the peer's receive window cannot stall. */
    tcp_recved(pcb, p->tot_len);
    (void)pbuf_free(p);
    return ERR_OK;
}

static void port_tcp_err(void *arg, err_t err)
{
    (void)err;
    if (tcp_peer_pcb == (struct tcp_pcb *)arg) tcp_peer_pcb = NULL;
}

static err_t port_tcp_poll(void *arg, struct tcp_pcb *pcb)
{
    (void)arg;
    if (tcp_peer_pcb == pcb) (void)tcp_output(pcb);
    return ERR_OK;
}

/* The MSS the peer sees is TCP_MSS from lwipopts.h; keep the boot line honest
 * when that header is not the documented one. */
#ifdef TCP_MSS
#define ENF_TCP_MSS_REPORT TCP_MSS
#else
#define ENF_TCP_MSS_REPORT 0
#endif
#ifdef TCP_WND
#define ENF_TCP_WND_REPORT TCP_WND
#else
#define ENF_TCP_WND_REPORT 0u
#endif

static err_t port_tcp_accept(void *arg, struct tcp_pcb *newpcb, err_t err)
{
    (void)arg;
    if (err != ERR_OK || newpcb == NULL) return ERR_VAL;

    /* The board session is single-owner, like the serial command link. A
     * fresh host connection replaces a stale peer left by an app restart. */
    if (tcp_peer_pcb != NULL && tcp_peer_pcb != newpcb) {
        struct tcp_pcb *old = tcp_peer_pcb;
        tcp_peer_pcb = NULL;
        tcp_arg(old, NULL);
        tcp_recv(old, NULL);
        tcp_err(old, NULL);
        tcp_poll(old, NULL, 0u);
        tcp_abort(old);
    }
    tcp_peer_pcb = newpcb;
    /* R284: say the window out loud at the moment a run becomes possible.
     * The two numbers decide whether the link can carry the configured load
     * at all, and they are compile-time constants of a header that lives
     * outside this repository — so the boot log is the only place a bench can
     * prove which build it is holding. A value still at 8192 is an unfixed
     * bench, stated by the firmware itself, before any Run is started. */
    printf("DBG net: TCP SND_BUF=%lu B  WND=%lu B  MSS=%u\r\n",
           (unsigned long)TCP_SND_BUF,
           (unsigned long)ENF_TCP_WND_REPORT,
           (unsigned)ENF_TCP_MSS_REPORT);
    tcp_arg(newpcb, newpcb);
    tcp_recv(newpcb, port_tcp_recv);
    tcp_err(newpcb, port_tcp_err);
    tcp_poll(newpcb, port_tcp_poll, 2u);
    tcp_nagle_disable(newpcb);
    return ERR_OK;
}

static int port_tcp_server_init(void)
{
    struct tcp_pcb *pcb;
    if (tcp_listener_ready != 0u && tcp_listen_pcb != NULL) return 0;
    pcb = tcp_new();
    if (pcb == NULL) return -1;
    if (tcp_bind(pcb, IP_ADDR_ANY, ENF_TCP_STREAM_PORT) != ERR_OK) {
        (void)tcp_close(pcb);
        return -1;
    }
    tcp_listen_pcb = tcp_listen(pcb);
    if (tcp_listen_pcb == NULL) {
        return -1;
    }
    tcp_accept(tcp_listen_pcb, port_tcp_accept);
    tcp_listener_ready = 1u;
    return 0;
}

static int port_stream_transport_supported(void *ctx, uint8_t transport)
{
    (void)ctx;
    if (transport == ENF_STREAM_TRANSPORT_UDP) return 1;
    return transport == ENF_STREAM_TRANSPORT_TCP
        && port_tcp_server_init() == 0;
}

static void port_set_stream_transport(void *ctx, uint8_t transport)
{
    (void)ctx;
    if (transport == ENF_STREAM_TRANSPORT_UDP
        || (transport == ENF_STREAM_TRANSPORT_TCP && tcp_listener_ready != 0u)) {
        cur_stream_transport = transport;
    }
}

static uint32_t port_tcp_sndbuf_free(struct tcp_pcb *pcb)
{
    uint32_t free_bytes;
    uint32_t capacity = (uint32_t)TCP_SND_BUF;
    if (pcb == NULL) return 0u;
    free_bytes = (uint32_t)tcp_sndbuf(pcb);
    return free_bytes > capacity ? capacity : free_bytes;
}

/* R282-round2 (bottleneck #1): THE WINDOW THE RUN ACTUALLY HAD.
 *
 * The bench on af6a942 ended BOTH runs in DeviceCapacityStop with
 * DATA_TX_REFUSED = 2,834,500 of 4,484,205 attempts. The arithmetic that
 * explains it needs two numbers this firmware never reported: the send
 * buffer size and the advertised receive window. 8192 total bytes in flight
 * over the measured ~1.1 ms round trip is ~59 Mbps -- and 3 channels at
 * 2.4 MS/s RAW-8 with ~3% framing needs ~59.3 -- so the run sat at ZERO
 * margin, every 2,875 samples/s of drift accumulated in the stage, and the
 * firmware honestly stopped the ADC at the 3/4 retention mark.
 *
 * Reporting them turns "double TCP_SND_BUF and hope" into a measurement:
 * the host pastes the two numbers, and if they are still 8192 the bench is
 * telling the operator, in his own log, that the ceiling has not moved.
 *
 * They travel in the TXBUF fields that already exist (capacity_bytes /
 * free_bytes), so NOTHING on the wire changes shape and no flag is
 * repurposed: capacity stays "the buffer the admission test uses", free
 * stays "what is left of it". */
static void port_tcp_window_bytes(void *ctx, uint32_t *snd_buf_bytes,
                                  uint32_t *wnd_bytes)
{
    (void)ctx;
    if (snd_buf_bytes != NULL) *snd_buf_bytes = (uint32_t)TCP_SND_BUF;
#ifdef TCP_WND
    if (wnd_bytes != NULL) *wnd_bytes = (uint32_t)TCP_WND;
#else
    if (wnd_bytes != NULL) *wnd_bytes = 0u;   /* unknown, never invented */
#endif
}

static void port_tcp_sndbuf_observe(struct tcp_pcb *pcb)
{
    uint32_t capacity, free_bytes, used;
    if (pcb == NULL) return;
    capacity = (uint32_t)TCP_SND_BUF;
    free_bytes = port_tcp_sndbuf_free(pcb);
    used = capacity - free_bytes;
    if (tcp_sndbuf_run_observed == 0u || used > tcp_sndbuf_run_used_high_water)
        tcp_sndbuf_run_used_high_water = used;
    if (tcp_sndbuf_window_observed == 0u || used > tcp_sndbuf_window_used_high_water)
        tcp_sndbuf_window_used_high_water = used;
    tcp_sndbuf_run_observed = 1u;
    tcp_sndbuf_window_observed = 1u;
}

static void port_stream_tx_session_start(void *ctx)
{
    (void)ctx;
    tcp_sndbuf_run_used_high_water = 0u;
    tcp_sndbuf_window_used_high_water = 0u;
    tcp_sndbuf_run_observed = 0u;
    tcp_sndbuf_window_observed = 0u;
}

static uint8_t port_stream_tx_diagnostics(void *ctx, uint32_t *capacity_bytes,
                                          uint32_t *free_bytes,
                                          uint32_t *run_high_water_bytes,
                                          uint32_t *window_high_water_bytes,
                                          uint8_t reset_window)
{
    struct tcp_pcb *pcb = tcp_peer_pcb;
    uint8_t flags = 0u;
    uint32_t capacity = (uint32_t)TCP_SND_BUF;
    uint32_t available = 0u;
    (void)ctx;
    if (cur_stream_transport != ENF_STREAM_TRANSPORT_TCP) return 0u;

    flags |= ENF_STATUS_DIAG_TXBUF_SUPPORTED;
    if (pcb != NULL) {
        port_tcp_sndbuf_observe(pcb);       /* timestamped GET_STATUS sample */
        available = port_tcp_sndbuf_free(pcb);
        flags |= ENF_STATUS_DIAG_TXBUF_CURRENT_VALID;
    }
    if (tcp_sndbuf_run_observed != 0u)
        flags |= ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID;
    if (tcp_sndbuf_window_observed != 0u)
        flags |= ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID;

    if (capacity_bytes != NULL) *capacity_bytes = capacity;
    if (free_bytes != NULL) *free_bytes = available;
    if (run_high_water_bytes != NULL)
        *run_high_water_bytes = tcp_sndbuf_run_used_high_water;
    if (window_high_water_bytes != NULL)
        *window_high_water_bytes = tcp_sndbuf_window_used_high_water;

    if (reset_window != 0u) {
        tcp_sndbuf_window_used_high_water = 0u;
        tcp_sndbuf_window_observed = 0u;
    }
    return flags;
}

static int port_stream_send_tcp(const uint8_t *dgram, uint16_t len)
{
    struct tcp_pcb *pcb = tcp_peer_pcb;
    uint8_t record[ENF_MTU_PAYLOAD + 2u];
    uint16_t record_len;
    err_t rc;
    ENF_PROF_BEGIN(t0);
    if (pcb == NULL || len < 12u || len > ENF_MTU_PAYLOAD) {
        ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
        return -1;
    }
    port_tcp_sndbuf_observe(pcb);           /* before the admission test */
    record_len = (uint16_t)(len + 2u);
    /* R282-round1 (TCP admission): ADMIT FIRST, THEN COPY. The bench on
     * af6a942 measured DATA_TX_REFUSED = 2,834,500 against STREAM_SEND =
     * 4,484,205 — 63% of the sends were refused here, and the old order
     * had already memcpy'd the whole ~1.47 KB payload into `record`
     * before discovering there was no room for it (~4.2 GB of copies
     * spent to build records that were immediately thrown away). The
     * refusal is decided by tcp_sndbuf() alone, so nothing about the
     * record's CONTENT can influence it: moving the test above the copy
     * is behaviour-identical (same return, same counters, same bytes on
     * the wire for the accepted path) and simply stops paying for
     * records that can never be sent. */
    if (tcp_sndbuf(pcb) < record_len) {
        /* R284 (the other half of the TCP fix): a refusal used to return
         * without touching the stack at all. tcp_sndbuf() counts only the
         * bytes lwIP has queued and NOT yet handed to the MAC, and that queue
         * is drained by ACKs — which come back only while a segment is in
         * flight. A queue that filled between two polls can therefore sit
         * full for a whole RTT with nothing to free it, and the sample cursor
         * pays for it in stage backlog. One tcp_output() is the documented way
         * to push the tail, it copies nothing, and the re-test is free. The
         * verdict is still tcp_sndbuf()'s alone — no admission rule changed,
         * only the chance that a second look succeeds. */
        (void)tcp_output(pcb);
        if (tcp_sndbuf(pcb) < record_len) {
            ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
            return -1;
        }
    }
    record[0] = (uint8_t)(len & 0xFFu);
    record[1] = (uint8_t)(len >> 8);
    memcpy(record + 2, dgram, len);
    rc = tcp_write(pcb, record, record_len, TCP_WRITE_FLAG_COPY);
    if (rc != ERR_OK) {
        ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
        return -1;
    }
    port_tcp_sndbuf_observe(pcb);           /* after lwIP queued the record */
    /* tcp_write has copied the full record into lwIP's retransmission queue.
     * A transient tcp_output refusal leaves it queued for a later poll/ACK;
     * report accepted here so the ENF sample cursor is not falsely advanced
     * as a drop while TCP owns the bytes. */
    (void)tcp_output(pcb);
    ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
    return 0;
}

static int port_stream_send(void *ctx, const uint8_t *dgram, uint16_t len)
{
    struct pbuf *p;
    ip_addr_t dst;
    err_t rc;
    (void)ctx;
    if (cur_stream_transport == ENF_STREAM_TRANSPORT_TCP) {
        return port_stream_send_tcp(dgram, len);
    }
    if (!tx_pcb) {
        return -1;
    }
    if (addr_pending) {
        apply_device_addr();             /* lwIP came up after ENF_STM32_Init */
    }
    ENF_PROF_BEGIN(t0);
#if ENF_HAS_HAL_ETH_ASYNC
    enf_eth_try_attach();
    if (enf_eth_async_active != 0u) {
        /* Bulk ADC (sid != 0 && tstamp/sample bit 0x20) and bulk Logic Analyzer
         * stream datagrams (sid == 0 && tstamp bit 0x01 && ENF_EV_LOGIC_STREAM).
         * Never stall ENF_Poll for 350 us on bulk data and always reserve 1 TX
         * descriptor for control replies, EOS, stats, and ARP. */
        uint8_t is_adc_bulk = (len >= 12u
            && dgram[0] == 'E' && dgram[1] == 'N'
            && dgram[2] == 'F' && dgram[3] == 'S'
            && dgram[5] != 0u && (dgram[6] & 0x20u) != 0u) ? 1u : 0u;
        uint8_t is_logic_bulk = (len >= 24u
            && dgram[0] == 'E' && dgram[1] == 'N'
            && dgram[2] == 'F' && dgram[3] == 'S'
            && dgram[5] == 0u && (dgram[6] & 0x01u) != 0u
            && dgram[20] == ENF_CH_EVENT && dgram[23] == ENF_EV_LOGIC_STREAM) ? 1u : 0u;
        uint8_t is_bulk_stream = (is_adc_bulk != 0u || is_logic_bulk != 0u) ? 1u : 0u;
        uint32_t min_free = (is_bulk_stream != 0u && ETH_TX_DESC_CNT > 1u) ? 2u : 1u;
        enf_eth_reap_tx();
        if (enf_eth_tx_slots_free() < min_free) {
            if (is_bulk_stream != 0u) {
                ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
                return -1;
            }
            {
                uint64_t wait_start = port_now_us(NULL);
                while (enf_eth_tx_slots_free() < min_free) {
                    enf_eth_reap_tx();
                    if ((port_now_us(NULL) - wait_start) >= 350ull) {
                        ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
                        return -1;
                    }
                }
            }
        }
    }
#endif
    p = pbuf_alloc(PBUF_TRANSPORT, len, PBUF_RAM);
    if (!p) {
        return -1;
    }
    {
        /* A-FW-06: the copy alone. R662 B12 already proved this copy
         * cannot simply be deleted -- dev->dg is one reused staging
         * buffer and a PBUF_REF would alias bytes the next datagram
         * overwrites -- so the only open question is whether the copy
         * costs enough to justify the ownership redesign. Measured, not
         * argued. */
        ENF_PROF_BEGIN(tc);
        enf_memcpy_fast(p->payload, dgram, len);
        ENF_PROF_END(tc, ENF_PROF_STREAM_COPY);
    }
    /* ip_be is the network-order word (the SET_NET payload verbatim); IP_ADDR4
     * builds the address portably for IPv4-only AND dual-stack lwIP. */
    IP_ADDR4(&dst,
             (cur_dest_ip) & 0xFFu, ((cur_dest_ip) >> 8) & 0xFFu,
             ((cur_dest_ip) >> 16) & 0xFFu, ((cur_dest_ip) >> 24) & 0xFFu);
    rc = udp_sendto(tx_pcb, p, &dst, cur_dest_port);
    pbuf_free(p);
    /* B30 asks what the UDP hand-off actually costs. This span is the
     * honest answer: the pbuf allocation, the payload copy A-FW-06 wants
     * to delete, and lwIP's own send path. */
    ENF_PROF_END(t0, ENF_PROF_STREAM_SEND);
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

/* ---- P1f (R250): the 3-engine ADC front end — one ADC per channel -----
 *
 * ENF's ruling (R249/R250): one pin per ADC, each converting exactly one
 * channel, each paced by ITS OWN timer — concurrent channels at full
 * per-channel rate, and the day CH1+CH2 share one TRGO they become
 * sample-synchronized by construction (a one-row change, §12). Wiring =
 * helper v0.2, HIS CubeMX source of truth:
 *
 *   CH1  PA3  ADC1_INP15  TIM6_TRGO  DMA1_S1 (req 9)    — proven since P1
 *   CH2  PA6  ADC12_INP3  TIM8_TRGO  DMA1_S4 (req 10)   — his drawing
 *   CH3  PF7  ADC3_INP3   TIM3_TRGO  DMA1_S5 (req 115)  — his drawing, but
 *         CubeMX had BDMA_Channel0 here: the D3 trap (BDMA writes ONLY
 *         SRAM4 0x38000000; these rings live in D2). ENF chose the
 *         DMA1_Stream5 switch (his call, 2026-09-30) so all three engines
 *         share this one proven pattern.
 *   PWM  PH10 TIM5_CH1 (AF2) — CH3's signal generator, the block below.
 *
 * STILL self-contained by the runtime-config law: no CubeMX objects, no
 * Cube-generated handles — the engines configure their own GPIO/ADC/TIM/
 * DMA at runtime. Facts (HARDWARE_EPOCH §12, RM0433, DS12110, the real
 * headers — the -p1a lesson):
 *
 *   - ADC kernel clock: ASYNC 36 MHz — the helper v0.2 tree (PLL2,
 *     ADCFreq_Value = 36 MHz). The old port used SYNC PCLK/4 = 30 MHz;
 *     the async source (ADC_CLOCK_ASYNC_DIV1 per ADC) lifts the 16-bit
 *     ceiling 1.76 -> 2.117 MS/s (17 cycles = 472.2 ns). The COMMON
 *     clock-source selection (ADC12_COMMON / ADC3_COMMON, CKMODE=00 ->
 *     the PLL2P via RCC D3CCIPR) is Cube's clock config, which the
 *     helper already carries — the port only picks the divider.
 *   - 16-bit timing = sample 8.5 + conversion 8.5 = 17 cycles (AN5354:
 *     t_conv = t_sample + N/2 + 0.5; there is no 6.5-cycle entry on
 *     this family — the -p1a build lesson). LQFP176 honesty: 16-bit
 *     no-missing-codes is guaranteed only to a 10 MHz kernel — the
 *     36 MHz scope setting trades that DNL guarantee for rate (the
 *     precision dial is P2 work, unchanged since P1).
 *   - Pacing: TIM6/TIM8/TIM3 — the helper tree runs APB1 = APB2 =
 *     120 MHz, so EVERY pacing timer clocks at 240 MHz: one uniform
 *     240/rate law. ARR is 16-BIT: a rate below 240 MHz/65536 =
 *     3662.1 Hz has no PSC=0 solution and is REJECTED (the ladder
 *     never offers one today; the PSC solver is a P2 ladder change).
 *     The -p1a..-p1e builds silently truncated ARR here — a latent
 *     bug nobody ever configured a sub-3.6 kHz rate to see.
 *   - Bus clocks: ADC1/2 = RCC_AHB1ENR.ADC12EN (AHB1); ADC3 =
 *     RCC_AHB4ENR.ADC3EN — the D3-domain INTERFACE, a different
 *     register (direct writes: the HAL macro names drift across H7
 *     releases, the -p1a lesson; the dummy read is the enable-delay
 *     workaround from stm32h7xx_ll_bus.h's own header).
 *   - PCSEL: the H7 needs the channel's PCSEL bit alongside SMPR —
 *     HAL_ADC_ConfigChannel sets it. VREF+ is shared by all three.
 *   - One ring per engine, 16384 samples = 32 KiB, in D2-domain SRAM at
 *     fixed addresses PAST the lwIP sections (0x30000000 descriptors,
 *     ~0x30004A00 RX pool, 0x30006000 + 16 KiB heap): 0x3000C000 /
 *     0x30014000 / 0x3001C000. DMA1 reaches all of D2. If the Cube
 *     memory map ever moves, move the three bases with it. LAW: the
 *     main loop must poll faster than ring_time/2 (~8.192 ms at 1 MHz;
 *     ~4.096 ms at 2 MHz). NDTR alone cannot reveal one or more complete
 *     DMA laps between polls, regardless of cursor width.
 *   - D-cache: the CPU never writes the rings, so invalidate-before-read
 *     is ALWAYS line-safe (R243h); invalidation is gated on NDTR
 *     movement and covers only the newly written span (the helper
 *     below, shared by the three engines).
 *   - The three engines arm as a UNIT (index order 0,1,2): the session
 *     mask selects what gets PACKED, the engines all pace the same
 *     rate, and W = min(W_i) — the slowest to arm paces the session
 *     (the twin models this as a fixed per-engine LAG). The per-mask
 *     power gate (only arm what the mask asks) is a P2 optimization
 *     with no wire-visible effect.
 */

#ifndef ENF_ADC_RING
#define ENF_ADC_RING 16384u                 /* samples per engine ring */
#endif
/* the three ring homes in D2 SRAM (see the block comment above); the
 * HOST stub overrides these to its own arrays before we get here */
#ifndef ENF_ADC_RING_PTR1
#define ENF_ADC_RING_PTR1 ((volatile uint16_t *)0x3000C000u)
#define ENF_ADC_RING_PTR2 ((volatile uint16_t *)0x30014000u)
#define ENF_ADC_RING_PTR3 ((volatile uint16_t *)0x3001C000u)
#endif
#ifndef ENF_VREFINT_CAL_PTR
/* RM0433 s25.4.32 / DS12110 Table 24: ST factory VREFINT_CAL word (3.300 V @ 30 C) */
#define ENF_VREFINT_CAL_PTR ((const volatile uint16_t *)0x1FF1E860u)
#endif
/* the 16-bit ARR floor: 240 MHz/65536 = 3662.1 Hz -> the first
 * representable integer rate is 3663. Below it: honest rejection, never
 * a silently truncated ARR (the latent -p1a..-p1e bug). */
#define ENF_ADC_RATE_MIN 3663u
/* R278: the kernel clock, named once — the sampling-time coupling law's
 * own constant. At the NOMINAL 36 MHz, 8-bit 1.5c (6 cycles) is 6.0 MS/s
 * and 16-bit 8.5c (17 cycles) is 2.118 MS/s; port_rate_ceiling_hz()
 * scales both by whatever the silicon really delivers, with no
 * artificial 2 MS/s cap. On Rev V the delivered clock is HALF this
 * constant (see the R700 note below) — never quote a rate from here. */
#define ENF_ADC_KERNEL_HZ 36000000u   /* the .ioc's PLL2P (DIVM2=5, DIVN2=72, DIVP2=10) */
/* R739 (the "raise the ADC clock?" study, docs/ADC_CLOCK_RESEARCH.md):
 * there is deliberately NO ENF_ADC_RATE_MAX here any more.
 *
 * The old line was `#define ENF_ADC_RATE_MAX (ENF_ADC_KERNEL_HZ / 6u)`
 * = 6 MS/s. Nothing ever read it, and nothing should: /6 is the 8-bit
 * 1.5-cycle ceiling of the NOMINAL clock, so the number was the exact
 * shape of the R700 bug — a rate law built on a clock tree the silicon
 * does not honour. On Rev V the real ceiling at that rung is 3 MS/s,
 * and at the 16-bit 8.5-cycle default it is 1.059 MS/s. A define that
 * only exists to be quoted in a README is worse than no define: it
 * cannot be wrong at compile time, and it cannot be right at run time.
 *
 * Everything that needs a ceiling calls port_rate_ceiling_hz(), which
 * reads the silicon's own kernel (port_adc_kernel_hz) and the caller's
 * (sample_time, resolution). Nothing else may name a maximum. */

/* R700 (his 2x bench: «دو برابر هر چیزی که من می‌دم اونجا ران می‌شه»).
 * The compile-time 36 MHz above is the CLOCK TREE'S wish, not the
 * converter's reality: silicon ABOVE Rev Y halves the ADC kernel clock
 * internally (the same revision split the RES-field translation below
 * already tracks), so the real `adc_ker_clk` here is 18 MHz.
 *
 * What that cost, in numbers: 16-bit at 8.5 cycles = 8.5 + 8.5 = 17
 * cycles = 944 ns at 18 MHz, against a TIM6 period of 500 ns at the
 * 2 MS/s the host asked for. The converter finished one conversion per
 * TWO triggers, the ring filled at exactly HALF the paced rate, and a
 * host that labelled those samples "2 MS/s" measured every DAC tone at
 * DOUBLE its real frequency — his 200 kHz read 400 kHz. Nothing in the
 * DAC path doubled: the ADC's own ceiling was simply 2.117 MS/s on
 * paper and 1.06 MS/s in silicon, and the arm let the pace through.
 *
 * The ceiling must be the SILICON's, so it is computed from this
 * function — never from the constant — and the START diag prints both
 * numbers plus the paced rate. ENF_ADC_KERNEL_HZ stays as the
 * published nominal (the wire's own law), while the guard uses the
 * effective value. */
static uint32_t port_adc_revision(void *ctx)
{
    (void)ctx;
    return HAL_GetREVID();
}

static uint32_t port_adc_kernel_hz(void)
{
    uint32_t hz = ENF_ADC_KERNEL_HZ;
#if defined(ADC_VER_V5_X)
    if (HAL_GetREVID() > REV_ID_Y) {
        hz >>= 1;                      /* the Rev V internal /2 (18 MHz) */
    }
#endif
    return hz;
}
/* R278 (his order: the smart rate coupling): a paced rate must leave the
 * ADC time to FINISH each conversion — t_conv = t_sample + N/2 + 0.5
 * cycles (AN5354). All in tenths of a cycle so the integer math is exact:
 * rate_max = kernel*10 / (smp_x10 + 5*bits + 5). At 36 MHz, 8-bit 1.5 c
 * yields 6 000 000 Hz, 16-bit 1.5 c yields 3 600 000 Hz, and 16-bit 8.5 c
 * yields 2 117 647 Hz. */
static uint32_t port_rate_ceiling_hz(uint16_t sample_time_x10,
                                     uint8_t resolution)
{
    uint32_t tenths = (uint32_t)sample_time_x10
                    + 5u * (uint32_t)resolution + 5u;
    return (port_adc_kernel_hz() * 10u) / tenths;
}

/* per-engine immutable facts — CH1 uses ADC3/PF7 (FAST INP3), CH2 uses
 * ADC2/PA6 (FAST INP3), and CH3 maps to ADC1/PA3 (SLOW INP15, off by
 * default so both oscilloscope channels ride FAST INP3 pins). */
static const struct {
    ADC_TypeDef        *adc;
    DMA_Stream_TypeDef *stream;
    uint32_t            dma_req;      /* DMAMUX1 (hal_dma.h — no guessing) */
    GPIO_TypeDef       *gpio;
    uint16_t            pin;
    uint32_t            channel;
    TIM_TypeDef        *tim;
    volatile uint32_t  *clk_reg;      /* &RCC->AHB1ENR / &RCC->AHB4ENR */
    uint32_t            clk_bit;      /* ADC12EN / ADC3EN */
    uint32_t            ext_trig;     /* the per-ADC EXTSEL row */
    volatile uint16_t  *ring;
} enf_hw[3] = {
    { ADC3, DMA1_Stream5, DMA_REQUEST_ADC3, GPIOF, GPIO_PIN_7,
      ADC_CHANNEL_3, TIM3, &RCC->AHB4ENR, RCC_AHB4ENR_ADC3EN,
      ADC_EXTERNALTRIG_T3_TRGO, ENF_ADC_RING_PTR3 },
    { ADC2, DMA1_Stream4, DMA_REQUEST_ADC2, GPIOA, GPIO_PIN_6,
      ADC_CHANNEL_3, TIM8, &RCC->AHB1ENR, RCC_AHB1ENR_ADC12EN,
      ADC_EXTERNALTRIG_T8_TRGO, ENF_ADC_RING_PTR2 },
    { ADC1, DMA1_Stream1, DMA_REQUEST_ADC1, GPIOA, GPIO_PIN_3,
      ADC_CHANNEL_15, TIM6, &RCC->AHB1ENR, RCC_AHB1ENR_ADC12EN,
      ADC_EXTERNALTRIG_T6_TRGO, ENF_ADC_RING_PTR1 },
};

static uint8_t adc_d2_ring_noncacheable;

static uint8_t adc_addr_in_d2_ring(uintptr_t addr, uint32_t bytes)
{
    int i;
    uintptr_t ring_bytes = (uintptr_t)ENF_ADC_RING * sizeof(uint16_t);
    for (i = 0; i < 3; i++) {
        uintptr_t base = (uintptr_t)enf_hw[i].ring;
        if (addr >= base && (uintptr_t)bytes <= ring_bytes
            && (addr - base) <= (ring_bytes - (uintptr_t)bytes)) {
            return 1u;
        }
    }
    return 0u;
}

static void adc_d2_mpu_probe(void)
{
    adc_d2_ring_noncacheable = 0u;
#if defined(__MPU_PRESENT) && (__MPU_PRESENT == 1U) && defined(MPU)
    if ((MPU->CTRL & MPU_CTRL_ENABLE_Msk) == 0u) {
        return;
    }
    {
        uint32_t regions = (MPU->TYPE & MPU_TYPE_DREGION_Msk) >> MPU_TYPE_DREGION_Pos;
        uint32_t r;
        uint32_t orig_rnr = MPU->RNR;
        int i;
        if (regions == 0u || regions > 16u) {
            regions = 16u;
        }
        for (i = 0; i < 3; i++) {
            uint64_t r_start = (uint64_t)(uintptr_t)enf_hw[i].ring;
            uint64_t r_end = r_start + (uint64_t)ENF_ADC_RING * 2ull;
            uint32_t winner_rasr = 0u;
            uint8_t found = 0u;
            for (r = 0u; r < regions; r++) {
                uint32_t rasr, rbar, sz_field;
                uint64_t m_start, m_end;
                MPU->RNR = r;
                __DSB();
                rasr = MPU->RASR;
                rbar = MPU->RBAR;
                if ((rasr & MPU_RASR_ENABLE_Msk) == 0u) {
                    continue;
                }
                sz_field = ((rasr & MPU_RASR_SIZE_Msk) >> MPU_RASR_SIZE_Pos) + 1u;
                if (sz_field < 5u || sz_field > 32u) {
                    continue;
                }
                m_start = (uint64_t)(rbar & MPU_RBAR_ADDR_Msk);
                m_end = (sz_field == 32u) ? (1ull << 32) : (m_start + (1ull << sz_field));
                if (r_start >= m_start && r_end <= m_end) {
                    winner_rasr = rasr;
                    found = 1u;
                }
            }
            if (found == 0u || (winner_rasr & MPU_RASR_SRD_Msk) != 0u) {
                MPU->RNR = orig_rnr;
                __DSB();
                return;
            }
            if ((winner_rasr & (MPU_RASR_TEX_Msk | MPU_RASR_C_Msk | MPU_RASR_B_Msk))
                != (1u << MPU_RASR_TEX_Pos)) {
                MPU->RNR = orig_rnr;
                __DSB();
                return;
            }
        }
        MPU->RNR = orig_rnr;
        __DSB();
        adc_d2_ring_noncacheable = 1u;
    }
#endif
}

/* per-engine running state (the handles + the write-cursor bookkeeping) */
typedef struct {
    ADC_HandleTypeDef hadc;                /* ours, not Cube's */
    DMA_HandleTypeDef hdma;
    TIM_HandleTypeDef htim;
    uint64_t w;                            /* absolute grid samples since START; poll-owned */
    uint32_t prev_pos;                     /* ring position at last status */
    uint32_t prev_ndtr;                    /* DMA counter at last status (cheap
                                            * "did anything move?" witness) */
    uint8_t  running;
    /* R671 (B2): the lap unwrap. A ring cursor is a value mod RING, so
     * the difference between two readings can only ever express ONE
     * lap -- poll slower than a ring period and whole laps vanish with
     * no trace at all (worst case: the cursor lands on the same slot
     * and the delta reads exactly 0 after N full rings). The cursor
     * cannot witness what it cannot represent, so the clock has to
     * supply the lap count. */
    uint32_t rate_hz;                      /* the solved pace, 0 = unknown */
    uint64_t last_us;                      /* when prev_pos was sampled */
    uint64_t stage_valid_from;             /* earliest contiguous sample in adc_stage */
} enf_engine_t;

static enf_engine_t enf_eng[3];
/* B2: session-scoped unobserved-lap counter + lock-free DMA TC IRQ counters. */
static uint32_t adc_laps_seen;
static volatile uint32_t adc_tc_laps[3];
static uint32_t adc_tc_laps_prev[3];
/* Number of poll observations of the ADC's sticky OVR flag during this
 * acquisition. Multiple hardware overruns between polls coalesce to one. */
static uint32_t adc_ovr_latch_observations[3];

void ENF_STM32_OnAdcDmaTc(int ch)
{
    if (ch >= 0 && ch < 3) {
        int target = ch;
        if (enf_eng[target].running == 0u) {
            if (ch == 2 && enf_eng[0].running != 0u && enf_hw[0].adc == ADC3) {
                target = 0;
            } else if (ch == 0 && enf_eng[2].running != 0u && enf_hw[2].adc == ADC1) {
                target = 2;
            } else {
                return;
            }
        }
        if (adc_tc_laps[target] != UINT32_MAX) {
            adc_tc_laps[target]++;
        }
    }
}

uint32_t ENF_STM32_AdcLapsSeen(void)
{
    return adc_laps_seen;
}

/* R185: 0u = Independent Per-ADC Pacers (TIM3/TIM8/TIM6); 1u = Synchronous
 * Shared TIM6_TRGO across ADC3+ADC2+ADC1 (0 ns inter-channel skew, freeing
 * TIM8 & TIM3 silicon timers; ENF_CMD_START selects 1u by default). */
static uint8_t adc_shared_tim6;
/* Channel-selective ADC arming mask (bits 0..2 = CH1..CH3). Defaults to
 * 0x07u so direct port callers without engine_set_channels keep legacy
 * behaviour; ENF_Ctl sets this from dev->cfg.channels before engine_start
 * so unchecked channels and disabled CH3 incur zero ADC/DMA overhead. */
static uint8_t adc_ch_mask = 0x07u;
static uint8_t adc_armed_mask;
static uint8_t adc_shared_tim6_armed;
/* Survive failed STOP/retry: the timer may already be off while MDMA is
 * still being recovered, so a later wall-clock reading is not its halt. */
static uint8_t adc_stopped_mask;
static uint64_t adc_stop_us[3];
static TIM_HandleTypeDef adc_shared_htim6;

static void port_engine_set_pacing(void *ctx, uint8_t shared_tim6)
{
    (void)ctx;
    adc_shared_tim6 = (shared_tim6 != 0u) ? 1u : 0u;
    /* P3-03 (2026-11-27, 3ch X-sync): multi-channel must share TIM6.
     * A caller that asks for 2 or 3 channels with Independent timers would
     * re-introduce the 0.012-sample jitter + PA3 SLOW skew that caused the
     * X-axis drift fixed by Stop/Run. The host always sends shared_tim6=1
     * for nch>=2; enforce it here rather than silently running skewed. */
    if (adc_shared_tim6 == 0u && (adc_ch_mask & (uint8_t)(adc_ch_mask - 1u)) != 0u) {
        /* Do not fail here — port_engine_start will refuse with
         * ENF_ADC_START_SHARED_START and the finals will name the mask.
         * This early store just makes the invariant visible to debuggers. */
        ENF_DIAG("DBG adc: pacing mismatch — mask 0x%02X with Independent timers; start will refuse (R185)\n",
                 (unsigned)adc_ch_mask);
    }
}

static void port_engine_set_channels(void *ctx, uint8_t channel_mask)
{
    (void)ctx;
    adc_ch_mask = (uint8_t)(channel_mask & 0x07u);
}

uint8_t ENF_STM32_AdcOwnsAuxTimers(void)
{
    return (((enf_eng[0].running != 0u) || (enf_eng[1].running != 0u))
            && adc_shared_tim6 == 0u) ? 1u : 0u;
}

/* the pacing timer's own bus clock: TIM6/TIM3 = APB1, TIM8 = APB2,
 * TIM5 = APB1 (the PWM block shares this helper) */
static void enf_tim_clk_enable(TIM_TypeDef *tim)
{
    if (tim == TIM6) {
        __HAL_RCC_TIM6_CLK_ENABLE();
    } else if (tim == TIM8) {
        __HAL_RCC_TIM8_CLK_ENABLE();
    } else if (tim == TIM3) {
        __HAL_RCC_TIM3_CLK_ENABLE();
    } else if (tim == TIM5) {
        __HAL_RCC_TIM5_CLK_ENABLE();
    }
}

static uint8_t adc_addr_in_d2_ring(uintptr_t addr, uint32_t bytes);

static void adc_invalidate_aligned(uintptr_t addr, uint32_t bytes)
{
    uint32_t prof_start = DWT->CYCCNT;
    uintptr_t aligned_start;
    uintptr_t aligned_end;
    if (bytes == 0u) {
        return;
    }
    if (adc_d2_ring_noncacheable != 0u
        && adc_addr_in_d2_ring(addr, bytes) != 0u) {
        __DSB();
        return;
    }
    /* FW-02 / ST AN4839: Cortex-M7 L1 D-Cache lines are 32 bytes wide;
     * aligning both start and end to 32-byte boundaries prevents partial
     * trailing-line staleness on arbitrary uint16_t ring offsets. */
    aligned_start = addr & ~(uintptr_t)31u;
    aligned_end   = (addr + (uintptr_t)bytes + 31u) & ~(uintptr_t)31u;
    SCB_InvalidateDCache_by_Addr((uint32_t *)aligned_start,
                                 (int32_t)(aligned_end - aligned_start));
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_CACHE_INVALIDATE,
                DWT->CYCCNT - prof_start);
}

static void adc_invalidate_span(volatile const uint16_t *ring,
                                 uint32_t from, uint32_t to)
{
    if (from == to) {
        return;
    }
    if (to > from) {
        adc_invalidate_aligned((uintptr_t)(ring + from), 2u * (to - from));
    } else {                                /* wrapped: [from,RING) + [0,to) */
        adc_invalidate_aligned((uintptr_t)(ring + from), 2u * (ENF_ADC_RING - from));
        if (to != 0u) {
            adc_invalidate_aligned((uintptr_t)ring, 2u * to);
        }
    }
}

/* arm one engine (index 0/1/2 = CH1/CH2/CH3) at the shared ARR. All the
 * HAL shapes are the ones the single-engine P1 build proved; only the
 * instance rows differ. Returns 0 ok, -1 refused (the caller disarms
 * what it already armed — a partial front end never runs). */
/* R264: the requested bits -> the H7's native ADC_RESOLUTION_* constant.
 * The SET layer already confines asks to 8/10/12/14/16 (the echo law);
 * anything else reaching this far still arms NOTHING (honest -1). NOTE:
 * ADC_RESOLUTION_16B is 0x0 — the VALIDITY test is port_resolution_ok,
 * never the constant's value. */
static int port_resolution_ok(uint8_t bits)
{
    return bits == 8u || bits == 10u || bits == 12u
        || bits == 14u || bits == 16u;
}

static uint32_t port_adc_resolution(uint8_t bits)
{
    switch (bits) {
    case 8u:  return ADC_RESOLUTION_8B;
    case 10u: return ADC_RESOLUTION_10B;
    case 12u: return ADC_RESOLUTION_12B;
    case 14u: return ADC_RESOLUTION_14B;
    default:  return ADC_RESOLUTION_16B;   /* 16 (the only other ok value) */
    }
}

/* STM32H743 Cube HAL keeps the public 8-bit constant at RES=100 for
 * compatibility with Rev.Y, but HAL_ADC_Init writes RES=111 for silicon
 * revisions above Y. Compare the register with the field HAL actually
 * writes, not the nominal API constant. All other resolutions retain the
 * exact comparison, and an unexpected field still refuses the arm. */
static uint32_t port_adc_expected_res_field(uint8_t bits)
{
    uint32_t field = port_adc_resolution(bits);
#if defined(ADC_VER_V5_X)
    if (bits == 8u && HAL_GetREVID() > REV_ID_Y) {
        field |= ADC_CFGR_RES_1 | ADC_CFGR_RES_0;
    }
#endif
    return field & ADC_CFGR_RES;
}

/* R278: the requested tenths-of-a-cycle -> the H7's SMPR constant. The
 * SET layer already confines asks to the eight rungs; anything else
 * reaching this far still arms NOTHING (the honest -1 law). */
static int port_sample_time_ok(uint16_t x10)
{
    return x10 == 15u || x10 == 25u || x10 == 85u || x10 == 165u
        || x10 == 325u || x10 == 645u || x10 == 3875u || x10 == 8105u;
}

static uint32_t port_adc_sample_time(uint16_t x10)
{
    switch (x10) {
    case 15u:   return ADC_SAMPLETIME_1CYCLE_5;
    case 25u:   return ADC_SAMPLETIME_2CYCLES_5;
    case 165u:  return ADC_SAMPLETIME_16CYCLES_5;
    case 325u:  return ADC_SAMPLETIME_32CYCLES_5;
    case 645u:  return ADC_SAMPLETIME_64CYCLES_5;
    case 3875u: return ADC_SAMPLETIME_387CYCLES_5;
    case 8105u: return ADC_SAMPLETIME_810CYCLES_5;
    default:    return ADC_SAMPLETIME_8CYCLES_5;   /* 85 (the only other ok) */
    }
}

/* The controller reads this only after a failed engine_start. Reset it
 * before every attempt, so a previous failure can never label a new one. */
static ENF_AdcStartFault adc_start_fault;
static uint8_t adc_start_fault_valid;

static int adc_start_fail(uint8_t stage, int engine, uint8_t resolution,
                          uint8_t hal_status, uint32_t actual, uint32_t expected)
{
    adc_start_fault.stage = stage;
    adc_start_fault.engine = engine < 0 ? 0u : (uint8_t)(engine + 1);
    adc_start_fault.resolution = resolution;
    adc_start_fault.hal_status = hal_status;
    adc_start_fault.revision = HAL_GetREVID();
    adc_start_fault.actual_res = actual;
    adc_start_fault.expected_res = expected;
    adc_start_fault_valid = 1u;
    return -1;
}

static int engine_arm(int i, uint32_t arr, uint8_t resolution,
                      uint16_t sample_time_x10)
{
    HAL_StatusTypeDef hal;
    GPIO_InitTypeDef gpio;
    ADC_ChannelConfTypeDef ch;
    TIM_MasterConfigTypeDef mc;
    enf_engine_t *e = &enf_eng[i];

    /* Zero the handles up front: the caller may disarm the FAILING engine
     * too (see engine_start), and the handles it inspects must never
     * describe a previous session. */
    memset(&e->hdma, 0, sizeof(e->hdma));
    memset(&e->hadc, 0, sizeof(e->hadc));
    memset(&e->htim, 0, sizeof(e->htim));

    if (!port_resolution_ok(resolution)) {
        return adc_start_fail(ENF_ADC_START_RESOLUTION, i, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }
    if (!port_sample_time_ok(sample_time_x10)) {
        return adc_start_fail(ENF_ADC_START_SAMPLE_TIME, i, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }

    /* the bus clock FIRST (the -p1b board lesson: a register read on an
     * UN_CLOCKED peripheral is undefined). ADC1/2 on AHB1, ADC3 on AHB4;
     * the GPIO port owns its own clock too (never rely on Cube's init). */
    *enf_hw[i].clk_reg |= enf_hw[i].clk_bit;
    (void)*enf_hw[i].clk_reg;               /* the enable-delay read-back */
    if (enf_hw[i].gpio == GPIOA) {
        __HAL_RCC_GPIOA_CLK_ENABLE();
    } else if (enf_hw[i].gpio == GPIOF) {
        __HAL_RCC_GPIOF_CLK_ENABLE();
    }
    __HAL_RCC_DMA1_CLK_ENABLE();
    if (adc_shared_tim6 == 0u) {
        enf_tim_clk_enable(enf_hw[i].tim);
    }

    /* the analog pin (PA3 / PA6 / PF7) */
    gpio.Pin = enf_hw[i].pin;
    gpio.Mode = GPIO_MODE_ANALOG;
    gpio.Pull = GPIO_NOPULL;
    HAL_GPIO_Init(enf_hw[i].gpio, &gpio);

    /* the DMA: one stream per engine, circular PERIPH->MEMORY halfwords */
    memset(&e->hdma, 0, sizeof(e->hdma));
    e->hdma.Instance = enf_hw[i].stream;
    e->hdma.Init.Request = enf_hw[i].dma_req;
    e->hdma.Init.Direction = DMA_PERIPH_TO_MEMORY;
    e->hdma.Init.PeriphInc = DMA_PINC_DISABLE;
    e->hdma.Init.MemInc = DMA_MINC_ENABLE;
    e->hdma.Init.PeriphDataAlignment = DMA_PDATAALIGN_HALFWORD;
    e->hdma.Init.MemDataAlignment = DMA_MDATAALIGN_HALFWORD;
    e->hdma.Init.Mode = DMA_CIRCULAR;
    e->hdma.Init.Priority = DMA_PRIORITY_VERY_HIGH; // CubeMX: VERY_HIGH + FIFO DISABLE — شما تست کردید 1/4 تاثیر نداشت، DISABLE شد
    e->hdma.Init.FIFOMode = DMA_FIFOMODE_DISABLE;
    hal = HAL_DMA_Init(&e->hdma);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_DMA_INIT, i, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }

    /* the ADC: one channel, ITS timer's TRGO pacing, DMA circular,
     * overrun-tolerant (a stalled reader must not wedge the converter).
     * The kernel divider picks the helper's 36 MHz async source
     * (ADC_CLOCK_ASYNC_DIV1 — the source mux itself is Cube's, already in
     * his clock tree). R264: the RESOLUTION is the caller's (the SET
     * payload's TagResolution, the H7's native 8/10/12/14/16) — the code
     * lands right-aligned in the DMA halfword and the sample hook shifts
     * it into the 16-bit container, so lower resolutions are REAL
     * quantization, not a label. */
    memset(&e->hadc, 0, sizeof(e->hadc));
    e->hadc.Instance = enf_hw[i].adc;
    e->hadc.Init.ClockPrescaler = ADC_CLOCK_ASYNC_DIV1;
    e->hadc.Init.Resolution = port_adc_resolution(resolution);
    e->hadc.Init.ScanConvMode = ADC_SCAN_DISABLE;
    e->hadc.Init.EOCSelection = ADC_EOC_SINGLE_CONV;
    e->hadc.Init.LowPowerAutoWait = DISABLE;
    e->hadc.Init.ContinuousConvMode = DISABLE;
    e->hadc.Init.NbrOfConversion = 1;
    e->hadc.Init.DiscontinuousConvMode = DISABLE;
    e->hadc.Init.ExternalTrigConv = (adc_shared_tim6 != 0u)
                                  ? ADC_EXTERNALTRIG_T6_TRGO
                                  : enf_hw[i].ext_trig;
    e->hadc.Init.ExternalTrigConvEdge = ADC_EXTERNALTRIGCONVEDGE_RISING;
    e->hadc.Init.ConversionDataManagement = ADC_CONVERSIONDATA_DMA_CIRCULAR;
    e->hadc.Init.Overrun = ADC_OVR_DATA_OVERWRITTEN;
    e->hadc.Init.LeftBitShift = ADC_LEFTBITSHIFT_NONE;
    e->hadc.Init.OversamplingMode = DISABLE;
    hal = HAL_ADC_Init(&e->hadc);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_ADC_INIT, i, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }
    /* Read back CFGR RES after HAL_ADC_Init and refuse an unexpected field.
     * The expected physical field accounts for the project's H743 HAL
     * revision-specific 8-bit translation (100 on Rev.Y, 111 above Y).
     * A matching register is not proof of physical sample fidelity. */
    {
        uint32_t actual = e->hadc.Instance->CFGR & ADC_CFGR_RES;
        uint32_t expected = port_adc_expected_res_field(resolution);
        if (actual != expected) {
            return adc_start_fail(ENF_ADC_START_RES_READBACK, i, resolution,
                                  (uint8_t)HAL_OK, actual, expected);
        }
    }
    __HAL_LINKDMA(&e->hadc, DMA_Handle, e->hdma);

    ch.Channel = enf_hw[i].channel;         /* PA3 = INP15 (a SLOW channel
                                               * — the 8.5-cycle sampling is
                                               * the deliberate choice over
                                               * the 2.5-cycle minimum:
                                               * settling headroom); PA6/PF7
                                               * = INP3 on ADC2/ADC3 (both
                                               * FAST pads) */
    ch.Rank = ADC_REGULAR_RANK_1;
    /* R278 (his order — the P1 hardcode becomes the caller's choice):
     * the H7 ladder's own rung, one per AN2834 Table 2. The PA3 note
     * stands: a SLOW channel pad wants settling headroom, and 8.5 cycles
     * was the deliberate minimum-side choice; the long rungs trade max
     * rate for source-impedance settling (his DAC-noise suspicion gets
     * its knob at last). The DAC output buffer is NOT touched by this
     * control — sampling time only, his standing order. */
    ch.SamplingTime = port_adc_sample_time(sample_time_x10);
    ch.SingleDiff = ADC_SINGLE_ENDED;
    ch.OffsetNumber = ADC_OFFSET_NONE;
    ch.Offset = 0;
    hal = HAL_ADC_ConfigChannel(&e->hadc, &ch);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_CHANNEL, i, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }
    /* the 3-argument calibration (their HAL generation added
     * CalibrationMode: offset-only — the documented after-power-up duty;
     * the slower offset+linearity mode and the factory FactorLoad stay
     * P2 accuracy work). ADC_CALIB_OFFSET verified against the real
     * adc_ex.h. One calibration per ADC, per the H7 rules. */
    hal = HAL_ADCEx_Calibration_Start(&e->hadc, ADC_CALIB_OFFSET,
                                      ADC_SINGLE_ENDED);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_CALIBRATION, i, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }

    /* the pacing timer: one TRGO per sample period (240 MHz/rate law,
     * the ARR computed once by the caller — the 16-bit floor is checked
     * there before anything moves). R185: in Shared TIM6_TRGO mode, TIM6
     * is configured and started once AFTER all active ADCs arm DMA so
     * sample[0] across active channels is captured on the exact same edge. */
    if (adc_shared_tim6 == 0u) {
        memset(&e->htim, 0, sizeof(e->htim));
        e->htim.Instance = enf_hw[i].tim;
        e->htim.Init.Prescaler = 0;
        e->htim.Init.CounterMode = TIM_COUNTERMODE_UP;
        e->htim.Init.Period = arr;
        e->htim.Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
        e->htim.Init.RepetitionCounter = 0;
        e->htim.Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
        hal = HAL_TIM_Base_Init(&e->htim);
        if (hal != HAL_OK) {
            return adc_start_fail(ENF_ADC_START_TIMER_INIT, i, resolution, (uint8_t)hal,
                                  UINT32_MAX, UINT32_MAX);
        }
        mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
        mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
        hal = HAL_TIMEx_MasterConfigSynchronization(&e->htim, &mc);
        if (hal != HAL_OK) {
            return adc_start_fail(ENF_ADC_START_TIMER_CONFIG, i, resolution, (uint8_t)hal,
                                  UINT32_MAX, UINT32_MAX);
        }
    } else {
        memset(&e->htim, 0, sizeof(e->htim));
    }

    e->w = 0;
    e->prev_pos = 0;
    e->prev_ndtr = (uint32_t)ENF_ADC_RING;   /* true the moment DMA is armed */
    e->stage_valid_from = 0u;
    hal = HAL_ADC_Start_DMA(&e->hadc, (uint32_t *)(uintptr_t)enf_hw[i].ring,
                            ENF_ADC_RING);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_ADC_DMA, i, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }
    if (adc_shared_tim6 == 0u) {
        /* Calibration/arming precede the first pacing edge. Counting that
         * time as ADC uptime can fabricate one or more DMA-ring laps. */
        e->last_us = port_now_us(NULL);
        hal = HAL_TIM_Base_Start(&e->htim);
        if (hal != HAL_OK) {
            (void)HAL_ADC_Stop_DMA(&e->hadc);
            return adc_start_fail(ENF_ADC_START_TIMER_START, i, resolution, (uint8_t)hal,
                                  UINT32_MAX, UINT32_MAX);
        }
    }
    e->running = 1;
    return 0;
}

static void engine_disarm(int i)
{
    enf_engine_t *e = &enf_eng[i];
    e->running = 0;                         /* status freezes here */
    if (adc_shared_tim6 == 0u && e->htim.Instance != NULL) {
        (void)HAL_TIM_Base_Stop(&e->htim);  /* stop the pacing first */
    }
    if (e->hadc.Instance != NULL) {
        (void)HAL_ADC_Stop_DMA(&e->hadc);
    }
}

/* ---- R284: THE STAGING RING OWNS THE BANK ----------------------------
 * His order: «بافر SDRAM 32 مگابایت، صرفا 55% ازش استفاده شده … از بقیه‌اش هم
 * استفاده کن برای اینکه جلوی هدر رفتن داده‌ها رو بگیری». The bank was 55% used:
 * 6 MiB ADC stage + 11.62 MiB replay. The replay ring had served ZERO requests
 * in 800 s of bench (replayReq=0 in every one of 758 TELEM lines across four
 * runs, with worst host queue depth 1.7% of its capacity). It is NOT deleted,
 * though: over UDP it is the only thing that can answer the host's "resend
 * dseq N", so it stays at 4096 slots (5.81 MiB, 58x the worst backlog ever
 * observed) and the stage takes what is left:
 *
 *     4,194,304 samples per channel         instead of 1,048,576
 *     8,388,608 B per channel = 24 MiB       instead of 6 MiB
 *
 * WHAT THAT BUYS, in samples the law can skip instead of stopping on:
 *   old: 3/4 x 1,048,576        = 786,432  -> 0.31 s of runway at 2.50 MS/s
 *   new: 3/4 x 4,194,304        = 3,145,728 -> 1.26 s at 2.50 MS/s
 *                                          -> 1.05 s at 3.00 MS/s
 * i.e. 4x, and it is the SAME law with a bigger ring: the trip point, the
 * skip decision and the accounting are untouched.
 *
 * WHY 2 B PER SAMPLE EVEN ON THE 8-BIT PATH: the ADC's native code IS 16-bit
 * and `ENF_DeviceSample` publishes the left-aligned i16 at every resolution,
 * so narrowing the store would have to shift on every read — that is a change
 * to the DATA PATH, not to a buffer, and it belongs to its own bench, not to
 * the round that is trying to stop the Run from ending itself. The honest
 * 4x is free; the extra 2x from an 8-bit store is a separate, measurable step.
 *
 * The +1 MiB the linker template is short (the repo template still says
 * ORIGIN 0xC0100000, see docs/HW_TEMPLATE_REVIEW.md §6) is why this stops at
 * 24 MiB rather than 28: 24 + 5.81 = 29.81 MiB of 32, i.e. 93% of the bank,
 * and still inside a 31 MiB window with 1.19 MiB to spare. The asserts below
 * are against the REAL OBJECTS, so a future tenant cannot silently push this
 * past the bank.
 *
 * Keep the DMA front-end's 16,384-sample RAM_D2 ring and its cache-coherent
 * copy path unchanged. The stage is a section tenant: the linker must place
 * .sdram inside the board's actual 32 MiB FMC region (see enf_sdram.ld).
 */
#define ENF_ADC_STAGE_RING  4194304u
#define ENF_ADC_STAGE_MASK  (ENF_ADC_STAGE_RING - 1u)
#define ENF_ADC_STAGE_BYTES (3u * ENF_ADC_STAGE_RING * 2u)
/* The ring is BYTES, not uint16_t[]. Every writer and reader addresses it
 * through ENF_ADC_STAGE_MASK on a sample index, so declaring it as bytes makes
 * the size a knob that a link-time assert can check against the bank; a typed
 * array would have to be re-declared (and its memset/copy sites re-typed) to
 * move it. Nothing here takes the address of an element. */
static uint8_t  adc_stage_raw[3][ENF_ADC_STAGE_BYTES / 3u] ENF_SECTION_SDRAM;
ENF_STATIC_ASSERT(sizeof(adc_stage_raw) == ENF_ADC_STAGE_BYTES,
                  adc_stage_is_24mib_in_sdram);

static inline uint16_t *adc_stage_slot(int ch)
{
    return (uint16_t *)(void *)adc_stage_raw[ch];
}

/* Aliases so every existing call site keeps its meaning exactly: the staged
 * ring for one channel is still `uint16_t *` at the same addresses.
 *
 * `adc_stage` used to be the OBJECT; it is now the accessor. The two places
 * that need the object rather than a channel pointer say so explicitly:
 * `sizeof` is spelled ENF_ADC_STAGE_BYTES, and the boot placement probe takes
 * `&adc_stage_raw[0][0]` (same address, no cast). */
#define adc_stage(ch)  adc_stage_slot(ch)
#define adc_stage_ptr  ((uint16_t *)(void *)&adc_stage_raw[0][0])
static uint8_t  adc_stage_on;
static uint8_t  adc_stage_force;
static uint8_t  adc_stage_diag_flags;
static uint32_t adc_stage_diag_address;

static uint32_t port_engine_retention_samples(void *ctx)
{
    (void)ctx;
    return adc_stage_on != 0u ? ENF_ADC_STAGE_RING : ENF_ADC_RING;
}

void ENF_STM32_SetAdcStageForce(uint8_t force)
{
    adc_stage_force = (force != 0u) ? 1u : 0u;
}

static void adc_stage_copy_span(int ch, uint32_t w_from, uint32_t count)
{
    uint32_t prof_start = DWT->CYCCNT;
    volatile uint16_t *src = enf_hw[ch].ring;
    uint16_t *dst = adc_stage(ch);
    if (count > ENF_ADC_RING) {
        w_from += (count - ENF_ADC_RING);
        count = ENF_ADC_RING;
    }
    __DMB();
    while (count != 0u) {
        uint32_t si = w_from & (ENF_ADC_RING - 1u);
        uint32_t di = w_from & ENF_ADC_STAGE_MASK;
        uint32_t s_rem = ENF_ADC_RING - si;
        uint32_t d_rem = ENF_ADC_STAGE_RING - di;
        uint32_t chunk = count;
        if (s_rem < chunk) chunk = s_rem;
        if (d_rem < chunk) chunk = d_rem;
        enf_memcpy_fast(dst + di, (const void *)(uintptr_t)(src + si),
                        (size_t)chunk * sizeof(uint16_t));
        w_from += chunk;
        count -= chunk;
    }
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_STAGE_COPY,
                DWT->CYCCNT - prof_start);
}


#if defined(ENF_ADC_STAGE_USE_MDMA)
/* Optional asynchronous D2-SRAM -> FMC-SDRAM staging offload.
 * The owner has reserved MDMA Channel0. ENF never assigns default handles:
 * the integrator must explicitly supply THREE exclusively owned handles,
 * verify their Cube init/IRQ, and leave Channel0 owned by the existing path.
 * Alias and reserved-channel bindings are rejected before changing callbacks.
 *
 * Stage and DMA rings are powers of two and both contain multiples of the
 * 32-byte cache line. The DMA bulk is aligned to 16 halfwords (one cache line)
 * at both ends; CPU copies only the short head/tail. This prevents the MDMA
 * destination invalidation from discarding dirty CPU head/tail samples. */
#if !defined(ENF_ADC_MDMA_HANDLE_CH1) || !defined(ENF_ADC_MDMA_HANDLE_CH2) || !defined(ENF_ADC_MDMA_HANDLE_CH3)
#error "ADC stage MDMA requires three explicit, exclusively owned handles; Channel0 is reserved"
#endif
/* The measured D2->SDRAM rate the margin gate prices its copies with. This
 * is a CONSERVATIVE figure for the H7 MDMA on an SDRAM_1 bank (the part can
 * burst faster); a slower real link only makes the gate demand more margin,
 * which is the safe direction. It is a NAME, not a tuning knob: changing it
 * changes how much runoff a deferred copy needs, and every deferral is
 * re-verified at reap time by the completed-transfer guard below. */
#define ENF_ADC_STAGE_COPY_MBPS 600u
#define ENF_ADC_STAGE_MDMA_MIN_SAMPLES 256u
#define ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES 16u
#define ENF_ADC_STAGE_MDMA_MAX_SEGMENTS 2u

extern MDMA_HandleTypeDef ENF_ADC_MDMA_HANDLE_CH1;
extern MDMA_HandleTypeDef ENF_ADC_MDMA_HANDLE_CH2;
extern MDMA_HandleTypeDef ENF_ADC_MDMA_HANDLE_CH3;

typedef struct {
    volatile uint8_t busy;
    volatile uint8_t done;
    volatile uint8_t failed;
    uint8_t segment_count;
    uint8_t next_segment;
    uint8_t update_stage_valid_from;
    uint8_t pending_reported; /* poll-thread only; reset with each new job */
    uint32_t src[ENF_ADC_STAGE_MDMA_MAX_SEGMENTS];
    uint32_t dst[ENF_ADC_STAGE_MDMA_MAX_SEGMENTS];
    uint32_t bytes[ENF_ADC_STAGE_MDMA_MAX_SEGMENTS];
    uint32_t tail_w;
    uint32_t tail_count;
    uint32_t start_cycles;
    uint32_t source_start_cycles;
    uint32_t end_cycles;
    uint32_t end_pos;
    uint32_t tc_snapshot;
    uint64_t end_w;
    uint64_t valid_from;
    uint64_t snapshot_us;
    uint64_t source_margin_cycles;
} ENF_AdcStageMdmaJob;

static MDMA_HandleTypeDef *const adc_stage_mdma_handles[3] = {
    &ENF_ADC_MDMA_HANDLE_CH1,
    &ENF_ADC_MDMA_HANDLE_CH2,
    &ENF_ADC_MDMA_HANDLE_CH3
};
static ENF_AdcStageMdmaJob adc_stage_mdma_jobs[3];
static uint8_t adc_stage_mdma_ready;
/* A conservative source-validity guard can disable MDMA for a whole Run.
 * Only that case can be revalidated at a subsequent clean START. HAL errors,
 * start failures and STOP aborts remain latched until full initialization. */
static uint8_t adc_stage_mdma_guard_rearm;

static void adc_stage_mdma_complete(MDMA_HandleTypeDef *hmdma);
static void adc_stage_mdma_error(MDMA_HandleTypeDef *hmdma);

static int adc_stage_mdma_index(MDMA_HandleTypeDef *hmdma)
{
    int i;
    for (i = 0; i < 3; i++) {
        if (adc_stage_mdma_handles[i] == hmdma) return i;
    }
    return -1;
}

static uint32_t adc_stage_mdma_burst_bytes(uint32_t burst, uint8_t destination)
{
    if (destination != 0u) {
        switch (burst) {
        case MDMA_DEST_BURST_4BEATS:  return 8u;
        case MDMA_DEST_BURST_8BEATS:  return 16u;
        case MDMA_DEST_BURST_16BEATS: return 32u;
        case MDMA_DEST_BURST_32BEATS: return 64u;
        case MDMA_DEST_BURST_64BEATS: return 128u;
        default: return 0u;
        }
    }
    switch (burst) {
    case MDMA_SOURCE_BURST_4BEATS:  return 8u;
    case MDMA_SOURCE_BURST_8BEATS:  return 16u;
    case MDMA_SOURCE_BURST_16BEATS: return 32u;
    case MDMA_SOURCE_BURST_32BEATS: return 64u;
    case MDMA_SOURCE_BURST_64BEATS: return 128u;
    default: return 0u;
    }
}

/* Diagnostic bitmask; zero has the same acceptance criteria as before.
 * Keep it side-effect free: these checks never modify Cube-generated config. */
static uint32_t adc_stage_mdma_config_errors(const MDMA_HandleTypeDef *h)
{
    uint32_t src_burst, dst_burst, errors = 0u;
    if (h == NULL || h->Instance == NULL) return 1u;
    /* Never inspect or attach to the owner's reserved peripheral channel. */
    if (h->Instance == MDMA_Channel0) return 16384u;
    if (h->State != HAL_MDMA_STATE_READY) errors |= 2u;
    if (h->Init.Request != MDMA_REQUEST_SW) errors |= 4u;
    if (h->Init.TransferTriggerMode != MDMA_BLOCK_TRANSFER) errors |= 8u;
    if (h->Init.Priority != MDMA_PRIORITY_HIGH && h->Init.Priority != MDMA_PRIORITY_VERY_HIGH) errors |= 16u;
    if (h->Init.Endianness != MDMA_LITTLE_ENDIANNESS_PRESERVE) errors |= 32u;
    if (h->Init.SourceInc != MDMA_SRC_INC_HALFWORD) errors |= 64u;
    if (h->Init.DestinationInc != MDMA_DEST_INC_HALFWORD) errors |= 128u;
    if (h->Init.SourceDataSize != MDMA_SRC_DATASIZE_HALFWORD) errors |= 256u;
    if (h->Init.DestDataSize != MDMA_DEST_DATASIZE_HALFWORD) errors |= 512u;
    if (h->Init.DataAlignment != MDMA_DATAALIGN_RIGHT) errors |= 1024u;
    src_burst = adc_stage_mdma_burst_bytes(h->Init.SourceBurst, 0u);
    dst_burst = adc_stage_mdma_burst_bytes(h->Init.DestBurst, 1u);
    if (src_burst < 8u) errors |= 2048u;
    if (dst_burst < 8u) errors |= 4096u;
    if (h->Init.BufferTransferLength > 128u || src_burst == 0u || dst_burst == 0u
        || h->Init.BufferTransferLength < src_burst || h->Init.BufferTransferLength < dst_burst
        || (h->Init.BufferTransferLength % src_burst) != 0u
        || (h->Init.BufferTransferLength % dst_burst) != 0u) errors |= 8192u;
    return errors;
}

static int adc_stage_mdma_config_valid(const MDMA_HandleTypeDef *h)
{
    return adc_stage_mdma_config_errors(h) == 0u;
}

static uint32_t adc_stage_mdma_binding_errors(int i)
{
    int j;
    MDMA_HandleTypeDef *h = adc_stage_mdma_handles[i];
    uint32_t errors = adc_stage_mdma_config_errors(h);
    if (errors != 0u) return errors;
    for (j = 0; j < 3; j++) {
        MDMA_HandleTypeDef *other = adc_stage_mdma_handles[j];
        if (j != i && other != NULL && (other == h || other->Instance == h->Instance))
            errors |= 32768u;
    }
    return errors;
}

static void adc_stage_mdma_bind(void)
{
    int i;
    adc_stage_mdma_guard_rearm = 0u;
    adc_stage_mdma_ready = 0u;
    /* Validate ALL before touching ANY callback: an invalid or aliased third
     * handle must not steal callbacks from valid first/second handles. */
    for (i = 0; i < 3; i++) {
        if (!adc_stage_mdma_config_valid(adc_stage_mdma_handles[i]) ||
            (adc_stage_mdma_binding_errors(i) & 32768u) != 0u) return;
    }
    for (i = 0; i < 3; i++) {
        MDMA_HandleTypeDef *h = adc_stage_mdma_handles[i];
        h->XferCpltCallback = adc_stage_mdma_complete;
        h->XferErrorCallback = adc_stage_mdma_error;
        memset(&adc_stage_mdma_jobs[i], 0, sizeof(adc_stage_mdma_jobs[i]));
    }
    __DMB();
    adc_stage_mdma_ready = 1u;
}

/* The MDMA writes external SDRAM without participating in the CPU D-cache.
 * Before launch, clean+invalidate only its cache-line-aligned destination;
 * after completion, invalidate those lines so the CPU sees the MDMA result.
 * Prefix/tail CPU-written lines are deliberately outside these ranges. */
static void adc_stage_mdma_cache_range(uint32_t address, uint32_t bytes,
                                       uint8_t after_dma)
{
    uint32_t prof_start = DWT->CYCCNT;
    if (bytes == 0u) return;
    if (after_dma != 0u) {
        SCB_InvalidateDCache_by_Addr((uint32_t *)(uintptr_t)address,
                                     (int32_t)bytes);
    } else {
        SCB_CleanInvalidateDCache_by_Addr((uint32_t *)(uintptr_t)address,
                                          (int32_t)bytes);
    }
#if !defined(ENF_PROF_DISABLE)
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_STAGE_MDMA_CACHE,
                DWT->CYCCNT - prof_start);
#else
    (void)prof_start;
#endif
}

/* One MDMA job per ADC is outstanding at most. A source ring or stage-ring
 * boundary splits a <=16K-sample copy into at most two contiguous transfers. */
static int adc_stage_mdma_begin(int ch, uint64_t w_from, uint32_t count,
                                uint64_t new_w, uint32_t pos, uint64_t now,
                                uint32_t tc_now, uint32_t source_start_cycles,
                                uint64_t source_margin_cycles, uint64_t valid_from,
                                uint8_t update_stage_valid_from)
{
    ENF_AdcStageMdmaJob *job;
    MDMA_HandleTypeDef *h;
    uint32_t prefix, bulk, tail, cursor, remaining;
    uint8_t segments = 0u;
    int rc;
    if (ch < 0 || ch >= 3 || adc_stage_mdma_ready == 0u) return 0;
    h = adc_stage_mdma_handles[ch];
    if (h == NULL || h->Instance == NULL || h->Instance == MDMA_Channel0) {
        adc_stage_mdma_ready = 0u;
        adc_stage_mdma_guard_rearm = 0u;
        return 0;
    }
    job = &adc_stage_mdma_jobs[ch];
    if (job->busy != 0u || count < ENF_ADC_STAGE_MDMA_MIN_SAMPLES
        || count > (ENF_ADC_RING / 2u) || cyc_per_us == 0u) return 0;
    /* R282-round2 (bottleneck #7): THE MARGIN IS THE COPY'S COST, NOT THE POLL'S.
     *
     * This guard is the honesty gate -- a source span may only be read by
     * MDMA while the ADC cannot overwrite it mid-flight -- so it must never
     * be weakened, only PRICED CORRECTLY. The old test demanded a blanket
     * 1 ms of source margin (`cyc_per_us * 1000`). One millisecond at the
     * bench's 2.4 MS/s is ~2,400 samples of dead runoff at the tail of
     * every ring, i.e. every snapshot in the last ~1 ms of its ring was
     * refused and fell back to the CPU memcpy (that is the 7.6% of
     * ENF_POLL that ADC_STAGE_COPY measures). What the transfer actually
     * needs is time to read `bytes` out of D2 SRAM: at ~600 MB/s that is
     * ~b/300 ns, so the old gate over-demanded by roughly two orders of
     * magnitude and bought nothing -- the reap-time completion check
     * (half-the-margin plus any TC in flight, below) is what certifies a
     * clean job, and it is untouched.
     *
     * The gate kept below is the same physics with a 2x safety factor,
     * with a 64 us floor for MDMA setup/launch latency and a 500 us
     * ceiling so a slow rate still cannot defer a copy arbitrarily far.
     * It never ADMITS a job the old gate rejected without at least 2x the
     * measured copy time of margin: strictly more conservative than
     * "margin >= actual copy cost", strictly less conservative than a
     * fixed millisecond. On a failed/absent DWT clock (`cyc_per_us == 0`,
     * already returned above) nothing here can be priced, so the old
     * blanket millisecond is demanded instead of guessing.
     */
    {
        uint64_t copy_ns = ((uint64_t)count * 2ull * 1000ull)
                           / (uint64_t)ENF_ADC_STAGE_COPY_MBPS;
        uint64_t need_us = (copy_ns * 2ull + 999ull) / 1000ull;   /* x2 safety */
        uint64_t need_cycles;
        if (need_us < 64ull) need_us = 64ull;
        if (need_us > 500ull) need_us = 500ull;
        need_cycles = need_us * (uint64_t)cyc_per_us;
        if (source_margin_cycles < need_cycles) {
#if !defined(ENF_PROF_DISABLE)
            /* Visible, not silent: a refused MDMA costs a full CPU copy,
             * and the operator must be able to tell a tight ring from a
             * broken one. Reuses the existing MDMA guard site. */
            ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_GUARD_MARGIN, 0u);
#endif
            return 0;
        }
    }

    prefix = (ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES
              - ((uint32_t)w_from & (ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES - 1u)))
             & (ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES - 1u);
    if (prefix > count) prefix = count;
    bulk = (count - prefix) & ~(ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES - 1u);
    tail = count - prefix - bulk;
    if (bulk < ENF_ADC_STAGE_MDMA_MIN_SAMPLES) return 0;

    memset(job, 0, sizeof(*job));
    job->end_w = new_w;
    job->end_pos = pos;
    job->tc_snapshot = tc_now;
    job->source_start_cycles = source_start_cycles;
    job->snapshot_us = now;
    job->source_margin_cycles = source_margin_cycles;
    job->valid_from = valid_from;
    job->update_stage_valid_from = update_stage_valid_from;
    job->tail_w = (uint32_t)(w_from + prefix + bulk);
    job->tail_count = tail;

    cursor = (uint32_t)(w_from + prefix);
    remaining = bulk;
    while (remaining != 0u && segments < ENF_ADC_STAGE_MDMA_MAX_SEGMENTS) {
        uint32_t si = cursor & (ENF_ADC_RING - 1u);
        uint32_t di = cursor & ENF_ADC_STAGE_MASK;
        uint32_t s_rem = ENF_ADC_RING - si;
        uint32_t d_rem = ENF_ADC_STAGE_RING - di;
        uint32_t chunk = remaining;
        if (s_rem < chunk) chunk = s_rem;
        if (d_rem < chunk) chunk = d_rem;
        chunk &= ~(ENF_ADC_STAGE_MDMA_ALIGN_SAMPLES - 1u);
        if (chunk == 0u) break;
        job->src[segments] = (uint32_t)(uintptr_t)(enf_hw[ch].ring + si);
        job->dst[segments] = (uint32_t)(uintptr_t)(adc_stage(ch) + di);
        job->bytes[segments] = chunk * (uint32_t)sizeof(uint16_t);
        segments++;
        cursor += chunk;
        remaining -= chunk;
    }
    if (remaining != 0u || segments == 0u) {
        memset(job, 0, sizeof(*job));
        return 0;
    }
    job->segment_count = segments;
    job->next_segment = 1u;
    h = adc_stage_mdma_handles[ch];

    /* All destination DMA segments begin/end on 32-byte cache-line
     * boundaries; prefix and tail are outside them. */
    {
        uint8_t i;
        for (i = 0; i < segments; i++) {
            adc_stage_mdma_cache_range(job->dst[i], job->bytes[i], 0u);
        }
    }
    job->start_cycles = DWT->CYCCNT;
    job->busy = 1u;
    __DMB();
    rc = HAL_MDMA_Start_IT(h, job->src[0], job->dst[0],
                           job->bytes[0], 1u);
    if (rc != HAL_OK) {
#if !defined(ENF_PROF_DISABLE)
        ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_START_FAIL, 0u);
#endif
        job->busy = 0u;
        memset(job, 0, sizeof(*job));
        adc_stage_mdma_guard_rearm = 0u; /* a HAL failure needs full reinitialization */
        adc_stage_mdma_ready = 0u; /* fall back to the known CPU path */
        return 0;
    }

    /* CPU handles <=15 leading samples while MDMA transfers the aligned
     * middle. Its cache lines end exactly where the MDMA destination starts. */
    if (prefix != 0u) adc_stage_copy_span(ch, (uint32_t)w_from, prefix);
    return 1;
}

static void adc_stage_mdma_finish_callback(MDMA_HandleTypeDef *hmdma,
                                           uint8_t failed)
{
    int ch = adc_stage_mdma_index(hmdma);
    ENF_AdcStageMdmaJob *job;
    if (ch < 0) return;
    job = &adc_stage_mdma_jobs[ch];
    if (job->busy == 0u || job->done != 0u) return;
    if (failed != 0u || hmdma->Instance == NULL || hmdma->Instance == MDMA_Channel0) {
        job->failed = 1u;
    } else if (job->next_segment < job->segment_count) {
        uint8_t seg = job->next_segment++;
        __DMB();
        if (HAL_MDMA_Start_IT(hmdma, job->src[seg], job->dst[seg],
                              job->bytes[seg], 1u) == HAL_OK) {
            return;
        }
        job->failed = 1u;
    } else if (job->tail_count != 0u) {
        /* The tail is <=15 samples, starts on a 16-halfword boundary, and
         * lies in a cache line disjoint from the MDMA bulk. Copy directly
         * here rather than call the profiled CPU helper from the ISR. */
        uint32_t si = job->tail_w & (ENF_ADC_RING - 1u);
        uint32_t di = job->tail_w & ENF_ADC_STAGE_MASK;
        uint32_t k;
        volatile uint16_t *src = enf_hw[ch].ring + si;
        uint16_t *dst = adc_stage(ch) + di;
        for (k = 0u; k < job->tail_count; k++) dst[k] = src[k];
    }
    job->end_cycles = DWT->CYCCNT;
#if !defined(ENF_PROF_DISABLE)
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_STAGE_MDMA,
                job->end_cycles - job->start_cycles);
#endif
    __DMB();
    job->done = 1u;
}

static void adc_stage_mdma_complete(MDMA_HandleTypeDef *hmdma)
{
    adc_stage_mdma_finish_callback(hmdma, 0u);
}

static void adc_stage_mdma_error(MDMA_HandleTypeDef *hmdma)
{
    adc_stage_mdma_finish_callback(hmdma, 1u);
}

/* Reap only in the ENF_Poll thread, never from an MDMA ISR. Cursor publication
 * is delayed until the entire cache-coherent stage copy has completed. A job
 * is rejected if it consumes half the snapshot-time source-overwrite margin
 * or if any full DMA-ring TC occurs while the transfer is in flight. */
static void adc_stage_mdma_reap(int ch)
{
    ENF_AdcStageMdmaJob *job;
    enf_engine_t *e;
    uint8_t failed;
    uint8_t i;
    if (ch < 0 || ch >= 3) return;
    job = &adc_stage_mdma_jobs[ch];
    if (job->busy == 0u) return;
    if (job->done == 0u) {
#if !defined(ENF_PROF_DISABLE)
        /* Passive evidence only: never abort or modify a live DMA transfer.
         * A missing callback can hold this channel's cursor indefinitely. */
        ENF_ProfMdmaPending(&ENF_DeviceInstance.prof, &job->pending_reported,
                            ch, job->start_cycles, DWT->CYCCNT, cyc_per_us);
#endif
        return;
    }
    __DMB();
    e = &enf_eng[ch];
    failed = job->failed;
    if (failed != 0u) adc_stage_mdma_guard_rearm = 0u;
#if !defined(ENF_PROF_DISABLE)
    if (failed != 0u) {
        /* Includes callback error, failure chaining a segment or STOP abort. */
        ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_ERROR, 0u);
    }
#endif
    if (failed == 0u && e->rate_hz != 0u && cyc_per_us != 0u) {
        uint32_t source_elapsed = job->end_cycles - job->source_start_cycles;
        uint32_t tc_after = adc_tc_laps[ch];
        uint8_t late = ((uint64_t)source_elapsed * 2ull >= job->source_margin_cycles);
        uint8_t tc_changed = (tc_after != job->tc_snapshot);
        /* TC is sampled at reap, so this observation may include a TC after
         * completion; keep the conservative validity guard unchanged. */
#if !defined(ENF_PROF_DISABLE)
        if (late != 0u) ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_GUARD_MARGIN, 0u);
        if (tc_changed != 0u) ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_GUARD_TC, 0u);
#endif
        if (late != 0u || tc_changed != 0u) {
            /* Only a still-active MDMA path can earn a clean-run rebind.
             * A concurrent HAL error must never be overwritten by a later
             * guard observation from a different channel. */
            if (adc_stage_mdma_ready != 0u) adc_stage_mdma_guard_rearm = 1u;
            failed = 1u;
        }
    }
    for (i = 0; i < job->segment_count; i++) {
        adc_stage_mdma_cache_range(job->dst[i], job->bytes[i], 1u);
    }
    __DMB();
    if (failed == 0u) {
        if (job->update_stage_valid_from != 0u) {
            e->stage_valid_from = job->valid_from;
        }
        e->w = job->end_w;
        e->prev_pos = job->end_pos;
        e->last_us = job->snapshot_us;
        adc_tc_laps_prev[ch] = job->tc_snapshot;
        if (e->hdma.Instance != NULL) {
            e->prev_ndtr = __HAL_DMA_GET_COUNTER(&e->hdma);
        }
    } else {
        /* A late/error MDMA copy cannot certify ANY sample in this submitted
         * span. Advance the source snapshot, but mark all stage data before
         * that boundary unavailable so the host reports the loss instead of
         * reading partially overwritten SDRAM. The next poll resumes from the
         * next physical ADC cursor using the CPU fallback. */
        e->stage_valid_from = job->end_w;
        e->w = job->end_w;
        e->prev_pos = job->end_pos;
        e->last_us = job->snapshot_us;
        adc_tc_laps_prev[ch] = job->tc_snapshot;
        adc_stage_mdma_ready = 0u; /* next poll retries with CPU memcpy */
    }
    job->busy = 0u;
    job->done = 0u;
    __DMB();
}

static int adc_stage_mdma_abort_pending(void)
{
    int i;
    for (i = 0; i < 3; i++) {
        ENF_AdcStageMdmaJob *job = &adc_stage_mdma_jobs[i];
        MDMA_HandleTypeDef *h = adc_stage_mdma_handles[i];
        if (job->busy == 0u) continue;
        /* Even a FAILED abort makes hardware state uncertain. Do not allow a
         * different channel's prior guard trip to authorize a later rebind. */
        adc_stage_mdma_guard_rearm = 0u;
        if (h == NULL || h->Instance == NULL || h->Instance == MDMA_Channel0) return -1;
        if (h->State == HAL_MDMA_STATE_BUSY) {
            if (HAL_MDMA_Abort(h) != HAL_OK) return -1;
        } else if ((h->Instance->CCR & MDMA_CCR_EN) != 0u) {
            /* Do not stop the ADC source if MDMA still owns a live read. */
            return -1;
        }
        job->failed = 1u;
        job->end_cycles = DWT->CYCCNT;
        __DMB();
        job->done = 1u;
        __DMB();
        adc_stage_mdma_reap(i); /* invalidates partial SDRAM and accounts loss */
        if (job->busy != 0u) return -1;
    }
    return 0;
}

static int adc_stage_mdma_wait_all(uint32_t timeout_us)
{
    uint32_t start = DWT->CYCCNT;
    uint64_t budget = (uint64_t)cyc_per_us * (uint64_t)timeout_us;
    for (;;) {
        uint8_t pending = 0u;
        int i;
        for (i = 0; i < 3; i++) {
            adc_stage_mdma_reap(i);
            if (adc_stage_mdma_jobs[i].busy != 0u) pending = 1u;
        }
        if (pending == 0u) return 0;
        if ((uint64_t)(uint32_t)(DWT->CYCCNT - start) >= budget) {
            /* -1: all outstanding MDMA jobs were aborted safely.
             * -2: at least one MDMA channel may still read the ADC ring. */
            return (adc_stage_mdma_abort_pending() == 0) ? -1 : -2;
        }
    }
}

#endif /* ENF_ADC_STAGE_USE_MDMA */

/* ---- R284: THE FLOOR, NOT A FREEZE ------------------------------------
 * His order: the acquisition must not stop itself. This is the port's half of
 * that bargain: it names the LOWEST absolute grid position it can still hand
 * back, so the session can decimate only the span that is about to be
 * overwritten by the ring it is writing into, keep the paced clock, and stay
 * running.
 *
 * WHERE THE FLOOR COMES FROM — two sources, whichever is HIGHER:
 *
 *   w - CAP + 1   for every ACTIVE channel. `w` is that channel's absolute
 *                 write cursor, so the sample about to be overwritten is
 *                 w - CAP + 1. The maximum over channels is the first
 *                 position ALL of them can still read (the datagram carries
 *                 every active channel on one common grid, so the slowest one
 *                 decides — the same law the poll already uses).
 *
 *   stage_valid_from
 *                 for the staging ring. A span below it was recorded while a
 *                 DMA cursor was unresolved and is already known-lossy; a
 *                 skip that lands on it would be claiming samples that were
 *                 never valid to begin with.
 *
 * FROZEN means the ADC is not being written any more (a STOP is in flight):
 * the floor becomes the frozen cursor itself, which yields a span of zero and
 * therefore no skip. That is deliberate — a skip must never invent a gap in a
 * capture that already ended.
 *
 * CHANNELS ARE ACTIVE, NOT "RUNNING". During the stop path `running` is
 * already cleared while the ring is still authoritative; treating that as
 * "nothing to say" would silently disable the floor exactly when the last
 * drain matters. The channel mask decides, and the mask is what the hardware
 * was actually armed with.
 */
static uint64_t port_engine_grid_skip_floor(void *ctx, uint64_t read_pos,
                                            uint32_t *backlog)
{
    uint32_t cap = (adc_stage_on != 0u) ? ENF_ADC_STAGE_RING : ENF_ADC_RING;
    uint64_t floor_pos = 0u;
    uint64_t lowest_w = 0u;
    int have_w = 0;
    int ch;
    (void)ctx;
    if (backlog != NULL) *backlog = 0u;
    for (ch = 0; ch < 3; ch++) {
        if ((adc_ch_mask & (uint8_t)(1u << ch)) == 0u) continue;
        {
            uint64_t w = enf_eng[ch].w;
            if (have_w == 0 || w < lowest_w) {
                lowest_w = w;
                have_w = 1;
            }
        }
    }
    if (have_w == 0) return 0u;         /* no active channel: nothing to say */
    if (backlog != NULL) {
        uint64_t pending = (lowest_w > read_pos) ? (lowest_w - read_pos) : 0u;
        *backlog = pending > 0xFFFFFFFFull ? 0xFFFFFFFFu : (uint32_t)pending;
    }
    /* The oldest position EVERY active channel can still serve. */
    floor_pos = (lowest_w >= cap) ? (lowest_w - cap + 1u) : 0u;
    if (adc_stage_on != 0u && enf_eng[0].stage_valid_from > floor_pos) {
        uint64_t v = enf_eng[0].stage_valid_from;
        uint32_t i;
        for (i = 1u; i < 3u; i++) {
            if ((adc_ch_mask & (uint8_t)(1u << i)) == 0u) continue;
            if (enf_eng[i].stage_valid_from > v) v = enf_eng[i].stage_valid_from;
        }
        floor_pos = v;
    }
    return floor_pos;
}

/* ---- R284: MAKE THE HARDWARE AGREE -------------------------------------
 * The session has already advanced its cursor and counted the span, so this
 * hook cannot fail and must not block long: its job is to leave the port in a
 * state that AGREES with a decision already taken.
 *
 * Why so little is needed — the write discipline makes a skip safe by
 * construction. Staged bytes are always written at `w_from & MASK` and `w_from`
 * only grows with the DMA cursor, so a span strictly BELOW `w` can never be
 * written again until the staging ring has wrapped a whole revolution — at
 * which point those positions receive fresh samples that legitimately replace
 * them. Nothing stale can be handed back as live data, because the cursor that
 * would have read it has already moved past.
 *
 * The one asynchronous writer is MDMA: a job started before the decision is
 * still copying ring bytes for a span the session no longer claims. That is
 * harmless for the same reason (it writes the span that was skipped), but a
 * NEW job must not be started on top of it. `adc_stage_mdma_wait_all` is the
 * port's own bounded settle primitive — START uses it with a 10 ms guard — so
 * one causal, bounded wait here keeps the poll loop from becoming an MDMA
 * supervisor. A job that will not settle inside the guard is left to the
 * existing guard/fallback path exactly as START leaves it.
 */
static void port_engine_grid_skip_commit(void *ctx, uint64_t from, uint64_t to)
{
    (void)ctx;
#if defined(ENF_ADC_STAGE_USE_MDMA)
    if (adc_stage_on == 0u) return;      /* D2 ring path: no staged writer */
    (void)adc_stage_mdma_wait_all(1000u);
#endif
    (void)from;
    (void)to;
}

static int arm_shared_tim6(uint32_t arr, uint8_t resolution)
{
    TIM_MasterConfigTypeDef mc;
    HAL_StatusTypeDef hal;

    enf_tim_clk_enable(TIM6);
    memset(&adc_shared_htim6, 0, sizeof(adc_shared_htim6));
    adc_shared_htim6.Instance = TIM6;
    adc_shared_htim6.Init.Prescaler = 0;
    adc_shared_htim6.Init.CounterMode = TIM_COUNTERMODE_UP;
    adc_shared_htim6.Init.Period = arr;
    adc_shared_htim6.Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    adc_shared_htim6.Init.RepetitionCounter = 0;
    adc_shared_htim6.Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    hal = HAL_TIM_Base_Init(&adc_shared_htim6);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_TIMER_INIT, 0, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }
    mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
    mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
    hal = HAL_TIMEx_MasterConfigSynchronization(&adc_shared_htim6, &mc);
    if (hal != HAL_OK) {
        return adc_start_fail(ENF_ADC_START_TIMER_CONFIG, 0, resolution, (uint8_t)hal,
                              UINT32_MAX, UINT32_MAX);
    }
    return 0;
}

static int port_engine_start(void *ctx, uint32_t rate, uint8_t resolution,
                             uint16_t sample_time_x10)
{
    uint32_t arr, ceiling;
    uint8_t mask;
    int i;
    HAL_StatusTypeDef hal;

    (void)ctx;
    adc_start_fault_valid = 0u;
    mask = (uint8_t)(adc_ch_mask & 0x07u);
    if (mask == 0u) {
        return adc_start_fail(ENF_ADC_START_RATE, -1, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }
    /* P3-03 (2026-11-27, 3ch X-sync): multi-channel MUST be Shared TIM6.
     * Independent TIM3/TIM8/TIM6 re-introduces the inter-channel jitter that
     * caused the X-axis drift (same-freq same-phase → fake phase, fixed by
     * Stop/Run). Refuse early with a named fault so the host can show
     * "need Shared TIM6 for 2/3ch" instead of a silent skew. */
    if (mask != 0u && (mask & (uint8_t)(mask - 1u)) != 0u && adc_shared_tim6 == 0u) {
        ENF_DIAG("DBG adc: REFUSED mask 0x%02X with Independent timers — need Shared TIM6_TRGO for 2/3ch (R185, X-sync)\n",
                 (unsigned)mask);
        return adc_start_fail(ENF_ADC_START_SHARED_START, -1, resolution, 0xFFu,
                              (uint32_t)mask, (uint32_t)adc_shared_tim6);
    }
    /* the window is real silicon, not a wish: the 16-bit ARR floor and
     * the timer kernel ceiling; per-resolution silicon rate limit is
     * enforced below via port_rate_ceiling_hz() */
    if (rate < ENF_ADC_RATE_MIN || rate > ENF_TIM_CLK) {
        return adc_start_fail(ENF_ADC_START_RATE, -1, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }
    /* R264: the resolution window is silicon too — the H7's native set */
    if (!port_resolution_ok(resolution)) {
        return adc_start_fail(ENF_ADC_START_RESOLUTION, -1, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }
    /* R278: and so is the (rate, sampling, resolution) COUPLING — a pace
     * above kernel/(smp + N/2 + 0.5) would request a conversion while
     * the previous one still runs; the ring would still fill, but with
     * silently duplicated samples.
     *
     * R700 (his 2x bench): this is the guard that USED to lie, because
     * the kernel it divided by was the .ioc's nominal 36 MHz while Rev V
     * silicon delivers 18 MHz. Name every number on the way out: a
     * refusal the bench can read is worth more than a pace that runs at
     * half and reports double. */
    ceiling = port_rate_ceiling_hz(sample_time_x10, resolution);
    if (rate > ceiling) {
        ENF_DIAG("DBG adc: REFUSED rate %lu Hz > ceiling %lu Hz"
                 " (ker=%lu Hz smp=%u.%u c res=%u bit t_conv=%lu ns"
                 " rev=%04lX) -- the converter cannot finish in the pace's"
                 " period; a pace above this drops triggers and runs at a"
                 " FRACTION of what the host labels the samples\n",
                 (unsigned long)rate, (unsigned long)ceiling,
                 (unsigned long)port_adc_kernel_hz(),
                 (unsigned)(sample_time_x10 / 10u), (unsigned)(sample_time_x10 % 10u),
                 (unsigned)resolution,
                 (unsigned long)(((unsigned long)(sample_time_x10 + 5u * resolution + 5u)
                                  * 100000000ul) / (unsigned long)port_adc_kernel_hz()),
                 (unsigned long)HAL_GetREVID());
        return adc_start_fail(ENF_ADC_START_RATE_WINDOW, -1, resolution, 0xFFu,
                              UINT32_MAX, UINT32_MAX);
    }
    ENF_DIAG("DBG adc: START rate %lu Hz ker=%lu Hz smp=%u.%u c res=%u bit"
             " t_conv=%lu ns ceiling=%lu Hz rev=%04lX\n",
             (unsigned long)rate, (unsigned long)port_adc_kernel_hz(),
             (unsigned)(sample_time_x10 / 10u), (unsigned)(sample_time_x10 % 10u),
             (unsigned)resolution,
             (unsigned long)(((unsigned long)(sample_time_x10 + 5u * resolution + 5u)
                              * 100000000ul) / (unsigned long)port_adc_kernel_hz()),
             (unsigned long)ceiling, (unsigned long)HAL_GetREVID());

#if defined(ENF_ADC_STAGE_USE_MDMA)
    if (adc_stage_mdma_wait_all(10000u) != 0) return -1;
    /* A previous Run with a conservative source-validity rejection remains
     * incomplete. At a new START only, after all old jobs are idle, validate
     * every Cube handle again so that one guard trip does not force CPU copy
     * indefinitely across later Runs. Never rearm HAL errors/abort failures. */
    if (adc_stage_mdma_ready == 0u && adc_stage_mdma_guard_rearm != 0u) {
        adc_stage_mdma_bind();
#if !defined(ENF_PROF_DISABLE)
        if (adc_stage_mdma_ready != 0u)
            ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_GUARD_REARM, 0u);
#endif
    }
#endif
    /* CONFIG already rounded TIM/div to integer Hz. Flooring TIM/rate
     * again loses one whole divisor whenever that echo rounded upwards
     * (e.g. 240 MHz / 86 -> 2790698 Hz -> floor divisor 85). Recover the
     * nearest divisor, exactly as ENF_ResolveRate does for a request. */
    arr = (uint32_t)(((uint64_t)ENF_TIM_CLK * 2u + rate) / (2ull * rate)) - 1u;
    adc_stage_on = (ENF_IN_SDRAM(adc_stage_ptr) || adc_stage_force != 0u) ? 1u : 0u;
#if !defined(ENF_PROF_DISABLE)
    /* One observation per START, after profile reset and pending-job drain.
     * Values are diagnostic codes/masks, not elapsed cycle measurements. */
#if defined(ENF_ADC_STAGE_USE_MDMA)
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_MODE,
                adc_stage_on == 0u ? 3u : (adc_stage_mdma_ready != 0u ? 1u : 2u));
    for (i = 0; i < 3; i++) {
        ENF_ProfAdd(&ENF_DeviceInstance.prof, (uint8_t)(ENF_PROF_MDMA_CFG_CH1 + i),
                    adc_stage_mdma_binding_errors(i));
    }
#else
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_MDMA_MODE,
                adc_stage_on == 0u ? 3u : 0u);
#endif
#endif
    adc_laps_seen = 0u;
#if !defined(ENF_PROF_DISABLE)
    adc_profile_epoch_valid = 0u;
    adc_profile_epoch_us = 0u;
#endif
    adc_armed_mask = 0u;
    adc_shared_tim6_armed = 0u;
    adc_stopped_mask = 0u;
    /* All diagnostics are acquisition-scoped; clearing counters does not
     * clear or alter the physical DAC/ADC state. */
    for (i = 0; i < 2; i++) {
        dac_underruns[i] = 0u;
        dac_rearm_failures[i] = 0u;
    }
    /* Arm only channels requested in mask (disabled channels and CH3 stay
     * unclocked, uncalibrated, and off DMA). */
    for (i = 0; i < 3; i++) {
        adc_tc_laps[i] = 0u;
        adc_tc_laps_prev[i] = 0u;
        adc_ovr_latch_observations[i] = 0u;
        enf_eng[i].running = 0u;
        enf_eng[i].w = 0u;
        enf_eng[i].prev_pos = 0u;
        enf_eng[i].prev_ndtr = (uint32_t)ENF_ADC_RING;  /* a fresh DMA counter */
        enf_eng[i].stage_valid_from = 0u;
        enf_eng[i].rate_hz = 0u;
        enf_eng[i].last_us = 0u;
        if ((mask & (uint8_t)(1u << i)) == 0u) {
            continue;
        }
        /* R671 (B2): the lap unwrap needs the pace and a time origin. */
        /* Match the integer-Hz echo used by the wire clock. */
        enf_eng[i].rate_hz = (uint32_t)(((uint64_t)ENF_TIM_CLK * 2u + (arr + 1u))
                                      / (2ull * (arr + 1u)));
        if (engine_arm(i, arr, resolution, sample_time_x10) != 0) {
            /* A partial front end never runs — not the engines armed before
             * the failure, and not the FAILING one either: at the
             * ADC_DMA/TIMER_* stages its ADC and DMA are already armed,
             * and leaving them hot makes the next START double-arm the
             * same handles. Its handles were zeroed at engine_arm entry,
             * so disarming anything set so far here is safe. */
            {
                int j;
                for (j = i; j >= 0; j--) {
                    if (j == i || (adc_armed_mask & (uint8_t)(1u << j)) != 0u) {
                        engine_disarm(j);   /* a partial front end never runs */
                    }
                }
            }
            adc_armed_mask = 0u;
            return -1;
        }
        adc_armed_mask |= (uint8_t)(1u << i);
    }
    if (adc_shared_tim6 != 0u) {
        if (arm_shared_tim6(arr, resolution) != 0) {
            for (i = 2; i >= 0; i--) {
                if ((adc_armed_mask & (uint8_t)(1u << i)) != 0u) {
                    engine_disarm(i);
                }
            }
            adc_armed_mask = 0u;
            return -1;
        }
        /* All active channels share the same pacing epoch. The previous
         * epoch was sampled before each ADC's calibration, sometimes several
         * milliseconds before TIM6 even ran, so the first status poll could
         * mistake setup time for one or more missed DMA-ring laps. */
        {
            uint64_t start_us = port_now_us(NULL);
#if !defined(ENF_PROF_DISABLE)
            adc_profile_epoch_us = start_us;
            adc_profile_epoch_valid = 1u;
#endif
            for (i = 0; i < 3; i++)
                if ((adc_armed_mask & (uint8_t)(1u << i)) != 0u)
                    enf_eng[i].last_us = start_us;
        }
        hal = HAL_TIM_Base_Start(&adc_shared_htim6);
        if (hal != HAL_OK) {
#if !defined(ENF_PROF_DISABLE)
            adc_profile_epoch_valid = 0u;
#endif
            for (i = 2; i >= 0; i--) {
                if ((adc_armed_mask & (uint8_t)(1u << i)) != 0u) {
                    engine_disarm(i);
                }
            }
            adc_armed_mask = 0u;
            return adc_start_fail(ENF_ADC_START_SHARED_START, 0, resolution,
                                  (uint8_t)hal, UINT32_MAX, UINT32_MAX);
        }
        adc_shared_tim6_armed = 1u;
    }
    return 0;
}

static int port_engine_start_fault(void *ctx, ENF_AdcStartFault *out)
{
    (void)ctx;
    if (adc_start_fault_valid == 0u || out == NULL) return 0;
    *out = adc_start_fault;
    return 1;
}

static uint64_t port_engine_status64(void *ctx, uint64_t read_pos,
                                     uint64_t *lost);
static uint64_t port_engine_status64_bounded(void *ctx, uint64_t read_pos,
        uint64_t *lost, const uint64_t stop_us[3], uint8_t stopped_mask);

#if !defined(ENF_PROF_DISABLE)
/* Saturated signed distance, biased into u32 for the existing v1 profile
 * wire format. This is an observed software cursor, not proof of a
 * physically synchronized ADC conversion. */
static uint32_t adc_freeze_biased_offset(uint64_t cursor, uint64_t reference)
{
    if (cursor >= reference) {
        uint64_t d = cursor - reference;
        return d > 0x7fffffffull ? UINT32_MAX : 0x80000000u + (uint32_t)d;
    }
    {
        uint64_t d = reference - cursor;
        return d >= 0x80000000ull ? 0u : 0x80000000u - (uint32_t)d;
    }
}
#endif

/* Halt pacing, observe each DMA cursor while the engines are still marked
 * running (including cache invalidation/staging), then stop ADC/DMA. The
 * returned grid is a best-effort observed prefix: a conversion already in
 * flight may finish after the NDTR snapshot, and a whole unobserved DMA lap
 * is indistinguishable. This is NOT a physical lossless STOP guarantee. */
static int port_engine_freeze64(void *ctx, uint64_t read_pos,
                                uint64_t *observed_w, uint64_t *lost)
{
    int i, result = 0;
    int timer_ok[3] = { 1, 1, 1 };
    int shared_ok = 1;
    /* A timed-out MDMA wait can exit before the first snapshot. Failure
     * never publishes this value; initialize it for enabled-MDMA builds. */
    uint64_t frozen = 0u, observed_lost = 0u;
    if (adc_shared_tim6 != 0u) {
        if (adc_shared_tim6_armed != 0u &&
            HAL_TIM_Base_Stop(&adc_shared_htim6) != HAL_OK) {
            result = -1;
            shared_ok = 0;
        }
        if (shared_ok) {
            uint64_t stopped = port_now_us(ctx);
            adc_shared_tim6_armed = 0u;
            for (i = 0; i < 3; i++) if (enf_eng[i].running != 0u &&
                    (adc_stopped_mask & (uint8_t)(1u << i)) == 0u) {
                adc_stop_us[i] = stopped;
                adc_stopped_mask |= (uint8_t)(1u << i);
            }
        }
    } else {
        for (i = 0; i < 3; i++) {
            if (enf_eng[i].running != 0u) {
                if (HAL_TIM_Base_Stop(&enf_eng[i].htim) != HAL_OK) {
                    result = -1;
                    timer_ok[i] = 0;
                } else if ((adc_stopped_mask & (uint8_t)(1u << i)) == 0u) {
                    adc_stop_us[i] = port_now_us(ctx);
                    adc_stopped_mask |= (uint8_t)(1u << i);
                }
            }
        }
    }
#if defined(ENF_ADC_STAGE_USE_MDMA)
    /* STOP freezes pacing before it waits: any in-flight staging copy must
     * finish before the ADC DMA source ring is torn down. A status snapshot
     * may itself schedule the final asynchronous copy, so alternate
     * wait/reap and status until a complete pass publishes no new job. */
    {
        int attempt;
        uint8_t pending = 0u;
        for (attempt = 0; attempt < 8; attempt++) {
            int j;
            {
                int wait_rc = adc_stage_mdma_wait_all(10000u);
                if (wait_rc == -2) {
                    /* MDMA could not be proven idle. Keep the ADC DMA source
                     * running; stopping it under an active MDMA read is unsafe. */
                    return -1;
                }
                if (wait_rc != 0) {
                    result = -1; /* safely aborted, but the physical tail is lost */
                    break;
                }
            }
            frozen = port_engine_status64_bounded(ctx, read_pos, &observed_lost,
                                                  adc_stop_us, adc_stopped_mask);
            pending = 0u;
            for (j = 0; j < 3; j++) {
                if (adc_stage_mdma_jobs[j].busy != 0u) pending = 1u;
            }
            if (pending == 0u) break;
        }
        if (pending != 0u || attempt == 8) {
            int wait_rc = adc_stage_mdma_wait_all(10000u);
            if (wait_rc == -2) {
                /* The final snapshot may have launched one last job. If it
                 * cannot be proven idle, do not tear down the ADC DMA source. */
                return -1;
            }
            result = -1; /* bounded drain exhausted; safely idle or aborted */
        }
    }
#else
    frozen = port_engine_status64_bounded(ctx, read_pos, &observed_lost,
                                          adc_stop_us, adc_stopped_mask);
#endif
    for (i = 0; i < 3; i++) {
        if (enf_eng[i].running != 0u) {
            int adc_ok = HAL_ADC_Stop_DMA(&enf_eng[i].hadc) == HAL_OK;
            /* A failed stop cannot be remembered as stopped. Keep the
             * ownership bit so an explicit recovery STOP retries the HAL
             * operation; otherwise a second freeze can falsely prove idle
             * while the timer or ADC is still active. */
            if (adc_ok && shared_ok && timer_ok[i]) enf_eng[i].running = 0u;
            else result = -1;
        }
    }
    /* Attempt every stop even on an earlier error, but do not publish a
     * frozen cursor or claim that the physical ADC/DMA is stopped. */
    if (result == 0) {
#if !defined(ENF_PROF_DISABLE)
        if (adc_shared_tim6 != 0u && adc_armed_mask != 0u) {
            int ref = 0;
            while (ref < 3 && (adc_armed_mask & (uint8_t)(1u << ref)) == 0u) ref++;
            if (ref < 3) for (i = 0; i < 3; i++) {
                if ((adc_armed_mask & (uint8_t)(1u << i)) == 0u) continue;
                ENF_ProfAdd(&ENF_DeviceInstance.prof,
                    (uint8_t)(ENF_PROF_ADC_FREEZE_OFFSET_CH1 + i),
                    adc_freeze_biased_offset(enf_eng[i].w, enf_eng[ref].w));
                ENF_ProfAdd(&ENF_DeviceInstance.prof,
                    (uint8_t)(ENF_PROF_ADC_TC_AT_FREEZE_CH1 + i), adc_tc_laps[i]);
            }
        }
#endif
        if (observed_w != NULL) *observed_w = frozen;
        if (lost != NULL) *lost = observed_lost;
    }
    return result;
}

static void port_engine_stop(void *ctx)
{
    /* Legacy callers have a void STOP contract and cannot report HAL errors. */
    (void)port_engine_freeze64(ctx, 0u, NULL, NULL);
}

/* THE INTERSECTION LAW: a grid index is streamable only when EVERY active
 * engine has it — the slowest W paces the session; and a grid index is LOST
 * when the FASTEST active engine's ring has lapped past it. Unarmed engines
 * (disabled channels and CH3 by default) are skipped completely. Each lost
 * sample is reported exactly once (the reader cursor skips it on the caller
 * side). */
static uint64_t port_engine_status64_bounded(void *ctx, uint64_t read_pos,
        uint64_t *lost, const uint64_t stop_us[3], uint8_t stopped_mask)
{
    uint64_t w_min = 0u, oldest_max = 0u, poll_max_laps = 0u;
#if !defined(ENF_PROF_DISABLE)
    uint64_t w_max = 0u;
#endif
    uint8_t any_running = 0, have_chan = 0;
    int i;
    uint32_t prof_start = DWT->CYCCNT;
    /* R282-round2 (bottleneck #4): ONE clock read per pass, not one per
     * channel. Three channels were each re-deriving the same microsecond
     * from DWT->CYCCNT (a read plus the 64-bit wrap accumulate) inside a
     * body that pays it 3x per poll, 17.9k times a second. The pass is
     * microseconds long, so a shared reading is what the old code was
     * approximating anyway -- and it makes the per-channel dt denominators
     * consistent with each other instead of three stale-but-similar ones. */
    uint64_t pass_now = port_now_us(NULL);

    (void)ctx;
    enf_eth_reap_tx();
    if (lost != NULL) {
        *lost = 0u;
    }
    /* R282-round2 (bottleneck #4): THE OBSERVER MUST NOT CHANGE WHAT IT SEES.
     *
     * ADC_STATUS_POLL measured 10.63 us per poll (18.7% of one core, 4.8M
     * times at a 182.6 us cadence) -- and only ~4 samples arrive per poll at
     * the bench's 2.4 MS/s, so almost all of it was spent LEARNING THAT
     * NOTHING HAD HAPPENED. The first test below is exact and free: the ADC
     * DMA has not rewritten NDTR (it only moves when samples are written)
     * and no TC happened and the clock says less than one grid elapsed, so
     * the cursor, the TC epoch, the lap law and the cache state are all
     * provably unchanged. Skipping the body in that case returns the SAME
     * cursor and the SAME zero loss the full pass would compute -- this is
     * an equality, not an approximation.
     *
     * It is a pure fast path over an unchanged observation, so every branch
     * that could differ from the old code takes the old code: an armed-but-
     * not-running engine, an overrun latch, a pending MDMA job, a frozen
     * clock (dt == 0 falls through to the frozen path below), a rate of 0.
     * The residual profile cost of a skipped poll is ~0.1 us, and because
     * it is counted on its own site the operator can see in the DWT table
     * exactly how many polls were real and how many were idle -- honesty
     * the old code could not offer, since it priced both the same. */
    if (poll_max_laps == 0u) {
        uint8_t touched = 0u;
        for (i = 0; i < 3; i++) {
            enf_engine_t *e = &enf_eng[i];
            if (e->running == 0u || e->rate_hz == 0u) { touched = 1u; break; }
            if (e->hdma.Instance != NULL
                && __HAL_DMA_GET_COUNTER(&e->hdma) != e->prev_ndtr) {
                touched = 1u; break;
            }
            if (adc_tc_laps[i] != adc_tc_laps_prev[i]) { touched = 1u; break; }
#if defined(ENF_ADC_STAGE_USE_MDMA)
            if (adc_stage_mdma_jobs[i].busy != 0u) { touched = 1u; break; }
#endif
        }
        if (touched == 0u) {
            uint64_t now_q;
            if (stopped_mask != 0u) {
                touched = 1u;       /* a frozen snapshot is never skipped */
            } else {
                now_q = port_now_us(NULL);
                for (i = 0; i < 3; i++) {
                    enf_engine_t *e = &enf_eng[i];
                    uint64_t dt = (now_q >= e->last_us) ? (now_q - e->last_us) : 0ull;
                    uint64_t expect = (dt * (uint64_t)e->rate_hz) / 1000000ull;
                    if (expect >= (uint64_t)ENF_ADC_RING) { touched = 1u; break; }
                }
            }
            if (touched == 0u) {
#if !defined(ENF_PROF_DISABLE)
                if (adc_status_idle_count != UINT32_MAX
                    && adc_status_idle_cycles <= UINT32_MAX
                                       - (DWT->CYCCNT - prof_start)) {
                    adc_status_idle_count++;
                    adc_status_idle_cycles += DWT->CYCCNT - prof_start;
                }
#endif
                if (lost != NULL) *lost = 0u;
                /* The published frontier is UNCHANGED, so the honest answer
                 * is the one the last real pass published: min(W_i) over the
                 * running engines. Recomputing it is three loads, and it is
                 * what makes the skip an EQUALITY, not a shortcut. */
                {
                    uint8_t armed = 0u;
                    w_min = 0u;
                    for (i = 0; i < 3; i++) {
                        enf_engine_t *e = &enf_eng[i];
                        if (e->running == 0u) continue;
                        if (armed == 0u || e->w < w_min) w_min = e->w;
                        armed = 1u;
                    }
                }
                return w_min;
            }
        }
    }
    for (i = 0; i < 3; i++) {
        enf_engine_t *e = &enf_eng[i];
        uint64_t w, oldest;
        if (e->running == 0u && (adc_armed_mask & (uint8_t)(1u << i)) == 0u) {
            continue;
        }
        /* Observe a sticky ADC overrun even while an asynchronous stage job
         * prevents cursor publication. The timestamp is when the poll sees
         * the latch, not the physical conversion or the number of lost grids. */
        if (e->running && __HAL_ADC_GET_FLAG(&e->hadc, ADC_FLAG_OVR) != RESET) {
            if (adc_ovr_latch_observations[i] != UINT32_MAX)
                adc_ovr_latch_observations[i]++;
            __HAL_ADC_CLEAR_FLAG(&e->hadc, ADC_FLAG_OVR);
#if !defined(ENF_PROF_DISABLE)
            adc_profile_elapsed((uint8_t)(ENF_PROF_ADC_OVR_CH1_MS + i), port_now_us(NULL));
#endif
        }
#if defined(ENF_ADC_STAGE_USE_MDMA)
        adc_stage_mdma_reap(i);
        if (e->running && adc_stage_mdma_jobs[i].busy != 0u) {
            /* Keep this channel's published cursor at the last fully copied
             * sample until the asynchronous SDRAM write completes. */
            any_running = 1u;
        } else
#endif
        if (e->running) {
#if defined(ENF_ADC_STAGE_USE_MDMA)
            uint32_t source_start_cycles = DWT->CYCCNT;
            uint64_t source_margin_cycles = 0ull;
#endif
            uint64_t now = pass_now;
            /* After a successful pacing stop, wall time spent waiting for
             * MDMA/other channels must not create phantom ADC ring laps.
             * The timestamp was captured just after the timer halt; it is
             * an upper bound, not proof of the final physical conversion. */
            if ((stopped_mask & (uint8_t)(1u << i)) != 0u && now > stop_us[i])
                now = stop_us[i];
            uint32_t tc_now = adc_tc_laps[i];
            uint8_t stage_deferred = 0u;
            uint32_t ndtr = __HAL_DMA_GET_COUNTER(&e->hdma);
            uint32_t pos = ENF_ADC_RING - ndtr;
            if (pos >= ENF_ADC_RING) {
                pos = 0u;                   /* the reload boundary */
            }
            uint32_t delta = (pos >= e->prev_pos)
                                ? (pos - e->prev_pos)
                                : (ENF_ADC_RING - e->prev_pos + pos);
            uint64_t laps = 0u;
            /* R671 (B2): ask the clock how many WHOLE rings went by that
             * the cursor could not show. Only whole laps are added back,
             * so this can never invent a partial sample; the visible
             * remainder is still the cursor's own answer. With a frozen
             * clock dt is 0 and this is exactly the old arithmetic. */
            if (e->rate_hz != 0u) {
                uint64_t dt = (now >= e->last_us) ? (now - e->last_us) : 0ull;
                /* R282-round2 (bottleneck #4): the ONLY way this estimate can
                 * add a lap is if a whole ring (or more) elapsed, and delta
                 * can never exceed RING-1. So the comparison settles it
                 * EXACTLY, and the 64-bit divide is only entered in the case
                 * it exists to describe: a poll that fell more than a ring
                 * behind (>= 6.8 ms at the bench's 2.4 MS/s pace). Before,
                 * three long divisions per poll priced a case that virtually
                 * never happened. No value changes: expect >= RING iff
                 * dt*rate >= RING*1e6, and both are floor-divided. */
                if (dt * (uint64_t)e->rate_hz
                        >= (uint64_t)ENF_ADC_RING * 1000000ull) {
                    uint64_t expect = (dt * (uint64_t)e->rate_hz) / 1000000ull;
                    if (expect > (uint64_t)delta) {
                        laps = (expect - (uint64_t)delta) / (uint64_t)ENF_ADC_RING;
                    }
                }
            }
            /* TC is a session-absolute count, not a per-poll increment.
             * NDTR can cross reload before its ISR executes: that wrap is
             * already included in delta, even if the callback appears during
             * a later poll. Treating the later callback as another delta
             * invents an entire ring. Compare absolute lower bounds instead.
             * A TC sampled BEFORE NDTR can only certify wraps that have
             * already happened; delayed or missing callbacks do not certify
             * continuity, and the elapsed-time estimate is still retained. */
            {
                uint64_t projected = e->w + (uint64_t)delta;
                uint64_t tc_position = (uint64_t)tc_now * (uint64_t)ENF_ADC_RING + pos;
                uint64_t laps_tc = tc_position > projected
                    ? (tc_position - projected) / (uint64_t)ENF_ADC_RING : 0ull;
#if !defined(ENF_PROF_DISABLE)
                if (tc_now != adc_tc_laps_prev[i] && laps_tc == 0u)
                    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_TC_COVERED, 0u);
                if (laps_tc > laps)
                    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_TC_EXTRA, 0u);
                else if (laps > laps_tc) {
                    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_TIME_EXTRA, 0u);
                    adc_profile_elapsed((uint8_t)(ENF_PROF_ADC_TIME_EXTRA_CH1 + i), now);
                }
#endif
                if (laps_tc > laps) laps = laps_tc;
            }
            if (laps > poll_max_laps) {
                poll_max_laps = laps;
            }
            if (delta != 0u || laps != 0u) {
                uint64_t new_w = e->w + (uint64_t)delta
                               + laps * (uint64_t)ENF_ADC_RING;
                if (laps != 0u) {
                    /* At least one whole DMA ring elapsed: invalidate the full
                     * DMA ring before copying the newest surviving span so no
                     * stale D-cache lines survive across the wrap. */
                    adc_invalidate_aligned((uintptr_t)enf_hw[i].ring,
                                           2u * (uint32_t)ENF_ADC_RING);
                } else {
                    adc_invalidate_span(enf_hw[i].ring, e->prev_pos,
                                        pos);   /* before ANY read (R243h) */
                }
                if (adc_stage_on != 0u) {
                    uint64_t copy_from;
                    uint32_t copy_n;
                    uint64_t valid_from;
                    uint8_t update_valid;
                    if (laps != 0u) {
                        valid_from = (new_w > (uint64_t)ENF_ADC_RING)
                                       ? (new_w - (uint64_t)ENF_ADC_RING) : 0ull;
                        copy_from = valid_from;
                        copy_n = (uint32_t)(new_w - valid_from);
                        update_valid = 1u;
                    } else {
                        valid_from = e->stage_valid_from;
                        copy_from = e->w;
                        copy_n = delta;
                        update_valid = 0u;
                    }
#if defined(ENF_ADC_STAGE_USE_MDMA)
                    /* MDMA is only used when this source span has a generous
                     * overwrite margin. A lapped-ring recovery begins at the
                     * current DMA cursor and is always copied synchronously. */
                    if (laps == 0u && e->rate_hz != 0u) {
                        uint64_t remaining = (uint64_t)ENF_ADC_RING - (uint64_t)delta;
                        source_margin_cycles =
                            (remaining * (uint64_t)cyc_per_us * 1000000ull)
                            / (uint64_t)e->rate_hz;
                        stage_deferred = (uint8_t)adc_stage_mdma_begin(
                            i, copy_from, copy_n, new_w, pos, now, tc_now,
                            source_start_cycles, source_margin_cycles,
                            valid_from, update_valid);
                    }
#endif
                    if (stage_deferred == 0u) {
                        adc_stage_copy_span(i, (uint32_t)copy_from, copy_n);
                        if (update_valid != 0u) e->stage_valid_from = valid_from;
                    }
                }
                if (stage_deferred == 0u) {
                    e->w = new_w;
                    e->prev_pos = pos;
                    e->prev_ndtr = ndtr;
                }
            }
            if (stage_deferred == 0u) {
                /* Cursor time and TC epoch are committed with the published
                 * sample cursor, never while an MDMA staging job is pending. */
                e->last_us = now;
                adc_tc_laps_prev[i] = tc_now;
                e->prev_ndtr = ndtr;
            }
            any_running = 1;
        }
        w = e->w;                           /* frozen post-STOP: same math */
#if !defined(ENF_PROF_DISABLE)
        if (!have_chan || w > w_max) w_max = w;
#endif
        if (!have_chan || w < w_min) {
            w_min = w;                      /* the slowest active engine paces */
            have_chan = 1u;
        }
        {
            uint32_t ring_cap = (adc_stage_on != 0u) ? ENF_ADC_STAGE_RING
                                                     : ENF_ADC_RING;
            oldest = (w > ring_cap) ? (w - ring_cap) : 0u;
            if (adc_stage_on != 0u && e->stage_valid_from > oldest) {
                oldest = e->stage_valid_from;
            }
        }
        if (oldest > oldest_max) {
            oldest_max = oldest;            /* the fastest active engine laps */
        }
    }
    if (!have_chan) {
        ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_STATUS_POLL,
                    DWT->CYCCNT - prof_start);
        return 0u;
    }
    if (poll_max_laps != 0u) {
        uint64_t total_laps = (uint64_t)adc_laps_seen + poll_max_laps;
        adc_laps_seen = (total_laps > UINT32_MAX) ? UINT32_MAX : (uint32_t)total_laps;
    }
    /* the lap law, once — and only while the engines RUN: frozen finals
     * (post-STOP) never re-report a loss the live pass already counted */
    if (any_running && lost != NULL && oldest_max > read_pos) {
        *lost = oldest_max - read_pos;
#if !defined(ENF_PROF_DISABLE)
        {
            uint64_t spread = w_max - w_min;
            uint64_t no_common = oldest_max > w_min ? oldest_max - w_min : 0u;
            ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_LOSS_W_SPREAD,
                spread > UINT32_MAX ? UINT32_MAX : (uint32_t)spread);
            ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_LOSS_NO_COMMON,
                no_common > UINT32_MAX ? UINT32_MAX : (uint32_t)no_common);
        }
#endif
    }
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_STATUS_POLL,
                DWT->CYCCNT - prof_start);
    return w_min;
}

/* While pacing runs, sample timing still recovers unobserved wraps using
 * the clock and TC lower bound. After a failed STOP it uses the saved halt. */
static uint64_t port_engine_status64(void *ctx, uint64_t read_pos, uint64_t *lost)
{
    return port_engine_status64_bounded(ctx, read_pos, lost,
                                        adc_stop_us, adc_stopped_mask);
}

/* Keep the old port slot for existing callers/tests. It exposes only the low
 * word and saturates a loss that cannot fit; long-session ENF_Poll always
 * selects the wide callback instead. */
static uint32_t port_engine_status(void *ctx, uint32_t read_pos, uint32_t *lost)
{
    uint64_t lost64 = 0u;
    uint64_t w = port_engine_status64(ctx, read_pos, &lost64);
    if (lost != NULL) *lost = lost64 > UINT32_MAX ? UINT32_MAX : (uint32_t)lost64;
    return (uint32_t)w;
}

static int16_t port_engine_sample(uint8_t ch, uint32_t n, uint8_t resolution)
{
    uint16_t raw;
    int16_t v;
    if (ch > 2u) {
        return 0;                           /* unreachable: the mask law */
    }
    raw = (adc_stage_on != 0u)
            ? adc_stage(ch)[n & ENF_ADC_STAGE_MASK]
            : enf_hw[ch].ring[n & (ENF_ADC_RING - 1u)];
    /* R264: the native code is RIGHT-ALIGNED in the halfword (an 8-bit
     * conversion reads 0..255). Shift it into the 16-bit scale FIRST, so
     * the offset-binary -> signed law and the PC's volts law (0 V =
     * -32768, VREF = +32767) hold at EVERY resolution — the quantization
     * step is the resolution's own, the volts mapping never moves. */
    if (resolution >= 8u && resolution < 16u) {
        raw = (uint16_t)(raw << (16u - resolution));
    }
    v = (int16_t)((uint16_t)raw ^ 0x8000u);  /* offset binary -> signed */
    /* R590: the source now returns the LEFT-ALIGNED i16 at EVERY
     * resolution. It used to return (v >> 8) at 8-bit -- a narrowed
     * [-128,127] code that exactly ONE consumer compensated for (the
     * legacy RAW packer, paired with the host's raw*256.0). The other
     * three read it raw and were all 256x small: the five aggregate
     * modes (MINMAX/AVG/SKIP/RMS/SUM, whose wire is resolution-
     * INDEPENDENT i16/i32 -- see ENF_WindowWireBytes), the on-board FFT
     * (enf_fft_volts), and packed RAW v1 (whose (v & 0xFF) test escaped
     * to 16 bits on 255 of 256 codes). The narrowing belongs to the RAW
     * PACKER alone, which now takes the high byte -- a BIT-IDENTICAL
     * wire byte. Mirror: tools/mirrors/mirror_r590_adc8_scale.py. */
    return v;
}

static int16_t port_engine_sample64(uint8_t ch, uint64_t n, uint8_t resolution)
{
    /* STM32's 16,384/1,048,576 rings divide 2^32, so low bits select
     * precisely the same slot on both sides of a 32-bit wrap. */
    return port_engine_sample(ch, (uint32_t)n, resolution);
}

static void port_engine_sample_raw_block_copy(const volatile uint16_t *ring,
                                              uint32_t ring_mask,
                                              uint64_t n_from,
                                              uint32_t count,
                                              uint8_t resolution,
                                              uint8_t *dst)
{
    uint32_t idx = (uint32_t)n_from & ring_mask;
    __DMB();
    while (count != 0u) {
        uint32_t contig = (ring_mask + 1u) - idx;
        uint32_t chunk = (count < contig) ? count : contig;
        const uint16_t *src = (const uint16_t *)(uintptr_t)(ring + idx);
        uint32_t k = 0u;
        if (resolution == 8u) {
            while (k < chunk && (((uintptr_t)(src + k)) & 7u) != 0u) {
                dst[k] = (uint8_t)((src[k] ^ 0x80u) & 0xFFu);
                k++;
            }
            while (k + 4u <= chunk) {
                uint64_t v;
                uint32_t lo, hi, p;
                memcpy(&v, src + k, 8u);
                v ^= 0x0080008000800080ULL;
                lo = (uint32_t)v;
                hi = (uint32_t)(v >> 32);
                p = (lo & 0x000000FFu)
                  | ((lo >> 8) & 0x0000FF00u)
                  | ((hi & 0x000000FFu) << 16)
                  | ((hi & 0x00FF0000u) << 8);
                memcpy(dst + k, &p, 4u);
                k += 4u;
            }
            while (k < chunk) {
                dst[k] = (uint8_t)((src[k] ^ 0x80u) & 0xFFu);
                k++;
            }
            dst += chunk;
        } else {
            while (k < chunk && (((uintptr_t)(src + k)) & 7u) != 0u) {
                uint16_t v = (uint16_t)(src[k] ^ 0x8000u);
                dst[2u * k]      = (uint8_t)(v & 0xFFu);
                dst[2u * k + 1u] = (uint8_t)(v >> 8);
                k++;
            }
            while (k + 4u <= chunk) {
                uint64_t v;
                memcpy(&v, src + k, 8u);
                v ^= 0x8000800080008000ULL;
                memcpy(dst + 2u * k, &v, 8u);
                k += 4u;
            }
            while (k < chunk) {
                uint16_t v = (uint16_t)(src[k] ^ 0x8000u);
                dst[2u * k]      = (uint8_t)(v & 0xFFu);
                dst[2u * k + 1u] = (uint8_t)(v >> 8);
                k++;
            }
            dst += 2u * chunk;
        }
        idx = (idx + chunk) & ring_mask;
        count -= chunk;
    }
}

/* NDTR and TC alone alias after a whole unobserved ring, especially when
 * the board does not wire the optional TC callback. Bound possible pacing
 * progress by elapsed time as well, with two microseconds of quantization
 * slack. This is a conservative fallback guard, not proof that the ADC clock
 * or DMA bus behaved ideally. A long interval simply selects staged data. */
static int adc_direct_time_safe(const enf_engine_t *e, uint64_t now,
                                uint64_t age, uint32_t max_age)
{
    uint64_t elapsed;
    if (e->rate_hz == 0u || now < e->last_us || age > max_age) return 0;
    elapsed = now - e->last_us;
    if (elapsed > 5000000ull) return 0; /* also bounds the multiplication */
    return age * 1000000ull + (elapsed + 2ull) * e->rate_hz
        <= (uint64_t)max_age * 1000000ull;
}

static void port_engine_sample_raw_block(uint8_t ch, uint64_t n_from,
                                         uint32_t count, uint8_t resolution,
                                         uint8_t *dst)
{
    uint32_t prof_start = DWT->CYCCNT;
    uint8_t use_d2_direct = 0u;
    uint32_t d2_tc0 = 0u;
    uint32_t d2_pos0 = 0u;
    uint32_t d2_adv0 = 0u;
    if (ch > 2u || dst == NULL || count == 0u) {
        return;
    }
    if (adc_stage_on != 0u) {
        enf_engine_t *e = &enf_eng[ch];
        /* Read from fast D2 SRAM ring while DMA still safely lags behind the
         * requested window (>=2048 samples headroom), falling back to SDRAM
         * adc_stage whenever the DMA cursor comes close or has frozen. */
        if (e->running != 0u && e->hdma.Instance != NULL
            && n_from >= e->stage_valid_from
            && n_from <= e->w && (uint64_t)count <= e->w - n_from
            && (e->w - n_from) <= (ENF_ADC_RING - 2048u)) {
            uint32_t tc0 = adc_tc_laps[ch];
            uint32_t ndtr0 = __HAL_DMA_GET_COUNTER(&e->hdma);
            uint32_t pos0 = ENF_ADC_RING - ndtr0;
            uint32_t adv0;
            if (pos0 >= ENF_ADC_RING) {
                pos0 = 0u;
            }
            adv0 = (pos0 >= e->prev_pos)
                     ? (pos0 - e->prev_pos)
                     : (ENF_ADC_RING - e->prev_pos + pos0);
            uint64_t now = port_now_us(NULL);
            if (tc0 == adc_tc_laps_prev[ch]
                && (e->w - n_from) + (uint64_t)adv0 <= (ENF_ADC_RING - 2048u)
                && adc_direct_time_safe(e, now, e->w - n_from, ENF_ADC_RING - 2048u)) {
                use_d2_direct = 1u;
                d2_tc0 = tc0;
                d2_pos0 = pos0;
                d2_adv0 = adv0;
            }
        }
    }
    if (use_d2_direct != 0u || adc_stage_on == 0u) {
        port_engine_sample_raw_block_copy(enf_hw[ch].ring, ENF_ADC_RING - 1u,
                                          n_from, count, resolution, dst);
        if (use_d2_direct != 0u) {
            enf_engine_t *e = &enf_eng[ch];
            uint32_t tc1 = adc_tc_laps[ch];
            uint32_t ndtr1 = __HAL_DMA_GET_COUNTER(&e->hdma);
            uint32_t pos1 = ENF_ADC_RING - ndtr1;
            uint32_t adv_during;
            if (pos1 >= ENF_ADC_RING) {
                pos1 = 0u;
            }
            adv_during = (pos1 >= d2_pos0)
                           ? (pos1 - d2_pos0)
                           : (ENF_ADC_RING - d2_pos0 + pos1);
            uint64_t now = port_now_us(NULL);
            if (tc1 != d2_tc0 || adv_during >= 1536u || e->running == 0u
                || (e->w - n_from) + (uint64_t)d2_adv0 + adv_during > ENF_ADC_RING - 512u
                || !adc_direct_time_safe(e, now, e->w - n_from, ENF_ADC_RING - 512u)) {
                port_engine_sample_raw_block_copy(adc_stage(ch),
                                                  ENF_ADC_STAGE_MASK,
                                                  n_from, count, resolution, dst);
            }
        }
    } else {
        port_engine_sample_raw_block_copy(adc_stage(ch), ENF_ADC_STAGE_MASK,
                                          n_from, count, resolution, dst);
    }
    ENF_ProfAdd(&ENF_DeviceInstance.prof, ENF_PROF_ADC_RAW_BLOCK,
                DWT->CYCCNT - prof_start);
}

/* ---- R148: the PWM output engine (SET_PWM) + the board table ---------
 *
 * History: born P1f (R250) as the TIM5_CH1/PH10 bench generator (one
 * hardcoded timer, ENF_PWM_Setup(freq,duty) solving its own integers
 * for CH3's loopback). R148 generalizes it into the table-driven
 * engine the protocol drives: the host solves the integers (the C#
 * PwmClockSolver), the portable core validates them against
 * ENF_PWM_BOARD, and this block only programs registers. The legacy
 * ENF_PWM_Setup/Stop stay as shims onto output 7 (the boot default
 * 1 kHz / 30% on PH10 is the §12 acceptance signal — until the first
 * SET_PWM claims the pin, the same handoff the DAC tones use).
 *
 * THE BOARD TABLE (the port's single source of truth): order IS the
 * descriptor order on the wire (GET_INFO tag 0x42 ships these exact
 * bytes). Pins/AF were settled against the schematic + his
 * Cube-generated MSP (docs/PWM_DIO_ANALYSIS §5): PA8 (RS485-DE given
 * up by his call), PB14/PB1 (TIM1 N-only channels), PB15, PB8,
 * PB9+PB7 (the one complementary pair), PH10 (legacy).
 *
 * THE START/STOP LAW — why not HAL_TIM_PWM_Start/Stop: on this HAL,
 * PWM_Stop unconditionally drops MOE AND the counter enable, so
 * stopping TIM1_CH1 would silently park CH2N/CH3N with it. Outputs
 * of one timer are independent citizens here, so the engine drives
 * the CCER enable bits (CCxE/CCxNE), MOE and CEN directly and uses
 * HAL only for Init/ConfigChannel/BDTR/MasterConfig. A timer parks
 * (MOE+CEN off) only when its LAST running output stops. Retunes
 * are register writes (PSC/ARR/CCR all shadowed: ARPE + OC preload
 * are on), so a live retune lands on the next update event.
 */

const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {
    /* TIM1 APB2 (advanced): CH1 main + CH2N/CH3N as N-only outputs */
    {  1u, 1u, 0x08u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_PATTERN },     /* PA8  */
    {  1u, 2u, 0x1Eu, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN }, /* PB14 */
    {  1u, 3u, 0x11u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN }, /* PB1  */
    /* TIM12 APB1 (general purpose) */
    { 12u, 2u, 0x1Fu, 0u },                                               /* PB15 */
    /* TIM16 APB2 (advanced, CH1 only — PB6 is QSPI_NCS) */
    { 16u, 1u, 0x18u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_PATTERN },     /* PB8  */
    /* TIM17 APB2 (advanced): the complementary pair */
    { 17u, 1u, 0x19u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_COMP | ENF_PWM_FLAG_PATTERN }, /* PB9  */
    { 17u, 1u, 0x17u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_COMP
                      | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN },         /* PB7  */
    /* TIM5 APB1 (32-bit, general purpose): the legacy bench PWM */
    {  5u, 1u, 0x7Au, ENF_PWM_FLAG_WIDE32 | ENF_PWM_FLAG_PATTERN },       /* PH10 */
};

/* the per-output silicon map (same order as ENF_PWM_BOARD) */
typedef struct {
    TIM_TypeDef  *tim;
    uint8_t       tim_slot;    /* index into pwm_tim[] below */
    uint32_t      channel;     /* TIM_CHANNEL_x */
    GPIO_TypeDef *gpio;
    uint16_t      pin;
    uint8_t       af;
} PwmHw;

enum { PWM_SLOT_TIM1, PWM_SLOT_TIM12, PWM_SLOT_TIM16, PWM_SLOT_TIM17,
       PWM_SLOT_TIM5, PWM_SLOT_COUNT };

static const PwmHw pwm_hw[ENF_PWM_OUTPUT_COUNT] = {
    { TIM1,  PWM_SLOT_TIM1,  TIM_CHANNEL_1, GPIOA, GPIO_PIN_8,  GPIO_AF1_TIM1  },
    { TIM1,  PWM_SLOT_TIM1,  TIM_CHANNEL_2, GPIOB, GPIO_PIN_14, GPIO_AF1_TIM1  },
    { TIM1,  PWM_SLOT_TIM1,  TIM_CHANNEL_3, GPIOB, GPIO_PIN_1,  GPIO_AF1_TIM1  },
    { TIM12, PWM_SLOT_TIM12, TIM_CHANNEL_2, GPIOB, GPIO_PIN_15, GPIO_AF2_TIM12 },
    { TIM16, PWM_SLOT_TIM16, TIM_CHANNEL_1, GPIOB, GPIO_PIN_8,  GPIO_AF1_TIM16 },
    { TIM17, PWM_SLOT_TIM17, TIM_CHANNEL_1, GPIOB, GPIO_PIN_9,  GPIO_AF1_TIM17 },
    { TIM17, PWM_SLOT_TIM17, TIM_CHANNEL_1, GPIOB, GPIO_PIN_7,  GPIO_AF1_TIM17 },
    { TIM5,  PWM_SLOT_TIM5,  TIM_CHANNEL_1, GPIOH, GPIO_PIN_10, GPIO_AF2_TIM5  },
};

typedef struct {
    TIM_HandleTypeDef h;
    uint8_t  inited;           /* HAL_TIM_PWM_Init ran for this timer */
    uint8_t  advanced;         /* has BDTR (dead-time/MOE) */
    uint8_t  dtg;              /* the BDTR value currently programmed */
    uint8_t  run_mask;         /* bit i (global output index) = driven */
} PwmTim;

static PwmTim pwm_tim[PWM_SLOT_COUNT];
static uint8_t pwm_on;         /* the legacy PH10 line for the 1 Hz diag */

static void pwm_tim_clock(uint8_t slot)
{
    switch (slot) {
    case PWM_SLOT_TIM1:  __HAL_RCC_TIM1_CLK_ENABLE();  break;
    case PWM_SLOT_TIM12: __HAL_RCC_TIM12_CLK_ENABLE(); break;
    case PWM_SLOT_TIM16: __HAL_RCC_TIM16_CLK_ENABLE(); break;
    case PWM_SLOT_TIM17: __HAL_RCC_TIM17_CLK_ENABLE(); break;
    default:             __HAL_RCC_TIM5_CLK_ENABLE();  break;
    }
}

static void pwm_gpio_clock(const GPIO_TypeDef *port)
{
    if (port == GPIOA) { __HAL_RCC_GPIOA_CLK_ENABLE(); }
    else if (port == GPIOB) { __HAL_RCC_GPIOB_CLK_ENABLE(); }
    else if (port == GPIOH) { __HAL_RCC_GPIOH_CLK_ENABLE(); }
}

/* advanced timers carry BDTR; the parked state must be a DRIVEN low
 * (OSSR/OSSI on + idle RESET), never a floating pad on a header. The
 * lock stays OFF so a later apply may rewrite dead-time live. */
static int pwm_bdtr(TIM_HandleTypeDef *h, uint8_t dtg)
{
    TIM_BreakDeadTimeConfigTypeDef bdtr;
    memset(&bdtr, 0, sizeof(bdtr));
    bdtr.OffStateRunMode = TIM_OSSR_ENABLE;
    bdtr.OffStateIDLEMode = TIM_OSSI_ENABLE;
    bdtr.LockLevel = TIM_LOCKLEVEL_OFF;
    bdtr.DeadTime = dtg;
    bdtr.BreakState = TIM_BREAK_DISABLE;
    bdtr.BreakPolarity = TIM_BREAKPOLARITY_HIGH;
    bdtr.BreakFilter = 0;
    bdtr.AutomaticOutput = TIM_AUTOMATICOUTPUT_DISABLE;
    return (HAL_TIMEx_ConfigBreakDeadTime(h, &bdtr) == HAL_OK) ? 0 : -1;
}

static int pwm_engine_apply_mode(uint8_t output, uint16_t psc, uint32_t arr,
                                 uint32_t ccr, uint8_t dtg, uint8_t invert,
                                 uint8_t start_counter)
{
    const PwmHw *hw = &pwm_hw[output];
    const ENF_PwmBoardEntry *be = &ENF_PWM_BOARD[output];
    PwmTim *t = &pwm_tim[hw->tim_slot];
    TIM_HandleTypeDef *h = &t->h;
    uint8_t is_n = (be->flags & ENF_PWM_FLAG_IS_N) != 0u;
    GPIO_InitTypeDef gpio;
    TIM_OC_InitTypeDef oc;

    /* THE BUS CLOCKS FIRST, the guards after (the -p1b board lesson) */
    pwm_tim_clock(hw->tim_slot);
    pwm_gpio_clock(hw->gpio);

    gpio.Pin = hw->pin;
    gpio.Mode = GPIO_MODE_AF_PP;
    gpio.Pull = GPIO_NOPULL;
    gpio.Speed = GPIO_SPEED_FREQ_VERY_HIGH;
    gpio.Alternate = hw->af;
    HAL_GPIO_Init(hw->gpio, &gpio);

    if (!t->inited) {
        TIM_MasterConfigTypeDef master;
        memset(h, 0, sizeof(*h));
        h->Instance = hw->tim;
        h->Init.Prescaler = psc;
        h->Init.CounterMode = TIM_COUNTERMODE_UP;
        h->Init.Period = arr;
        h->Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
        h->Init.RepetitionCounter = 0;
        h->Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_ENABLE;
        if (HAL_TIM_PWM_Init(h) != HAL_OK) {
            return -1;
        }
        memset(&master, 0, sizeof(master));
        master.MasterOutputTrigger = TIM_TRGO_RESET;
        master.MasterOutputTrigger2 = TIM_TRGO2_RESET;
        master.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
        if (HAL_TIMEx_MasterConfigSynchronization(h, &master) != HAL_OK) {
            return -1;
        }
        t->advanced = (be->flags & ENF_PWM_FLAG_ADVANCED) != 0u;
        if (t->advanced && pwm_bdtr(h, dtg) != 0) {
            return -1;
        }
        t->dtg = dtg;
        t->inited = 1;
    } else {
        /* a retune: shadowed register writes land on the next update */
        hw->tim->PSC = psc;
        hw->tim->ARR = arr;
        if (t->advanced && dtg != t->dtg) {
            if (pwm_bdtr(h, dtg) != 0) {
                return -1;
            }
            t->dtg = dtg;
        }
    }

    memset(&oc, 0, sizeof(oc));
    oc.OCMode = TIM_OCMODE_PWM1;
    oc.Pulse = ccr;
    oc.OCPolarity = invert ? TIM_OCPOLARITY_LOW : TIM_OCPOLARITY_HIGH;
    oc.OCNPolarity = invert ? TIM_OCNPOLARITY_LOW : TIM_OCNPOLARITY_HIGH;
    oc.OCFastMode = TIM_OCFAST_DISABLE;
    oc.OCIdleState = TIM_OCIDLESTATE_RESET;
    oc.OCNIdleState = TIM_OCNIDLESTATE_RESET;
    if (HAL_TIM_PWM_ConfigChannel(h, &oc, hw->channel) != HAL_OK) {
        return -1;
    }

    /* drive THIS output only (the CCER law — see the block comment):
     * CCxE at bit 4*(ch-1), CCxNE two bits up; then MOE + the counter. */
    {
        uint32_t shift = 4u * ((hw->channel >> 2) & 0x3u);
        hw->tim->CCER |= is_n ? (TIM_CCER_CC1NE << shift)
                              : (TIM_CCER_CC1E << shift);
    }
    if (t->advanced) {
        hw->tim->BDTR |= TIM_BDTR_MOE;
    }
    if (start_counter) hw->tim->CR1 |= TIM_CR1_CEN;
    t->run_mask = (uint8_t)(t->run_mask | (uint8_t)(1u << output));
    if (output == 7u) {
        pwm_on = 1;
    }
    return 0;
}

static int pwm_engine_apply(uint8_t output, uint16_t psc, uint32_t arr,
                            uint32_t ccr, uint8_t dtg, uint8_t invert)
{
    return pwm_engine_apply_mode(output, psc, arr, ccr, dtg, invert, 1u);
}

static int pwm_engine_stop(uint8_t output)
{
    const PwmHw *hw = &pwm_hw[output];
    const ENF_PwmBoardEntry *be = &ENF_PWM_BOARD[output];
    PwmTim *t = &pwm_tim[hw->tim_slot];
    uint8_t is_n = (be->flags & ENF_PWM_FLAG_IS_N) != 0u;
    uint32_t shift = 4u * ((hw->channel >> 2) & 0x3u);

    pwm_tim_clock(hw->tim_slot);        /* registers need their clock */
    hw->tim->CCER &= is_n ? ~(TIM_CCER_CC1NE << shift)
                          : ~(TIM_CCER_CC1E << shift);
    t->run_mask = (uint8_t)(t->run_mask & (uint8_t)~(1u << output));
    if (t->run_mask == 0u) {
        /* the timer's last citizen left: park the whole timer */
        if (t->advanced) {
            hw->tim->BDTR &= ~TIM_BDTR_MOE;
        }
        hw->tim->CR1 &= ~TIM_CR1_CEN;
    }
    if (output == 7u) {
        pwm_on = 0;
    }
    return 0;
}

/* A finished DMA_NORMAL keeps the idle CCR driven. This is NOT static
 * PWM ownership; it may be re-armed by the next paced protocol segment. */
static uint8_t pat_idle_mask;

static void pat_halt_channel(uint8_t tim_slot, uint32_t channel);
static uint8_t pat_has_sibling(uint8_t tim_slot, uint32_t channel);

static int port_pwm_apply(void *ctx, uint8_t output, uint16_t psc,
                          uint32_t arr, uint32_t ccr, uint8_t dtg,
                          uint8_t invert)
{
    (void)ctx;
    if (output >= ENF_PWM_OUTPUT_COUNT) {
        return -1;
    }
    /* R151 defensive interlock (the core halts by law; the legacy
     * ENF_PWM_Setup shim lands here without the protocol) */
    /* A static retune of the shared counter must not corrupt live DMA
     * patterns on sibling channels. */
    if (pat_has_sibling(pwm_hw[output].tim_slot, pwm_hw[output].channel))
        return -1;
    pat_halt_channel(pwm_hw[output].tim_slot, pwm_hw[output].channel);
    pat_idle_mask &= (uint8_t)~(1u << output);
    return pwm_engine_apply(output, psc, arr, ccr, dtg, invert);
}

static int port_pwm_stop(void *ctx, uint8_t output)
{
    (void)ctx;
    if (output >= ENF_PWM_OUTPUT_COUNT) {
        return -1;
    }
    return pwm_engine_stop(output);
}
/* ---- R151: the pattern engine (SET_PWM_PATTERN) ------------------------
 * One DMA2 stream per patterned COMPARE CHANNEL; multiple DMAMUX channels
 * may select the same timer update request (TIM1 CH1/CH2/CH3). A circular
 * ROTATE-BY-TWO word buffer holds active=T0, preload=T1 and DMA feeds
 * T2..T0 cyclically. The group is held until all CCRs are primed; no CPU
 * runs during steady-state playback. Requests per the
 * shipped HAL header: TIM1_UP 15, TIM5_UP 59, TIM16_UP 110,
 * TIM17_UP 112. TIM12 has no DMA request in silicon (the core
 * refuses its output by the flag law; this code never sees it).
 * Streams: DMA2_Stream0..3 (Cube owns DMA1_Stream0..5 in the bench
 * .ioc — collision-free); the port clocks DMA2 + DMAMUX1 itself.
 * Buffers ride the DAC AWG idiom: static, 32-byte aligned, D-cache
 * cleaned over the used span at apply.
 */
#define PAT_POOL 4
typedef struct {
    DMA_HandleTypeDef hdma;
    uint8_t  used;
    uint8_t  tim_slot;
    uint32_t channel;      /* TIM_CHANNEL_x of the patterned channel */
    uint8_t  output_idx;   /* R189: descriptor output index (0..7) */
    uint8_t  finite_mode;  /* R189: 1 when DMA_NORMAL burst (1x / Nx) */
    uint8_t  held;         /* R189: 1 while timer counter held at CNT=0 */
    uint16_t psc;          /* reject incompatible shared-counter plans */
    uint32_t arr;
    uint32_t first_ccr, second_ccr; /* re-prime ALL shared channels at release */
} PatSlot;

static PatSlot pat_slots[PAT_POOL];

/* R171.2: the capture engine's state that the PATTERN engine has to respect —
 * declared here, once, because a pattern may not take a DMA2 stream a running
 * capture holds (the definitions used to sit with the capture code below). */
static uint8_t la_running;
static DMA_Stream_TypeDef *la_stream_h;
static DMA_Stream_TypeDef *la_stream_d;
/* R719: 64 KB pattern tables sit in internal zero-wait-state RAM_D1 AXI SRAM
 * (.dma_buffer_d1, 240 MHz) instead of 120 MHz 16-bit external FMC SDRAM:
 * at >= 1 MS/s SPI (4 MHz DMA2 word rate = 250 ns), 3 concurrent SDRAM
 * streams hit Bank-0 row misses (~105 ns each), starving DMA2_Stream2 (CS)
 * by ~40-50 us behind Stream0 (SCLK) and Stream1 (MOSI). DMA2 cleans/reads
 * RAM_D1 with the same D-cache clean law at apply and zero FMC contention. */
static uint32_t pat_buf[PAT_POOL][ENF_PAT_MAX_POINTS] ENF_SECTION_RAM_D1;
ENF_STATIC_ASSERT(sizeof(pat_buf) == ENF_PAT_POOL_BYTES,
                  pat_pool_is_the_ledgers_64k);
static DMA_Stream_TypeDef *const pat_streams[PAT_POOL] = {
    DMA2_Stream0, DMA2_Stream1, DMA2_Stream2, DMA2_Stream3
};
static uint8_t pat_inited;

static void pat_ensure_init(void)
{
    if (pat_inited) {
        return;
    }
    pat_inited = 1;
    /* DMA2's clock only: H743 has NO DMAMUX clock-enable bit (the mux
     * rides the DMA controllers' clock domain — Cube's MX_DMA_Init
     * never enables one either; his bench link error proved the point,
     * R151). __HAL_RCC_DMA2_CLK_ENABLE is a no-op when already on. */
    __HAL_RCC_DMA2_CLK_ENABLE();
}

static uint32_t pat_request_for(uint8_t tim_slot)
{
    switch (tim_slot) {
    case PWM_SLOT_TIM1:  return DMA_REQUEST_TIM1_UP;
    case PWM_SLOT_TIM16: return DMA_REQUEST_TIM16_UP;
    case PWM_SLOT_TIM17: return DMA_REQUEST_TIM17_UP;
    case PWM_SLOT_TIM5:  return DMA_REQUEST_TIM5_UP;
    default:             return 0u;    /* TIM12: no request exists */
    }
}

/* A DMAMUX update request may feed several DMA2 streams. Each stream
 * owns ONE compare register; the timer counter and update event are shared.
 * No update request is enabled until ALL held channels have been re-primed. */
static int8_t pat_find_output(uint8_t output)
{
    int8_t i;
    for (i = 0; i < PAT_POOL; i++) {
        if (pat_slots[i].used && pat_slots[i].output_idx == output) return i;
    }
    return -1;
}

static void pat_halt_slot(int8_t idx)
{
    PatSlot *s;
    int i, siblings = 0;
    if (idx < 0 || idx >= PAT_POOL) return;
    s = &pat_slots[idx];
    if (!s->used) return;
    (void)HAL_DMA_Abort(&s->hdma);
    s->used = 0;
    for (i = 0; i < PAT_POOL; i++) {
        if (pat_slots[i].used && pat_slots[i].tim_slot == s->tim_slot)
            siblings++;
    }
    if (!siblings) pwm_hw[s->output_idx].tim->DIER &= ~TIM_DIER_UDE;
}

static uint8_t pat_has_sibling(uint8_t tim_slot, uint32_t channel)
{
    int i;
    for (i = 0; i < PAT_POOL; i++)
        if (pat_slots[i].used && pat_slots[i].tim_slot == tim_slot
            && pat_slots[i].channel != channel) return 1u;
    return 0u;
}

static void pat_halt_channel(uint8_t tim_slot, uint32_t channel)
{
    int8_t i;
    pat_ensure_init();
    for (i = 0; i < PAT_POOL; i++) {
        if (pat_slots[i].used && pat_slots[i].tim_slot == tim_slot
            && pat_slots[i].channel == channel) {
            uint8_t old_output = pat_slots[i].output_idx;
            pat_halt_slot(i);
            pat_idle_mask &= (uint8_t)~(1u << old_output);
            /* TIM17 CH1/CH1N are distinct pins but ONE CCR: last
             * owner wins and the previous pin must be disabled. */
            if (pwm_hw[old_output].tim_slot == tim_slot
                && pwm_hw[old_output].channel == channel)
                (void)pwm_engine_stop(old_output);
        }
    }
}

static int port_pwm_pattern_apply_ex(void *ctx, uint8_t output,
                                     const uint32_t *table, uint16_t points,
                                     uint16_t psc, uint32_t arr, uint8_t dtg,
                                     uint8_t invert, uint16_t repeat_count,
                                     uint8_t hold_start)
{
    const PwmHw *hw;
    PatSlot *s;
    int8_t idx = -1;
    uint32_t chIdx;
    volatile uint32_t *ccr_reg;
    uint32_t i;
    uint32_t dma_words = 0u;
    (void)ctx;
    if (output >= ENF_PWM_OUTPUT_COUNT || table == NULL || points < 1u) {
        return -1;
    }
    hw = &pwm_hw[output];
    pat_ensure_init();
    /* reap any already-completed finite DMA_NORMAL slots first so their
     * DMA2 streams return to the pool immediately */
    for (i = 0; i < PAT_POOL; i++) {
        if (pat_slots[i].used && pat_slots[i].finite_mode && !pat_slots[i].held) {
            const DMA_Stream_TypeDef *st =
                (const DMA_Stream_TypeDef *)pat_slots[i].hdma.Instance;
            if (st == NULL || st->NDTR == 0u) {
                pat_idle_mask |= (uint8_t)(1u << pat_slots[i].output_idx);
                pat_halt_slot((int8_t)i);
            }
        }
    }
    /* One point needs no DMA. Never retune an active shared timer. */
    if (points == 1u && hold_start == 0u) {
        for (i = 0; i < PAT_POOL; i++)
            if (pat_slots[i].used && pat_slots[i].tim_slot == hw->tim_slot
                && pat_slots[i].channel != hw->channel)
                return -1;
    }
    /* one driver per channel: any pattern on THIS channel dies first */
    pat_halt_channel(hw->tim_slot, hw->channel);
    pat_idle_mask &= (uint8_t)~(1u << output);
    if (points == 1u && hold_start == 0u) {
        /* a 1-word pattern IS a static duty — no DMA claimed */
        return pwm_engine_apply(output, psc, arr, table[0], dtg, invert);
    }
    if (pat_request_for(hw->tim_slot) == 0u) {
        return -1;                      /* no DMA path (core guards too) */
    }
    if (repeat_count > 0u && points > 1u
            && ((uint32_t)repeat_count * (uint32_t)points) > ((uint32_t)ENF_PAT_MAX_POINTS + 1u)) {
        return -1;
    }
    /* A held group cannot take over a static PWM sibling: retuning its
     * shared counter would silently change that output's frequency. */
    if (hold_start) {
        uint8_t o;
        for (o = 0; o < ENF_PWM_OUTPUT_COUNT; o++) {
            if (o != output && pwm_hw[o].tim_slot == hw->tim_slot
                && (pwm_tim[hw->tim_slot].run_mask & (uint8_t)(1u << o))
                && pat_find_output(o) < 0
                && !(pat_idle_mask & (uint8_t)(1u << o)))
                return -1;
        }
    }
    /* Shared TIM1 channels are allowed only as held patterns with exactly
     * matching PSC/ARR; never reconfigure an actively ticking sibling. */
    for (i = 0; i < PAT_POOL; i++) {
        PatSlot *other = &pat_slots[i];
        if (other->used && other->tim_slot == hw->tim_slot) {
            if (!hold_start || !other->held || other->psc != psc
                || other->arr != arr || other->channel == hw->channel)
                return -1;
        }
    }
    for (i = 0; i < PAT_POOL; i++) {
        /* Try ALL four candidates before touching the pin. A different
         * peripheral may own a DMA2 stream even when LA is not running;
         * HAL_DMA_Init can also refuse a stale-enabled stream. Never call
         * DeInit on an enabled stream belonging to somebody else. */
        if (pat_slots[i].used || (pat_streams[i]->CR & DMA_SxCR_EN) != 0u
            || (la_running != 0u
                && (pat_streams[i] == la_stream_h || pat_streams[i] == la_stream_d)))
            continue;
        s = &pat_slots[i];
        if (points > 1u) {
            memset(&s->hdma, 0, sizeof(s->hdma));
            s->hdma.Instance = pat_streams[i];
            (void)HAL_DMA_DeInit(&s->hdma);
            if ((pat_streams[i]->CR & DMA_SxCR_EN) != 0u) continue;
            s->hdma.Init.Request = pat_request_for(hw->tim_slot);
            s->hdma.Init.Direction = DMA_MEMORY_TO_PERIPH;
            s->hdma.Init.PeriphInc = DMA_PINC_DISABLE;
            s->hdma.Init.MemInc = DMA_MINC_ENABLE;
            s->hdma.Init.PeriphDataAlignment = DMA_PDATAALIGN_WORD;
            s->hdma.Init.MemDataAlignment = DMA_MDATAALIGN_WORD;
            s->hdma.Init.Mode = (repeat_count == 0u) ? DMA_CIRCULAR : DMA_NORMAL;
            s->hdma.Init.Priority = DMA_PRIORITY_HIGH;
            s->hdma.Init.FIFOMode = DMA_FIFOMODE_DISABLE;
            if (HAL_DMA_Init(&s->hdma) != HAL_OK) continue;
        }
        idx = (int8_t)i;
        break;
    }
    if (idx < 0) return -1; /* all four streams genuinely unavailable */
    s = &pat_slots[idx];
    /* the static law first: clocks, pin, init, BDTR, CCR=T0, driven */
    if (pwm_engine_apply_mode(output, psc, arr, table[0], dtg, invert,
                              (uint8_t)(hold_start == 0u)) != 0) {
        return -1;
    }
    if (hold_start != 0u) {
        /* R189: freeze timer counter at CNT=0 while keeping CCxE/MOE active
         * so the pin sits cleanly on table[0] (the protocol idle level)
         * until ENF_CMD_PWM_SYNC_START releases all bus wires together. */
        hw->tim->CR1 &= ~TIM_CR1_CEN;
        hw->tim->CNT = 0u;
    }
    if (points == 1u) {
        s->tim_slot = hw->tim_slot;
        s->channel = hw->channel;
        s->output_idx = output;
        s->finite_mode = (repeat_count > 0u) ? 1u : 0u;
        s->held = (hold_start != 0u) ? 1u : 0u;
        s->used = 1u;
        s->psc = psc; s->arr = arr;
        s->first_ccr = table[0]; s->second_ccr = table[0];
        return 0;
    }
    chIdx = (hw->channel >> 2) & 0x3u;
    ccr_reg = (volatile uint32_t *)(&hw->tim->CCR1) + chIdx;
    /* preload ON for this channel (OCxPE: CCMR1 ch1/2, CCMR2 ch3/4) */
    if (chIdx < 2u) {
        hw->tim->CCMR1 |= (1u << (3u + 8u * chIdx));
    } else {
        hw->tim->CCMR2 |= (1u << (3u + 8u * (chIdx - 2u)));
    }
    /* deterministic start: active=T0 NOW (UG with the request still
     * off consumes no DMA beat), preload peeking T1; clear UIF from
     * the software UG so no stale update flag lingers when UDE arms. */
    hw->tim->DIER &= ~TIM_DIER_UDE;
    *ccr_reg = table[0];
    hw->tim->EGR = TIM_EGR_UG;
    hw->tim->SR &= ~TIM_SR_UIF;
    if (hold_start != 0u) {
        hw->tim->CNT = 0u;
    }
    *ccr_reg = table[1];
    if (repeat_count == 0u) {
        /* infinite loop: rotate-by-two buffer feeds T2..Tn-1,T0,T1 cyclically */
        for (i = 0; i < points; i++) {
            pat_buf[idx][i] = table[(i + 2u) % points];
        }
        dma_words = points;
    } else {
        /* R189 finite DMA_NORMAL burst (1x or Nx):
         * Period 0 plays active=seq[0], Period 1 plays preload=seq[1],
         * DMA feeds seq[2 .. M-1] + final idle_ccr=table[points-1] at seq[M]
         * (total dma_words = M - 1 <= ENF_PAT_MAX_POINTS). On UEV #M,
         * preload loads idle_ccr, DMA EN=0 in hardware, and the pin holds
         * the protocol idle state permanently with 0 ns CPU jitter. */
        uint32_t m_total = (uint32_t)repeat_count * (uint32_t)points;
        uint32_t idle_ccr = table[points - 1u];
        dma_words = m_total - 1u;
        for (i = 0; i < dma_words; i++) {
            uint32_t seq_k = i + 2u;
            pat_buf[idx][i] = (seq_k < m_total)
                            ? table[seq_k % (uint32_t)points]
                            : idle_ccr;
        }
    }
    SCB_CleanDCache_by_Addr((uint32_t *)pat_buf[idx],
                            (int32_t)(dma_words * 4u));
    s->tim_slot = hw->tim_slot;
    s->channel = hw->channel;
    s->output_idx = output;
    s->finite_mode = (repeat_count > 0u) ? 1u : 0u;
    s->held = (hold_start != 0u) ? 1u : 0u;
    s->used = 1;
    s->psc = psc; s->arr = arr;
    s->first_ccr = table[0]; s->second_ccr = table[1];
    if (HAL_DMA_Start(&s->hdma, (uint32_t)(uintptr_t)pat_buf[idx],
                      (uint32_t)(uintptr_t)ccr_reg, dma_words) != HAL_OK) {
        s->used = 0;
        s->held = 0;
        return -1;
    }
    if (!hold_start) hw->tim->DIER |= TIM_DIER_UDE;
    return 0;
}

static int port_pwm_pattern_apply(void *ctx, uint8_t output,
                                  const uint32_t *table, uint16_t points,
                                  uint16_t psc, uint32_t arr, uint8_t dtg,
                                  uint8_t invert)
{
    return port_pwm_pattern_apply_ex(ctx, output, table, points,
                                     psc, arr, dtg, invert, 0u, 0u);
}

static uint8_t port_pwm_pattern_sync_start(void *ctx, uint8_t output_mask)
{
    TIM_TypeDef *tims[PAT_POOL];
    uint8_t tim_count = 0u, started_mask = 0u;
    uint32_t i, k;
    (void)ctx;
    pat_ensure_init();
    /* Refuse a partial group BEFORE starting any wire. The same timer has
     * one UDE: leaving an unselected held sibling armed is unsafe. */
    for (i = 0; i < PAT_POOL; i++) {
        PatSlot *s = &pat_slots[i];
        if (!s->used) continue;
        if (s->held && (output_mask & (uint8_t)(1u << s->output_idx))) {
            for (k = 0; k < PAT_POOL; k++) {
                if (pat_slots[k].used && pat_slots[k].tim_slot == s->tim_slot
                    && (!pat_slots[k].held || !(output_mask & (uint8_t)(1u << pat_slots[k].output_idx))))
                    return 0u;
            }
        }
    }
    for (i = 0; i < PAT_POOL; i++) {
        PatSlot *s = &pat_slots[i];
        TIM_TypeDef *t;
        uint32_t ch;
        volatile uint32_t *ccr;
        if (!s->used || !s->held || !(output_mask & (uint8_t)(1u << s->output_idx))) continue;
        t = pwm_hw[s->output_idx].tim;
        ch = (s->channel >> 2) & 0x3u;
        ccr = (volatile uint32_t *)(&t->CCR1) + ch;
        t->DIER &= ~TIM_DIER_UDE;
        *ccr = s->first_ccr;
        for (k = 0; k < tim_count && tims[k] != t; k++) { }
        if (k == tim_count) tims[tim_count++] = t;
        started_mask |= (uint8_t)(1u << s->output_idx);
    }
    /* One software UG latches the initial compare for EVERY channel of a
     * timer. The next write preloads every channel's second compare. */
    for (k = 0; k < tim_count; k++) {
        tims[k]->CR1 &= ~TIM_CR1_CEN;
        tims[k]->CNT = 0u;
        tims[k]->EGR = TIM_EGR_UG;
        tims[k]->SR &= ~TIM_SR_UIF;
    }
    for (i = 0; i < PAT_POOL; i++) {
        PatSlot *s = &pat_slots[i];
        TIM_TypeDef *t;
        uint32_t ch;
        if (!(started_mask & (uint8_t)(1u << s->output_idx)) || !s->used) continue;
        t = pwm_hw[s->output_idx].tim;
        ch = (s->channel >> 2) & 0x3u;
        *((volatile uint32_t *)(&t->CCR1) + ch) = s->second_ccr;
        s->held = 0u;
    }
    for (k = 0; k < tim_count; k++) {
        tims[k]->CNT = 0u;
        tims[k]->SR &= ~TIM_SR_UIF;
        tims[k]->DIER |= TIM_DIER_UDE;
    }
    __DSB();
    for (k = 0; k < tim_count; k++) tims[k]->CR1 |= TIM_CR1_CEN;
    return started_mask;
}

static uint8_t port_pwm_pattern_is_running(void *ctx, uint8_t output)
{
    int8_t idx;
    PatSlot *s;
    const DMA_Stream_TypeDef *st;
    (void)ctx;
    if (output >= ENF_PWM_OUTPUT_COUNT) {
        return 0u;
    }
    pat_ensure_init();
    idx = pat_find_output(output);
    if (idx < 0 || idx >= PAT_POOL) {
        return 0u;
    }
    s = &pat_slots[idx];
    if (!s->used || s->output_idx != output) {
        return 0u;
    }
    if (s->held) {
        return 0u;
    }
    if (!s->finite_mode) {
        return 1u;
    }
    st = (const DMA_Stream_TypeDef *)s->hdma.Instance;
    if (st == NULL || st->NDTR == 0u) {
        /* DMA_NORMAL burst completed; pin already holds idle_ccr — release
         * the DMA2 stream back to the pool without parking the idle level. */
        pat_idle_mask |= (uint8_t)(1u << output);
        pat_halt_slot(idx); /* other channels may still own this timer's UDE */
        return 0u;
    }
    return 1u;
}

static int port_pwm_pattern_stop(void *ctx, uint8_t output)
{
    const PwmHw *hw;
    (void)ctx;
    if (output >= ENF_PWM_OUTPUT_COUNT) {
        return -1;
    }
    hw = &pwm_hw[output];
    pat_ensure_init();
    /* halts whatever pattern this output's TIMER carries, then the
     * normal park law for THIS output (its sibling keeps its own
     * driven/parked state — the CCER law) */
    pat_halt_channel(hw->tim_slot, hw->channel);
    pat_idle_mask &= (uint8_t)~(1u << output);
    return pwm_engine_stop(output);
}


/* ---- the legacy bring-up surface (P1f) — now shims onto output 7 -------
 * ENF_PWM_Setup keeps its original integer law (the bench's §12
 * numbers must not drift: 1 kHz -> PSC 3, ARR 59999, CCR 18000) and
 * simply drives the engine's TIM5/PH10 output with them. The first
 * SET_PWM for PH10 takes the pin over seamlessly (same handle). */
int ENF_PWM_Setup(uint32_t freq_hz, uint16_t duty)
{
    uint32_t psc, arr, ccr;

    if (freq_hz == 0u || freq_hz > 1000000u || duty > 100u) {
        return -1;
    }
    /* the 240 MHz law with the 16-bit registers: PSC covers the low
     * frequencies (1 kHz -> PSC 3, ARR 59999 — exact); PSC stays 0 above
     * ~3.7 kHz. CCR = duty x (ARR+1) / 100 (30% of 60000 = 18000). */
    psc = ENF_TIM_CLK / freq_hz / 65536u;
    arr = ENF_TIM_CLK / (psc + 1u) / freq_hz - 1u;
    ccr = ((uint32_t)duty * (arr + 1u)) / 100u;

    if (pwm_engine_apply(7u, (uint16_t)psc, arr, ccr, 0u, 0u) != 0) {
        return -1;
    }
    /* the boot/retune self-report (debug TEXT, R244g — the bench reads the
     * frequency/duty straight off the registers; the once-per-second diag
     * repeats them live). */
    ENF_DIAG("DBG pwm: TIM5.CR1=%08lx PSC=%lu ARR=%lu CCR1=%lu"
           " (freq = 240 MHz/(PSC+1)/(ARR+1), duty = CCR1/(ARR+1))\n",
           (unsigned long)TIM5->CR1, (unsigned long)TIM5->PSC,
           (unsigned long)TIM5->ARR, (unsigned long)TIM5->CCR1);
    return 0;
}

void ENF_PWM_Stop(void)
{
    if (!pwm_on) {
        return;
    }
    (void)pwm_engine_stop(7u);
}

/* ---- P1b (R247): DAC test tones — bring-up scaffolding, not protocol ---
 *
 * ENF has no signal generator yet, so the two DAC channels ARE the analog
 * reference for the ADC loopback (one wire: PA4 -> PA3). Self-contained
 * like the engine (runtime-config law): no CubeMX objects, and NO HAL_DAC
 * module dependency — that module may not even be compiled in this project,
 * so the tiny register set is driven directly while everything that CAN
 * drift (DMA, TIM) goes through the proven HAL_DMA/HAL_TIM paths the
 * engine already uses.
 *
 *   PA4 = DAC1_OUT1 : 50 Hz sine  (400-step table @ 20 kHz update)
 *   PA5 = DAC1_OUT2 : 100 Hz sine (200-step table @ 20 kHz update)
 *
 *   TIM7 (APB1 basic timer, 240 MHz clock — the sibling of the engine
 *   pacing timers TIM3/TIM6/TIM8; TIM5 belongs to the PWM block) TRGO
 *   paces BOTH channels at 20 kHz: same trigger,
 *   different table lengths -> 20000/400 = 50 Hz, 20000/200 = 100 Hz.
 *   DMA2_Stream6 (DMAMUX request DAC1_CH1 = 67) and DMA2_Stream7
 *   (DAC1_CH2 = 68 — the requests were verified against the real
 *   stm32h7xx_hal_dma.h, the -p1a lesson), circular memory->periph
 *   halfwords, flash tables into DHR12R1/DHR12R2 (~40 kB/s of traffic).
 *   (P1f: DMA1 S1/S4/S5 belong to the ADC engines, DMA2 S0..S5 to the
 *   logic capture — this block never touches them, and its conflict
 *   guard only claims S6/S7. The owner's CubeMX moved these from
 *   DMA1_Stream2/3 to DMA2_Stream6/7; the host stub and its battery
 *   were updated to match.)
 *   Amplitude: mid 2048 +/- 1750 counts = min 298 / max 3798 (~2.81 Vpp
 *   at VDDA 3.3 V) — inside the output buffer's linear range (buffer ON:
 *   MCR MODE = 000 per DAC_OUTPUTBUFFER_ENABLE = 0; ~0.2 V headroom per
 *   rail, full-scale would clip the tips).
 *
 * Shapes copied from the REAL headers (the -p1a build lesson — never from
 * memory again): DAC_TRIGGER_T7_TRGO = TSEL 0b0110 (TSEL1_2|TSEL1_1), the
 * channel-2 CR bits are the channel-1 bits << 16 (the HAL's own
 * __HAL_DAC_ENABLE idiom — channel-2 CMSIS bit names are not assumed),
 * DAC clock = RCC_APB1LENR.DAC12EN (register write: macro names drift).
 *
 * This is SCAFFOLDING for the analog bring-up only — the protocol DAC
 * (R211: 2 DAC + 16 PWM/latch) replaces it in its own epoch. Start/stop
 * are idempotent and conflict-guarded: a stream or the DAC already owned
 * by someone else aborts the start with an honest -1.
 */

#define ENF_DAC_TONE_HZ     20000u                    /* TIM7 update rate */
#define ENF_DAC_TIM7_ARR    ((ENF_TIM_CLK / ENF_DAC_TONE_HZ) - 1u)  /* 11999 */
#define ENF_DAC_CR_CH       ((DAC_CR_TSEL1_2 | DAC_CR_TSEL1_1) | \
                              DAC_CR_TEN1 | DAC_CR_DMAEN1)
#define ENF_DAC_MAX_RATE_HZ 24000000u                 /* 24 MS/s unbuffered DMA1+TIMx ceiling (240 MHz / 10) */
#ifndef DAC_MCR_HFSEL_0
#define DAC_MCR_HFSEL_0     (1u << 14)                /* RM0433: APB1 = 120 MHz (> 80 MHz) */
#endif
#ifndef DAC_MCR_HFSEL_Msk
#define DAC_MCR_HFSEL_Msk   (3u << 14)
#endif

static const uint16_t dac_sine_50[] = {
    2048, 2075, 2103, 2130, 2158, 2185, 2213, 2240, 2267, 2295, 2322, 2349,
    2376, 2403, 2430, 2457, 2483, 2510, 2536, 2563, 2589, 2615, 2641, 2667,
    2692, 2718, 2743, 2768, 2793, 2818, 2842, 2867, 2891, 2915, 2939, 2962,
    2986, 3009, 3032, 3054, 3077, 3099, 3121, 3142, 3163, 3185, 3205, 3226,
    3246, 3266, 3285, 3305, 3324, 3342, 3361, 3379, 3396, 3414, 3431, 3447,
    3464, 3480, 3495, 3511, 3526, 3540, 3554, 3568, 3582, 3595, 3607, 3620,
    3631, 3643, 3654, 3665, 3675, 3685, 3695, 3704, 3712, 3721, 3729, 3736,
    3743, 3750, 3756, 3762, 3767, 3772, 3776, 3781, 3784, 3787, 3790, 3793,
    3795, 3796, 3797, 3798, 3798, 3798, 3797, 3796, 3795, 3793, 3790, 3787,
    3784, 3781, 3776, 3772, 3767, 3762, 3756, 3750, 3743, 3736, 3729, 3721,
    3712, 3704, 3695, 3685, 3675, 3665, 3654, 3643, 3631, 3620, 3607, 3595,
    3582, 3568, 3554, 3540, 3526, 3511, 3495, 3480, 3464, 3447, 3431, 3414,
    3396, 3379, 3361, 3342, 3324, 3305, 3285, 3266, 3246, 3226, 3205, 3185,
    3163, 3142, 3121, 3099, 3077, 3054, 3032, 3009, 2986, 2962, 2939, 2915,
    2891, 2867, 2842, 2818, 2793, 2768, 2743, 2718, 2692, 2667, 2641, 2615,
    2589, 2563, 2536, 2510, 2483, 2457, 2430, 2403, 2376, 2349, 2322, 2295,
    2267, 2240, 2213, 2185, 2158, 2130, 2103, 2075, 2048, 2021, 1993, 1966,
    1938, 1911, 1883, 1856, 1829, 1801, 1774, 1747, 1720, 1693, 1666, 1639,
    1613, 1586, 1560, 1533, 1507, 1481, 1455, 1429, 1404, 1378, 1353, 1328,
    1303, 1278, 1254, 1229, 1205, 1181, 1157, 1134, 1110, 1087, 1064, 1042,
    1019,  997,  975,  954,  933,  911,  891,  870,  850,  830,  811,  791,
     772,  754,  735,  717,  700,  682,  665,  649,  632,  616,  601,  585,
     570,  556,  542,  528,  514,  501,  489,  476,  465,  453,  442,  431,
     421,  411,  401,  392,  384,  375,  367,  360,  353,  346,  340,  334,
     329,  324,  320,  315,  312,  309,  306,  303,  301,  300,  299,  298,
     298,  298,  299,  300,  301,  303,  306,  309,  312,  315,  320,  324,
     329,  334,  340,  346,  353,  360,  367,  375,  384,  392,  401,  411,
     421,  431,  442,  453,  465,  476,  489,  501,  514,  528,  542,  556,
     570,  585,  601,  616,  632,  649,  665,  682,  700,  717,  735,  754,
     772,  791,  811,  830,  850,  870,  891,  911,  933,  954,  975,  997,
    1019, 1042, 1064, 1087, 1110, 1134, 1157, 1181, 1205, 1229, 1254, 1278,
    1303, 1328, 1353, 1378, 1404, 1429, 1455, 1481, 1507, 1533, 1560, 1586,
    1613, 1639, 1666, 1693, 1720, 1747, 1774, 1801, 1829, 1856, 1883, 1911,
    1938, 1966, 1993, 2021
};

static const uint16_t dac_sine_100[] = {
    2048, 2103, 2158, 2213, 2267, 2322, 2376, 2430, 2483, 2536, 2589, 2641,
    2692, 2743, 2793, 2842, 2891, 2939, 2986, 3032, 3077, 3121, 3163, 3205,
    3246, 3285, 3324, 3361, 3396, 3431, 3464, 3495, 3526, 3554, 3582, 3607,
    3631, 3654, 3675, 3695, 3712, 3729, 3743, 3756, 3767, 3776, 3784, 3790,
    3795, 3797, 3798, 3797, 3795, 3790, 3784, 3776, 3767, 3756, 3743, 3729,
    3712, 3695, 3675, 3654, 3631, 3607, 3582, 3554, 3526, 3495, 3464, 3431,
    3396, 3361, 3324, 3285, 3246, 3205, 3163, 3121, 3077, 3032, 2986, 2939,
    2891, 2842, 2793, 2743, 2692, 2641, 2589, 2536, 2483, 2430, 2376, 2322,
    2267, 2213, 2158, 2103, 2048, 1993, 1938, 1883, 1829, 1774, 1720, 1666,
    1613, 1560, 1507, 1455, 1404, 1353, 1303, 1254, 1205, 1157, 1110, 1064,
    1019,  975,  933,  891,  850,  811,  772,  735,  700,  665,  632,  601,
     570,  542,  514,  489,  465,  442,  421,  401,  384,  367,  353,  340,
     329,  320,  312,  306,  301,  299,  298,  299,  301,  306,  312,  320,
     329,  340,  353,  367,  384,  401,  421,  442,  465,  489,  514,  542,
     570,  601,  632,  665,  700,  735,  772,  811,  850,  891,  933,  975,
    1019, 1064, 1110, 1157, 1205, 1254, 1303, 1353, 1404, 1455, 1507, 1560,
    1613, 1666, 1720, 1774, 1829, 1883, 1938, 1993
};

static DMA_HandleTypeDef hdma_dac1c1;
static DMA_HandleTypeDef hdma_dac1c2;
static TIM_HandleTypeDef  htim7;
/* R122 (his bench: the FIRST send broke the OTHER DAC): the tones
 * are per-channel state now — each with the timer that paces it
 * (0 = TIM7, 1 = TIM2; both start on TIM7). The retirement below
 * is SURGICAL: an AWG apply retires only ITS channel's tone, and
 * a survivor whose pacer the apply claims is re-paced to the free
 * timer (same 20 kHz integers — TIM7/TIM2 share the APB clock). */
static uint8_t            tones_on[2];
static uint8_t            tones_tim[2];

/* ---- R282m: the AWG engine (his «فاز اصلی» order) -----------------------
 * TWO independent channels, each with its OWN pacing timer:
 *   ch 0 (PA4/DAC1_OUT1): DMA2_Stream6 (req 67), TIM7 TRGO (TSEL 6 — the
 *                         proven TestTones path), CR = ENF_DAC_CR_CH
 *   ch 1 (PA5/DAC1_OUT2): DMA2_Stream7 (req 68), TIM2 TRGO (TSEL 2 =
 *                         DAC_CR_TSEL1_1 — TIM2 is owned by nobody in
 *                         this port; both TIM7 and TIM2 sit on APB1
 *                         whose timer clock is ENF_TIM_CLK, so the
 *                         host's ONE planner math (240 MHz, PSC/ARR) is
 *                         exact for BOTH). GPT build-fix 5 (his bench:
 *                         «DAC2 تقریباً صاف می‌شه»): this line said
 *                         "TSEL 1" and the bits below agreed — but on
 *                         the H7 TSEL 1 is TIM1 (a timer nobody in this
 *                         port starts), TIM2 is TSEL 2. The one-bit slip
 *                         selected a dead trigger: the AWG started TIM2,
 *                         its TRGO reached nothing, DMA never moved a
 *                         code, DOR2 froze — the pin sat FLAT while the
 *                         echo said RUNNING (the echo reports the
 *                         ENGINE's table, not the pin). The H7 TSEL
 *                         table, from ST's own header (the -p1a lesson
 *                         this file wrote and R282m broke): 0 NONE,
 *                         1 TIM1, 2 TIM2, 3 TIM4, 4 TIM5, 5 TIM6,
 *                         6 TIM7, 7 TIM8, 8 TIM15.
 * THE CLOCK LAW: the host sends the integers; fs = TIM_CLK/((PSC+1)(ARR+1))
 * and Fout = fs/N — exact when the plan is exact (the R229 law on wire).
 * THE BUFFER LAW (his order): awg_dma_buf is 2 x 4096 u16 = 16 KiB static,
 * 32-byte aligned (one full cache line); the apply COPIES the completed
 * table in, CLEANS the D-cache over exactly the used span (rounded up to
 * a line), and hands NDTR = N to the stream — the numbers are all here. */
/* Move awg_dma_buf from slow FMC SDRAM to zero-wait-state 240 MHz AXI SRAM
 * (.dma_buffer_d1, RAM_D1): at >= 1 MS/s DAC rates, SDRAM row-miss latency
 * plus DMA_PRIORITY_LOW caused DAC_SR_DMAUDR1/2 latches that halt all further
 * DAC DMA requests until cleared. */
#ifndef DAC_SR_DMAUDR1
#define DAC_SR_DMAUDR1 (1UL << 13)
#endif
#ifndef DAC_SR_DMAUDR2
#define DAC_SR_DMAUDR2 (1UL << 29)
#endif

static inline void dac_clear_sr_flags(uint32_t flags)
{
#ifdef STUB_STM32H7XX_HAL_H
    DAC1->SR &= ~flags;
#else
    DAC1->SR = flags;   /* hardware rc_w1: writing 1 clears the flag */
#endif
}

static uint16_t awg_dma_buf[2][ENF_DAC_MAX_POINTS] ENF_SECTION_RAM_D1;
ENF_STATIC_ASSERT(sizeof(awg_dma_buf) == ENF_AWG_POOL_BYTES,
                  awg_pool_is_the_ledgers_16k);
static uint8_t  awg_buf_mode[2] = { 2u, 2u }; /* 0=OFF, 1=ON, 2=Auto */
static uint16_t awg_points[2];  /* R118: each running channel's N (the SYNC restart re-arms NDTR with it) */
static TIM_HandleTypeDef htim2;
/* P1e: WHY a start is not running (0 = running/never refused) — the periodic
 * diag reports it so "NOT STARTED" never hides a silent refusal again. */
#define ENF_DAC_REFUSED_NONE 0u
#define ENF_DAC_REFUSED_TABLES 1u
#define ENF_DAC_REFUSED_DMA 2u
#define ENF_DAC_REFUSED_DAC 3u
static uint8_t dac_refused;

/* ---- R122: the surgical tone retirement ---------------------------------
 * The old takeover (TestTones_Stop: CR = 0, abort BOTH streams, stop
 * TIM7) ran on the first AWG apply of either channel — the other
 * pin's waveform died with it (his "first send breaks the other DAC;
 * the second send is fine" — the tones were already gone by then).
 * The law now: retirement touches ONE channel (its stream, its CR
 * field); a pacing timer stops only when its LAST tone leaves (and
 * never while an AWG channel owns it); and when an apply claims the
 * survivor's pacer (AWG ch0 takes TIM7) the survivor is re-paced to
 * the free timer first — same table, same 20 kHz — so its pin never
 * misses its song. The DBG line names every re-pace. */
static DMA_HandleTypeDef *const tone_hdma[2] = { &hdma_dac1c1, &hdma_dac1c2 };
static TIM_HandleTypeDef *const tone_htim[2] = { &htim7, &htim2 };
static TIM_TypeDef *const tone_timreg[2] = { TIM7, TIM2 };
static const uint16_t *const tone_table[2] = { dac_sine_50, dac_sine_100 };
/* the points per tone table (400/200 — the start's anchor check pins
 * the tables' sizeof to these numbers before any hardware moves) */
static const uint16_t tone_points[2] = { 400u, 200u };

/* one channel's whole CR footprint: the full TSEL field + TEN/DMAEN/EN */
static uint32_t tone_field_mask(uint8_t ch)
{
    return ((DAC_CR_TSEL1_0 | DAC_CR_TSEL1_1 | DAC_CR_TSEL1_2 | DAC_CR_TSEL1_3 |
             DAC_CR_TEN1 | DAC_CR_DMAEN1 | DAC_CR_EN1) << (16u * ch));
}

/* a tone channel's CR bits when paced by timer tim (EN included) */
static uint32_t tone_cr_bits(uint8_t ch, uint8_t tim)
{
    uint32_t bits = (tim == 0u) ? ENF_DAC_CR_CH
                                : (DAC_CR_TSEL1_1 | DAC_CR_TEN1 | DAC_CR_DMAEN1);
    return ((bits | DAC_CR_EN1) << (16u * ch));
}

static void tones_stop_timer_if_idle(uint8_t tim)
{
    if (!awg_on[tim] &&
        !(tones_on[0] && tones_tim[0] == tim) &&
        !(tones_on[1] && tones_tim[1] == tim)) {
        (void)HAL_TIM_Base_Stop(tone_htim[tim]);
    }
}

/* re-pace one tone to the other timer: the stream re-arms on the held
 * handle (Abort leaves it READY with the request config intact), the
 * CR field swaps TSEL, the new pacer starts with the tone integers
 * (PSC 0, ARR 11999 — ENF_DAC_TIM7_ARR is a RATE on the shared APB1
 * clock, exact on TIM2 as on TIM7). Stream armed BEFORE the trigger
 * source runs, the TestTones order — no DMA underrun window. */
static void tones_repace(uint8_t ch, uint8_t to_tim)
{
    TIM_HandleTypeDef *ht = tone_htim[to_tim];
    TIM_MasterConfigTypeDef mc;
    volatile uint32_t *dhr = (ch == 0u) ? &DAC1->DHR12R1 : &DAC1->DHR12R2;

    if (to_tim == 0u) {
        __HAL_RCC_TIM7_CLK_ENABLE();
    } else {
        __HAL_RCC_TIM2_CLK_ENABLE();
    }
    (void)HAL_DMA_Abort(tone_hdma[ch]);
    dac_clear_sr_flags((ch == 0u) ? DAC_SR_DMAUDR1 : DAC_SR_DMAUDR2);
    DAC1->CR = (DAC1->CR & ~tone_field_mask(ch)) | tone_cr_bits(ch, to_tim);
    (void)HAL_DMA_Start(tone_hdma[ch], (uint32_t)(uintptr_t)tone_table[ch],
                        (uint32_t)(uintptr_t)dhr, tone_points[ch]);
    memset(ht, 0, sizeof(*ht));
    ht->Instance = tone_timreg[to_tim];
    ht->Init.Prescaler = 0;
    ht->Init.CounterMode = TIM_COUNTERMODE_UP;
    ht->Init.Period = ENF_DAC_TIM7_ARR;      /* 20 kHz on either APB1 timer */
    ht->Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    ht->Init.RepetitionCounter = 0;
    ht->Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    (void)HAL_TIM_Base_Init(ht);
    mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
    mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
    (void)HAL_TIMEx_MasterConfigSynchronization(ht, &mc);
    (void)HAL_TIM_Base_Start(ht);
    tones_tim[ch] = to_tim;
    ENF_DIAG("DBG dac: ch%u tone RE-PACED to TIM%u (the AWG took its timer; the tone plays on)\n",
           (unsigned)ch, (to_tim == 0u) ? 7u : 2u);
}

/* retire ONE channel's tone: its stream aborts, its CR field clears —
 * the other channel's register image is not touched. awg_claims_tim
 * is the timer an incoming AWG apply is about to take (its channel
 * index), or -1 for a plain stop; a survivor paced by the claimed
 * timer is re-paced out of the apply's way first. */
static void tones_retire_channel(uint8_t ch, int awg_claims_tim)
{
    uint8_t tim, other;

    if (ch >= 2u || !tones_on[ch]) {
        return;
    }
    tim = tones_tim[ch];
    other = (uint8_t)(1u - ch);
    (void)HAL_DMA_Abort(tone_hdma[ch]);
    DAC1->CR &= ~tone_field_mask(ch);
    tones_on[ch] = 0;
    if (tones_on[other] && tones_tim[other] == tim &&
        awg_claims_tim == (int)tim) {
        tones_repace(other, (uint8_t)(1u - tim));
    }
    tones_stop_timer_if_idle(tim);
}

static uint8_t la_maxperf_on;  /* R174.12: 1 when competing DMA/SDRAM engines are quiesced */

int ENF_DAC_TestTones(void)
{
    GPIO_InitTypeDef gpio;
    TIM_MasterConfigTypeDef mc;
    uint32_t cr;

    if (tones_on[0] && tones_on[1]) {
        return 0;                             /* idempotent */
    }
    if (la_maxperf_on != 0u) {
        dac_refused = ENF_DAC_REFUSED_DMA;
        ENF_DIAG("DBG dac: REFUSED - LA Max-Performance owns DMA2\n");
        return -1;
    }
    /* R122: never stomp a live AWG — the tones would reconfigure its
     * streams under it (the mirror image of his first-send bug) */
    if (awg_on[0] || awg_on[1]) {
        dac_refused = ENF_DAC_REFUSED_DAC;
        ENF_DIAG("DBG dac: REFUSED - the AWG owns a channel (stop it first)\n");
        return -1;
    }
    /* a partial survivor (one tone retired by an AWG that has since
     * stopped): retire it cleanly and rebuild the pair below */
    tones_retire_channel(0u, -1);
    tones_retire_channel(1u, -1);
    /* self-check: the tables are GENERATED data — a corrupted build would
     * silently feed the ADC a garbage "reference", so their anchors (mid,
     * quarter-cycle peak, trough) are verified before any hardware moves.
     * mid 2048 +/- 1750: [100] = 3798, [300] = 298, [200] = 2048. */
    if (dac_sine_50[0] != 2048 || dac_sine_50[100] != 3798 ||
        dac_sine_50[200] != 2048 || dac_sine_50[300] != 298 ||
        dac_sine_100[0] != 2048 || dac_sine_100[50] != 3798 ||
        dac_sine_100[100] != 2048 || dac_sine_100[150] != 298 ||
        sizeof(dac_sine_50) / sizeof(dac_sine_50[0]) != 400u ||
        sizeof(dac_sine_100) / sizeof(dac_sine_100[0]) != 200u) {
        dac_refused = ENF_DAC_REFUSED_TABLES;
        ENF_DIAG("DBG dac: REFUSED - the table anchors are wrong\n");
        return -1;                            /* the tables are wrong — refuse */
    }
    /* THE BUS CLOCKS FIRST, the guards after (the -p1b board lesson):
     * reading a register on an UN_CLOCKED peripheral is undefined — if
     * the garbage showed an EN bit, the old order silently refused the
     * start and the tones never ran (the board then read a dead ~0.2 V
     * pin on every capture, whichever pin was wired). */
    __HAL_RCC_GPIOA_CLK_ENABLE();
    __HAL_RCC_DMA1_CLK_ENABLE();
    __HAL_RCC_TIM7_CLK_ENABLE();
    RCC->APB1LENR |= RCC_APB1LENR_DAC12EN;    /* register write (name drift) */
    (void)RCC->APB1LENR;                      /* enable-delay read-back */

    /* conflict guards — never stomp someone else's hardware (read over
     * CLOCKED registers only, and SAY so when they fire) */
    if ((DMA2_Stream6->CR & DMA_SxCR_EN) != 0u ||
        (DMA2_Stream7->CR & DMA_SxCR_EN) != 0u) {
        dac_refused = ENF_DAC_REFUSED_DMA;
        ENF_DIAG("DBG dac: REFUSED - a DMA2 stream is owned (S6=%08lx S7=%08lx)\n",
               (unsigned long)DMA2_Stream6->CR,
               (unsigned long)DMA2_Stream7->CR);
        return -1;
    }
    if ((DAC1->CR & (DAC_CR_EN1 | (DAC_CR_EN1 << 16))) != 0u) {
        dac_refused = ENF_DAC_REFUSED_DAC;
        ENF_DIAG("DBG dac: REFUSED - the DAC is owned (CR=%08lx)\n",
               (unsigned long)DAC1->CR);
        return -1;                            /* a DAC channel is in use */
    }

    /* PA4 + PA5 -> analog (DAC1_OUT1 / DAC1_OUT2) */
    gpio.Pin = GPIO_PIN_4 | GPIO_PIN_5;
    gpio.Mode = GPIO_MODE_ANALOG;
    gpio.Pull = GPIO_NOPULL;
    HAL_GPIO_Init(GPIOA, &gpio);

    /* the two streams: flash tables -> DHR12Rx, circular halfwords */
    memset(&hdma_dac1c1, 0, sizeof(hdma_dac1c1));
    hdma_dac1c1.Instance = DMA2_Stream6; // CubeMX: DMA2_Stream6 — جدا از DMA1_ADC (Stream1/4/5) و LA (0..5) برای عدم تداخل
    hdma_dac1c1.Init.Request = DMA_REQUEST_DAC1_CH1;          /* 67 */
    hdma_dac1c1.Init.Direction = DMA_MEMORY_TO_PERIPH;
    hdma_dac1c1.Init.PeriphInc = DMA_PINC_DISABLE;
    hdma_dac1c1.Init.MemInc = DMA_MINC_ENABLE;
    hdma_dac1c1.Init.PeriphDataAlignment = DMA_PDATAALIGN_HALFWORD;
    hdma_dac1c1.Init.MemDataAlignment = DMA_MDATAALIGN_HALFWORD;
    hdma_dac1c1.Init.Mode = DMA_CIRCULAR;
    hdma_dac1c1.Init.Priority = DMA_PRIORITY_HIGH; // CubeMX: HIGH — شما گذاشتید HIGH، هماهنگ با .ioc
    hdma_dac1c1.Init.FIFOMode = DMA_FIFOMODE_DISABLE; // CubeMX: DISABLE — شما درست گفتید FIFO برای DAC لازم نیست
    hdma_dac1c1.Init.FIFOThreshold = DMA_FIFO_THRESHOLD_HALFFULL;
    hdma_dac1c1.Init.MemBurst = DMA_MBURST_SINGLE;
    hdma_dac1c1.Init.PeriphBurst = DMA_PBURST_SINGLE;
    if (HAL_DMA_Init(&hdma_dac1c1) != HAL_OK) {
        return -1;
    }

    memset(&hdma_dac1c2, 0, sizeof(hdma_dac1c2));
    hdma_dac1c2.Instance = DMA2_Stream7; // CubeMX: DMA2_Stream7 — جفت DAC1_CH1
    hdma_dac1c2.Init.Request = DMA_REQUEST_DAC1_CH2;          /* 68 */
    hdma_dac1c2.Init.Direction = DMA_MEMORY_TO_PERIPH;
    hdma_dac1c2.Init.PeriphInc = DMA_PINC_DISABLE;
    hdma_dac1c2.Init.MemInc = DMA_MINC_ENABLE;
    hdma_dac1c2.Init.PeriphDataAlignment = DMA_PDATAALIGN_HALFWORD;
    hdma_dac1c2.Init.MemDataAlignment = DMA_MDATAALIGN_HALFWORD;
    hdma_dac1c2.Init.Mode = DMA_CIRCULAR;
    hdma_dac1c2.Init.Priority = DMA_PRIORITY_HIGH; // CubeMX: HIGH — مثل DAC1
    hdma_dac1c2.Init.FIFOMode = DMA_FIFOMODE_DISABLE; // CubeMX: DISABLE
    hdma_dac1c2.Init.FIFOThreshold = DMA_FIFO_THRESHOLD_HALFFULL;
    hdma_dac1c2.Init.MemBurst = DMA_MBURST_SINGLE;
    hdma_dac1c2.Init.PeriphBurst = DMA_PBURST_SINGLE;
    if (HAL_DMA_Init(&hdma_dac1c2) != HAL_OK) {
        return -1;
    }

    /* DAC: both channels normal mode, buffer ON (MCR MODE = 000), HFSEL=01 (APB1=120 MHz > 80 MHz),
     * TIM7-TRGO triggered, DMA armed BEFORE the trigger source runs so the
     * first trigger finds the streams ready (no DMA underrun). */
    if (DAC1->MCR != DAC_MCR_HFSEL_0) {
        DAC1->MCR = DAC_MCR_HFSEL_0;          /* R118 write-once law */
    }
    dac_clear_sr_flags(DAC_SR_DMAUDR1 | DAC_SR_DMAUDR2);
    cr = ENF_DAC_CR_CH | (ENF_DAC_CR_CH << 16);   /* channel 2 = ch1 << 16 */
    DAC1->CR = cr;

    if (HAL_DMA_Start(&hdma_dac1c1, (uint32_t)(uintptr_t)dac_sine_50,
                      (uint32_t)(uintptr_t)&DAC1->DHR12R1,
                      sizeof(dac_sine_50) / sizeof(dac_sine_50[0])) != HAL_OK) {
        return -1;
    }
    if (HAL_DMA_Start(&hdma_dac1c2, (uint32_t)(uintptr_t)dac_sine_100,
                      (uint32_t)(uintptr_t)&DAC1->DHR12R2,
                      sizeof(dac_sine_100) / sizeof(dac_sine_100[0])) != HAL_OK) {
        return -1;
    }
    DAC1->CR = cr | DAC_CR_EN1 | (DAC_CR_EN1 << 16);   /* channels ON */

    /* TIM7: one TRGO every 50 us (the same pacing shape as the engine's
     * TIM6 — ARR = 240 MHz / 20 kHz - 1 = 11999, PSC = 0) */
    memset(&htim7, 0, sizeof(htim7));
    htim7.Instance = TIM7;
    htim7.Init.Prescaler = 0;
    htim7.Init.CounterMode = TIM_COUNTERMODE_UP;
    htim7.Init.Period = ENF_DAC_TIM7_ARR;
    htim7.Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    htim7.Init.RepetitionCounter = 0;
    htim7.Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    if (HAL_TIM_Base_Init(&htim7) != HAL_OK) {
        return -1;
    }
    mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
    mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
    if (HAL_TIMEx_MasterConfigSynchronization(&htim7, &mc) != HAL_OK) {
        return -1;
    }
    if (HAL_TIM_Base_Start(&htim7) != HAL_OK) {
        return -1;
    }

    tones_on[0] = 1; tones_on[1] = 1;         /* R122: per-channel state */
    tones_tim[0] = 0; tones_tim[1] = 0;       /* both paced by TIM7 */
    dac_refused = ENF_DAC_REFUSED_NONE;

    /* the boot self-report (debug TEXT, R244g): read it once with the
     * terminal open and the DAC question is settled —
     *   CR   : both channels must show TEN|TSEL(6)|DMAEN|EN
     *   SR   : must be 0 (bits 13/29 = a DMA underrun happened)
     *   DOR1/2: the LIVE outputs — a running tone reads mid-scale-ish
     *          (2048 +/- 1750 walked by TIM7), a dead one reads 0
     *   S6/S7: the table cursors — must have stepped off 400/200
     *   TIM7 : CR1 bit0 = CEN, CNT counting (20 kHz) */
    HAL_Delay(3);                             /* ~60 tone updates at 20 kHz */
    ENF_DIAG("DBG dac: CR=%08lx SR=%08lx DOR1=%lu DOR2=%lu S6=%lu S7=%lu"
           " TIM7.CR1=%08lx TIM7.CNT=%lu\n",
           (unsigned long)DAC1->CR, (unsigned long)DAC1->SR,
           (unsigned long)DAC1->DOR1, (unsigned long)DAC1->DOR2,
           (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c1),
           (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c2),
           (unsigned long)TIM7->CR1, (unsigned long)TIM7->CNT);
    return 0;
}

void ENF_DAC_TestTones_Stop(void)
{
    /* R122: surgical — each tone retires alone (its stream, its CR
     * field, its pacer stops only when its last tone leaves it);
     * an AWG channel sharing the package is never silenced here.
     * NON-CORRUPTION LAW (his first-send report): DAC1->CR is never
     * zeroed wholesale on any DAC path anymore. */
    tones_retire_channel(0u, -1);
    tones_retire_channel(1u, -1);
}

/* ---- R282m: the port's AWG hooks (ENF_Port.dac_apply / dac_stop) -------- */

/* the per-channel hardware map: stream, request, DHR register, trigger CR
 * bits (TEN|DMAEN|TSEL), the pacing timer and its clock enable */
static int port_dac_stop(void *ctx, uint8_t channel);

static DMA_Stream_TypeDef *const awg_stream[2] = { DMA2_Stream6, DMA2_Stream7 }; // CubeMX: DMA2_Stream6/7
static uint32_t const awg_dmareq[2] = { DMA_REQUEST_DAC1_CH1, DMA_REQUEST_DAC1_CH2 };
static volatile uint32_t *const awg_dhr[2] = { &DAC1->DHR12R1, &DAC1->DHR12R2 };
/* ch0 = TIM7 TRGO (TSEL 6, the bench-proven bits); ch1 = TIM2 TRGO
 * (TSEL 2 = DAC_CR_TSEL1_1, written in the TSEL1 field then shifted 16
 * into TSEL2 — the same twin trick TestTones used for the whole CR).
 * GPT build-fix 5: ch1 said TSEL1_0 = TIM1 on the H7 — a dead trigger
 * (nobody starts TIM1); the pin sat flat with the echo saying RUNNING.
 * TIM2 is TSEL1_1 (the H7's own table, above). */
static uint32_t const awg_cr_bits[2] = {
    ENF_DAC_CR_CH,
    ((DAC_CR_TSEL1_1) | DAC_CR_TEN1 | DAC_CR_DMAEN1) << 16
};
static TIM_TypeDef *const awg_tim[2] = { TIM7, TIM2 };
static TIM_HandleTypeDef *awg_htim[2];

static void port_dac_set_buffer(void *ctx, uint8_t channel, uint8_t buffer_mode)
{
    uint8_t mode = (buffer_mode <= 2u) ? buffer_mode : 2u;
    (void)ctx;
    if (channel >= 2u) {
        return;
    }
    awg_buf_mode[channel] = mode;
    if (awg_on[channel] && mode != 2u) {
        uint32_t want_mode = (mode == 0u) ? (0x2u << (16u * channel)) : 0u;
        uint32_t mode_mask = (0x7u << (16u * channel));
        uint32_t mcr_mask = mode_mask | DAC_MCR_HFSEL_Msk;
        uint32_t mcr_want = want_mode | DAC_MCR_HFSEL_0;
        if ((DAC1->MCR & mcr_mask) != mcr_want) {
            DAC1->MCR = (DAC1->MCR & ~mcr_mask) | mcr_want;
        }
    }
}

static int port_dac_apply(void *ctx, uint8_t channel, const uint16_t *codes,
                          uint16_t points, uint16_t psc, uint16_t arr)
{
    DMA_HandleTypeDef *h;
    TIM_HandleTypeDef *ht;
    uint32_t span, fs_hz, div_total;
    uint32_t want_mode, mode_mask, mcr_mask, mcr_want;
    int bypass_buf;
    uint16_t k;

    (void)ctx;
    if (la_maxperf_on != 0u) {
        return -1;
    }
    if (channel >= 2u || codes == NULL || points < 16u) {
        return -1;
    }
    /* the host's plan is the law here. R282aa (his bench: the editor let
     * him program > 20 kHz but the pin kept the OLD tone — «یه فرکانس به
     * شدت پرت ... شدت ضعیف میشه»): the 1 Msps REFUSAL that lived here was
     * the second wall, the port's own — the host lifted its editor wall
     * (R282y) and every plan above fs = 1 MHz died HERE instead, silently
     * keeping the previous program running. The 1 Msps number is the
     * OUTPUT BUFFER's settle spec (AN4566: ~1.7 us for a full-scale step),
     * NOT a pacing limit — above 1 MS/s we bypass this channel's output
     * buffer (MODE=010) and keep HFSEL=01 for APB1=120 MHz up to the
     * 24 MS/s DMA1/TIMx ceiling. The real hardware guards stay: NDTR is
     * 16-bit, the table is 16..4096, and fs <= ENF_DAC_MAX_RATE_HZ. */
    if (points > 4096u) {
        return -1;
    }
    div_total = (uint32_t)(psc + 1u) * (uint32_t)(arr + 1u);
    if (div_total == 0u) {
        return -1;
    }
    fs_hz = ENF_TIM_CLK / div_total;
    if (fs_hz > ENF_DAC_MAX_RATE_HZ) {
        ENF_DIAG("DBG awg: REFUSED ch%u - fs=%lu Hz exceeds 24 MS/s DMA1/DAC ceiling\n",
                 (unsigned)channel, (unsigned long)fs_hz);
        return -1;
    }

    /* R122: retire ONLY this channel's boot tone (the old global
     * stop silenced the other pin on the first send — his bench).
     * A surviving twin tone keeps playing, re-paced when this apply
     * claims its timer. The AWG timer index equals the channel
     * index (ch0 = TIM7, ch1 = TIM2). */
    if (tones_on[channel]) {
        tones_retire_channel(channel, (int)channel);
    }
    /* a re-apply of a running AWG channel: park it first (clean restart) */
    if (awg_on[channel]) {
        (void)port_dac_stop(ctx, channel);
    }

    /* THE BUS CLOCKS FIRST, the guards after (the -p1b board lesson) */
    __HAL_RCC_GPIOA_CLK_ENABLE();
    __HAL_RCC_DMA1_CLK_ENABLE();
    if (channel == 0u) {
        __HAL_RCC_TIM7_CLK_ENABLE();
    } else {
        __HAL_RCC_TIM2_CLK_ENABLE();
    }
    RCC->APB1LENR |= RCC_APB1LENR_DAC12EN;
    (void)RCC->APB1LENR;

    /* guards: a stream/DAC-channel/timer owned by someone else (not us,
     * not just-stopped TestTones) is an honest refusal, never a stomp */
    if ((awg_stream[channel]->CR & DMA_SxCR_EN) != 0u) {
        ENF_DIAG("DBG awg: REFUSED ch%u - the stream is owned\n", (unsigned)channel);
        return -1;
    }
    if (channel == 0u) {
        if ((DAC1->CR & (DAC_CR_TEN1 | DAC_CR_DMAEN1)) != 0u) {
            ENF_DIAG("DBG awg: REFUSED ch0 - the DAC channel is owned (CR=%08lx)\n",
                   (unsigned long)DAC1->CR);
            return -1;
        }
        if ((TIM7->CR1 & TIM_CR1_CEN) != 0u) {
            ENF_DIAG("DBG awg: REFUSED ch0 - TIM7 is owned\n");
            return -1;
        }
    } else {
        if ((DAC1->CR & ((DAC_CR_TEN1 | DAC_CR_DMAEN1) << 16)) != 0u) {
            ENF_DIAG("DBG awg: REFUSED ch1 - the DAC channel is owned (CR=%08lx)\n",
                   (unsigned long)DAC1->CR);
            return -1;
        }
        if ((TIM2->CR1 & TIM_CR1_CEN) != 0u) {
            ENF_DIAG("DBG awg: REFUSED ch1 - TIM2 is owned\n");
            return -1;
        }
    }

    /* PA4 + PA5 -> analog (both pins, the TestTones law — the idle twin
     * parks at whatever its DOR holds, no digital driver fights it) */
    {
        GPIO_InitTypeDef gpio;
        gpio.Pin = GPIO_PIN_4 | GPIO_PIN_5;
        gpio.Mode = GPIO_MODE_ANALOG;
        gpio.Pull = GPIO_NOPULL;
        HAL_GPIO_Init(GPIOA, &gpio);
    }

    /* copy the completed table into the DMA buffer, then CLEAN the
     * D-cache over exactly the used span — the bytes the CPU just wrote
     * must reach SRAM before the DMA reads them (his cache order). The
     * buffer is 32-byte aligned; the span rounds UP to a full line (a
     * clean never corrupts: it only writes back). */
    for (k = 0; k < points; k++) {
        awg_dma_buf[channel][k] = codes[k];
    }
    span = ((uint32_t)points * 2u + 31u) & ~31u;
    if (span > (uint32_t)ENF_DAC_MAX_POINTS * 2u) {
        span = (uint32_t)ENF_DAC_MAX_POINTS * 2u;
    }
    SCB_CleanDCache_by_Addr((uint32_t *)awg_dma_buf[channel], (int32_t)span);

    /* the stream: our buffer -> DHR12Rx, circular halfwords, NDTR = N */
    h = (channel == 0u) ? &hdma_dac1c1 : &hdma_dac1c2;
    memset(h, 0, sizeof(*h));
    h->Instance = awg_stream[channel];
    h->Init.Request = awg_dmareq[channel];
    h->Init.Direction = DMA_MEMORY_TO_PERIPH;
    h->Init.PeriphInc = DMA_PINC_DISABLE;
    h->Init.MemInc = DMA_MINC_ENABLE;
    h->Init.PeriphDataAlignment = DMA_PDATAALIGN_HALFWORD;
    h->Init.MemDataAlignment = DMA_MDATAALIGN_HALFWORD;
    h->Init.Mode = DMA_CIRCULAR;
    h->Init.Priority = DMA_PRIORITY_VERY_HIGH;
    h->Init.FIFOMode = DMA_FIFOMODE_ENABLE;
    h->Init.FIFOThreshold = DMA_FIFO_THRESHOLD_HALFFULL;
    h->Init.MemBurst = DMA_MBURST_SINGLE;
    h->Init.PeriphBurst = DMA_PBURST_SINGLE;
    if (HAL_DMA_Init(h) != HAL_OK) {
        return -1;
    }
    dac_clear_sr_flags((channel == 0u) ? DAC_SR_DMAUDR1 : DAC_SR_DMAUDR2);
    if (HAL_DMA_Start(h, (uint32_t)(uintptr_t)awg_dma_buf[channel],
                      (uint32_t)(uintptr_t)awg_dhr[channel], points) != HAL_OK) {
        return -1;                          /* NDTR = points (16..4096) */
    }

    /* DAC: normal mode + high-frequency interface mode (HFSEL=01 for APB1=120MHz > 80MHz).
     * Buffer policy (awg_buf_mode[channel]):
     *   0 = explicitly OFF -> MODE=010 (bypass internal buffer, R_DAC ~13k)
     *   1 = explicitly ON  -> MODE=000 (internal output buffer enabled)
     *   2 = Auto (legacy)  -> ON for fs <= 1 MS/s, bypassed (MODE=010) for fs > 1 MS/s */
    if (awg_buf_mode[channel] == 0u) {
        bypass_buf = 1;
    } else if (awg_buf_mode[channel] == 1u) {
        bypass_buf = 0;
    } else {
        bypass_buf = (fs_hz > 1000000u) ? 1 : 0;
    }
    want_mode = bypass_buf ? (0x2u << (16u * channel)) : 0u;
    mode_mask = (0x7u << (16u * channel));
    mcr_mask = mode_mask | DAC_MCR_HFSEL_Msk;
    mcr_want = want_mode | DAC_MCR_HFSEL_0;
    if ((DAC1->MCR & mcr_mask) != mcr_want) {
        DAC1->MCR = (DAC1->MCR & ~mcr_mask) | mcr_want;
    }
    DAC1->CR = (DAC1->CR & ~awg_cr_bits[channel]) | awg_cr_bits[channel];
    DAC1->CR |= (channel == 0u) ? DAC_CR_EN1 : (DAC_CR_EN1 << 16);

    /* the pacing timer: the HOST's PSC/ARR verbatim. PSC is shadowed —
     * the UG event force-loads it and zeroes CNT (one premature TRGO
     * merely pre-latches code[0], harmless). */
    ht = (channel == 0u) ? &htim7 : &htim2;
    awg_htim[channel] = ht;
    memset(ht, 0, sizeof(*ht));
    ht->Instance = awg_tim[channel];
    ht->Init.Prescaler = psc;
    ht->Init.CounterMode = TIM_COUNTERMODE_UP;
    ht->Init.Period = arr;
    ht->Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    ht->Init.RepetitionCounter = 0;
    ht->Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    if (HAL_TIM_Base_Init(ht) != HAL_OK) {
        return -1;
    }
    {
        TIM_MasterConfigTypeDef mc;
        mc.MasterOutputTrigger = TIM_TRGO_UPDATE;
        mc.MasterSlaveMode = TIM_MASTERSLAVEMODE_DISABLE;
        if (HAL_TIMEx_MasterConfigSynchronization(ht, &mc) != HAL_OK) {
            return -1;
        }
    }
    awg_tim[channel]->EGR = TIM_EGR_UG;     /* force-load PSC, CNT = 0 */
    if (HAL_TIM_Base_Start(ht) != HAL_OK) {
        return -1;
    }

    awg_on[channel] = 1;
    awg_fs_hz[channel] = fs_hz;
    awg_points[channel] = points;   /* R118: the SYNC restart re-arms with this N */
    /* the self-report (his حساب‌ها — every number the engine runs on) */
    ENF_DIAG("DBG awg: ch%u START N=%u PSC=%u ARR=%u fs=%lu Hz Fout=%lu Hz"
           " (Fs/N) NDTR=%u DOR=%lu TIMx_CNT=%lu BUF=%s%s\n",
           (unsigned)channel, (unsigned)points, (unsigned)psc, (unsigned)arr,
           (unsigned long)fs_hz,
           (unsigned long)(fs_hz / points),
           (unsigned)__HAL_DMA_GET_COUNTER(h),
           (unsigned long)((channel == 0u) ? DAC1->DOR1 : DAC1->DOR2),
           (unsigned long)awg_tim[channel]->CNT,
           bypass_buf ? "OFF(010)" : "ON(000)",
           (fs_hz > 1000000u)
               ? (bypass_buf
                   ? " [!] above the DAC's 1 Msps settle spec (AN4566) - output buffer bypassed (MODE=010, HFSEL=01)"
                   : " [!] above 1 Msps with output buffer ON (MODE=000) - ~1.7 us buffer slew limits step swing")
               : "");
    return 0;
}

int port_dac_stop(void *ctx, uint8_t channel)
{
    (void)ctx;
    if (channel >= 2u) {
        return -1;
    }
    /* Explicit STOP also parks the boot reference tone on this pin. The
     * protocol cannot infer tone ownership from its uploaded-table state. */
    if (tones_on[channel]) {
        tones_retire_channel(channel, -1);
    }
    if (!awg_on[channel]) {
        return 0;                            /* idempotent */
    }
    (void)HAL_TIM_Base_Stop(awg_htim[channel]);   /* pacing off first */
    (void)HAL_DMA_Abort((channel == 0u) ? &hdma_dac1c1 : &hdma_dac1c2);
    /* clear ONLY this channel's TEN/DMAEN/TSEL/EN (the other channel's
     * live bits ride along untouched — read-modify-write) */
    if (channel == 0u) {
        DAC1->CR &= ~(ENF_DAC_CR_CH | DAC_CR_EN1);
    } else {
        DAC1->CR &= ~(awg_cr_bits[1] | (DAC_CR_EN1 << 16));
    }
    awg_on[channel] = 0;
    awg_fs_hz[channel] = 0;
    awg_points[channel] = 0;
    ENF_DIAG("DBG awg: ch%u STOP (CR=%08lx)\n",
           (unsigned)channel, (unsigned long)DAC1->CR);
    return 0;
}

/* ---- R118: the SYNC hook — PHASE IS A COMMAND ---------------------------
 * His bench: two channels applied seconds apart (A, then B) ran at an
 * arbitrary relative phase — each apply starts its OWN timer at its
 * own wall instant. The sync restarts every RUNNING channel from
 * sample 0 at one instant: stop both timers, abort + re-arm both DMA
 * streams at the buffer start (NDTR = the remembered N), zero both
 * counters (UG also re-latches the prescaler — one TRGO merely
 * pre-latches code[0], the apply path's own law), then start both
 * timers back-to-back. The residual skew is NOT measured here (one HAL
 * start call separates the enables); this is not a hardware-simultaneous
 * trigger. A stopped
 * channel is never started (silence stays silent); TestTones-owned
 * hardware has awg_on clear, so tones are never stomped either.
 * The DAC CR is untouched (TEN/DMAEN/EN keep the channels' config —
 * only the DMA cursors and the timer phases restart). Returns the
 * restarted mask, or -1 if a re-arm fails (that channel then sits
 * stopped with awg_on cleared — the DBG line names it). */
int port_dac_sync_all(void *ctx)
{
    int mask = 0;
    int ch;
    (void)ctx;
    for (ch = 0; ch < 2; ch++) {
        if (awg_on[ch] && awg_points[ch] > 0u) {
            (void)HAL_TIM_Base_Stop(awg_htim[ch]);   /* pacing off first (the stop law) */
            (void)HAL_DMA_Abort((ch == 0) ? &hdma_dac1c1 : &hdma_dac1c2);
            mask |= (1 << ch);
        }
    }
    if (mask == 0) {
        ENF_DIAG("DBG awg: SYNC - nothing running (mask 0)\n");
        return 0;
    }
    for (ch = 0; ch < 2; ch++) {
        if ((mask & (1 << ch)) != 0) {
            DMA_HandleTypeDef *h = (ch == 0) ? &hdma_dac1c1 : &hdma_dac1c2;
            dac_clear_sr_flags((ch == 0) ? DAC_SR_DMAUDR1 : DAC_SR_DMAUDR2);
            if (HAL_DMA_Start(h, (uint32_t)(uintptr_t)awg_dma_buf[ch],
                              (uint32_t)(uintptr_t)awg_dhr[ch],
                              awg_points[ch]) != HAL_OK) {
                awg_on[ch] = 0;
                awg_fs_hz[ch] = 0;
                awg_points[ch] = 0;
                dac_rearm_failures[ch]++;
                ENF_DIAG("DBG awg: SYNC ch%d re-arm REFUSED (channel stopped)\n", ch);
                return -1;
            }
            awg_tim[ch]->EGR = TIM_EGR_UG;          /* CNT = 0 — the phase origin */
        }
    }
    for (ch = 0; ch < 2; ch++) {
        if ((mask & (1 << ch)) != 0) {
            (void)HAL_TIM_Base_Start(awg_htim[ch]); /* back-to-back: one call of skew */
        }
    }
    ENF_DIAG("DBG awg: SYNC mask=%d (both tables reset; timers enabled back-to-back, not hardware-simultaneous)\n", mask);
    return mask;
}

/* On STM32H743, a latched DAC_SR_DMAUDRx halts all subsequent DMA requests on
 * that channel until cleared by writing 1 and re-arming the DMA/trigger.
 * If both AWGs are playing, restarting ONLY the underrun channel changes its
 * relative phase by the arbitrary polling latency. Restart the pair from
 * their common table origin instead. Count only channels whose latch was
 * observed; do not pretend the already-affected analog samples were intact. */
static void dac_poll_recover(void)
{
    uint32_t sr;
    uint8_t ch;
    if (!awg_on[0] && !awg_on[1] && !tones_on[0] && !tones_on[1]) {
        return;
    }
    sr = DAC1->SR;
    if ((sr & (DAC_SR_DMAUDR1 | DAC_SR_DMAUDR2)) == 0u) {
        return;
    }
#if !defined(ENF_PROF_DISABLE)
    if (ENF_DeviceInstance.streaming && adc_profile_epoch_valid) {
        uint64_t observed_us = port_now_us(NULL); /* poll observation, not latch time */
        if ((sr & DAC_SR_DMAUDR1) != 0u)
            adc_profile_elapsed(ENF_PROF_DAC_UNDERRUN_CH1_MS, observed_us);
        if ((sr & DAC_SR_DMAUDR2) != 0u)
            adc_profile_elapsed(ENF_PROF_DAC_UNDERRUN_CH2_MS, observed_us);
    }
#endif
    if (awg_on[0] && awg_on[1] && awg_points[0] > 0u && awg_points[1] > 0u) {
        if ((sr & DAC_SR_DMAUDR1) != 0u) dac_underruns[0]++;
        if ((sr & DAC_SR_DMAUDR2) != 0u) dac_underruns[1]++;
        /* port_dac_sync_all stops BOTH pacers before touching either DMA;
         * its re-arm clears both underrun latches. The pin output between
         * the latch and this poll is untrusted, but post-recovery the two
         * tables again start from the same commanded origin. */
        (void)port_dac_sync_all(NULL);
        return;
    }
    for (ch = 0u; ch < 2u; ch++) {
        uint32_t mask = (ch == 0u) ? DAC_SR_DMAUDR1 : DAC_SR_DMAUDR2;
        if ((sr & mask) == 0u) {
            continue;
        }
        dac_underruns[ch]++;
        if (awg_on[ch] && awg_htim[ch] != NULL && awg_points[ch] > 0u) {
            DMA_HandleTypeDef *h = (ch == 0u) ? &hdma_dac1c1 : &hdma_dac1c2;
            (void)HAL_TIM_Base_Stop(awg_htim[ch]);
            (void)HAL_DMA_Abort(h);
            dac_clear_sr_flags(mask);
            if (HAL_DMA_Start(h, (uint32_t)(uintptr_t)awg_dma_buf[ch],
                              (uint32_t)(uintptr_t)awg_dhr[ch],
                              awg_points[ch]) == HAL_OK) {
                awg_tim[ch]->EGR = TIM_EGR_UG;
                if (HAL_TIM_Base_Start(awg_htim[ch]) != HAL_OK) {
                    (void)HAL_DMA_Abort(h);
                    awg_on[ch] = 0u;
                    awg_fs_hz[ch] = 0u;
                    awg_points[ch] = 0u;
                    dac_rearm_failures[ch]++;
                }
            } else {
                awg_on[ch] = 0u;
                awg_fs_hz[ch] = 0u;
                awg_points[ch] = 0u;
                dac_rearm_failures[ch]++;
            }
        } else if (tones_on[ch]) {
            uint8_t tim = tones_tim[ch];
            uint8_t other = (uint8_t)(1u - ch);
            int shared = (tones_on[other] && tones_tim[other] == tim) ||
                         (awg_on[tim] != 0u);
            if (!shared) {
                (void)HAL_TIM_Base_Stop(tone_htim[tim]);
            }
            (void)HAL_DMA_Abort(tone_hdma[ch]);
            dac_clear_sr_flags(mask);
            (void)HAL_DMA_Start(tone_hdma[ch],
                                (uint32_t)(uintptr_t)tone_table[ch],
                                (uint32_t)(uintptr_t)awg_dhr[ch],
                                tone_points[ch]);
            if (!shared) {
                tone_timreg[tim]->EGR = TIM_EGR_UG;
                (void)HAL_TIM_Base_Start(tone_htim[tim]);
            }
        } else {
            dac_clear_sr_flags(mask);
        }
    }
}

uint32_t ENF_STM32_DacUnderruns(uint8_t ch)
{
    return (ch < 2u) ? dac_underruns[ch] : 0u;
}

/* ---- P1d (R247c): the once-per-second DAC diag ---------------------------
 *
 * The -p1b/-p1c board rounds taught us two visibility lessons: a REFUSED
 * start can be silent, and a BOOT-time print is missed whenever the
 * terminal opens after boot (it always does — the bench needs the port
 * closed). So the port prints the DAC state once per second from the
 * poll path. This is debug TEXT (R244g — the bring-up engineer's
 * prerogative; never protocol bytes), and the capture tool ECHOES these
 * lines into its report, so every capture run answers all by itself:
 * which build is on the chip, whether ENF_DAC_TestTones() was ever
 * called, and what the live DAC/TIM7 registers are doing. Deleted with
 * the scaffolding when the R211 protocol DAC lands. */
static uint64_t dac_diag_last_us;

static void dac_diag_line(void)
{
    /* R670 (A-FW-10): say what the silence cost before saying anything
     * else. Every diagnostic suppressed during a stream is counted, and
     * the count is read out the moment the stream stops -- so an
     * operator who saw nothing for ten seconds learns that the
     * instrument was busy, not broken, and exactly how many answers it
     * withheld. An uncounted suppression is indistinguishable from a
     * dead UART. */
    if (!diag_stream_live() && diag_suppressed != 0u) {
        uint32_t held = diag_suppressed;
        diag_suppressed = 0u;
        printf("DBG diag: %lu diagnostic line(s) held back while the capture "
               "ran (printf blocks ~87 us/char at 115200; the raw ring "
               "tolerated %lu us at %lu Hz)\r\n",
               (unsigned long)held,
               (unsigned long)((la_depth > 256u && la_actual_rate > 0u)
                               ? ((uint64_t)(la_depth - 256u) * 1000000u
                                  / la_actual_rate)
                               : 0u),
               (unsigned long)la_actual_rate);
    }
    if (tones_on[0] || tones_on[1]) {
        ENF_DIAG("DBG dac: fw=%s tones=%u%u pacers=TIM%u/TIM%u CR=%08lx SR=%08lx DOR1=%lu DOR2=%lu"
               " S6=%lu S7=%lu TIM7.CR1=%08lx TIM7.CNT=%lu\n",
               ENF_DeviceInstance.fw_version,
               (unsigned)tones_on[0], (unsigned)tones_on[1],
               (tones_tim[0] == 0u) ? 7u : 2u, (tones_tim[1] == 0u) ? 7u : 2u,
               (unsigned long)DAC1->CR, (unsigned long)DAC1->SR,
               (unsigned long)DAC1->DOR1, (unsigned long)DAC1->DOR2,
               (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c1),
               (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c2),
               (unsigned long)TIM7->CR1, (unsigned long)TIM7->CNT);
    } else if (dac_refused == ENF_DAC_REFUSED_TABLES) {
        ENF_DIAG("DBG dac: fw=%s START REFUSED - the table anchors are wrong\n",
               ENF_DeviceInstance.fw_version);
    } else if (dac_refused == ENF_DAC_REFUSED_DMA) {
        ENF_DIAG("DBG dac: fw=%s START REFUSED - a DMA1 stream was owned at"
               " start time (check the Cube project's DMA1 Stream2/3)\n",
               ENF_DeviceInstance.fw_version);
    } else if (dac_refused == ENF_DAC_REFUSED_DAC) {
        ENF_DIAG("DBG dac: fw=%s START REFUSED - the DAC was owned at start"
               " time (check the Cube project's DAC usage)\n",
               ENF_DeviceInstance.fw_version);
    } else if (awg_on[0] || awg_on[1]) {
        /* R118: this used to fall into NOT STARTED whenever TestTones
         * were off — printing "never called" while the AWG was audibly
         * running (the diag lied on exactly the benches that read it).
         * The AWG state is the truth here. */
        ENF_DIAG("DBG dac: fw=%s AWG on=%u%u N=%u/%u CR=%08lx SR=%08lx udr=%lu/%lu"
               " DOR1=%lu DOR2=%lu NDTR=%lu/%lu CNT7=%lu CNT2=%lu\n",
               ENF_DeviceInstance.fw_version,
               (unsigned)awg_on[0], (unsigned)awg_on[1],
               (unsigned)awg_points[0], (unsigned)awg_points[1],
               (unsigned long)DAC1->CR, (unsigned long)DAC1->SR,
               (unsigned long)dac_underruns[0], (unsigned long)dac_underruns[1],
               (unsigned long)DAC1->DOR1, (unsigned long)DAC1->DOR2,
               (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c1),
               (unsigned long)__HAL_DMA_GET_COUNTER(&hdma_dac1c2),
               (unsigned long)TIM7->CNT, (unsigned long)TIM2->CNT);
    } else {
        ENF_DIAG("DBG dac: fw=%s no active AWG/tone (check STOP/refusal/re-arm counters below)\n",
               ENF_DeviceInstance.fw_version);
    }
    /* Always emit the post-run forensic snapshot, including when a failed
     * DMA re-arm cleared awg_on, or a surviving boot tone hid the AWG line.
     * During high-rate AWG/ADC/LA this is counted but UART-suppressed. */
    ENF_DIAG("DBG awg: health on=%u%u fs=%lu/%lu N=%u/%u udr=%lu/%lu rearmFail=%lu/%lu"
             " CR=%08lx MCR=%08lx SR=%08lx S6=%lu S7=%lu T7=%08lx T2=%08lx DOR=%lu/%lu\n",
             (unsigned)awg_on[0], (unsigned)awg_on[1],
             (unsigned long)awg_fs_hz[0], (unsigned long)awg_fs_hz[1],
             (unsigned)awg_points[0], (unsigned)awg_points[1],
             (unsigned long)dac_underruns[0], (unsigned long)dac_underruns[1],
             (unsigned long)dac_rearm_failures[0], (unsigned long)dac_rearm_failures[1],
             (unsigned long)DAC1->CR, (unsigned long)DAC1->MCR, (unsigned long)DAC1->SR,
             (unsigned long)DMA2_Stream6->NDTR, (unsigned long)DMA2_Stream7->NDTR,
             (unsigned long)TIM7->CR1, (unsigned long)TIM2->CR1,
             (unsigned long)DAC1->DOR1, (unsigned long)DAC1->DOR2);
    /* P1f (R250): the PWM state rides the same once-per-second line — the
     * bench reads PH10's frequency/duty straight off the registers (the
     * capture tool echoes these DBG lines into its report). */
    if (pwm_on) {
        ENF_DIAG("DBG pwm: TIM5.CR1=%08lx PSC=%lu ARR=%lu CCR1=%lu"
               " (freq = 240 MHz/(PSC+1)/(ARR+1), duty = CCR1/(ARR+1))\n",
               (unsigned long)TIM5->CR1, (unsigned long)TIM5->PSC,
               (unsigned long)TIM5->ARR, (unsigned long)TIM5->CCR1);
    } else {
        ENF_DIAG("DBG pwm: OFF (ENF_PWM_Setup(freq_hz, duty_pct) starts it)\n");
    }
    /* R617/R618: the worst gap between two ENF_LogicStreamPoll calls in
     * the last stream, against the budget THIS BOARD actually had.
     *
     * R618: the first version of this line quoted "13056 us at 5 MS/s"
     * -- my own arithmetic, baked into a diagnostic. A diagnostic that
     * carries someone's hand-computed constant is a diagnostic that can
     * be confidently wrong, and mine already had been (R617 costed the
     * UART at 115200 baud; the .ioc in this repo says 1000000). So the
     * line now derives the budget from la_depth and la_actual_rate --
     * the very variables the discard branch in la_stream_queue_rle
     * tests -- and states its own verdict. Nothing here to trust. */
    {
        uint32_t gap_us = ENF_LogicPollGapMaxUs(&ENF_DeviceInstance);
        uint32_t safe   = (la_depth > 256u) ? (la_depth - 256u) : la_depth;
        uint32_t budget = (la_actual_rate > 0u)
            ? (uint32_t)(((uint64_t)safe * 1000000ull) / (uint64_t)la_actual_rate)
            : 0u;
        if (la_depth == 0u || la_actual_rate == 0u) {
            ENF_DIAG("DBG la: no logic stream has run yet\n");
        } else {
            ENF_DIAG("DBG la: worst poll gap %lu us vs ring budget %lu us"
                   " (depth %lu, rate %lu Hz) - %s\n",
                   (unsigned long)gap_us, (unsigned long)budget,
                   (unsigned long)la_depth, (unsigned long)la_actual_rate,
                   (gap_us > budget)
                     ? "OVER BUDGET: the board discarded spans; the seam is the board"
                     : "within budget: the board was NOT starved; hunt elsewhere");
        }
    }
    ENF_DIAG("DBG adc: worst poll gap %lu us, laps %lu, stage high-water %lu\n",
             (unsigned long)ENF_DeviceInstance.adc_poll_gap_max_us,
             (unsigned long)ENF_STM32_AdcLapsSeen(),
             (unsigned long)ENF_DeviceInstance.adc_stage_high_water);
}

/* ---- the port ------------------------------------------------------------ */

/* R280: the on-board FFT engine's poll hook — ENF_Poll calls it inside
 * the streaming block; the engine (enf_fft_engine.c) reads the device's
 * FFT config and its own sample_fn rings. NULL would mean "no hardware
 * FFT"; the board wires it — his library is the whole point of R280. */
static void port_fft_poll(void *ctx, ENF_Device *dev)
{
    ENF_PROF_BEGIN(t0);
    (void)ctx;
    (void)ENF_FftEngineTick(dev);
    /* B30: one FFT frame, measured where it is actually driven. */
    ENF_PROF_END(t0, ENF_PROF_FFT);
}


/* ---- R160: the LOGIC CAPTURE engine (the LA's real source) ---------------
 *
 * The mechanism the board census designed (PWM_DIO_ANALYSIS §3, PLAN A):
 * a pacing timer's UP event asks DMA to READ `GPIOH->IDR` — one atomic
 * 16-bit snapshot of the whole port per sample, ZERO CPU in the loop.
 *
 *   pace   TIM4 (APB1, ENF_TIM_CLK) — refused if a PWM output owns it
 *   lane   PH8, PH9, PH11..PH15 -> D0..D6. PH10 is PWM and is
 *          removed by ENF_LogicPackWord; Port D is retired for this board.
 *   DMA    one DMA2 stream reads the GPIOH high byte per sample.
 *   depth  up to 65,504 samples in H-only byte mode; the port reports
 *          its capacity through the hook and echo tag 0x57.
 *
 * Honest limits, stated here so nobody discovers them on the bench:
 *   - one port, one byte lane, ONE capture at a time;
 *   - the DMAMUX request comes from hal_dma.h's own enum (never a
 *     hand-typed number — the R151 lesson);
 *   - the software trigger lives in enf_logic.c (ENF_LogicFindTrigger):
 *     the H7's GPIO has no comparator, so "trigger" here means the first
 *     match inside the captured record, found after the fact;
 *   - this code has NOT run on the board yet (no hardware in this round):
 *     its shapes follow the proven ADC pattern in this same file, and the
 *     host battery exercises start/stop/read against the stub.
 */
/* R163: HIS LINKER OVERFLOW. R160/R161 put two 128 KB records in .bss
 * (262,144 B) and the board's link failed: "region RAM_D1 overflowed by
 * 129376 bytes" — RAM_D1 simply has no second 128 KB to spare. The record is
 * therefore ONE pool with a stated budget (the project's linker script is a
 * Cube file and is never edited by hand, so the budget is what fits in .bss):
 *
 *   LA_POOL_BYTES 98304 (96 KB)  ->  one group: 49152 samples
 *                                    both:      24576 samples per port
 *
 * The number is NOT hidden: ENF_LogicDepthMax() reports it through the port's
 * capacity hook, the SET_LOGIC echo carries it (tag 0x57), and the host clamps
 * with it. Moving the pool to SDRAM would need a section in the .ld (Cube's
 * file) — that is the owner's call, not a silent edit here. */
#define LA_POOL_BYTES     98304u
#define LA_PORT_SAMPLES   (LA_POOL_BYTES / 2u)          /* 49152, single-port halfword */
#define LA_PORT_SAMPLES2  (LA_POOL_BYTES / 4u)          /* 24576, two groups */
/* R183: pure 7-pin Port H (PH8,PH9,PH11..PH15) 1-byte upper-IDR DMA ceiling:
 * 65,504 = 2047 * 32 bytes (exact 32 B Cortex-M7 D-cache line multiple,
 * safely <= 65,535 16-bit DMA_SxNDTR single-shot register limit, 1 byte/sample
 * inside the 96 KB la_pool = 4x lower SDRAM bus load vs 2-port halfword). */
#define LA_PORT_SAMPLES_H1B 65504u
#define LA_PORT_GPIO_H    GPIOH
#define LA_PORT_GPIO_D    GPIOD
#define LA_PORT_SHIFT       8u          /* Port H high byte: PH8..PH15 */

/* ONE pool, two views: the H record always starts at 0, the D record follows
 * the half the caller may use — so a two-group capture never exceeds the
 * budget and a one-group capture may use the whole thing. */
/* R718: 96 KB LA DMA2 ring moves out of slow SDRAM into upper RAM_D2
 * (0x30024000..0x30047FFF, above ETH/lwIP/ENF_ADC_RING_PTR1..3), or
 * falls back safely to RAM_D1 if .ram_d2_la is absent in the .ld.
 * DMA2 cannot access DTCMRAM, and la_dcache_invalidate_span stays in
 * place so both cached RAM_D1 fallback and non-cacheable RAM_D2 work. */
static uint16_t la_pool[LA_POOL_BYTES / 2u] ENF_SECTION_RAM_D2_LA;
ENF_STATIC_ASSERT(sizeof(la_pool) == LA_POOL_BYTES,
                  the_record_pool_is_the_ledgers_96k);
#define la_buf_h    (la_pool)
#define la_buf_h_u8 ((uint8_t *)la_pool)
#define la_buf_d    (la_pool + (LA_POOL_BYTES / 4u))
static DMA_HandleTypeDef la_dma_h;
static DMA_HandleTypeDef la_dma_d;
static TIM_HandleTypeDef la_tim;
static uint32_t la_filled;
static uint32_t la_depth;
static uint16_t la_groups;
static uint8_t  la_dma_d_on;
static uint8_t  la_dma_h_on;
static uint8_t  la_captured_d;  /* R174.12: survives la_disarm() so port_logic_read() reads Port D! */
static uint8_t  la_byte_mode_h; /* R183: 1 when Port H ran 1-byte GPIOH->IDR[15:8] atomic DMA */
static uint8_t  la_d2_pool_noncacheable; /* 1 when MPU Region makes RAM_D2_LA non-cacheable */
static uint32_t la_pull_cfg;    /* 2 bits/lane GPIO PUPDR bias (0=none, 1=UP, 2=DOWN) */
static uint16_t la_h8_pack_lut[256] __attribute__((aligned(32)));
static uint8_t  la_h8_lut_ready;

/* R174.12 — 2-bit-per-pin GPIO register masks (MODER / PUPDR / OSPEEDR):
 *   * GPIOH: PH8 (17:16), PH9 (19:18), [SKIP PH10 = TIM5_CH1 (21:20)!],
 *            PH11..PH15 (31:22) => 0xFFCF0000u (7 real input pins).
 *   * GPIOD: PD2..PD7 (15:4) => 0x0000FFF0u (all 6 real input pins; PD0/PD1/
 *            PD8..10/PD14..15 are FMC SDRAM and remain untouched). */
#define LA_GPIO_H_2BIT_MASK  0xFFCF0000u
#define LA_GPIO_D_2BIT_MASK  0x0000FFF0u

static void la_h8_lut_init(void)
{
    uint32_t b;
    if (la_h8_lut_ready != 0u) {
        return;
    }
    for (b = 0u; b < 256u; b++) {
        la_h8_pack_lut[b] = ENF_LogicPackH8((uint8_t)b);
    }
    la_h8_lut_ready = 1u;
}

static void la_d2_mpu_probe(void)
{
    la_d2_pool_noncacheable = 0u;
#if defined(__MPU_PRESENT) && (__MPU_PRESENT == 1U) && defined(MPU)
    if ((MPU->CTRL & MPU_CTRL_ENABLE_Msk) == 0u || !ENF_IN_RAM_D2_LA(la_pool)) {
        return;
    }
    {
        uint32_t regions = (MPU->TYPE & MPU_TYPE_DREGION_Msk) >> MPU_TYPE_DREGION_Pos;
        uint32_t r;
        uint32_t orig_rnr = MPU->RNR;
        uint64_t r_start = (uint64_t)(uintptr_t)la_pool;
        uint64_t r_end = r_start + (uint64_t)sizeof(la_pool);
        uint32_t winner_rasr = 0u;
        uint8_t found = 0u;
        if (regions == 0u || regions > 16u) {
            regions = 16u;
        }
        for (r = 0u; r < regions; r++) {
            uint32_t rasr, rbar, sz_field;
            uint64_t m_start, m_end;
            MPU->RNR = r;
            __DSB();
            rasr = MPU->RASR;
            rbar = MPU->RBAR;
            if ((rasr & MPU_RASR_ENABLE_Msk) == 0u) {
                continue;
            }
            sz_field = ((rasr & MPU_RASR_SIZE_Msk) >> MPU_RASR_SIZE_Pos) + 1u;
            if (sz_field < 5u || sz_field > 32u) {
                continue;
            }
            m_start = (uint64_t)(rbar & MPU_RBAR_ADDR_Msk);
            m_end = (sz_field == 32u) ? (1ull << 32) : (m_start + (1ull << sz_field));
            if (r_start >= m_start && r_end <= m_end) {
                winner_rasr = rasr;
                found = 1u;
            }
        }
        MPU->RNR = orig_rnr;
        __DSB();
        if (found != 0u && (winner_rasr & MPU_RASR_SRD_Msk) == 0u
            && (winner_rasr & (MPU_RASR_TEX_Msk | MPU_RASR_C_Msk | MPU_RASR_B_Msk))
               == (1u << MPU_RASR_TEX_Pos)) {
            la_d2_pool_noncacheable = 1u;
        }
    }
#endif
}

static void la_apply_pull_hw(uint16_t groups, uint32_t pull_cfg)
{
    uint32_t pupd_h = 0u;
    uint32_t pupd_d = 0u;
    uint32_t lane;
    if ((groups & ENF_LOGIC_GROUP_H) != 0u) {
        static const uint8_t h_shifts[7] = { 16u, 18u, 22u, 24u, 26u, 28u, 30u };
        __HAL_RCC_GPIOH_CLK_ENABLE();
        for (lane = 0u; lane < 7u; lane++) {
            uint32_t mode = (pull_cfg >> (2u * lane)) & 0x3u;
            if (mode == 1u || mode == 2u) {
                pupd_h |= (mode << h_shifts[lane]);
            }
        }
        LA_PORT_GPIO_H->PUPDR = (LA_PORT_GPIO_H->PUPDR & ~LA_GPIO_H_2BIT_MASK)
                              | (pupd_h & LA_GPIO_H_2BIT_MASK);
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        __HAL_RCC_GPIOD_CLK_ENABLE();
        for (lane = 0u; lane < 6u; lane++) {
            uint32_t mode = (pull_cfg >> (2u * (7u + lane))) & 0x3u;
            if (mode == 1u || mode == 2u) {
                pupd_d |= (mode << (4u + 2u * lane));
            }
        }
        LA_PORT_GPIO_D->PUPDR = (LA_PORT_GPIO_D->PUPDR & ~LA_GPIO_D_2BIT_MASK)
                              | (pupd_d & LA_GPIO_D_2BIT_MASK);
    }
}

static void la_dcache_invalidate_span(const void *ptr, uint32_t bytes)
{
    uintptr_t raw = (uintptr_t)ptr;
    uintptr_t aligned = raw & ~(uintptr_t)31u;
    uint32_t span = (uint32_t)((raw - aligned) + bytes);
    if (la_d2_pool_noncacheable != 0u && ENF_IN_RAM_D2_LA(ptr)) {
        __DSB();
        return;
    }
    span = (span + 31u) & ~31u;
    if (span != 0u) {
        SCB_InvalidateDCache_by_Addr((uint32_t *)aligned, (int32_t)span);
    }
}

/* ---- R166: THE PLACEMENT IS VERIFIED, NEVER ASSUMED ---------------------
 *
 * His two orders met here: SDRAM through its SECTION (never a pointer), and
 * RAM_D1 left emptier. The record pool (96 KB) and the pattern tables
 * (64 KB) now carry ENF_SECTION_SDRAM, so 160 KB of RAM_D1 become 32 MB of
 * address space that the linker can see.
 *
 * But an `__attribute__((section(".sdram")))` is only a REQUEST: if the Cube
 * linker script has no `.sdram` output section, GNU ld treats the section as
 * an orphan and (by its own placement rule) usually drops it straight back
 * into RAM_D1 — silently, with the budget unchanged. A buffer that believes
 * it moved is worse than one that never did, so the port asks the memory
 * itself at boot:
 *
 *   - `_ssdram` is a WEAK reference to the fragment's first symbol: if it is
 *     defined, the .ld really provides the section (and the linker placed the
 *     buffers inside it);
 *   - the buffers' own addresses are compared with the chip's window
 *     (ENF_IN_SDRAM) — an address outside 0xC0000000..0xC1FFFFFF is the
 *     honest proof the placement did not happen;
 *   - when the pool IS in SDRAM, three words are written and read back at the
 *     pool's start, its midpoint (the two-group boundary) and its last
 *     sample. A dead FMC bus (init failed, no refresh) shows up here as a
 *     mismatch instead of as a mysterious capture of zeros. The pattern
 *     tables are NOT touched: they may already hold an applied table, and a
 *     probe must never corrupt a live output.
 *
 * The verdict prints once, at ENF_STM32_Init, in the same DBG idiom as the
 * CRC self-check above. It is a boot fact, not a promise.
 */
#define LA_RLE_Q_CAP   65536u
#define LA_RLE_Q_MASK  (LA_RLE_Q_CAP - 1u)
#define LA_RLE_Q_BYTES (LA_RLE_Q_CAP * 4u)
/* R718: CPU-only RLE queue (256 KiB) moved out of 90 MHz CAS-3 SDRAM into
 * 240 MHz 64-bit cached RAM_D1 (.bss) — eliminates the 3 SDRAM accesses per
 * sample that throttled captures above 5 MS/s. */
static uint16_t la_rle_word[LA_RLE_Q_CAP] __attribute__((aligned(32)));
static uint16_t la_rle_run[LA_RLE_Q_CAP]  __attribute__((aligned(32)));

#if defined(__GNUC__) || defined(__clang__)
extern char _ssdram    __attribute__((weak));   /* the .ld fragment's start */
extern char _sram_d2_la __attribute__((weak));  /* enf_ram_d2_la.ld start */
#endif

static void la_pool_probe(void)
{
    uint32_t pool_at = (uint32_t)(uintptr_t)la_pool;
    uint32_t rlew_at = (uint32_t)(uintptr_t)la_rle_word;
    uint32_t rler_at = (uint32_t)(uintptr_t)la_rle_run;
    uint32_t adc_at  = (uint32_t)(uintptr_t)adc_stage_ptr;
    uint32_t pat_at  = (uint32_t)(uintptr_t)pat_buf;
    uint32_t awg_at  = (uint32_t)(uintptr_t)awg_dma_buf;
    int adc_here = ENF_IN_SDRAM(adc_stage_ptr) ? 1 : 0;
    int pat_d1   = ENF_IN_RAM_D1(pat_buf) ? 1 : 0;
    int pat_sd   = ENF_IN_SDRAM(pat_buf) ? 1 : 0;
    int awg_d1   = ENF_IN_RAM_D1(awg_dma_buf) ? 1 : 0;
    int awg_sd   = ENF_IN_SDRAM(awg_dma_buf) ? 1 : 0;
    int pool_d2  = ENF_IN_RAM_D2_LA(la_pool) ? 1 : 0;
    int pool_bad = (ENF_IN_SDRAM(la_pool) || ENF_IN_RAM_D2_RESERVED(la_pool)) ? 1 : 0;
    int rle_sram = (!ENF_IN_SDRAM(la_rle_word) && !ENF_IN_SDRAM(la_rle_run)) ? 1 : 0;
    int linked = 0;
    int linked_d2 = 0;

#if defined(__GNUC__) || defined(__clang__)
    linked = ((const void *)&_ssdram != (const void *)0) ? 1 : 0;
    linked_d2 = ((const void *)&_sram_d2_la != (const void *)0) ? 1 : 0;
#endif

    printf("DBG mem: LA pool @%08lX (%s%s), RLE @%08lX/%08lX (%s), pat @%08lX (%s), awg @%08lX (%s)\r\n",
           (unsigned long)pool_at,
           pool_bad ? "COLLISION!" : (pool_d2 ? "RAM_D2_LA" : "RAM_D1"),
           (!pool_d2 && !linked_d2) ? " - paste enf_ram_d2_la.ld for +96 KB D1" : "",
           (unsigned long)rlew_at, (unsigned long)rler_at,
           rle_sram ? "RAM_D1" : "SDRAM!",
           (unsigned long)pat_at,
           pat_d1 ? "RAM_D1" : (pat_sd ? "SDRAM!" : "OTHER"),
           (unsigned long)awg_at,
           awg_d1 ? "RAM_D1" : (awg_sd ? "SDRAM!" : "OTHER"));

    /* the probe runs at ENF_STM32_Init, i.e. AFTER the Cube's own MX_FMC /
     * MX_SDRAM init (main.c) — writing into an uninitialised bank would be a
     * bus fault, which is loud, never silent. adc_stage is scratch until START;
     * pat_buf and awg_dma_buf live in RAM_D1 and are never written here. */
    if (adc_here) {
        uint32_t offs[3];
        uint16_t want[3] = { 0xA55Au, 0x5AA5u, 0xC33Cu };
        int ok = 1;
        uint32_t k;
        offs[0] = 0u;
        offs[1] = ENF_ADC_STAGE_RING / 2u;
        offs[2] = ENF_ADC_STAGE_RING - 16u;
        for (k = 0u; k < 3u; k++) {
            adc_stage(0)[offs[k]] = want[k];
        }
        for (k = 0u; k < 3u; k++) {
            SCB_CleanInvalidateDCache_by_Addr((uint32_t *)(uintptr_t)&adc_stage(0)[offs[k]],
                                              32);
        }
        for (k = 0u; k < 3u; k++) {
            if (adc_stage(0)[offs[k]] != want[k]) {
                ok = 0;
            }
        }
        for (k = 0u; k < 3u; k++) {
            adc_stage(0)[offs[k]] = 0u;
        }
        SCB_CleanInvalidateDCache_by_Addr((uint32_t *)(uintptr_t)&adc_stage(0)[0], 32);
        adc_stage_diag_flags = (uint8_t)(0x03u | (ok ? 0x04u : 0u) | (linked ? 0x08u : 0u));
        adc_stage_diag_address = adc_at;
        printf("DBG mem: adc_stage @%08lX = SDRAM (%lu KB)  write/read %s\r\n",
               (unsigned long)adc_at,
               (unsigned long)(ENF_SDRAM_TENANTS_BYTES / 1024u),
               ok ? "OK" : "MISMATCH - the FMC bus or its init is the suspect");
        return;
    }

    /* the honest fallback: name what happened and what to paste */
    adc_stage_diag_flags = (uint8_t)(linked ? 0x08u : 0u);
    adc_stage_diag_address = adc_at;
    printf("DBG mem: %s - adc_stage @%08lX (%s)\r\n",
           linked ? "the .ld has .sdram but adc_stage landed outside it"
                  : "no .sdram in the linker script (paste firmware/enf/enf_sdram.ld)",
           (unsigned long)adc_at, adc_here ? "SDRAM" : "RAM_D1");
    printf("DBG mem: %lu KB still counted against RAM_D1 - the budget on the "
           "PC side is unaffected (the depth is the same), only where the "
           "bytes live\r\n",
           (unsigned long)(ENF_SDRAM_TENANTS_BYTES / 1024u));
}

static void port_engine_stage_diagnostics(void *ctx, uint8_t *flags,
                                             uint32_t *address,
                                             uint32_t *capacity_samples)
{
    (void)ctx;
    if (flags != NULL) *flags = adc_stage_diag_flags;
    if (address != NULL) *address = adc_stage_diag_address;
    if (capacity_samples != NULL) {
        *capacity_samples = (adc_stage_diag_flags & 0x01u) != 0u
            ? ENF_ADC_STAGE_RING : ENF_ADC_RING;
    }
}

/* Snapshot only: no timer, DMA, ADC or DAC register is modified here.
 * The UART-only AWG diagnostics are mirrored into the end-of-session ENFS
 * evidence so a scope run does not require a second serial terminal. */
static void port_engine_hardware_diagnostics(void *ctx,
        uint32_t adc_ovr[3], uint32_t adc_dma_error[3],
        uint32_t dac_underrun[2], uint32_t dac_rearm[2])
{
    int i;
    (void)ctx;
    for (i = 0; i < 3; i++) {
        if (adc_ovr != NULL) adc_ovr[i] = adc_ovr_latch_observations[i];
        if (adc_dma_error != NULL) {
            adc_dma_error[i] = (adc_ch_mask & (uint8_t)(1u << i)) != 0u
                             ? enf_eng[i].hdma.ErrorCode : 0u;
        }
    }
    for (i = 0; i < 2; i++) {
        if (dac_underrun != NULL) dac_underrun[i] = dac_underruns[i];
        if (dac_rearm != NULL) dac_rearm[i] = dac_rearm_failures[i];
    }
}

/* R671 (R-07): this refusal used to be UNREACHABLE and therefore was not
 * protection, only the appearance of it. The loop asks whether any PWM
 * output is mapped to TIM4 -- but pwm_hw[] maps TIM1/TIM12/TIM16/TIM17/
 * TIM5 and nothing else, so on this board the answer is always "no" and
 * ENF_LOGIC_ERR_TIMER_OWNED could never be returned. (Measured: with all
 * eight PWM outputs running, an LA arm still succeeded.)
 *
 * The table scan is kept, because it is the right answer for a future
 * board whose map does put an output on TIM4. What is added is the LIVE
 * question: is TIM4 counting right now for somebody who is not us? That
 * is the condition the refusal was always meant to describe, and unlike
 * the table it can actually be true. `la_running` is the ownership test:
 * while a capture is up the timer is ours and a re-arm is legitimate
 * (la_disarm stops it a few lines below). */
static int la_timer_busy(void)
{
    uint8_t o;
    for (o = 0; o < ENF_PWM_OUTPUT_COUNT; o++) {
        if (pwm_hw[o].tim == TIM4) {
            return 1;
        }
    }
    if (la_running == 0u && (TIM4->CR1 & TIM_CR1_CEN) != 0u) {
        return 1;
    }
    return 0;
}

/* R161: the transfer counter of a stream. The H7's DMA_HandleTypeDef
 * declares `void *Instance` (stm32h7xx_hal_dma.h — verified, not guessed),
 * so the counter must be read through the stream type: his bench build
 * refused the direct NDTR access with "request for member 'NDTR' in
 * something not a structure or union". One cast, one place. */
static uint32_t la_stream_ndtr(const DMA_HandleTypeDef *h)
{
    return (uint32_t)((const DMA_Stream_TypeDef *)h->Instance)->NDTR;
}

/* R171: the SAME cast for the control register. His bench build refused the
 * direct CR access with "request for member 'CR' in something not a structure
 * or union" — `Instance` is `void *` on the H7 exactly like the NDTR case, and
 * clearing EN is a WRITE, so this helper takes the mutable handle. One cast,
 * one place, both streams. */
static void la_stream_clear_enable(DMA_HandleTypeDef *h)
{
    DMA_Stream_TypeDef *stream = (DMA_Stream_TypeDef *)h->Instance;
    uint32_t guard = 0u;
    stream->CR &= ~DMA_SxCR_EN;
    /* the silicon needs a few cycles to drop it; the guard is bounded so a
     * dead stream can never hang the ARM */
    while ((stream->CR & DMA_SxCR_EN) != 0u && guard++ < 100000u) {
    }
    /* RM0433: DBM and CT are write-protected while EN=1; clear them once EN=0
     * so switching from Double-Buffer Live back to single-shot Capture starts clean. */
    stream->CR &= ~(DMA_SxCR_DBM | DMA_SxCR_CT);
}

static void la_disarm(void);

/* R171.2 (his bench: EVERY ARM answered 0x06): the capture asked for
 * DMA2_Stream4/5 by NAME, and on his board those two are exactly the streams
 * Cube's own init can leave enabled (the display/camera/SDMMC peripherals) —
 * an ENABLED stream makes HAL_DMA_Init answer HAL_ERROR, forever. The engine
 * now TAKES whichever DMA2 streams are free: the four the pattern engine
 * proves on his bench first (0..3), the old pair (4/5) after them, and a
 * refusal by name when every one of the six is busy. A stream a running
 * pattern owns is never stolen. */
/* the candidates, in preference order: the pair this engine always used
 * (4/5) first — it collides with nothing on his bench — then the four a
 * running pattern may own (0..3), which la_stream_taken() filters out. */
static DMA_Stream_TypeDef *const la_stream_pool[6] = {
    DMA2_Stream4, DMA2_Stream5, DMA2_Stream0,
    DMA2_Stream1, DMA2_Stream2, DMA2_Stream3
};

static DMA_Stream_TypeDef *la_cand[6];
static int la_cand_n;

static int la_stream_taken(DMA_Stream_TypeDef *s)
{
    int i;
    for (i = 0; i < PAT_POOL; i++) {
        if (pat_slots[i].used && pat_slots[i].hdma.Instance == s) {
            return 1;
        }
    }
    return 0;
}

/* every DMA2 stream a running pattern does NOT own, most-preferred first;
 * the count (not a single pick) is what ARM needs: a candidate that still
 * refuses HAL_DMA_Init is skipped and the next one tried. */
static int la_pick_streams(void)
{
    int i;
    la_cand_n = 0;
    la_stream_h = NULL;
    la_stream_d = NULL;
    for (i = 0; i < 6; i++) {
        if (!la_stream_taken(la_stream_pool[i])) {
            la_cand[la_cand_n++] = la_stream_pool[i];
        }
    }
    return la_cand_n;
}

static uint8_t  la_circular_mode;
static uint32_t la_dbm_bank;
static uint32_t la_stream_rpos;
static uint32_t la_actual_rate;
static uint64_t la_stream_last_us;

/* R186: 256 KB SDRAM RLE staging queue (65,536 entries x 4 B) fed from
 * Hardware Double-Buffer DMA. Bounded storage absorbs bursts, not unlimited
 * backpressure. Gap markers keep queued pre-gap runs separate from later data. */
/* R710 (v2-1 M-2): the pump's drain unit. One scratch chunk is one
 * copy-plus-push, and it is also the UNIT the ENF_PROF_LOGIC_PUMP
 * profile site counts -- see the unit law beside that site in enf.h.
 * It used to be a bare 512 in three places; a measurement whose
 * denominator is a literal repeated three times is one edit away from
 * reporting cycles per sample that are not cycles per sample. */
#define LA_PUMP_CHUNK_WORDS 512u
/* ---- R719 / R718 / B12 (R662): the bank's whole tenancy, bound to the real
 * objects. Every .sdram resident in this file appears below (pat_buf and
 * awg_dma_buf moved to internal RAM_D1 .dma_buffer_d1). If a pool is added,
 * grown or removed without updating ENF_SDRAM_TENANTS_BYTES in enf.h, this
 * stops compiling - which is the point. */
ENF_STATIC_ASSERT(sizeof(adc_stage_raw) + ENF_REPLAY_BYTES
                  == ENF_SDRAM_TENANTS_BYTES, sdram_tenancy_matches_objects);
ENF_STATIC_ASSERT(ENF_SDRAM_TENANTS_BYTES < ENF_SDRAM_BYTES,
                  sdram_tenancy_fits_the_bank);
/* R284: the stage took the space this headroom used to reserve. What must
 * survive is the linker template's 1 MiB shortfall (SDRAM ORIGIN is one
 * megabyte high, docs/HW_TEMPLATE_REVIEW.md section 6): the tenancy has to fit
 * inside 31 MiB and not 32 before the template is corrected. 24 + 2.90 =
 * 29.81 MiB (93%), so this is 1.19 MiB of proof rather than a promise. */
ENF_STATIC_ASSERT(ENF_SDRAM_TENANTS_BYTES + 1024u * 1024u <= ENF_SDRAM_BYTES,
                  sdram_tenancy_fits_the_short_template);
ENF_STATIC_ASSERT(ENF_SDRAM_FREE_BYTES >= 2u * 1024u * 1024u,
                  sdram_retention_leaves_2mib_headroom);

/* ---- R1 region 6 (R682e): the bank's SIZE is now its GEOMETRY.
 * `32 MiB` used to be a literal in enf.h that nothing compared to the
 * pin map it came from. It is now derived from the width, the rows,
 * the columns and the banks, so these three asserts are the whole
 * chain: the geometry is one the FMC can be programmed with, it
 * produces the size the board reports to the host over
 * ENF_TAG_SDRAM_BYTES, and the window ENF_IN_SDRAM admits is exactly
 * that size and not a byte more. (The pointer form of the last law
 * cannot live here - a cast integer is not a constant expression - so
 * it is a run-time check in tests/test_host.c instead.) */
ENF_STATIC_ASSERT(ENF_SDRAM_BUS_BITS == 8u || ENF_SDRAM_BUS_BITS == 16u
                  || ENF_SDRAM_BUS_BITS == 32u,
                  sdram_width_is_one_the_fmc_can_drive);
ENF_STATIC_ASSERT(ENF_SDRAM_BYTES == 32u * 1024u * 1024u,
                  sdram_geometry_yields_the_reported_size);
ENF_STATIC_ASSERT(ENF_SDRAM_BASE + ENF_SDRAM_BYTES > ENF_SDRAM_BASE
                  && ENF_SDRAM_BASE + ENF_SDRAM_BYTES <= 0xD0000000u,
                  sdram_window_fits_the_sdne0_aperture);

ENF_STATIC_ASSERT(sizeof(la_rle_word) + sizeof(la_rle_run) == LA_RLE_Q_BYTES,
                  la_rle_q_is_256k_in_sram);
#define LA_DIRECT_MAX_RATE 2000000u
static uint32_t la_q_head;
static uint32_t la_q_tail;
static uint32_t la_q_dropped;
static uint32_t la_q_rpos;
static uint64_t la_q_last_us;
static uint64_t la_q_rem_num;
static uint64_t la_stream_rem_num;
static uint32_t la_fifo_hold;
/* R694 (LA audit M-3): set once the DMA has been halted but the ring is
 * still readable. la_fifo_hold exists to hide the newest samples while a
 * writer might still have them in the DMA FIFO; once there is no writer
 * that protection has nothing left to protect against, and holding on to
 * it threw the last 16 samples of every capture above 2 MS/s away. While
 * quiesced the write cursor can no longer be read from NDTR (the stream
 * is disabled and the register is not meaningful), so the final position
 * is latched here instead. */
static uint32_t la_quiesced;
static uint32_t la_final_wpos;
/* R710 (v2-1 C-2): the clock, latched with the cursor.
 *
 * la_final_wpos exists because NDTR stops describing a live transfer
 * once the stream is disabled. The sample CLOCK has exactly the same
 * problem and had no equivalent: the overrun estimate is rate x
 * elapsed, so after the writer stops, wall time keeps running and the
 * estimate keeps inventing samples nobody produced. R694 worked around
 * that by exempting the whole decision while quiesced, which cured the
 * false overrun by also silencing the true one -- a real overrun that
 * happened just BEFORE the stop was reported as zero loss.
 *
 * Latching the instant the writer was halted stops the estimate because
 * time stopped, not because the check was turned off. Read it through
 * la_now_us_latched(), never directly. */
static uint64_t la_quiesce_us;
static uint8_t  la_tones_paused_by_maxperf;
static uint16_t la_lane_mask = (1u << ENF_BOARD_LA_LANES) - 1u; /* physical RLE mask */

static uint8_t la_init_byte_mode = 0u;
static uint8_t la_init_circular = 0u;
static uint8_t la_init_fifo_mode = 1u;

/* one stream, from a clean handle: DeInit, clear EN by hand, configure, Init.
 * R174.12 / R183 / R185 / R187: dedicated DMAMUX1 request (DMA_REQUEST_TIM4_UP
 * for Port H, DMA_REQUEST_TIM4_CH1 for Port D), Direct Mode at <= 2 MS/s so
 * zero samples linger in DMA2's hardware FIFO, 4-word hardware FIFO + INC4
 * memory bursts above 2 MS/s, R183 1-byte mode when capturing pure 7-pin Port H,
 * and R185 DMA_CIRCULAR continuous ring mode for gapless Live streaming. */
static int la_stream_init(DMA_HandleTypeDef *h, DMA_Stream_TypeDef *s)
{
    uint32_t dma_request = (h == &la_dma_d) ? DMA_REQUEST_TIM4_CH1
                                            : DMA_REQUEST_TIM4_UP;
    memset(h, 0, sizeof(*h));
    h->Instance = s;
    (void)HAL_DMA_DeInit(h);
    la_stream_clear_enable(h);
    h->Init.Request = dma_request;
    h->Init.Direction = DMA_PERIPH_TO_MEMORY;
    h->Init.PeriphInc = DMA_PINC_DISABLE;
    h->Init.MemInc = DMA_MINC_ENABLE;
    h->Init.PeriphDataAlignment = (la_init_byte_mode != 0u) ? DMA_PDATAALIGN_BYTE
                                                            : DMA_PDATAALIGN_HALFWORD;
    h->Init.MemDataAlignment = (la_init_byte_mode != 0u) ? DMA_MDATAALIGN_BYTE
                                                         : DMA_MDATAALIGN_HALFWORD;
    h->Init.Mode = (la_init_circular != 0u) ? DMA_CIRCULAR : DMA_NORMAL;
    h->Init.Priority = DMA_PRIORITY_VERY_HIGH;
    if (la_init_fifo_mode != 0u) {
        h->Init.FIFOMode = DMA_FIFOMODE_ENABLE;
        h->Init.FIFOThreshold = DMA_FIFO_THRESHOLD_HALFFULL;
        h->Init.MemBurst = DMA_MBURST_INC4;
    } else {
        h->Init.FIFOMode = DMA_FIFOMODE_DISABLE;
        h->Init.FIFOThreshold = DMA_FIFO_THRESHOLD_HALFFULL;
        h->Init.MemBurst = DMA_MBURST_SINGLE;
    }
    h->Init.PeriphBurst = DMA_PBURST_SINGLE;
    return (HAL_DMA_Init(h) == HAL_OK) ? 0 : -1;
}

static int la_arm(uint32_t rate_hz, uint32_t depth, uint16_t groups)
{
    uint32_t psc = 0u;
    uint32_t arr = 0u;
    uint32_t solved_rate;
    uint32_t ceiling;
    uint8_t  pure_h_byte = (groups == ENF_LOGIC_GROUP_H) ? 1u : 0u;
    uint8_t  circular = la_init_circular;
    uint32_t rate_cap = (la_maxperf_on != 0u) ? ENF_LOGIC_MAXPERF_RATE
                                              : ENF_LOGIC_MAX_RATE;
    la_init_circular = 0u;

    if (rate_hz < ENF_LOGIC_MIN_RATE || rate_hz > rate_cap) {
        return ENF_LOGIC_ERR_CONFIG;
    }
    if (ENF_LogicGroupValid(groups) == 0u
        || (groups & (uint16_t)~ENF_BOARD_LA_GROUPS) != 0u) {
        return ENF_LOGIC_ERR_CONFIG;     /* retired groups never touch GPIO/DMA */
    }
    /* R183: pure Port H (7 pins in GPIOH->IDR[15:8]) uses 1-byte DMA up to
     * LA_PORT_SAMPLES_H1B (65,504 samples <= 65,535 NDTR); Port D uses 49,152
     * halfwords; combined H+D splits the pool into 24,576 per port. */
    ceiling = (groups == ENF_LOGIC_GROUP_H) ? LA_PORT_SAMPLES_H1B
            : ((groups == ENF_LOGIC_GROUP_BOTH) ? LA_PORT_SAMPLES2 : LA_PORT_SAMPLES);
    if (depth < 16u || depth > ceiling) {
        return ENF_LOGIC_ERR_CONFIG;
    }
    /* Resolve/refuse before disarming any existing DMA capture. A direct
     * port caller must not turn retired /7 into a destructive failed arm. */
    solved_rate = ENF_LogicSolveTimerRate(ENF_TIM_CLK, rate_hz, &psc, &arr);
    if (solved_rate == 0u || (psc == 0u && arr == 6u)
        || arr == 0u || arr > 65535u) {
        return ENF_LOGIC_ERR_CONFIG;
    }
    if (la_timer_busy()) {
        return ENF_LOGIC_ERR_TIMER_OWNED;    /* TIM4 is a PWM output right now */
    }
    la_disarm();
    la_captured_d = 0u;
    la_byte_mode_h = 0u;
    la_circular_mode = 0u;
    if (la_pick_streams() < ((groups & ENF_LOGIC_GROUP_D) != 0u ? 2 : 1)) {
        return ENF_LOGIC_ERR_STREAM_BUSY;   /* patterns own every DMA2 stream */
    }

    __HAL_RCC_TIM4_CLK_ENABLE();
    __HAL_RCC_DMA2_CLK_ENABLE();

    if ((groups & ENF_LOGIC_GROUP_H) != 0u) {
        /* R174.12: 7 real Port H inputs (PH8, PH9, PH11..PH15).
         * PH10 (bits 21:20) is TIM5_CH1 PWM output and MUST NEVER be clobbered! */
        __HAL_RCC_GPIOH_CLK_ENABLE();
        LA_PORT_GPIO_H->MODER &= ~LA_GPIO_H_2BIT_MASK;
        LA_PORT_GPIO_H->OSPEEDR |= LA_GPIO_H_2BIT_MASK;
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        /* R174.12: all 6 Port D inputs (PD2..PD7, 2-bit fields bits 15:4).
         * PD0/PD1/PD8..10/PD14..15 belong to FMC SDRAM and remain untouched. */
        __HAL_RCC_GPIOD_CLK_ENABLE();
        LA_PORT_GPIO_D->MODER &= ~LA_GPIO_D_2BIT_MASK;
        LA_PORT_GPIO_D->OSPEEDR |= LA_GPIO_D_2BIT_MASK;
    }
    la_apply_pull_hw(groups, la_pull_cfg);
    la_h8_lut_init();

    la_dma_h_on = 0u;
    {
        int i;
        uint8_t use_fifo = (solved_rate > LA_DIRECT_MAX_RATE) ? 1u : 0u;
        la_init_byte_mode = pure_h_byte;
        la_init_circular = circular;
        la_init_fifo_mode = use_fifo;
        for (i = 0; i < la_cand_n && la_dma_h_on == 0u; i++) {
            if (la_stream_init(&la_dma_h, la_cand[i]) == 0) {
                la_stream_h = la_cand[i];
                la_dma_h_on = 1u;
            }
        }
    }
    if (la_dma_h_on == 0u) {
        return ENF_LOGIC_ERR_DMA_INIT;
    }
    la_dma_d_on = 0u;
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        int i;
        uint8_t use_fifo = (solved_rate > LA_DIRECT_MAX_RATE) ? 1u : 0u;
        la_init_byte_mode = 0u;
        la_init_circular = circular;
        la_init_fifo_mode = use_fifo;
        for (i = 0; i < la_cand_n && la_dma_d_on == 0u; i++) {
            if (la_cand[i] == la_stream_h) {
                continue;
            }
            if (la_stream_init(&la_dma_d, la_cand[i]) == 0) {
                la_stream_d = la_cand[i];
                la_dma_d_on = 1u;
            }
        }
        if (la_dma_d_on == 0u) {
            return ENF_LOGIC_ERR_DMA_D_INIT;
        }
    }
    /* R174.12 / R183 / R186: drop any dirty WBWA D-cache lines over the target
     * record BEFORE DMA starts. When circular != 0u (Live stream), arm STM32H7
     * Hardware Double-Buffer Mode (DMA_SxCR_DBM, M0AR = Bank 0, M1AR = Bank 1)
     * with 32-byte cache-line-aligned ping-pong banks so the CPU invalidates
     * and drains the quiescent bank into SDRAM while DMA writes the active bank. */
    la_dbm_bank = 0u;
    if (circular != 0u) {
        uint32_t bank = depth / 2u;
        if (pure_h_byte != 0u) {
            if (bank >= 32u) {
                bank &= ~31u; /* exact 32-byte D-cache line boundary for M1AR */
            } else if (bank < 8u) {
                bank = 8u;
            }
            depth = 2u * bank;
            la_dbm_bank = bank;
            la_dcache_invalidate_span(la_buf_h_u8, depth);
            if (HAL_DMAEx_MultiBufferStart(
                    &la_dma_h,
                    (uint32_t)(((uintptr_t)&LA_PORT_GPIO_H->IDR) + 1u),
                    (uint32_t)(uintptr_t)&la_buf_h_u8[0],
                    (uint32_t)(uintptr_t)&la_buf_h_u8[bank],
                    bank) != HAL_OK) {
                return ENF_LOGIC_ERR_DMA_START;
            }
        } else {
            if (bank >= 16u) {
                bank &= ~15u; /* 16 halfwords = 32-byte D-cache line boundary */
            } else if (bank < 8u) {
                bank = 8u;
            }
            depth = 2u * bank;
            la_dbm_bank = bank;
            la_dcache_invalidate_span(la_buf_h, depth * 2u);
            if (la_dma_d_on != 0u) {
                la_dcache_invalidate_span(la_buf_d, depth * 2u);
            }
            if (HAL_DMAEx_MultiBufferStart(
                    &la_dma_h,
                    (uint32_t)(uintptr_t)&LA_PORT_GPIO_H->IDR,
                    (uint32_t)(uintptr_t)&la_buf_h[0],
                    (uint32_t)(uintptr_t)&la_buf_h[bank],
                    bank) != HAL_OK) {
                return ENF_LOGIC_ERR_DMA_START;
            }
            if (la_dma_d_on != 0u) {
                if (HAL_DMAEx_MultiBufferStart(
                        &la_dma_d,
                        (uint32_t)(uintptr_t)&LA_PORT_GPIO_D->IDR,
                        (uint32_t)(uintptr_t)&la_buf_d[0],
                        (uint32_t)(uintptr_t)&la_buf_d[bank],
                        bank) != HAL_OK) {
                    (void)HAL_DMA_Abort(&la_dma_h);
                    la_dma_d_on = 0u;
                    return ENF_LOGIC_ERR_DMA_D_START;
                }
            }
        }
    } else {
        if (pure_h_byte != 0u) {
            la_dcache_invalidate_span(la_buf_h_u8, depth);
            if (HAL_DMA_Start(&la_dma_h,
                              (uint32_t)(((uintptr_t)&LA_PORT_GPIO_H->IDR) + 1u),
                              (uint32_t)(uintptr_t)la_buf_h_u8, depth) != HAL_OK) {
                return ENF_LOGIC_ERR_DMA_START;
            }
        } else {
            la_dcache_invalidate_span(la_buf_h, depth * 2u);
            if (la_dma_d_on != 0u) {
                la_dcache_invalidate_span(la_buf_d, depth * 2u);
            }
            /* the HAL's own u32 length: depth never truncates (its NDTR is 16-bit,
             * the API's parameter is not) */
            if (HAL_DMA_Start(&la_dma_h, (uint32_t)(uintptr_t)&LA_PORT_GPIO_H->IDR,
                              (uint32_t)(uintptr_t)la_buf_h, depth) != HAL_OK) {
                return ENF_LOGIC_ERR_DMA_START;
            }
        }
        if (la_dma_d_on != 0u) {
            if (HAL_DMA_Start(&la_dma_d, (uint32_t)(uintptr_t)&LA_PORT_GPIO_D->IDR,
                              (uint32_t)(uintptr_t)la_buf_d, depth) != HAL_OK) {
                (void)HAL_DMA_Abort(&la_dma_h);
                la_dma_d_on = 0u;
                return ENF_LOGIC_ERR_DMA_D_START;
            }
        }
    }

    /* the timer: UEV triggers la_dma_h; internal CCR1=0 triggers la_dma_d on
     * the exact same timer period over its own independent DMAMUX1 line */
    memset(&la_tim, 0, sizeof(la_tim));
    la_tim.Instance = TIM4;
    la_tim.Init.Prescaler = psc;
    la_tim.Init.CounterMode = TIM_COUNTERMODE_UP;
    la_tim.Init.Period = arr;
    la_tim.Init.ClockDivision = TIM_CLOCKDIVISION_DIV1;
    la_tim.Init.RepetitionCounter = 0;
    la_tim.Init.AutoReloadPreload = TIM_AUTORELOAD_PRELOAD_DISABLE;
    if (HAL_TIM_Base_Init(&la_tim) != HAL_OK) {
        (void)HAL_DMA_Abort(&la_dma_h);
        if (la_dma_d_on != 0u) {
            (void)HAL_DMA_Abort(&la_dma_d);
            la_dma_d_on = 0u;
        }
        return ENF_LOGIC_ERR_TIMER_INIT;
    }
    la_tim.Instance->CNT = 0u;
    la_tim.Instance->SR = 0u;
    la_tim.Instance->CCR1 = 0u;
    la_tim.Instance->DIER |= TIM_DIER_UDE
        | ((la_dma_d_on != 0u) ? TIM_DIER_CC1DE : 0u);
    la_filled = 0u;
    la_depth = depth;
    la_groups = groups;
    la_captured_d = la_dma_d_on;
    la_byte_mode_h = pure_h_byte;
    la_circular_mode = (circular != 0u) ? 1u : 0u;
    la_fifo_hold = (circular != 0u && solved_rate > LA_DIRECT_MAX_RATE && depth >= 64u)
                 ? 16u
                 : 0u;
    la_quiesced = 0u;
    la_final_wpos = 0u;
    la_quiesce_us = 0ull;
    la_stream_rpos = 0u;
    la_actual_rate = solved_rate;
    la_stream_last_us = port_now_us(NULL);
    la_stream_rem_num = 0ull;
    la_q_head = 0u;
    la_q_tail = 0u;
    la_q_dropped = 0u;
    la_q_rpos = 0u;
    la_q_last_us = la_stream_last_us;
    la_q_rem_num = 0ull;
    la_running = 1u;
    if (HAL_TIM_Base_Start(&la_tim) != HAL_OK) {
        /* R671 (B08): this is the ONE failure path that is reached with the
         * DMA already RUNNING -- the streams were started several branches
         * above, and TIM4's DIER was armed for their requests just before
         * this call. The HAL_TIM_Base_Init path a few lines up aborts both
         * streams; this one used to abort nothing, so a board whose timer
         * refused to start was left with two enabled DMA2 streams and a
         * TIM4 still advertising UDE/CC1DE. TIM4 is shared with the PWM
         * block (see la_timer_busy), so the next owner to start that timer
         * would have driven DMA into this record. Tear the whole arm down,
         * in the order that cannot race: requests off at the source first,
         * then the transfers. */
        la_tim.Instance->DIER &= ~(TIM_DIER_UDE | TIM_DIER_CC1DE);
        (void)HAL_DMA_Abort(&la_dma_h);
        if (la_dma_d_on != 0u) {
            (void)HAL_DMA_Abort(&la_dma_d);
        }
        la_dma_d_on = 0u;
        la_running = 0u;
        la_captured_d = 0u;
        la_byte_mode_h = 0u;
        la_circular_mode = 0u;
        return ENF_LOGIC_ERR_TIMER_START;
    }
    return 0;
}

static uint32_t la_dbm_wpos(const DMA_HandleTypeDef *h);

static uint32_t la_wpos_now(const DMA_HandleTypeDef *h)
{
    return (la_quiesced != 0u) ? la_final_wpos : la_dbm_wpos(h);
}

/* R710 (v2-1 C-2): the clock twin of la_wpos_now, and the only clock
 * any LA reader may use. The pair must move together -- a latched
 * cursor read against a live clock is the exact shape of C-2: the
 * cursor says "nothing new", the clock says "a ring and a half went
 * by", and the estimate wins. */
static uint64_t la_now_us_latched(void)
{
    return (la_quiesced != 0u) ? la_quiesce_us : port_now_us(NULL);
}

static void la_disarm(void)
{
    /* R170 (his bench: LOGIC_ARM refused with 0x03 on every try): the old
     * early return meant a run that died between ARM and its first sample
     * left DMA2_Stream4/5 ENABLED — and an enabled stream makes the NEXT
     * HAL_DMA_Init answer HAL_ERROR, i.e. "bad parameter" for the rest of
     * the session. The disarm is unconditional now: the timer stops, both
     * streams abort, and the state is whatever the registers say. */
    /* R671 (B08): the timer stop and the DIER clear are UNCONDITIONAL, for
     * the same reason R170 made the aborts unconditional one paragraph
     * down. An arm that failed at HAL_TIM_Base_Start leaves la_running at
     * 0 with DIER still advertising UDE/CC1DE -- so a clear that lives
     * inside `if (la_running)` is skipped by exactly the case that needs
     * it, and the stale request bits survive every later stop. The handle
     * is NULL until the first arm, so the write is guarded by the
     * register's existence, never by our own idea of the state. */
    if (la_tim.Instance != NULL) {
        /* stop the pace FIRST, then the transfer: the byte that was in
         * flight is the honest end of the record */
        (void)HAL_TIM_Base_Stop(&la_tim);
        la_tim.Instance->DIER &= ~(TIM_DIER_UDE | TIM_DIER_CC1DE);
    }
    if (la_running) {
        /* the record ends where the FURTHEST stream got to: a lane pair must
         * describe the same span, never one port's extra sample */
        {
            uint32_t filled_h = la_depth - la_stream_ndtr(&la_dma_h);
            uint32_t filled_d = (la_dma_d_on != 0u)
                ? (la_depth - la_stream_ndtr(&la_dma_d)) : filled_h;
            la_filled = (filled_h < filled_d) ? filled_h : filled_d;
        }
    }
    /* R170/R171.2: the STOP and the aborts run ALWAYS — the old early return
     * on !la_running left an enabled stream behind for the next ARM.
     *
     * R171.2 (the HAL's own source, not a guess): HAL_DMA_Abort returns
     * HAL_ERROR WITHOUT clearing EN when hdma->State is not HAL_DMA_STATE_BUSY
     * — so an abort alone never frees a stream that a dead run (or another
     * owner) left READY-but-ENABLED. The EN bit is cleared here by hand, on
     * both streams, because that write is the only one that always lands. */
    (void)HAL_DMA_Abort(&la_dma_h);
    (void)HAL_DMA_Abort(&la_dma_d);
    if (la_dma_h.Instance != NULL) {
        la_stream_clear_enable(&la_dma_h);
    }
    if (la_dma_d.Instance != NULL) {
        la_stream_clear_enable(&la_dma_d);
    }
    __DSB();
    la_dma_d_on = 0u;
    la_running = 0u;
    la_circular_mode = 0u;
    la_fifo_hold = 0u;
    la_quiesced = 0u;
    la_final_wpos = 0u;
    la_quiesce_us = 0ull;
}

/* R163 / R183: the port's own record budget, asked by ENF_LogicDepthMax */
static uint32_t port_logic_capacity(void *ctx, uint16_t groups)
{
    (void)ctx;
    if (groups != ENF_LOGIC_GROUP_H) return 0u;
    return LA_PORT_SAMPLES_H1B;
}

static int port_logic_start(void *ctx, uint32_t rate_hz, uint32_t depth,
                            uint16_t trigger_mask, uint16_t trigger_value,
                            uint16_t pre_samples, uint16_t groups)
{
    (void)ctx;
    /* the trigger and the pre-split are the PORTABLE layer's (the H7's GPIO
     * has no comparator — the honest trigger is the software search in
     * enf_logic.c). Refusing here would lie about having hardware to arm. */
    (void)trigger_mask;
    (void)trigger_value;
    (void)pre_samples;
    return la_arm(rate_hz, depth, groups);
}

/* R694 (LA audit M-3): halt the capture but leave the ring readable.
 *
 * Above LA_DIRECT_MAX_RATE the streaming readers hold back la_fifo_hold
 * (16) samples, because the DMA FIFO may not have flushed its newest
 * words to memory yet and reading them would return stale SDRAM. That is
 * right while the capture runs. It was also never undone: at STOP the
 * ring was torn down with those 16 samples still in it, so EVERY capture
 * above 2 MS/s lost its last 16 samples -- deterministically, and with
 * the board reporting zero loss, because they were never "dropped", just
 * never collected.
 *
 * Stopping the writer first is what makes them safe to read: with the
 * stream disabled and a DSB behind it, what is in the ring is all there
 * is, and the hold has nothing left to protect against.
 *
 * This deliberately does NOT clear la_running or la_circular_mode -- both
 * readers check them, and clearing them here would close the door this
 * function exists to open. port_logic_stop still does the real teardown.
 */
static void port_logic_quiesce(void *ctx)
{
    (void)ctx;
    if (la_running == 0u || la_circular_mode == 0u || la_quiesced != 0u) {
        return;
    }
    /* R710 (v2-1 C-2): latch the CLOCK first, then the cursor. Both
     * must be taken before the stream is disabled -- afterwards NDTR no
     * longer describes a live transfer and wall time no longer
     * describes production. Time first is the conservative order: the
     * estimate it feeds (rate x elapsed) can then only be smaller than
     * what the cursor already proves, so the pair can fail to notice an
     * overrun but can never invent one. */
    la_quiesce_us = port_now_us(NULL);
    la_final_wpos = la_dbm_wpos(&la_dma_h);
    if (la_dma_d_on != 0u) {
        uint32_t wpos_d = la_dbm_wpos(&la_dma_d);
        uint32_t avail_h = (la_final_wpos >= la_stream_rpos)
                         ? (la_final_wpos - la_stream_rpos)
                         : (la_depth - la_stream_rpos + la_final_wpos);
        uint32_t avail_d = (wpos_d >= la_stream_rpos)
                         ? (wpos_d - la_stream_rpos)
                         : (la_depth - la_stream_rpos + wpos_d);
        if (avail_d < avail_h) {
            la_final_wpos = wpos_d;      /* the slower of the two groups */
        }
    }
    if (la_dma_h.Instance != NULL) {
        (void)HAL_DMA_Abort(&la_dma_h);
        la_stream_clear_enable(&la_dma_h);
    }
    if (la_dma_d_on != 0u && la_dma_d.Instance != NULL) {
        (void)HAL_DMA_Abort(&la_dma_d);
        la_stream_clear_enable(&la_dma_d);
    }
    __DSB();
    la_quiesced = 1u;
    la_fifo_hold = 0u;
}

static void port_logic_stop(void *ctx)
{
    (void)ctx;
    la_disarm();
}

static uint16_t port_logic_read(void *ctx, uint32_t from,
                                uint16_t *out, uint16_t count)
{
    uint32_t i;
    (void)ctx;
    if (out == NULL || from >= la_filled) {
        return 0u;
    }
    if ((uint32_t)count + from > la_filled) {
        count = (uint16_t)(la_filled - from);     /* the honest cut */
    }
    if (la_byte_mode_h != 0u) {
        la_dcache_invalidate_span(&la_buf_h_u8[from], (uint32_t)count);
        for (i = 0u; i < count; i++) {
            uint16_t raw_h = (uint16_t)(((uint16_t)la_buf_h_u8[from + i]) << 8);
            out[i] = ENF_LogicPackWord(raw_h, 0u, la_groups);
        }
        return count;
    }
    /* the DMA wrote memory: drop the CPU's stale view before reading it
     * (R174.12: 32-byte cache-line aligned, and gated on la_captured_d so
     * StopLogic() -> ReadLogicBlock() never zeroes Port D!)
     *
     * R670 (A-FW-01, B01): ONE call, the aligning one. Until now each of
     * these six sites ran the raw SCB_InvalidateDCache_by_Addr on
     * &buf[from] FIRST and the aligning helper second. `from` is a
     * sample index, so the raw address is unaligned whenever the host
     * reads anything but the first chunk -- and an unaligned invalidate
     * discards the whole 32-byte line containing it, i.e. the tail of
     * the PREVIOUS chunk, which the CPU may still hold dirty. Rounding
     * down and extending the span is the entire reason
     * la_dcache_invalidate_span exists; leaving the old line in front of
     * it meant the hazard was performed and then papered over. Every
     * test still passed, because the second call does leave the right
     * data visible. */
    la_dcache_invalidate_span(&la_buf_h[from], 2u * (uint32_t)count);
    if (la_captured_d != 0u) {
        la_dcache_invalidate_span(&la_buf_d[from], 2u * (uint32_t)count);
    }
    /* the ONE packing law lives in enf_logic.c — the port only supplies the
     * two raw port snapshots */
    for (i = 0u; i < count; i++) {
        uint16_t raw_d = (la_captured_d != 0u) ? la_buf_d[from + i] : 0u;
        out[i] = ENF_LogicPackWord(la_buf_h[from + i], raw_d, la_groups);
    }
    (void)LA_PORT_SHIFT;
    return count;
}

static void la_copy_contig_span(uint32_t from, uint16_t count, uint16_t *out)
{
    uint32_t k;
    if (count == 0u) {
        return;
    }
    if (la_byte_mode_h != 0u) {
        /* R716 (v2-1 5.3, Fix D): FOUR SAMPLES PER BUS ACCESS.
         *
         * Byte mode is the only mode this board has, and the loop that read
         * it took one uncached SDRAM access per raw sample to fetch a single
         * byte -- the narrowest possible use of a 32-bit bus. The ring is a
         * byte array, so four consecutive samples share one aligned word.
         *
         * ENF_LogicPackH8 is the same law as ENF_LogicPackWord specialised
         * for port_h = b << 8 (see enf.h); the port battery proves the two
         * agree on all 256 bytes rather than trusting this comment. An
         * un-captured Port H still reads as zero, exactly as before. */
        const uint8_t *src = &la_buf_h_u8[from];
        la_dcache_invalidate_span(src, (uint32_t)count);
        if ((la_groups & ENF_LOGIC_GROUP_H) == 0u) {
            for (k = 0u; k < count; k++) {
                out[k] = 0u;
            }
            return;
        }
        la_h8_lut_init();
        k = 0u;
#if !defined(__BYTE_ORDER__) || (__BYTE_ORDER__ == __ORDER_LITTLE_ENDIAN__)
        while (k < (uint32_t)count
               && ((((uintptr_t)src + k) & 3u) != 0u)) {
            out[k] = ENF_LogicPackH8(src[k]);
            k++;
        }
        while (k + 4u <= (uint32_t)count) {
            uint32_t quad;
            memcpy(&quad, src + k, sizeof quad);   /* aligned: one access */
            if (((quad ^ (quad >> 8)) & 0x00FFFFFFu) == 0u) {
                uint16_t packed = la_h8_pack_lut[(uint8_t)(quad >> 24)];
                out[k]      = packed;
                out[k + 1u] = packed;
                out[k + 2u] = packed;
                out[k + 3u] = packed;
            } else {
                out[k]      = la_h8_pack_lut[(uint8_t)(quad)];
                out[k + 1u] = la_h8_pack_lut[(uint8_t)(quad >> 8)];
                out[k + 2u] = la_h8_pack_lut[(uint8_t)(quad >> 16)];
                out[k + 3u] = la_h8_pack_lut[(uint8_t)(quad >> 24)];
            }
            k += 4u;
        }
#endif
        for (; k < (uint32_t)count; k++) {
            out[k] = ENF_LogicPackH8(src[k]);
        }
        return;
    }
    la_dcache_invalidate_span(&la_buf_h[from], 2u * (uint32_t)count);
    if (la_captured_d != 0u) {
        la_dcache_invalidate_span(&la_buf_d[from], 2u * (uint32_t)count);
    }
    for (k = 0u; k < count; k++) {
        uint16_t raw_d = (la_captured_d != 0u) ? la_buf_d[from + k] : 0u;
        out[k] = ENF_LogicPackWord(la_buf_h[from + k], raw_d, la_groups);
    }
}

static int port_logic_stream_start(void *ctx, uint32_t rate_hz,
                                   uint32_t depth, uint16_t groups)
{
    (void)ctx;
    la_init_circular = 1u;
    return la_arm(rate_hz, depth, groups);
}

/* R694: the write cursor, valid both while the DMA runs and after
 * port_logic_quiesce has stopped it. Everything that used la_dbm_wpos to
 * find out how much data the ring holds must go through this, or it will
 * read a disabled stream's NDTR and conclude the ring is empty. */
static uint32_t la_wpos_now(const DMA_HandleTypeDef *h);

static uint32_t la_dbm_wpos(const DMA_HandleTypeDef *h)
{
    const DMA_Stream_TypeDef *s = (const DMA_Stream_TypeDef *)h->Instance;
    uint32_t cr1;
    uint32_t cr2;
    uint32_t ndtr;
    uint32_t tries;
    uint32_t bank_off;
    uint32_t in_bank;

    if (la_depth == 0u) {
        return 0u;
    }
    if (la_dbm_bank == 0u) {
        ndtr = s->NDTR;
        return (ndtr > 0u && ndtr <= la_depth) ? (la_depth - ndtr) : 0u;
    }

    /* R187: atomic (CT, NDTR, CT) read + exact ndtr==0 end-of-bank handling.
     * During the 1-2 AHB clock transition at the end of a DBM bank before
     * NDTR reloads and CT flips (hit frequently at 50..200 kS/s because
     * ENF_Poll samples NDTR hundreds of times per TIM4 period), NDTR reads 0
     * while CT still names the completed bank. Mapping ndtr==0 to 0 instead
     * of la_dbm_bank jumped wpos backwards by 32,736 samples and replayed the
     * stale opposite bank across all 7 lanes. */
    cr1 = s->CR & DMA_SxCR_CT;
    ndtr = s->NDTR;
    for (tries = 0u; tries < 4u; tries++) {
        cr2 = s->CR & DMA_SxCR_CT;
        if (cr1 == cr2 && ndtr != 0u) {
            break;
        }
        cr1 = cr2;
        ndtr = s->NDTR;
    }

    if (la_dbm_bank == 0u || ndtr > la_dbm_bank) {
        return (ndtr == 0u || ndtr >= la_depth) ? 0u : (la_depth - ndtr);
    }

    bank_off = (cr1 != 0u) ? la_dbm_bank : 0u;
    in_bank = (ndtr == 0u) ? la_dbm_bank : (la_dbm_bank - ndtr);
    return (bank_off + in_bank) % la_depth;
}

/* ---- R670 (A-FW-03, B03, B04): ONE overrun decision ---------------------
 *
 * Two readers walk the same circular DMA ring: port_logic_stream_read,
 * which hands raw words to the control plane, and la_rle_pump_from_dbm,
 * which run-length-encodes them into the streaming queue. Both face the
 * identical hazard -- NDTR and elapsed time cannot prove how many laps
 * the DMA made, so once the unread span passes safe_cap the reader no
 * longer knows WHICH samples it is holding.
 *
 * Both computed safe_cap and est_samples with the same arithmetic,
 * character for character, and then disagreed about what to do:
 *
 *   stream_read  rescued the newest clean_tail samples (cap + the FIFO
 *                hold, bounded by safe_cap), reported the rest as
 *                dropped, and returned real data.
 *   pump         threw the whole ambiguous span away -- `la_q_rpos =
 *                wpos` -- and returned nothing but a gap marker.
 *
 * So the same overrun on the same ring cost nothing in one window and
 * everything in the other, and the queue path lost samples it was
 * perfectly able to prove it held: the newest ones, the ones nothing
 * has overwritten yet, sitting immediately behind the write cursor.
 * That is the "preserve without loss on board" item A-FW-03 and B03
 * have carried open, and the undefined suffix B04 names.
 *
 * The decision is made here, once, and both callers obey it. The policy
 * is the one stream_read already had, because it is the correct one:
 * the tail immediately behind the write cursor is the span the DMA has
 * most recently written and is least likely to overwrite next, so it is
 * both the freshest data and the safest to keep.
 *
 * Ordering is unchanged and remains the law of this file: the gap is
 * reported BEFORE the salvaged suffix, so a host that reads a gap
 * marker knows every sample after it is newer than every sample before
 * it. */
typedef struct {
    uint32_t keep;      /* newest samples that may still be trusted */
    uint32_t dropped;   /* samples the ring can no longer prove it holds */
} la_overrun_plan;

/* R688 (LA audit C-3, second term): pull the clock's estimate onto the
 * residue the DMA cursor actually measures.
 *
 * est_samples = rate x elapsed is a guess at how many samples were produced
 * while nobody was reading. The audit measured it wrong by +8 and +24
 * samples on two instrumented events, and that error lands directly in
 * Header.First, so every timestamp after an overrun is shifted and the seam
 * the host inserts is the wrong length. The error never self-corrects: it
 * accumulates once per event, forever.
 *
 * The audit concluded this needs a lap counter, i.e. a DMA interrupt the LA
 * path does not have. It does not. THE RING IS ALREADY A MODULO COUNTER:
 *
 *     raw_avail = (wpos - rpos) mod depth
 *     true_unread = produced_abs - rpos_abs
 *     produced_abs = wpos (mod depth),  rpos_abs = rpos (mod depth)
 *  => true_unread = raw_avail (mod depth)        -- exactly, by construction
 *
 * So the cursor already knows WHERE in the lap we are, to the sample, in
 * hardware. The only thing missing is WHICH lap, and that is a coarse
 * question the clock answers easily. Snapping the estimate to the nearest
 * value congruent to raw_avail therefore removes the whole residue error.
 *
 * Checked against the audit's own instrumented events (depth 65472, implied
 * by its safe_cap of 65216): true_unread - raw_avail was 2 x depth and
 * 1 x depth EXACTLY, and snapping makes both events land on the true index
 * with zero error instead of +24 and +40.
 *
 * The margin is the half-period: the snap is exact while the clock error
 * stays under depth/2, which at depth 65472 is 32736 samples against a
 * measured worst case of 24 -- a factor of 1363. But a shallow ring has no
 * such luxury (at the 64-sample minimum the half-period is 32, and 24 is
 * already most of it), so the correction is refused when it is larger than
 * depth/8. A refusal leaves the old estimate in place: no worse than today,
 * and never a confidently wrong lap. */
static uint64_t la_snap_to_ring(uint64_t est_samples, uint32_t raw_avail,
                                uint32_t depth)
{
    uint64_t d;
    uint64_t res;
    uint64_t num;
    uint64_t k;
    uint64_t snapped;
    uint64_t delta;

    if (depth == 0u) {
        return est_samples;
    }
    d = (uint64_t)depth;
    res = (uint64_t)(raw_avail % depth);
    /* the nearest value >= 0 that is congruent to res, ties rounding up */
    num = est_samples + (d / 2u);
    k = (num >= res) ? ((num - res) / d) : 0ull;
    snapped = res + k * d;
    delta = (snapped > est_samples) ? (snapped - est_samples)
                                    : (est_samples - snapped);
    /* Refuse a correction the ring is too shallow to make unambiguous. */
    if (delta > (d / 8u)) {
        return est_samples;
    }
    return snapped;
}

/* ---- R716 (v2-1 C-1): THE READ BARRIER, RE-PROVED MID-DRAIN ---------
 *
 * Both readers prove `raw_avail <= safe_cap` once, from a cursor read at
 * the top of the call, and then copy for as long as it takes. The proof
 * is only true at the instant the cursor was read. The DMA is
 * free-running and has `depth - raw_avail` samples of slack; if the
 * pump costs more than one sample-period per sample it overtakes the
 * reader INSIDE the call, and from that point the loop copies bytes the
 * DMA has already overwritten -- data from one ring later -- and pushes
 * them under the old labels. The next call sees that a ring's worth of
 * time has passed and queues a gap, but the gap lands AFTER the
 * mislabelled stretch, so the host is told the splice is somewhere it
 * is not. Nothing on the wire can detect this: Header.First stays
 * continuous, so the host's own sequence arithmetic has no objection.
 *
 * The audit measured it: at 5 MS/s with a 233 ns/sample pump, 40 938
 * samples arrive wrong at their own index and every one of them equals
 * the true sample exactly `depth` positions later. The cliff is at
 * cost x rate = 1 and it is vertical -- 100% clean on one side, ~12%
 * delivered and corrupt on the other.
 *
 * So the barrier is re-proved once per chunk, against two witnesses:
 *
 *   the cursor -- raw can only GROW while nothing is consumed, so if
 *                 the modulo distance from the reader to the write
 *                 cursor has SHRUNK below what we still intend to read,
 *                 the cursor has come round past us.
 *   the clock  -- if most of a ring's worth of time has gone by since
 *                 THIS CALL read its cursor, the cursor's answer is
 *                 ambiguous even when it looks sane.
 *
 * R717 fixes the instant the clock witness measures from. It first
 * measured elapsed time from la_q_last_us / la_stream_last_us -- the
 * timestamp of the last sample actually DELIVERED. That is a different
 * question, and it made the barrier fire on healthy readers: the shared
 * overrun branch tolerates est up to safe_cap (depth - 256), while this
 * witness trips at (depth + safe_cap) / 2 = depth - 128, so a reader that
 * arrived with est anywhere in the last 128 samples below safe_cap had
 * only to spend 129 samples' worth of time copying -- about 26 us at
 * 5 MS/s, which any real copy exceeds -- and the barrier refused a read
 * that was perfectly good. Refusing it loses nothing by itself, but it
 * leaves the span unread, so the NEXT call arrives past safe_cap and
 * takes the overrun branch: a near-miss is converted into real, reported
 * loss. On a slow host poll that is a steady drip of invented gaps.
 *
 * The barrier's question was never "how long since the last delivered
 * sample"; it is "has the world moved since I proved this barrier". So
 * the reference is the clock reading taken WITH the top-of-call cursor,
 * and the threshold keeps its meaning: a whole-ring slip inside one call
 * still means a ring's worth of time passed inside that call. Detection
 * is unchanged -- the lap is still caught -- and the false positive is
 * gone by construction, because a healthy call spends far less than half
 * a ring of time between reading its cursor and finishing a chunk.
 *
 * This is NOT a guard inside a per-sample hot loop (which 5.3 rejects
 * for cost): it is one cursor read and one division per 512 samples.
 *
 * On failure the caller discards the chunk it just copied and leaves
 * the loop WITHOUT advancing its read cursor or its sample clock. That
 * is the whole point: the next call then takes the ordinary shared
 * overrun branch above, which declares the loss in the right place,
 * with its gap marker before the salvaged suffix. The fix makes
 * saturation HONEST; it does not make the board faster (5.3, Fix C/D).
 *
 * The clock threshold is (depth + safe_cap) / 2 and not safe_cap: the
 * stricter form fails two of this repo's own R670 checks on a
 * 128-sample ring, where safe_cap is most of the ring and an ordinary
 * healthy drain can legitimately straddle it. */
static int la_read_barrier_holds(uint32_t rpos, uint32_t pending,
                                 uint64_t ref_us, uint32_t safe_cap)
{
    uint32_t wpos2, raw2;
    uint64_t now2, dt2, est2;

    if (la_depth == 0u) {
        return 0;
    }
    wpos2 = la_wpos_now(&la_dma_h);
    raw2 = (wpos2 >= rpos) ? (wpos2 - rpos) : (la_depth - rpos + wpos2);
    if (la_dma_d_on != 0u) {
        uint32_t wpos_d = la_wpos_now(&la_dma_d);
        uint32_t raw_d = (wpos_d >= rpos) ? (wpos_d - rpos)
                                          : (la_depth - rpos + wpos_d);
        if (raw_d < raw2) {
            raw2 = raw_d;
        }
    }
    if (raw2 < pending) {
        return 0;
    }
    now2 = la_now_us_latched();
    dt2 = (now2 >= ref_us) ? (now2 - ref_us) : 0ull;
    est2 = (la_actual_rate > 0u)
         ? ((dt2 * (uint64_t)la_actual_rate) / 1000000ull)
         : 0ull;
    if (est2 >= (uint64_t)((la_depth + safe_cap) / 2u)) {
        return 0;
    }
    return 1;
}

static la_overrun_plan la_overrun_decide(uint32_t raw_avail,
                                         uint64_t est_samples,
                                         uint32_t safe_cap,
                                         uint32_t want,
                                         uint32_t hold,
                                         uint32_t depth)
{
    la_overrun_plan plan;
    uint32_t clean_tail = (safe_cap > want + hold) ? (want + hold) : safe_cap;
    uint32_t clean_win;
    /* THE WRITE CURSOR IS THE ONLY WITNESS THAT SAMPLES EXIST.
     *
     * est_samples comes from the clock: rate x elapsed. It is the right
     * instrument for HOW MANY samples were produced, and the wrong one
     * for WHETHER any were. When the DMA cursor has not moved at all,
     * nothing was written into this ring however much time has passed --
     * a stalled stream, a stopped engine, a bench that froze the
     * peripheral. Salvaging a "fresh tail" there would re-read bytes
     * from the previous lap and present them as new samples, which is
     * fabrication, not recovery.
     *
     * So: the clock decides the size of the loss, the cursor decides
     * whether there is anything to keep. */
    if (raw_avail == 0u) {
        clean_tail = 0u;
    }
    /* R688 (LA audit C-3, first term): this was `clean_tail - hold`, and
     * that one subtraction is a systematic +hold error in Header.First on
     * EVERY overrun event, for the life of the capture.
     *
     * plan.keep is clean_tail: the cursor jumps to wpos - keep, so ALL
     * clean_tail samples survive in the ring. The caller then reads only
     * keep - hold of them this round, because the last `hold` may still be
     * sitting in the DMA FIFO rather than in memory -- but those held
     * samples are not lost, they are read on the NEXT round as ordinary
     * data. Crediting only keep - hold therefore counted them as dropped
     * AND delivered them, once per event, with nothing on the wire able to
     * notice.
     *
     * The audit confirmed the diagnosis the cleanest way there is: with the
     * bias in place the reported-loss error over 10 overruns was +161, i.e.
     * 10 x 16 + 1 -- exactly la_fifo_hold per event. */
    clean_win = clean_tail;
    plan.keep = clean_tail;
    /* Now that the loss is measured against the samples that really
     * survive, remove the clock's residue error too (la_snap_to_ring).
     * Both terms of the drift are addressed here; what remains is only a
     * whole-lap ambiguity, which needs a witness the hardware does not
     * provide. */
    est_samples = la_snap_to_ring(est_samples, raw_avail, depth);
    /* R716 (v2-1 m-1): NO LAP, NO REWIND, NO INVENTED LOSS.
     *
     * clean_tail is bounded by safe_cap, which on a shallow ring is MORE
     * than is unread. The cursor then jumps to wpos - keep, i.e. BACKWARDS
     * past the reader: those samples are delivered twice and the "at least
     * one" clause below adds a phantom loss on top, so Header.First is
     * permanently wrong by the difference. The audit caught it on a
     * 1024-sample ring -- `cursor moved -4 samples while Header.First moved
     * +1`, and every later block wrong at its own index.
     *
     * When the estimate says fewer than `depth` samples were produced since
     * the reader's own timestamp, no lap is possible: nothing has been
     * overwritten, raw_avail IS the unread span, and it is the whole truth.
     * So keep may never exceed it, and the loss is exactly the samples we
     * are choosing not to carry this round -- which is 0 when we take them
     * all. A zero needs no seam, and the callers already emit none:
     * la_rle_note_drop(0) adds nothing and la_rle_flush_gap() returns at
     * once while la_q_dropped is 0.
     *
     * The "at least one" floor below therefore applies only where it was
     * ever justified: when a lap IS evidenced and the count is a guess. */
    if (depth > 0u && est_samples < (uint64_t)depth) {
        if (plan.keep > raw_avail) {
            plan.keep = raw_avail;
        }
        plan.dropped = raw_avail - plan.keep;
        return plan;
    }
    /* At least one sample is always reported lost: reaching this branch
     * IS the loss, even when the estimate cannot put a number on it.
     *
     * R688: saturate rather than truncate on the way down to u32. A stall
     * long enough to produce more than 2^32 samples would otherwise wrap
     * and report a SMALL loss for an enormous one -- the same class of
     * under-report this round exists to end. */
    if (est_samples > (uint64_t)clean_win) {
        uint64_t loss = est_samples - (uint64_t)clean_win;
        plan.dropped = (loss > 0xFFFFFFFFull) ? 0xFFFFFFFFu : (uint32_t)loss;
    } else {
        plan.dropped = 1u;
    }
    return plan;
}

static uint16_t port_logic_stream_read(void *ctx, uint16_t *out,
                                       uint16_t cap, uint32_t *dropped_out)
{
    uint32_t wpos, raw_avail, avail, safe_cap;
    uint64_t now_us, dt_us, est_samples;
    uint16_t take, first_part;

    ENF_PROF_BEGIN(t0);

    (void)ctx;
    if (dropped_out != NULL) {
        *dropped_out = 0u;
    }
    if (out == NULL || cap == 0u || !la_running || !la_circular_mode || la_depth == 0u) {
        return 0u;
    }

    wpos = la_wpos_now(&la_dma_h);
    raw_avail = (wpos >= la_stream_rpos)
              ? (wpos - la_stream_rpos)
              : (la_depth - la_stream_rpos + wpos);
    if (la_dma_d_on != 0u) {
        uint32_t wpos_d = la_wpos_now(&la_dma_d);
        uint32_t avail_d = (wpos_d >= la_stream_rpos)
                         ? (wpos_d - la_stream_rpos)
                         : (la_depth - la_stream_rpos + wpos_d);
        if (avail_d < raw_avail) {
            raw_avail = avail_d;
            wpos = wpos_d;
        }
    }

    safe_cap = (la_depth > 256u) ? (la_depth - 256u)
             : ((la_depth > 4u) ? (la_depth - 4u) : la_depth);
    now_us = la_now_us_latched();
    dt_us = (now_us >= la_stream_last_us) ? (now_us - la_stream_last_us) : 0ull;
    est_samples = (la_actual_rate > 0u)
                ? ((dt_us * (uint64_t)la_actual_rate + la_stream_rem_num) / 1000000ull)
                : 0ull;

    if (est_samples >= (uint64_t)safe_cap || raw_avail > safe_cap) {
        /* R670: the shared decision -- see la_overrun_decide.
         *
         * R694 used to exempt this branch while quiesced (the guard read
         * `la_quiesced == 0u &&`), because est_samples is rate x elapsed
         * and a stopped DMA keeps producing in that arithmetic for as
         * long as the host takes to collect the tail -- so the recovery
         * would discard the very tail the quiesce was opened to deliver.
         *
         * R710 (v2-1 C-2) removes the exemption and stops the CLOCK
         * instead: now_us comes from la_now_us_latched(), which freezes
         * at the instant the writer was halted. Elapsed stops growing
         * because time stopped. The first read after the latch therefore
         * still decides a REAL overrun -- the one that happened before
         * the stop, which the exemption used to report as zero loss --
         * and no later read can invent one, because dt_us cannot grow
         * once both terms are fixed. */
        la_overrun_plan plan = la_overrun_decide(raw_avail, est_samples,
                                                 safe_cap, (uint32_t)cap,
                                                 la_fifo_hold, la_depth);
        la_stream_rpos = (wpos + la_depth - plan.keep) % la_depth;
        raw_avail = plan.keep;
        if (dropped_out != NULL) {
            *dropped_out = plan.dropped;
        }
        la_stream_last_us = now_us - ((la_actual_rate > 0u)
            ? (((uint64_t)plan.keep * 1000000ull) / (uint64_t)la_actual_rate)
            : 0ull);
        la_stream_rem_num = 0ull;
    }

    if (raw_avail == 0u) {
        la_stream_last_us = now_us;
        la_stream_rem_num = 0ull;
        return 0u;
    }
    if (raw_avail <= la_fifo_hold) {
        return 0u;
    }
    avail = raw_avail - la_fifo_hold;

    take = (avail > (uint32_t)cap) ? cap : (uint16_t)avail;
    first_part = (la_stream_rpos + (uint32_t)take <= la_depth)
               ? take
               : (uint16_t)(la_depth - la_stream_rpos);
    la_copy_contig_span(la_stream_rpos, first_part, out);
    if (take > first_part) {
        la_copy_contig_span(0u, (uint16_t)(take - first_part), out + first_part);
    }
    /* R716 (v2-1 C-1): the same barrier the push pump re-proves per chunk.
     * This leg copies once per call, so once is enough. Returning 0 leaves
     * la_stream_rpos and la_stream_last_us untouched, so the caller
     * consumes nothing and the next read reaches the overrun branch with a
     * clock that has had time to grow -- the loss is declared there, not
     * papered over by delivering samples from the wrong lap. */
    if (!la_read_barrier_holds(la_stream_rpos, raw_avail,
                               now_us, safe_cap)) {
        return 0u;
    }
    /* B02/B-9: the logic capture drain, measured where the work is. Only
     * the path that actually moves samples is sampled -- an early return
     * that moved nothing is not a cost, and counting it would drag every
     * average toward zero and hide the real worst case.
     *
     * R705c (M-4c): spelled ENF_PROF_LOGIC_DRAIN because that is what it
     * is. This runs in THREAD context, not an ISR -- see the slot's
     * comment in enf.h. The index is unchanged; only the word is. */
    ENF_PROF_END(t0, ENF_PROF_LOGIC_DRAIN);
    return take;
}

/* R671 (B13): the streaming clock, readable from outside.
 *
 * la_stream_last_us is the sample-counted wall clock the overrun
 * decision divides by. At a rate that does not divide 1 us (3 MS/s is
 * one third of a microsecond per sample) a clock that rounded each step
 * would shed up to a microsecond per consume and the estimate would
 * drift away from the write cursor within a second of streaming --
 * which is precisely the quantity B13 says is "modelled but not
 * measured". The rational remainder (la_stream_rem_num) exists to stop
 * that, so the remainder has to be observable or the claim is a
 * comment. Read-only; no caller may set it. */
uint64_t ENF_PortStreamClockUs(void)
{
    return la_stream_last_us;
}

static void port_logic_stream_consume(void *ctx, uint16_t count)
{
    uint64_t now_us;
    (void)ctx;
    if (!la_running || !la_circular_mode || la_depth == 0u || count == 0u) {
        return;
    }
    la_stream_rpos = (la_stream_rpos + (uint32_t)count) % la_depth;
    if (la_actual_rate > 0u) {
        uint64_t num = (uint64_t)count * 1000000ull + la_stream_rem_num;
        la_stream_last_us += num / (uint64_t)la_actual_rate;
        la_stream_rem_num = num % (uint64_t)la_actual_rate;
    }
    /* R710 (v2-1 C-2): the latched clock here too. This clamp says
     * "the sample clock may not run ahead of real time"; while quiesced
     * the production clock IS la_quiesce_us, and clamping against a wall
     * clock that keeps ticking after the writer stopped lets the sample
     * clock claim production time that never happened -- which is
     * exactly what the next read's estimate then spends. */
    now_us = la_now_us_latched();
    if (la_stream_last_us > now_us) {
        la_stream_last_us = now_us;
        la_stream_rem_num = 0ull;
    }
}

static uint16_t port_logic_supported_groups(void *ctx)
{
    (void)ctx;
    return ENF_BOARD_LA_GROUPS;
}

static uint16_t port_logic_supported_lanes(void *ctx)
{
    (void)ctx;
    return (uint16_t)((1u << ENF_BOARD_LA_LANES) - 1u);
}

static void port_logic_set_lane_mask(void *ctx, uint16_t lane_mask)
{
    (void)ctx;
    /* The portable 0xFFFF sentinel means every *physical* input, not D7+. */
    la_lane_mask = (uint16_t)(lane_mask & port_logic_supported_lanes(ctx));
}

/* A loss count is a u32 wire value. Saturate rather than wrapping.
 * The rejected-new-sample portion is exact until saturation. Any count
 * containing a raw DMA-overrun is an estimate, even if saturated: NDTR
 * alone cannot reveal complete unseen laps or prove a lower bound. */
static void la_rle_note_drop(uint32_t count)
{
    if (count > 0xFFFFFFFFu - la_q_dropped) {
        la_q_dropped = 0xFFFFFFFFu;
    } else {
        la_q_dropped += count;
    }
}

/* The data wire marks a gap BEFORE a block, never inside it. Store each
 * gap in two run==0 queue entries: the two words are its low/high u16.
 * Runs always have length >= 1, so this needs no extra SDRAM array or wire
 * change. Queue operations are owned by the same poll thread as before. */
static void la_rle_flush_gap(void)
{
    uint32_t used = la_q_head - la_q_tail;
    if (la_q_dropped == 0u) return;
    if (used >= 2u && la_rle_run[(la_q_head - 1u) & LA_RLE_Q_MASK] == 0u) {
        uint32_t lo = (la_q_head - 2u) & LA_RLE_Q_MASK;
        uint32_t hi = (la_q_head - 1u) & LA_RLE_Q_MASK;
        uint32_t old = (uint32_t)la_rle_word[lo] | ((uint32_t)la_rle_word[hi] << 16);
        uint32_t value = (la_q_dropped > 0xFFFFFFFFu - old) ? 0xFFFFFFFFu : old + la_q_dropped;
        la_rle_word[lo] = (uint16_t)value;
        la_rle_word[hi] = (uint16_t)(value >> 16);
        la_q_dropped = 0u;
    } else if (used <= LA_RLE_Q_CAP - 2u) {
        uint32_t lo = la_q_head & LA_RLE_Q_MASK;
        uint32_t hi = (la_q_head + 1u) & LA_RLE_Q_MASK;
        la_rle_run[lo] = la_rle_run[hi] = 0u;
        la_rle_word[lo] = (uint16_t)la_q_dropped;
        la_rle_word[hi] = (uint16_t)(la_q_dropped >> 16);
        la_q_head += 2u;
        la_q_dropped = 0u;
    }
    /* If full, leave the pending gap AFTER the queued runs. New samples
     * cannot be appended until it has a position; account for them below. */
}

/* R716 (v2-1 5.3, Fix C): the open run is counted in REGISTERS.
 *
 * la_rle_word and la_rle_run live in SDRAM (ENF_SECTION_SDRAM), and this
 * board's SDRAM is not data-cached: the Cube project marks region 1
 * Shareable, and a Cortex-M7 treats Normal Cacheable Shared locations as
 * Non-cacheable unless CACR.SIWT says otherwise -- which nothing in this
 * repository or the owner's project writes. So each access here was a bus
 * transaction to a 90 MHz CAS-3 part, and the two arrays are 131 072 bytes
 * apart, which puts the pair in different rows of the same internal bank.
 *
 * The common case -- a sample that CONTINUES the current run -- used to
 * cost three of those: load la_rle_run[last], load la_rle_word[last],
 * store la_rle_run[last]. Per raw sample. That is 25 instructions and 3
 * SDRAM accesses for an operation whose entire state is two u16.
 *
 * Now the tail entry is adopted into locals on entry and written back only
 * when the run ENDS or the call returns. Same entries, same order, same
 * queue -- the byte stream is unchanged, which is what the port battery
 * checks. A continuing sample costs no SDRAM at all.
 *
 * The queue is handed back WHOLE before either rare path that reads it
 * (la_rle_flush_gap and la_rle_note_drop both touch the tail entry), so no
 * observer ever sees an under-counted run. There is no concurrent reader:
 * port_logic_stream_peek_rle pumps and then reads on the same thread. */
static void la_rle_push_words(const uint16_t *words, uint16_t count)
{
    uint16_t i;
    uint16_t mask = la_lane_mask;
    uint32_t open_at = 0u;    /* queue slot the open run occupies */
    uint16_t open_w = 0u;     /* its word  -- mirror of la_rle_word[open_at] */
    uint16_t open_run = 0u;   /* its count -- 0 means "no run is open" */

    /* Adopt the queue's current tail entry, if it is a run and not a gap
     * marker, so a run continuing across two calls still compacts. */
    if (la_q_head != la_q_tail) {
        uint32_t last = (la_q_head - 1u) & LA_RLE_Q_MASK;
        if (la_rle_run[last] != 0u) {
            open_at = last;
            open_w = la_rle_word[last];
            open_run = la_rle_run[last];
        }
    }

    for (i = 0u; i < count; i++) {
        uint16_t w;
        if (la_q_dropped != 0u) {
            if (open_run != 0u) {
                la_rle_run[open_at] = open_run;
                open_run = 0u;
            }
            la_rle_flush_gap();
            if (la_q_dropped != 0u) {
                la_rle_note_drop(1u);
                continue;
            }
        }
        if (open_run != 0u && open_run <= 65531u
            && (uint32_t)i + 4u <= (uint32_t)count) {
            if ((uint16_t)(words[i] & mask) == open_w
                && (uint16_t)(words[i + 1u] & mask) == open_w
                && (uint16_t)(words[i + 2u] & mask) == open_w
                && (uint16_t)(words[i + 3u] & mask) == open_w) {
                open_run = (uint16_t)(open_run + 4u);
                i = (uint16_t)(i + 3u);
                continue;
            }
        }
        w = (uint16_t)(words[i] & mask);
        if (open_run != 0u && open_w == w && open_run < 65535u) {
            open_run = (uint16_t)(open_run + 1u);
            continue;
        }
        if (open_run != 0u) {
            la_rle_run[open_at] = open_run;
            open_run = 0u;
        }
        if ((la_q_head - la_q_tail) >= LA_RLE_Q_CAP) {
            /* Preserve already queued data. Bounded memory cannot preserve
             * a new transition indefinitely; report it after that prefix. */
            la_rle_note_drop(1u);
            continue;
        }
        open_at = la_q_head & LA_RLE_Q_MASK;
        la_rle_word[open_at] = w;
        la_rle_run[open_at] = 1u;
        open_w = w;
        open_run = 1u;
        la_q_head++;
    }
    if (open_run != 0u) {
        la_rle_run[open_at] = open_run;
    }
}

static void la_rle_pump_from_dbm(void)
{
    uint32_t wpos, raw_avail, avail, safe_cap;
    uint64_t now_us, dt_us, est_samples;
    uint16_t scratch[LA_PUMP_CHUNK_WORDS];

    if (!la_running || !la_circular_mode || la_depth == 0u) {
        return;
    }
    wpos = la_wpos_now(&la_dma_h);
    raw_avail = (wpos >= la_q_rpos)
              ? (wpos - la_q_rpos)
              : (la_depth - la_q_rpos + wpos);
    if (la_dma_d_on != 0u) {
        uint32_t wpos_d = la_wpos_now(&la_dma_d);
        uint32_t avail_d = (wpos_d >= la_q_rpos)
                         ? (wpos_d - la_q_rpos)
                         : (la_depth - la_q_rpos + wpos_d);
        if (avail_d < raw_avail) {
            raw_avail = avail_d;
            wpos = wpos_d;
        }
    }

    safe_cap = (la_depth > 256u) ? (la_depth - 256u)
             : ((la_depth > 4u) ? (la_depth - 4u) : la_depth);
    now_us = la_now_us_latched();
    dt_us = (now_us >= la_q_last_us) ? (now_us - la_q_last_us) : 0ull;
    est_samples = (la_actual_rate > 0u)
                ? ((dt_us * (uint64_t)la_actual_rate + la_q_rem_num) / 1000000ull)
                : 0ull;

    if (est_samples >= (uint64_t)safe_cap || raw_avail > safe_cap) {
        /* R710 (v2-1 C-2): this guard used to read `la_quiesced == 0u &&`
         * for the reason spelled out at the matching branch in
         * port_logic_stream_read -- a stopped DMA produces nothing, so a
         * rate x elapsed estimate must not be allowed to declare an
         * overrun. The clock is latched now (la_now_us_latched), so the
         * estimate stops on its own and the branch can stay armed: a
         * real overrun from before the stop is still declared here, in
         * the right place, with its gap marker.
         *
         * NDTR/time cannot prove the number of laps. Preserve already
         * queued runs, mark the estimated loss AFTER that prefix, and
         * then -- R670 (A-FW-03, B03, B04) -- keep the newest span the
         * ring CAN still prove it holds, instead of discarding the lot.
         *
         * This used to read `la_q_rpos = wpos`, which threw away the
         * samples sitting immediately behind the write cursor: the
         * freshest data in the ring, and the least likely to be
         * overwritten next. The other reader of this same ring never
         * did that. Both now ask la_overrun_decide.
         *
         * The ceiling is what the queue can actually absorb -- its free
         * entries, less the two the gap marker needs. Promising to keep
         * more than there is room for would only convert a raw-ring
         * loss into a queue loss one line later. */
        uint32_t q_used = la_q_head - la_q_tail;
        uint32_t q_free = (LA_RLE_Q_CAP > q_used) ? (LA_RLE_Q_CAP - q_used) : 0u;
        /* Two bounds, both real: what the queue can hold (less the two
         * entries the gap marker itself needs), and what this pass can
         * move without turning a recovery into a latency spike -- the
         * scratch chunk below is LA_PUMP_CHUNK_WORDS words, and a
         * 65280-sample memcpy inside one poll would simply relocate the
         * overrun. */
        uint32_t want = (q_free > 2u) ? (q_free - 2u) : 0u;
        la_overrun_plan plan;
        if (want > (uint32_t)(sizeof scratch / sizeof scratch[0])) {
            want = (uint32_t)(sizeof scratch / sizeof scratch[0]);
        }
        plan = la_overrun_decide(raw_avail, est_samples, safe_cap,
                                 want, la_fifo_hold, la_depth);
        la_rle_note_drop(plan.dropped);
        /* the gap goes in BEFORE the salvaged suffix, so a host that
         * reads it knows everything after it is newer */
        la_rle_flush_gap();
        la_q_rpos = (wpos + la_depth - plan.keep) % la_depth;
        la_q_last_us = now_us - ((la_actual_rate > 0u)
            ? (((uint64_t)plan.keep * 1000000ull) / (uint64_t)la_actual_rate)
            : 0ull);
        la_q_rem_num = 0ull;
        raw_avail = plan.keep;
        /* fall through: the copy loop below now has a suffix to push */
    }

    if (raw_avail == 0u) {
        la_q_last_us = now_us;
        la_q_rem_num = 0ull;
        return;
    }
    if (raw_avail <= la_fifo_hold) {
        return;
    }
    avail = raw_avail - la_fifo_hold;

    while (avail > 0u) {
        uint16_t take = (avail > LA_PUMP_CHUNK_WORDS)
                      ? (uint16_t)LA_PUMP_CHUNK_WORDS
                      : (uint16_t)avail;
        uint16_t first_part = (la_q_rpos + (uint32_t)take <= la_depth)
                            ? take
                            : (uint16_t)(la_depth - la_q_rpos);
        ENF_PROF_BEGIN(tp);
        la_copy_contig_span(la_q_rpos, first_part, scratch);
        if (take > first_part) {
            la_copy_contig_span(0u, (uint16_t)(take - first_part),
                                scratch + first_part);
        }
        /* R716 (v2-1 C-1): the copy above took real time, and the DMA did
         * not stop for it. Re-prove the barrier before these samples are
         * given labels. `avail + la_fifo_hold` is what we still intend to
         * read from la_q_rpos, so the cursor must still be at least that
         * far ahead of us. Leaving WITHOUT touching la_q_rpos or
         * la_q_last_us hands the next call an unread span and a stale
         * clock -- exactly the state the shared overrun branch above is
         * written to resolve, which is where the gap belongs. */
        if (!la_read_barrier_holds(la_q_rpos, avail + la_fifo_hold,
                                   now_us, safe_cap)) {
            break;
        }
        la_rle_push_words(scratch, take);
        /* R710 (v2-1 M-2): the pump's cost, measured where the work is.
         * The span covers the copy out of the ring AND the RLE push,
         * because together they are the per-sample cost 5.3 argues
         * about; measuring only the copy would charge half the price.
         *
         * FULL CHUNKS ONLY -- the unit law in enf.h. Every observation
         * on this site is exactly LA_PUMP_CHUNK_WORDS samples, so
         * mean / LA_PUMP_CHUNK_WORDS is cycles per raw sample with no
         * second counter to keep in step. A short tail chunk is not the
         * same unit of work and would drag the mean toward a pass that
         * never happens at rate. The same reasoning the poll leg uses
         * to skip an early return that moved nothing. */
        if (take == (uint16_t)LA_PUMP_CHUNK_WORDS) {
            ENF_PROF_END(tp, ENF_PROF_LOGIC_PUMP);
        }
        la_q_rpos = (la_q_rpos + (uint32_t)take) % la_depth;
        if (la_actual_rate > 0u) {
            uint64_t num = (uint64_t)take * 1000000ull + la_q_rem_num;
            la_q_last_us += num / (uint64_t)la_actual_rate;
            la_q_rem_num = num % (uint64_t)la_actual_rate;
        }
        avail -= (uint32_t)take;
    }
    if (la_q_last_us > now_us) {
        la_q_last_us = now_us;
    }
}

static uint16_t port_logic_stream_peek_rle(void *ctx, uint16_t *out_index,
                                           uint16_t *out_word,
                                           uint16_t max_pairs,
                                           uint32_t *out_samples,
                                           uint32_t *out_dropped)
{
    uint32_t cur;
    uint32_t samples = 0u;
    uint16_t pairs = 0u;
    uint16_t prev_w = 0u;

    (void)ctx;
    la_rle_pump_from_dbm();
    la_rle_flush_gap();
    if (out_dropped != NULL) *out_dropped = 0u;
    if (out_samples != NULL) *out_samples = 0u;
    if (out_index == NULL || out_word == NULL || max_pairs == 0u) return 0u;

    cur = la_q_tail;
    if (cur != la_q_head && la_rle_run[cur & LA_RLE_Q_MASK] == 0u) {
        uint32_t lo = la_rle_word[cur & LA_RLE_Q_MASK];
        uint32_t hi = la_rle_word[(cur + 1u) & LA_RLE_Q_MASK];
        /* Never conceal a gap from a caller that did not request it. */
        if (out_dropped == NULL) return 0u;
        *out_dropped = lo | (hi << 16);
        cur += 2u;
    }
    for (; cur != la_q_head; cur++) {
        uint32_t idx = cur & LA_RLE_Q_MASK;
        uint16_t w = la_rle_word[idx];
        uint16_t run = la_rle_run[idx];
        uint32_t room;
        uint16_t take_run;

        /* A later marker belongs to the next packet, even when both sides
         * carry the same level. Never synthesize continuity across it. */
        if (run == 0u) break;
        if (pairs > 0u && w == prev_w) {
            room = 65535u - samples;
            if (room == 0u) {
                break;
            }
            take_run = ((uint32_t)run <= room) ? run : (uint16_t)room;
            samples += (uint32_t)take_run;
            if (take_run < run) {
                break;
            }
            continue;
        }
        if (pairs >= max_pairs) {
            break;
        }
        room = 65535u - samples;
        if (room == 0u) {
            break;
        }
        take_run = ((uint32_t)run <= room) ? run : (uint16_t)room;
        out_index[pairs] = (uint16_t)samples;
        out_word[pairs] = w;
        pairs++;
        prev_w = w;
        samples += (uint32_t)take_run;
        if (take_run < run) {
            break;
        }
    }

    if (out_samples != NULL) {
        *out_samples = samples;
    }
    return pairs;
}

static void port_logic_stream_commit_rle(void *ctx, uint32_t samples)
{
    (void)ctx;
    /* Commit only the gap and sample count returned by the preceding peek.
     * A defensive oversize count never consumes a later gap or its data. */
    if (la_q_tail != la_q_head && la_rle_run[la_q_tail & LA_RLE_Q_MASK] == 0u)
        la_q_tail += 2u;
    while (samples > 0u && la_q_tail != la_q_head) {
        uint32_t idx = la_q_tail & LA_RLE_Q_MASK;
        uint16_t run = la_rle_run[idx];
        if (run == 0u) break;
        if ((uint32_t)run <= samples) {
            samples -= (uint32_t)run;
            la_q_tail++;
        } else {
            la_rle_run[idx] = (uint16_t)(run - samples);
            samples = 0u;
        }
    }
}

/* R688 (LA audit C-4): the samples sitting in the staging queue right now,
 * counted in SAMPLES. Pure accounting -- it reads the ring but moves no
 * cursor, so calling it never costs the caller data.
 *
 * Everything here dies when port_logic_stop tears the queue down, and none
 * of it was ever reported as dropped: these samples were captured and
 * encoded successfully, then abandoned because the link would not take them
 * before the user pressed stop. Counting the pending gap too, because a gap
 * that was never flushed into a marker is loss that no datagram carried.
 * Saturating rather than wrapping: a wrapped total would under-report, and
 * under-reporting loss is the exact defect this exists to end. */
static uint32_t port_logic_stream_queued(void *ctx)
{
    uint32_t cur;
    uint32_t total = la_q_dropped;   /* the gap that never got a marker */
    (void)ctx;
    for (cur = la_q_tail; cur != la_q_head; cur++) {
        uint32_t idx = cur & LA_RLE_Q_MASK;
        uint16_t run = la_rle_run[idx];
        if (run == 0u) {
            /* A gap marker: its payload is the drop count's lo/hi halves,
             * and it occupies TWO entries. Those samples never existed on
             * the wire, but they are loss and the host must hear about it. */
            uint32_t lo = la_rle_word[idx];
            uint32_t hi = la_rle_word[(cur + 1u) & LA_RLE_Q_MASK];
            uint32_t gap = lo | (hi << 16);
            total = (gap > 0xFFFFFFFFu - total) ? 0xFFFFFFFFu : total + gap;
            cur++;              /* the loop's own ++ steps over the second */
            continue;
        }
        total = ((uint32_t)run > 0xFFFFFFFFu - total)
                ? 0xFFFFFFFFu : total + (uint32_t)run;
    }
    return total;
}

static void port_logic_maxperf(void *ctx, uint8_t enable)
{
    (void)ctx;
    la_maxperf_on = (enable != 0u) ? 1u : 0u;
    if (enable != 0u) {
        /* R174.12: stop the continuous boot-time 20 kHz DAC TestTones
         * (DMA2_Stream6 + DMA2_Stream7) so DMA/bus arbitration is 100% clean. */
        la_tones_paused_by_maxperf = 1u;
        ENF_DAC_TestTones_Stop();
    } else if (la_tones_paused_by_maxperf != 0u) {
        /* R187: exit Max-Performance cleanly — re-enable DAC1 buffered outputs
         * (PA4/PA5) when no custom AWG owns them so wired PA3/PA6 oscilloscope
         * inputs never see floating High-Z noise upon returning from LA! */
        la_tones_paused_by_maxperf = 0u;
        if (!awg_on[0] && !awg_on[1]) {
            (void)ENF_DAC_TestTones();
        }
    }
}

/* R184: on-demand silicon VREFINT (ADC3_INP19, 1.212 V bandgap calibrated by
 * ST at 0x1FF1E860 @ 3.300000 V, 30 C). Strictly lazy: never runs at boot or
 * while ADC3 DMA streaming is active (returns cached value when running).
 * Averages 8 single-shot 16-bit conversions at maximum 810.5-cycle sampling
 * (~22.5 us per sample @ 36 MHz, comfortably exceeding RM0433's 4.3 us min). */
static uint32_t vref_cached_uv;

static uint32_t port_vref_measure_uv(void *ctx)
{
    ADC_HandleTypeDef h;
    ADC_ChannelConfTypeDef vref_cfg;
    volatile uint32_t clk_readback;
    uint16_t cal;
    uint32_t acc = 0u;
    uint32_t got = 0u;
    uint32_t k;
    uint32_t uv;
    (void)ctx;

    if (enf_eng[2].running) {
        return vref_cached_uv;
    }
    cal = *ENF_VREFINT_CAL_PTR;
    if (cal == 0u || cal == 0xFFFFu) {
        return vref_cached_uv;
    }

    RCC->AHB4ENR |= RCC_AHB4ENR_ADC3EN;
    clk_readback = RCC->AHB4ENR;
    (void)clk_readback;
    ADC3_COMMON->CCR |= ADC_CCR_VREFEN;

    memset(&h, 0, sizeof(h));
    h.Instance = ADC3;
    h.Init.ClockPrescaler           = ADC_CLOCK_ASYNC_DIV1;
    h.Init.Resolution               = ADC_RESOLUTION_16B;
    h.Init.ScanConvMode             = ADC_SCAN_DISABLE;
    h.Init.EOCSelection             = ADC_EOC_SINGLE_CONV;
    h.Init.LowPowerAutoWait         = DISABLE;
    h.Init.ContinuousConvMode       = DISABLE;
    h.Init.NbrOfConversion          = 1u;
    h.Init.DiscontinuousConvMode    = DISABLE;
    h.Init.ExternalTrigConv         = ADC_SOFTWARE_START;
    h.Init.ExternalTrigConvEdge     = ADC_EXTERNALTRIGCONVEDGE_NONE;
    h.Init.ConversionDataManagement = ADC_CONVERSIONDATA_DR;
    h.Init.Overrun                  = ADC_OVR_DATA_OVERWRITTEN;
    h.Init.LeftBitShift             = ADC_LEFTBITSHIFT_NONE;
    h.Init.OversamplingMode         = DISABLE;
    if (HAL_ADC_Init(&h) != HAL_OK) {
        ADC3_COMMON->CCR &= ~ADC_CCR_VREFEN;
        return vref_cached_uv;
    }
    if (HAL_ADCEx_Calibration_Start(&h, ADC_CALIB_OFFSET,
                                    ADC_SINGLE_ENDED) != HAL_OK) {
        ADC3_COMMON->CCR &= ~ADC_CCR_VREFEN;
        return vref_cached_uv;
    }

    memset(&vref_cfg, 0, sizeof(vref_cfg));
    vref_cfg.Channel      = ADC_CHANNEL_VREFINT;
    vref_cfg.Rank         = ADC_REGULAR_RANK_1;
    vref_cfg.SamplingTime = ADC_SAMPLETIME_810CYCLES_5;
    vref_cfg.SingleDiff   = ADC_SINGLE_ENDED;
    vref_cfg.OffsetNumber = ADC_OFFSET_NONE;
    vref_cfg.Offset       = 0;
    if (HAL_ADC_ConfigChannel(&h, &vref_cfg) != HAL_OK) {
        ADC3_COMMON->CCR &= ~ADC_CCR_VREFEN;
        return vref_cached_uv;
    }

    for (k = 0u; k < 8u; k++) {
        if (HAL_ADC_Start(&h) == HAL_OK) {
            if (HAL_ADC_PollForConversion(&h, 10u) == HAL_OK) {
                acc += (HAL_ADC_GetValue(&h) & 0xFFFFu);
                got++;
            }
            (void)HAL_ADC_Stop(&h);
        }
    }
    if (got == 0u) {
        ADC3_COMMON->CCR &= ~ADC_CCR_VREFEN;
        return vref_cached_uv;
    }
    uv = ENF_CalcVrefUv(cal, (uint16_t)((acc + (got / 2u)) / got));
    if (uv != 0u) {
        vref_cached_uv = uv;
    }
    ADC3_COMMON->CCR &= ~ADC_CCR_VREFEN;
    return vref_cached_uv;
}

/* R682: ENF_Init calls this AFTER its device memset. Keeping the
 * divisor and the bracket calibration here prevents startup order from
 * writing profiler state into an object that is about to be erased. */
static void port_profiler_init(void *ctx, ENF_Device *dev)
{
    (void)ctx;
    /* This hardware adapter owns one static device instance. The profiling
     * macros below intentionally target that same instance; refusing a
     * different target is safer than calibrating the wrong device. */
    if (dev == NULL || dev != &ENF_DeviceInstance) {
        return;
    }

    /* This assignment now happens AFTER ENF_Init's memset. */
    ENF_DeviceInstance.prof_cyc_per_us = cyc_per_us;
    if (cyc_per_us == 0u) {
        return;                         /* no initialized DWT clock: stay honest */
    }
#if !defined(ENF_PROF_DISABLE)
    {
        int i;
        for (i = 0; i < 64; i++) {
            ENF_PROF_BEGIN(t0);
            ENF_PROF_END(t0, ENF_PROF_BRACKET_OVERHEAD);
        }
    }
#endif
}

static int port_logic_set_pull(void *ctx, uint16_t groups, uint32_t pull_cfg)
{
    (void)ctx;
    la_pull_cfg = pull_cfg;
    la_apply_pull_hw(groups, pull_cfg);
    return 0;
}

static void port_logic_pump(void *ctx)
{
    (void)port_logic_stream_peek_rle(ctx, NULL, NULL, 0u, NULL, NULL);
}

static uint32_t port_profiler_cycle_count(void *ctx)
{
    (void)ctx;
    return DWT->CYCCNT;
}

static const ENF_Port stm32_port = {
    NULL,
    port_stream_send,
    port_set_dest,
    port_uart_rx,
    port_now_us,
    port_engine_start,
    port_engine_stop,
    port_engine_status,
    port_engine_sample,
    port_fft_poll,         /* R280: the on-board FFTA engine */
    port_dac_apply,        /* R282m: the AWG engine (the host's plan) */
    port_dac_stop,
    port_dac_sync_all,     /* R118: the shared phase origin */
    port_pwm_apply,        /* R148: the PWM output engine */
    port_pwm_stop,
    port_pwm_pattern_apply, /* R151: the pattern (variable-duty) engine */
    port_pwm_pattern_stop,
    port_logic_start,      /* R160: the logic capture engine (LA source) */
    port_logic_stop,
    port_logic_read,
    port_logic_capacity    /* R163: its real record budget (RAM_D1's truth) */,
    port_logic_maxperf     /* R174.12: hardware Max-Performance quiesce */,
    port_vref_measure_uv   /* R184: factory VREFINT VDDA rail measurement */,
    port_engine_set_pacing /* R185: Shared TIM6_TRGO vs Independent TIM6/8/3 */,
    port_logic_stream_start,
    port_logic_stream_read,
    port_logic_stream_consume,
    port_logic_stream_peek_rle,
    port_logic_stream_commit_rle,
    port_logic_set_lane_mask,     /* R189: active LA lane RLE bitmask */
    port_pwm_pattern_apply_ex,    /* R189: DMA_NORMAL finite bursts + held sync */
    port_pwm_pattern_sync_start,  /* R189: <10 ns multi-timer sync release */
    port_pwm_pattern_is_running,  /* R189: DMA_NORMAL burst completion reap */
    port_logic_supported_groups,
    port_logic_supported_lanes,
    port_engine_start_fault,
    port_engine_status64,
    port_engine_sample64,
    port_engine_freeze64,
    port_logic_stream_queued,     /* R688: honest stop-time loss (audit C-4) */
    port_logic_quiesce,           /* R694: deliver the held-back tail (M-3) */
    port_engine_set_channels,     /* channel-selective ADC arming mask */
    port_engine_sample_raw_block, /* fast linear RAW 8/16-bit block packer */
    port_dac_set_buffer,          /* explicit DAC output buffer ON/OFF/Auto */
    1u,                          /* shared TIM1 CH1/CH2N/CH3N held group */
    port_adc_revision,            /* silicon revision in GET_INFO, before first START */
    port_engine_retention_samples, /* finite physical grid capacity */
    port_engine_stage_diagnostics, /* boot placement/probe facts for GET_INFO */
    port_engine_hardware_diagnostics, /* session ADC/DMA/DAC evidence in EOS */
    port_profiler_init,             /* R682: post-memset DWT profiler seed */
    port_profiler_cycle_count,      /* R682: full ENF_Poll cycle timing */
    port_logic_set_pull,            /* GPIO PUPDR pull-up/pull-down per lane */
    port_logic_pump,                /* DMA-to-RLE ring drain during concurrent ADC */
    port_stream_transport_supported,
    port_set_stream_transport,
    port_stream_tx_session_start,    /* GET_STATUS: reset TCP send-buffer run peaks */
    port_stream_tx_diagnostics,
    port_tcp_window_bytes,           /* R282-round2: TCP_SND_BUF/TCP_WND facts */
    port_engine_grid_skip_floor,     /* R284: name the oldest surviving grid position */
    port_engine_grid_skip_commit     /* R284: make the staged bytes agree with a skip */
};

const ENF_Port *ENF_STM32_Port(void)
{
    return &stm32_port;
}

int ENF_STM32_Init(void)
{
    tx_pcb = NULL;
    tcp_listen_pcb = NULL;
    tcp_peer_pcb = NULL;
    cur_stream_transport = ENF_STREAM_TRANSPORT_UDP;
    tcp_listener_ready = 0u;
    tcp_sndbuf_run_used_high_water = 0u;
    tcp_sndbuf_window_used_high_water = 0u;
    tcp_sndbuf_run_observed = 0u;
    tcp_sndbuf_window_observed = 0u;
    adc_ch_mask = 0x07u;
    adc_armed_mask = 0u;
    adc_shared_tim6_armed = 0u;
    adc_stopped_mask = 0u;
    dwt_start();

#ifdef ENF_CRC_HW
    enf_crc_hw_init();       /* R281: the silicon CRC, self-checked at boot */
#endif

    /* R166: where the big buffers really are (section vs the old .bss) */
    la_h8_lut_init();
    la_pool_probe();
    adc_d2_mpu_probe();
    la_d2_mpu_probe();
#if ENF_HAS_HAL_ETH_ASYNC
    enf_eth_txfree_probed = 0u;
    enf_eth_async_active = 0u;
    enf_eth_prev_linkoutput = NULL;
#endif

    /* the CYCCNT divisor: c_k (SYSCLK >> D1CPRE) straight from the
     * registers, cached once — clocks do not change at runtime here, and
     * no HAL/CMSIS variable can poison it afterwards (see the block
     * comment above for the 2.00x-wall story). */
    cyc_per_us = (HAL_RCC_GetSysClockFreq() >> d1cpre_shift()) / 1000000u;
    if (cyc_per_us == 0u) {
        cyc_per_us = 1u;                   /* degenerate decode: never /0 */
    }
#if defined(ENF_ADC_STAGE_USE_MDMA)
    /* MX_MDMA_Init must run before ENF_STM32_Init. Missing/uninitialized
     * CubeMX handles leave the CPU memcpy path active instead of failing boot. */
    adc_stage_mdma_bind();
    ENF_DIAG("DBG adc stage: MDMA %s (ENF_ADC_STAGE_USE_MDMA)\n",
             adc_stage_mdma_ready != 0u ? "ready" : "unavailable; CPU memcpy fallback");
#endif

    /* R682: preserve the port-only contract too: test_port_stub and any
     * direct port diagnostic may use the global instance without ENF_Init.
     * The application then calls ENF_Init, whose memset erases these values;
     * port_profiler_init deliberately re-seeds them AFTER that memset. */
    ENF_DeviceInstance.prof_cyc_per_us = cyc_per_us;
#if !defined(ENF_PROF_DISABLE)
    {
        int i;
        for (i = 0; i < 64; i++) {
            ENF_PROF_BEGIN(t0);
            ENF_PROF_END(t0, ENF_PROF_BRACKET_OVERHEAD);
        }
    }
#endif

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
    enf_eth_try_attach();

    /* UDP remains the legacy send-only plane; the TCP listener uses the
     * same numeric port in the separate TCP namespace. */
    tx_pcb = udp_new();
    if (!tx_pcb) {
        return -1;
    }
    if (udp_bind(tx_pcb, IP_ADDR_ANY, ENF_TCP_STREAM_PORT) != ERR_OK) {
        return -1;
    }
    /* no udp_recv — the UDP data plane still has no back-channel */

    /* TCP is additive: failure to reserve a listener must not break the
     * existing UDP device. SET_STREAM_TRANSPORT(TCP) will report PARAM
     * unless the listener is ready. A later command retries this lazily. */
    if (port_tcp_server_init() != 0) {
        ENF_DIAG("DBG stream: TCP listener unavailable; UDP remains active\n");
    }

    /* P1e: the test tones AUTO-START here. The -p1b/-p1d board rounds spent
     * three flashes on a missing main.c line ("ENF_DAC_TestTones() was
     * never called") — bring-up scaffolding must not depend on a manual
     * call. The explicit ENF_DAC_TestTones() stays valid (idempotent) and
     * ENF_DAC_TestTones_Stop() still frees PA4/PA5; a refusal is REPORTED
     * by the once-per-second diag with its reason code. Deleted with the
     * scaffolding when the R211 protocol DAC lands. */
    (void)ENF_DAC_TestTones();

    /* P1f (R250): the PWM generator for CH3's bench signal, same
     * auto-start law — 1 kHz / 30% are the §12 acceptance numbers; the
     * jumper loop is PH10 -> PF7. ENF_PWM_Setup(freq, duty) retunes it
     * live; ENF_PWM_Stop() parks the pin. */
    (void)ENF_PWM_Setup(1000u, 30u);

    return 0;
}
