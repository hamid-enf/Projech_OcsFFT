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
 *   - µs clock: DWT cycle counter (wrap-safe, polled every ENF_Poll).
 *
 * Runtime config law: the device's own IP is set HERE at runtime (never a
 * Cube edit). Default bench: device 192.168.137.2 → PC 192.168.137.1.
 */

#include "enf_stm32_port.h"
#include "enf_internal.h"
#include "stm32h7xx_hal.h"
#include "usart.h"               /* huart1 (Cube-generated) */
#include "lwip.h"                /* gnetif (Cube-generated) */
#include "lwip/udp.h"
#include "lwip/pbuf.h"

/* The bench default. Change here if the PC side lives on another subnet;
 * everything else (destination) is runtime via SET_NET. */
#define ENF_STM32_DEVICE_IP   "192.168.137.2"
#define ENF_STM32_DEVICE_MASK "255.255.255.0"

ENF_Device ENF_DeviceInstance;

/* ---- UART RX: circular DMA, polled -------------------------------------- */

#define UART_RX_BUF 512                    /* power of two (mask wrap) */
static uint8_t  uart_rx_buf[UART_RX_BUF];
static uint16_t uart_rd;
static uint8_t  uart_started;

static uint16_t port_uart_rx(void *ctx, uint8_t *out, uint16_t cap)
{
    uint16_t wr, n = 0;
    (void)ctx;
    if (!uart_started) {
        if (HAL_UART_Receive_DMA(&huart1, uart_rx_buf, UART_RX_BUF) != HAL_OK) {
            return 0;
        }
        uart_started = 1;
    }
    wr = (uint16_t)((UART_RX_BUF - __HAL_DMA_GET_COUNTER(huart1.hdmarx)) &
                    (UART_RX_BUF - 1));
    while (uart_rd != wr && n < cap) {
        out[n++] = uart_rx_buf[uart_rd];
        uart_rd = (uint16_t)((uart_rd + 1) & (UART_RX_BUF - 1));
    }
    return n;
}

/* ---- UDP: send-only socket ---------------------------------------------- */

static struct udp_pcb *tx_pcb;
static uint32_t cur_dest_ip = 0;           /* big-endian */
static uint16_t cur_dest_port = 50000;

static int port_stream_send(void *ctx, const uint8_t *dgram, uint16_t len)
{
    struct pbuf *p;
    ip_addr_t dst;
    err_t rc;
    (void)ctx;
    if (!tx_pcb) {
        return -1;
    }
    p = pbuf_alloc(PBUF_TRANSPORT, len, PBUF_RAM);
    if (!p) {
        return -1;
    }
    memcpy(p->payload, dgram, len);
    dst.addr = cur_dest_ip;                /* lwIP v1.x ip4 address word */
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

/* ---- µs clock: DWT, wrap-safe (ENF_Poll runs at most ~8.9 s apart) ------ */

static uint32_t cyc_last;
static uint64_t cyc_base;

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
    return cyc_base / (SystemCoreClock / 1000000u);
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
    ip_addr_t ip, nm, gw;

    dwt_start();

    /* the device's own address — runtime, never a Cube edit */
    ip4addr_aton(ENF_STM32_DEVICE_IP, &ip);
    ip4addr_aton(ENF_STM32_DEVICE_MASK, &nm);
    ip_addr_set_zero(&gw);
    netif_set_addr(&gnetif, &ip, &nm, &gw);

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
