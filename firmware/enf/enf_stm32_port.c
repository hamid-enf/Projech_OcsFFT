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

/* ---- the port ------------------------------------------------------------ */

static const ENF_Port stm32_port = {
    NULL,
    port_stream_send,
    port_set_dest,
    port_uart_rx,
    port_now_us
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
