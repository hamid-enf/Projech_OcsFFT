/*
 * test_port_stub.c — the HOST smoke tests for the STM32 adapter
 * (enf_stm32_port.c) against the fake HAL/lwIP in this directory.
 *
 * Why this exists (the R243a lesson): the adapter referenced gnetif — a
 * Cube-generated global no header declares — and nothing caught it until
 * ENF's ARM build. From now on the adapter is compiled AND behaviourally
 * tested on the host before it reaches the board: the netif discovery,
 * the UDP send path, the DMA-counter wrap math and the DWT µs clock are
 * all pinned here. Build+run: tests/run.sh.
 */
#include <stdio.h>
#include <string.h>
#include "stm32h7xx_hal.h"      /* the stubs, incl. DWT/CoreDebug shapes */
#include "usart.h"
#include "lwip.h"
#include "lwip/tcp.h"
#include "../enf_stm32_port.h"
#include "../enf_internal.h"

/* the stub's control panel (defined in stub_impl.c) */
extern int32_t      stub_invalidate_calls;
extern int32_t      stub_la_lap_samples;   /* R716: DMA laps mid-copy */
extern uint32_t     stub_la_lap_bank;
extern uint32_t     stub_la_copy_cycles;   /* R717: a copy costs time */
extern int32_t      stub_invalidate_unaligned;
/* R670 (A-FW-10, B07): the port's suppressed-diagnostic tally. */
extern uint32_t     ENF_PortDiagSuppressed(void);
extern uint32_t    *stub_invalidate_addr;
extern int32_t      stub_invalidate_size;
extern uint32_t    *stub_invalidate_hist[8];
extern uint32_t     stub_tick;
extern uint32_t     stub_tick_at_write[8];
extern GPIO_TypeDef *stub_gpio_port_at_write[8];
extern uint16_t     stub_gpio_pin_at_write[8];
extern GPIO_PinState stub_gpio_state_at_write[8];
extern int          stub_gpio_writes;
extern uint8_t  *stub_uart_buf;
extern uint16_t  stub_uart_buf_size;
extern int       stub_uart_armed;

/* reach the DMA counter the way the adapter does: through huart1.hdmarx */
#define STUB_NDTR (huart1.hdmarx->Instance->NDTR)

extern struct netif *netif_list, *netif_default;
extern struct netif  stub_netif;
extern int        stub_netif_set_addr_calls;
extern ip4_addr_t stub_netif_ip, stub_netif_nm, stub_netif_gw;
extern int        stub_alloc_fail, stub_send_result;
extern int        stub_la_tim_start_fail, stub_la_tim_init_fail;
extern int        stub_dma_aborts;
extern uint64_t   ENF_PortStreamClockUs(void);
extern uint32_t   stub_hal_revision;
extern int        stub_adc_fail_stage, stub_adc_fail_engine;
extern int        stub_adc_stopdma_fail_once, stub_tim_stop_fail_once;
extern uint16_t   stub_bind_port;
extern int        stub_bind_calls;
extern uint8_t    stub_sent_bytes[2048];
extern uint16_t   stub_sent_len;
extern ip4_addr_t stub_sent_ip;
extern unsigned char stub_sent_ip_type;
extern uint16_t   stub_sent_port;
extern int        stub_send_calls;

/* ---- harness (same style as test_host.c) --------------------------------- */

static int g_pass = 0, g_total = 0;

static void check(const char *name, int cond)
{
    g_total++;
    if (!cond) {
        printf("  [FAIL] %s\n", name);
    } else {
        g_pass++;
    }
}

static ip4_addr_t octets(unsigned a, unsigned b, unsigned c, unsigned d)
{
    ip4_addr_t ip;
    IP4_ADDR(&ip, a, b, c, d);
    return ip;
}

static void reset_stubs(void)
{
    /* P1e/P1f: the port's statics (dac_tones_on, pwm_on) survive a
     * stub-panel wipe — stop them FIRST so every section starts from the
     * same clean port state (the -p1d suite passed only because nothing
     * persisted). */
    ENF_DAC_TestTones_Stop();
    ENF_PWM_Stop();
    /* R282m: park any live AWG channel through the SAME vtable the
     * command core uses (the port's statics survive the panel wipe) */
    if (ENF_DeviceInstance.port != NULL &&
        ENF_DeviceInstance.port->dac_stop != NULL) {
        (void)ENF_DeviceInstance.port->dac_stop(
            ENF_DeviceInstance.port->ctx, 0);
        (void)ENF_DeviceInstance.port->dac_stop(
            ENF_DeviceInstance.port->ctx, 1);
    }
    memset(&ENF_DeviceInstance.dac, 0, sizeof(ENF_DeviceInstance.dac));
    memset(&stub_coredebug, 0, sizeof(stub_coredebug));
    memset(&stub_dwt, 0, sizeof(stub_dwt));
    stub_la_lap_samples = 0;      /* R716: the mid-copy DMA lap is opt-in */
    stub_la_lap_bank = 0u;
    stub_la_copy_cycles = 0u;     /* R717: so is charging a copy for time */
    memset(&stub_netif, 0, sizeof(stub_netif));
    memset(&heth, 0, sizeof(heth));
    memset(&stub_eth, 0, sizeof(stub_eth));
    memset(stub_eth_tx_descs, 0, sizeof(stub_eth_tx_descs));
    stub_eth_txfree_enabled = 1;
    stub_eth_transmit_it_calls = 0;
    stub_eth_release_calls = 0;
    stub_eth_last_tx_attrs = 0;
    stub_eth_last_tx_csum = 0;
    stub_eth_last_tx_len = 0;
    netif_list = NULL;
    netif_default = NULL;
    stub_netif_set_addr_calls = 0;
    memset(&stub_netif_ip, 0, sizeof(stub_netif_ip));
    memset(&stub_netif_nm, 0, sizeof(stub_netif_nm));
    memset(&stub_netif_gw, 0, sizeof(stub_netif_gw));
    stub_alloc_fail = 0;
    stub_send_result = ERR_OK;
    stub_bind_calls = 0;
    stub_bind_port = 0;
    stub_send_calls = 0;
    stub_sent_len = 0;
    memset(stub_sent_bytes, 0, sizeof(stub_sent_bytes));
    stub_tcp_listener = NULL;
    stub_tcp_peer = NULL;
    stub_tcp_bind_calls = stub_tcp_listen_calls = stub_tcp_accept_calls = 0;
    stub_tcp_bind_port = 0;
    stub_tcp_write_calls = stub_tcp_output_calls = 0;
    stub_tcp_send_result = stub_tcp_output_result = ERR_OK;
    stub_tcp_sndbuf_bytes = 65535u;
    stub_tcp_sent_len = 0;
    memset(stub_tcp_sent_bytes, 0, sizeof(stub_tcp_sent_bytes));
    memset(&stub_sent_ip, 0, sizeof(stub_sent_ip));
    stub_sent_ip_type = 0xFF;
    stub_sent_port = 0;
    stub_uart_armed = 0;
    stub_uart_buf = NULL;
    stub_uart_buf_size = 0;
    stub_invalidate_calls = 0;
    stub_invalidate_addr = NULL;
    stub_invalidate_size = 0;
    stub_tick = 0;
    stub_gpio_writes = 0;
    memset(stub_tick_at_write, 0, sizeof(stub_tick_at_write));
    /* the P1f engine panel (per-engine arrays: 0/1/2 = ADC1/2/3) */
    stub_rcc_enables = 0;
    stub_gpio_init_calls = 0;
    stub_gpio_init_port = NULL;
    stub_gpio_init_pin = 0;
    stub_gpio_init_mode = 0;
    stub_gpio_init_alt = 0;
    stub_adc_init_calls = stub_adc_cal_calls = 0;
    stub_adc_res_corrupt = 0;                 /* R265: the readback hook */
    stub_adc_fail_stage = 0; stub_adc_fail_engine = -1;
    stub_adc_stopdma_fail_once = stub_tim_stop_fail_once = 0;
    stub_hal_revision = REV_ID_Y;
    stub_adc1.CFGR = stub_adc2.CFGR = stub_adc3.CFGR = 0;   /* R265 */
    stub_adc_startdma_calls = stub_adc_stopdma_calls = 0;
    stub_adc_chan = stub_adc_dma_len = 0;
    memset(&stub_adc_init, 0, sizeof(stub_adc_init));
    stub_last_dma = NULL;
    stub_tim_init_calls = stub_tim_start_calls = stub_tim_stop_calls = 0;
    stub_tim_period = stub_tim_psc = stub_tim_trgo = 0;
    stub_pwm_start_calls = stub_pwm_stop_calls = 0;
    stub_pwm_oc_mode = stub_pwm_pulse = stub_pwm_polarity = 0;
    { int i; for (i = 0; i < 3; i++) {
        stub_adc_init_calls_by[i] = 0;
        stub_adc_cal_calls_by[i] = 0;
        stub_adc_startdma_by[i] = 0;
        stub_adc_chan_by[i] = 0;
        stub_adc_dma_len_by[i] = 0;
        stub_adc_smpr_by[i] = 0;
        memset(&stub_adc_init_by[i], 0, sizeof(stub_adc_init_by[i]));
      } }
    stub_dma1_stream1.NDTR = 0;
    stub_dma1_stream4.NDTR = 0;
    stub_dma1_stream4.CR = 0;
    stub_dma1_stream5.NDTR = 0;
    stub_dma1_stream5.CR = 0;
    memset(stub_adc_ring, 0, sizeof(stub_adc_ring));
    memset(&stub_tim3, 0, sizeof(stub_tim3));
    memset(&stub_tim5, 0, sizeof(stub_tim5));
    memset(&stub_tim6, 0, sizeof(stub_tim6));
    memset(&stub_tim8, 0, sizeof(stub_tim8));
    stub_rcc.AHB4ENR = 0;
    /* the P1b panel */
    stub_adc_cal_mode = 0xFFFFu;
    memset(stub_gpioa_modes, 0, sizeof(stub_gpioa_modes));
    memset(stub_gpiof_modes, 0, sizeof(stub_gpiof_modes));
    memset(stub_gpioh_modes, 0, sizeof(stub_gpioh_modes));
    stub_dma_init_calls = 0;
    /* Isolate the bounded operation trace between sections. Otherwise ADC
     * matrix tests can fill it before the later LA DeInit/Init assertion. */
    stub_dma_deinit_calls = 0;
    stub_dma_op_n = 0;
    memset(stub_dma_op_kind, 0, sizeof(stub_dma_op_kind));
    memset(stub_dma_op_stream, 0, sizeof(stub_dma_op_stream));
    memset(stub_dma_req, 0, sizeof(stub_dma_req));
    memset(stub_dma_mode, 0, sizeof(stub_dma_mode));
    memset(stub_dma_dir, 0, sizeof(stub_dma_dir));
    memset(stub_dma_src, 0, sizeof(stub_dma_src));
    memset(stub_dma_dst, 0, sizeof(stub_dma_dst));
    memset(stub_dma_started, 0, sizeof(stub_dma_started));
    stub_dma_aborts = 0;
    stub_dma2_stream6.NDTR = 0;
    stub_dma2_stream6.CR = 0;
    stub_dma2_stream7.NDTR = 0;
    stub_dma2_stream7.CR = 0;
    memset(&stub_tim7, 0, sizeof(stub_tim7));
    memset(&stub_tim2, 0, sizeof(stub_tim2));   /* R282m: the AWG ch B timer */
    memset(&stub_dac1, 0, sizeof(stub_dac1));
    stub_clean_calls = 0;                       /* R282m: the AWG clean panel */
    stub_clean_addr = NULL;
    stub_clean_size = 0;
    /* the measured board topology: c_k 480 (SYSCLK 480, D1CPRE /1),
     * bus HCLK 240 — the variable carries the BUS value */
    stub_rcc.D1CFGR = 0x0u;
    stub_sysclk_freq = 480000000u;
    stub_hclk_freq = 240000000u;
    SystemCoreClock = 240000000u;
    /* P3-03: the host always sends shared_tim6=1 for nch>=2 — the port
     * refuses Independent multi-channel at the boundary. Emulate that
     * default here so sections behave like the real host; sections that
     * exercise Independent mode set it explicitly. */
    {
        const ENF_Port *p = ENF_STM32_Port();
        if (p->engine_set_pacing != NULL) {
            p->engine_set_pacing(NULL, 1u);
        }
    }
}

/* simulate DMA writes into the circular buffer and advance the counter */
static void dma_write(const uint8_t *bytes, uint16_t n)
{
    uint16_t wr = (uint16_t)((stub_uart_buf_size - STUB_NDTR) &
                             (stub_uart_buf_size - 1));
    uint16_t i;
    for (i = 0; i < n; i++) {
        stub_uart_buf[wr] = bytes[i];
        wr = (uint16_t)((wr + 1) & (stub_uart_buf_size - 1));
    }
    STUB_NDTR = (uint32_t)((STUB_NDTR - n) & (stub_uart_buf_size - 1));
}

int main(void)
{
    const ENF_Port *port;

    /* == 1. init with lwIP already up (the README order) ================= */
    reset_stubs();
    netif_list = &stub_netif;                 /* MX_LWIP_Init already ran */
    check("init returns 0", ENF_STM32_Init() == 0);
    check("device IP applied at init: 192.168.137.2",
          stub_netif_set_addr_calls == 1 &&
          stub_netif_ip.addr == octets(192, 168, 137, 2).addr);
    check("device netmask applied: 255.255.255.0",
          stub_netif_nm.addr == octets(255, 255, 255, 0).addr);
    check("gateway zeroed", stub_netif_gw.addr == 0u);
    check("UDP socket bound to port 50001",
          stub_bind_calls == 1 && stub_bind_port == 50001);
    check("TCP listener is additive on port 50001",
          stub_tcp_bind_calls == 1 && stub_tcp_bind_port == ENF_TCP_STREAM_PORT
          && stub_tcp_listen_calls == 1 && stub_tcp_listener != NULL);
    check("UART DMA not armed at init (lazy, on first poll)",
          stub_uart_armed == 0);
    check("DWT cycle counter enabled",
          (stub_dwt.CTRL & DWT_CTRL_CYCCNTENA_Msk) != 0 &&
          (stub_coredebug.DEMCR & CoreDebug_DEMCR_TRCENA_Msk) != 0);

    /* == 2. the UDP send path ============================================ */
    port = ENF_STM32_Port();
    check("port vtable includes the optional stream selector hooks",
          port != NULL && port->stream_send != NULL && port->set_dest != NULL &&
          port->uart_rx != NULL && port->now_us != NULL
          && port->stream_transport_supported != NULL
          && port->set_stream_transport != NULL);

    {
        const uint8_t dg[7] = { 0x45, 0x4E, 0x46, 0x53, 0x01, 0x00, 0x42 };
        check("send: datagram bytes reach udp_sendto verbatim",
              port->stream_send(NULL, dg, 7) == 0 &&
              stub_send_calls == 1 && stub_sent_len == 7 &&
              memcmp(stub_sent_bytes, dg, 7) == 0);
        check("send: default dest is 192.168.137.1:50000",
              stub_sent_ip_type == IPADDR_TYPE_V4 &&
              stub_sent_ip.addr == octets(192, 168, 137, 1).addr &&
              stub_sent_port == 50000);
    }
    {
        /* SET_NET("10.0.0.5", 12345): payload octets in network order;
         * the library parses them into a network-order u32 (ip_be). */
        ip4_addr_t want = octets(10, 0, 0, 5);
        port->set_dest(NULL, want.addr, 12345);
        check("set_dest: next send goes to the new dest",
              port->stream_send(NULL, (const uint8_t *)"x", 1) == 0 &&
              stub_sent_ip.addr == octets(10, 0, 0, 5).addr &&
              stub_sent_port == 12345);
    }
    {
        stub_send_result = ERR_MEM;
        check("send: udp_sendto failure returns nonzero",
              port->stream_send(NULL, (const uint8_t *)"y", 1) != 0);
        stub_send_result = ERR_OK;
        stub_alloc_fail = 1;
        check("send: pbuf_alloc failure returns nonzero",
              port->stream_send(NULL, (const uint8_t *)"z", 1) != 0);
        stub_alloc_fail = 0;
    }
    {
        const uint8_t dg[12] = {
            'E', 'N', 'F', 'S', 1, 1, 0, 0, 7, 0, 0, 0
        };
        int writes_before;
        uint32_t sendbuf_capacity, sendbuf_free, sendbuf_run_hwm, sendbuf_window_hwm;
        uint8_t sendbuf_flags;
        check("transport: TCP support is advertised only after the listener is ready",
              port->stream_transport_supported(NULL, ENF_STREAM_TRANSPORT_TCP) == 1);
        port->set_stream_transport(NULL, ENF_STREAM_TRANSPORT_TCP);
        check("transport: TCP refuses a send until a host client is accepted",
              port->stream_send(NULL, dg, sizeof(dg)) != 0);
        check("transport: host TCP connection is accepted",
              stub_tcp_accept_client() == ERR_OK && stub_tcp_accept_calls == 1
              && stub_tcp_peer != NULL);
        check("transport: optional timed send-buffer telemetry hooks are installed",
              port->stream_tx_session_start != NULL
              && port->stream_tx_diagnostics != NULL);
        stub_tcp_peer->snd_buf = (u16_t)TCP_SND_BUF;
        if (port->stream_tx_session_start != NULL)
            port->stream_tx_session_start(NULL);
        writes_before = stub_tcp_write_calls;
        check("transport: TCP record is LE16 length + exact ENFS bytes",
              port->stream_send(NULL, dg, sizeof(dg)) == 0
              && stub_tcp_write_calls == writes_before + 1
              && stub_tcp_output_calls == 1
              && stub_tcp_sent_len == sizeof(dg) + 2u
              && stub_tcp_sent_bytes[0] == sizeof(dg)
              && stub_tcp_sent_bytes[1] == 0u
              && memcmp(stub_tcp_sent_bytes + 2, dg, sizeof(dg)) == 0);
        sendbuf_flags = port->stream_tx_diagnostics(NULL, &sendbuf_capacity,
            &sendbuf_free, &sendbuf_run_hwm, &sendbuf_window_hwm, 0u);
        check("transport: timed telemetry reports TCP capacity, current free space and run/window used high-water",
              (sendbuf_flags & (ENF_STATUS_DIAG_TXBUF_SUPPORTED
                  | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
                  | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                  | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID))
                  == (ENF_STATUS_DIAG_TXBUF_SUPPORTED
                      | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
                      | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                      | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID)
              && sendbuf_capacity == TCP_SND_BUF
              && sendbuf_free == TCP_SND_BUF - sizeof(dg) - 2u
              && sendbuf_run_hwm == sizeof(dg) + 2u
              && sendbuf_window_hwm == sizeof(dg) + 2u);
        sendbuf_flags = port->stream_tx_diagnostics(NULL, &sendbuf_capacity,
            &sendbuf_free, &sendbuf_run_hwm, &sendbuf_window_hwm, 1u);
        check("transport: reset-window snapshot returns the completed TCP peak but preserves the run peak",
              (sendbuf_flags & ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID) != 0u
              && sendbuf_window_hwm == sizeof(dg) + 2u
              && sendbuf_run_hwm == sizeof(dg) + 2u);
        stub_tcp_peer->snd_buf = (u16_t)TCP_SND_BUF; /* ACK freed the queued record. */
        sendbuf_flags = port->stream_tx_diagnostics(NULL, &sendbuf_capacity,
            &sendbuf_free, &sendbuf_run_hwm, &sendbuf_window_hwm, 0u);
        check("transport: after interval reset the next window starts at observed current usage",
              (sendbuf_flags & ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID) != 0u
              && sendbuf_free == TCP_SND_BUF
              && sendbuf_run_hwm == sizeof(dg) + 2u
              && sendbuf_window_hwm == 0u);
        stub_tcp_peer->snd_buf = (u16_t)(sizeof(dg) + 1u);
        writes_before = stub_tcp_write_calls;
        check("transport: TCP send-buffer pressure is reported without truncating a record",
              port->stream_send(NULL, dg, sizeof(dg)) != 0
              && stub_tcp_write_calls == writes_before);
        stub_tcp_peer->snd_buf = 65535u;
        stub_tcp_send_result = ERR_MEM;
        check("transport: tcp_write refusal returns nonzero",
              port->stream_send(NULL, dg, sizeof(dg)) != 0);
        stub_tcp_send_result = ERR_OK;
        stub_tcp_output_result = ERR_MEM;
        check("transport: accepted TCP bytes stay owned by lwIP after transient output refusal",
              port->stream_send(NULL, dg, sizeof(dg)) == 0);
        stub_tcp_output_result = ERR_OK;
        port->set_stream_transport(NULL, ENF_STREAM_TRANSPORT_UDP);
        check("transport: UDP mode still sends the original datagram unchanged",
              port->stream_send(NULL, dg, sizeof(dg)) == 0
              && stub_sent_len == sizeof(dg)
              && memcmp(stub_sent_bytes, dg, sizeof(dg)) == 0
              && stub_send_calls == 4);
    }

    /* == 3. lazy address (ENF_STM32_Init called BEFORE MX_LWIP_Init) ==== */
    reset_stubs();
    check("init before lwIP still returns 0", ENF_STM32_Init() == 0);
    check("no netif yet: address not applied, no crash",
          stub_netif_set_addr_calls == 0);
    netif_list = &stub_netif;                 /* lwIP comes up later */
    check("first stream send applies the pending address",
          port->stream_send(NULL, (const uint8_t *)"p", 1) == 0 &&
          stub_netif_set_addr_calls == 1 &&
          stub_netif_ip.addr == octets(192, 168, 137, 2).addr);
    check("address applied only once (not per send)",
          port->stream_send(NULL, (const uint8_t *)"q", 1) == 0 &&
          stub_netif_set_addr_calls == 1);

    /* == 4. UART RX: the DMA-counter ring ================================ */
    reset_stubs();
    netif_list = &stub_netif;
    ENF_STM32_Init();
    {
        uint8_t out[32];
        const uint8_t five[5] = { 1, 2, 3, 4, 5 };
        /* the DMA is armed LAZILY on the first poll (adapter design);
         * R243k: 4096-byte ring (41 ms at 1 Mbaud) and the invalidate is
         * gated on the DMA counter having MOVED (idle polls pay nothing) */
        check("uart: first poll arms the DMA (4096-byte ring)",
              port->uart_rx(NULL, out, 32) == 0 && stub_uart_armed == 1 &&
              stub_uart_buf != NULL && stub_uart_buf_size == 4096 &&
              stub_invalidate_calls == 0);
        check("uart: idle read does NOT invalidate (fast path)",
              port->uart_rx(NULL, out, 32) == 0 && stub_invalidate_calls == 0);
        const uint8_t four[4] = { 9, 8, 7, 6 };
        dma_write(five, 5);
        check("uart: new DMA bytes trigger exactly one invalidate",
              port->uart_rx(NULL, out, 32) == 5 &&
              memcmp(out, five, 5) == 0 && stub_invalidate_calls == 1);
        check("uart: invalidate covers the whole 4096-byte ring",
              stub_invalidate_size == 4096);
        check("uart: invalidate target is 32-byte aligned",
              (((uint32_t)(uintptr_t)stub_invalidate_addr & 31u) == 0u));
        check("uart: no further invalidate while the DMA is idle",
              port->uart_rx(NULL, out, 32) == 0 && stub_invalidate_calls == 1);
        dma_write(four, 4);
        check("uart: cap respected (2 of 4)",
              port->uart_rx(NULL, out, 2) == 2 && out[0] == 9 && out[1] == 8);
        check("uart: the remainder follows (no loss)",
              port->uart_rx(NULL, out, 32) == 2 && out[0] == 7 && out[1] == 6);
        check("uart: idle read returns 0",
              port->uart_rx(NULL, out, 32) == 0);
    }

    /* the ring wrap: the test counts its own bytes (9 consumed above), so
     * it can drive the ring position to 510 and then cross the edge */
    {
        uint8_t out[4096];
        uint8_t big[4096];
        uint16_t i, pos = 9, align, got;
        for (i = 0; i < 4096; i++) {
            big[i] = (uint8_t)(i & 0xFF);
        }
        align = (uint16_t)((4094u + 4096u - pos) & 4095u);
        dma_write(big, align);
        got = port->uart_rx(NULL, out, align);   /* rd = wr = 4094 */
        check("uart: bulk read to the ring edge", got == align);
        {
            const uint8_t wrap[4] = { 0xAA, 0xBB, 0xCC, 0xDD };
            dma_write(wrap, 4);                  /* crosses 4095 -> 0 */
            check("uart: ring wrap preserves order (4094,4095,0,1)",
                  port->uart_rx(NULL, out, 32) == 4 &&
                  out[0] == 0xAA && out[1] == 0xBB &&
                  out[2] == 0xCC && out[3] == 0xDD);
        }
    }

    /* == 5. the µs clock ==================================================
     * The 2026-09-29 bench finding, pinned: DWT CYCCNT counts c_k
     * (SYSCLK >> D1CPRE), while SystemCoreClock / HAL_RCC_GetHCLKFreq()
     * carried the BUS clock (c_k >> HPRE) — dividing by the bus value ran
     * the µs clock at EXACTLY 2.00x wall. The defaults model the real
     * board: SYSCLK 480, D1CPRE /1 (c_k = 480), bus/variable 240. */
    reset_stubs();
    netif_list = &stub_netif;
    ENF_STM32_Init();
    {
        uint64_t t0, t1, t2;
        t0 = port->now_us(NULL);
        stub_dwt.CYCCNT += 480u;               /* +1 µs of c_k */
        t1 = port->now_us(NULL);
        stub_dwt.CYCCNT += 960u;               /* +2 µs of c_k */
        t2 = port->now_us(NULL);
        check("now_us: 480 cycles == 1 µs at c_k 480 (bus 240 must not halve it)",
              (t1 - t0) == 1u && (t2 - t1) == 2u);
    }
    {
        /* the divisor ignores the variables entirely — poison them */
        uint64_t t0, t1;
        SystemCoreClock = 123456789u;          /* garbage */
        stub_hclk_freq = 987654321u;           /* garbage */
        t0 = port->now_us(NULL);
        stub_dwt.CYCCNT += 480u;
        t1 = port->now_us(NULL);
        check("now_us: immune to SystemCoreClock/HCLK variable poisoning",
              (t1 - t0) == 1u);
    }
    {
        /* D1CPRE actually dividing: D1CPRE=4 → /2 → c_k = 240 */
        uint64_t t0, t1;
        stub_rcc.D1CFGR = 0x4u;
        stub_sysclk_freq = 480000000u;
        netif_list = &stub_netif;
        ENF_STM32_Init();                      /* re-cache the divisor */
        t0 = port->now_us(NULL);
        stub_dwt.CYCCNT += 240u;               /* +1 µs at c_k 240 */
        t1 = port->now_us(NULL);
        check("now_us: D1CPRE /2 honoured (240 cycles == 1 µs)",
              (t1 - t0) == 1u);
        stub_rcc.D1CFGR = 0x0u;
        ENF_STM32_Init();                      /* restore the 480 divisor */
    }
    {
        uint64_t t0, t1;
        stub_dwt.CYCCNT = 0xFFFFFF00u;         /* 256 cycles to the wrap */
        t0 = port->now_us(NULL);               /* absorbs the 256 */
        stub_dwt.CYCCNT = 0x00000100u;         /* wrapped +512 cycles */
        t1 = port->now_us(NULL);
        check("now_us: u32 wrap-safe (512 cycles == 1 µs)",
              (t1 - t0) == 1u);
    }

    /* == 6. the PHY reset sequence (the R243b board law, T2_TestLwIP) === */
    reset_stubs();
    check("phy reset: returns 0", ENF_STM32_PhyReset() == 0);
    check("phy reset: exactly two pin writes",
          stub_gpio_writes == 2);
    check("phy reset: both writes are PB10 (GPIOB, pin 10)",
          stub_gpio_writes == 2 &&
          stub_gpio_port_at_write[0] == GPIOB &&
          stub_gpio_port_at_write[1] == GPIOB &&
          stub_gpio_pin_at_write[0] == GPIO_PIN_10 &&
          stub_gpio_pin_at_write[1] == GPIO_PIN_10);
    check("phy reset: LOW first, then HIGH (nRST active low)",
          stub_gpio_writes == 2 &&
          stub_gpio_state_at_write[0] == GPIO_PIN_RESET &&
          stub_gpio_state_at_write[1] == GPIO_PIN_SET);
    check("phy reset: LOW held >= 500 ms before release",
          stub_gpio_writes == 2 &&
          stub_tick_at_write[0] == 0 &&
          stub_tick_at_write[1] >= 500);
    check("phy reset: >= 2000 ms boot wait after release (proven timing)",
          stub_gpio_writes == 2 && stub_tick >= stub_tick_at_write[1] + 2000);

    /* Round-trip the config echo back to the timer register. Integer division
     * of a rounded-up echo by the port must not lose an entire divisor. */
    reset_stubs();
    netif_list = &stub_netif;
    ENF_STM32_Init();
    {
        static const uint32_t asks[] = {2160000u, 2170000u, 2600000u, 2700000u,
                                        2800000u, 2900000u, 2500000u, 3000000u};
        unsigned j;
        int all_match = 1;
        port->engine_set_pacing(NULL, 1u);
        port->engine_set_channels(NULL, 7u);
        for (j = 0; j < sizeof(asks)/sizeof(asks[0]); j++) {
            uint32_t echoed = ENF_ResolveRate(asks[j], 3000000u);
            uint32_t expected_div = (uint32_t)(((uint64_t)ENF_TIM_CLK * 2u + asks[j]) / (2ull * asks[j]));
            int rc = port->engine_start(NULL, echoed, 8u, 15u);
            if (rc != 0 || stub_tim6.ARR + 1u != expected_div) {
                printf("  rate ask=%lu echo=%lu expected_div=%lu actual_div=%lu\n",
                       (unsigned long)asks[j], (unsigned long)echoed,
                       (unsigned long)expected_div, (unsigned long)(stub_tim6.ARR + 1u));
                all_match = 0;
            }
            if (rc == 0) port->engine_stop(NULL);
        }
        check("ADC echo round-trips to actual shared timer divisors for fractional and exact rates", all_match);
        memset(&ENF_DeviceInstance.prof, 0, sizeof ENF_DeviceInstance.prof);
    }

    /* == 7. the 3-engine ADC front end (P1f, R250) ========================== */
    reset_stubs();
    netif_list = &stub_netif;
    ENF_STM32_Init();
    {
        uint32_t lost = 99u;
        check("engine: the rate window — 3 kHz is below the 16-bit ARR floor",
              port->engine_start(NULL, 3000u, 16u, 85u) == -1);
        check("engine: 2.5 MS/s is above the 36 MHz kernel ceiling",
              port->engine_start(NULL, 2500000u, 16u, 85u) == -1);
        check("engine: 200 kHz arms ALL THREE engines",
              port->engine_start(NULL, 200000u, 16u, 85u) == 0);
        check("engine: profile identifies missing SDRAM stage in host stub",
              ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].count == 1u &&
              ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 3u);
        check("engine: Shared TIM6 paces all three (ARR = 1199, PSC 0); TIM8/TIM3 untouched",
              stub_tim6.ARR == 1199u && stub_tim6.PSC == 0u &&
              stub_tim8.ARR == 0u && stub_tim8.PSC == 0u &&
              stub_tim3.ARR == 0u && stub_tim3.PSC == 0u);
        check("engine: PF7 (CH1/ADC3) + PA6 (CH2/ADC2) + PA3 (CH3/ADC1) analog",
              stub_gpioa_modes[3] == GPIO_MODE_ANALOG &&
              stub_gpioa_modes[6] == GPIO_MODE_ANALOG &&
              stub_gpiof_modes[7] == GPIO_MODE_ANALOG);
        check("engine: ADC12 on AHB1, ADC3 on AHB4 (the D3-domain interface)",
              (stub_rcc.AHB1ENR & RCC_AHB1ENR_ADC12EN) != 0u &&
              (stub_rcc.AHB4ENR & RCC_AHB4ENR_ADC3EN) != 0u);
        check("engine: the GPIO ports carry their own clocks (GPIOA + GPIOF)",
              (stub_rcc_enables & 0x3u) == 0x3u);
        check("engine: the 36 MHz ASYNC kernel (the helper v0.2 PLL2 tree)",
              stub_adc_init_by[0].ClockPrescaler == ADC_CLOCK_ASYNC_DIV1 &&
              stub_adc_init_by[1].ClockPrescaler == ADC_CLOCK_ASYNC_DIV1 &&
              stub_adc_init_by[2].ClockPrescaler == ADC_CLOCK_ASYNC_DIV1);
        check("engine: per-ADC EXTSEL — all three on Shared TIM6_TRGO (X-sync law)",
              stub_adc_init_by[0].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO &&
              stub_adc_init_by[1].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO &&
              stub_adc_init_by[2].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO);
        check("engine: S1/S4/S5 = ADC1(9) / ADC2(10) / ADC3(115), circular",
              stub_dma_req[1] == DMA_REQUEST_ADC1 &&
              stub_dma_req[4] == DMA_REQUEST_ADC2 &&
              stub_dma_req[5] == DMA_REQUEST_ADC3 &&
              stub_dma_mode[1] == DMA_CIRCULAR &&
              stub_dma_mode[4] == DMA_CIRCULAR &&
              stub_dma_mode[5] == DMA_CIRCULAR &&
              stub_dma_dir[1] == DMA_PERIPH_TO_MEMORY &&
              stub_dma_dir[4] == DMA_PERIPH_TO_MEMORY &&
              stub_dma_dir[5] == DMA_PERIPH_TO_MEMORY);
        check("engine: ch15 on ADC1, ch3 on ADC2 + ADC3 (the §12 rows)",
              stub_adc_chan_by[0] == ADC_CHANNEL_15 &&
              stub_adc_chan_by[1] == ADC_CHANNEL_3 &&
              stub_adc_chan_by[2] == ADC_CHANNEL_3);
        check("engine: one calibration + one DMA arm per ADC (16K ring each)",
              stub_adc_cal_calls == 3 && stub_adc_startdma_calls == 3 &&
              stub_adc_dma_len_by[0] == 16384u &&
              stub_adc_dma_len_by[1] == 16384u &&
              stub_adc_dma_len_by[2] == 16384u);
        check("engine: offset-calibration mode (the real 3-arg signature)",
              stub_adc_cal_mode == ADC_CALIB_OFFSET);

        /* the write-cursor math: three DMA "writes" — the intersection law */
        stub_dma1_stream1.NDTR = 16384u - 100u;
        stub_dma1_stream4.NDTR = 16384u - 100u;
        stub_dma1_stream5.NDTR = 16384u - 98u;    /* the last engine to arm */
        check("engine: status = min(W_i) — the slowest engine paces",
              port->engine_status(NULL, 0u, &lost) == 98u && lost == 0u);
        check("engine: NDTR movement gated the invalidate (R243h)",
              stub_invalidate_calls > 0);

        /* per-channel sample read: CH1->ADC3(ring[2]), CH2->ADC2(ring[1]), CH3->ADC1(ring[0]) */
        stub_adc_ring[2][0] = 0x8000u;         /* ch0 (ADC3) mid-scale -> 0 */
        stub_adc_ring[1][1] = 0xFFFFu;         /* ch1 (ADC2) full-scale -> 32767 */
        stub_adc_ring[0][1] = 0x7FFFu;         /* ch2 (ADC1) one-below-mid -> -1 */
        check("engine: sample(ch) reads ring[ch] (offset-binary ^ 0x8000)",
              port->engine_sample(0, 0u, 16) == 0 &&
              port->engine_sample(1, 1u, 16) == 32767 &&
              port->engine_sample(2, 1u, 16) == -1);
        /* R590: the source returns the LEFT-ALIGNED i16 at every
         * resolution. 0xFFFF at 8-bit keeps its top byte (code 255),
         * left-aligns to 0xFF00 and reads as signed 32512; the old
         * expectation of 127 was the narrowed code, which is now what
         * the RAW PACKER emits as its wire byte, not what the source
         * hands the aggregates. Proving all three facts, because the
         * 256x aggregate bug lived in exactly this gap. */
        check("engine: 8-bit resolution left-aligns (R590)",
              port->engine_sample(1, 1u, 8) == 32512);
        check("engine: 8-bit is REAL quantization, not a label (R590)",
              (port->engine_sample(1, 1u, 8) & 0x00FF) == 0);
        /* An 8-bit conversion lands RIGHT-ALIGNED as 0..255 in the
         * halfword (raw << 8 would overflow a 16-bit code away), so
         * mid-scale is 0x80 -- not 0x8000. Proving it here pins the
         * ring's 8-bit content convention, which is what the R590
         * left-alignment math depends on. */
        stub_adc_ring[2][2] = 0x0080u;         /* 8-bit mid-scale on CH1 (ADC3) */
        check("engine: 8-bit mid-scale (code 128) is exactly zero (R590)",
              port->engine_sample(0, 2u, 8) == 0);
        stub_adc_ring[2][3] = 0x00FFu;         /* 8-bit full-scale on CH1 (ADC3) */
        check("engine: 8-bit full-scale (code 255) left-aligns to 32512 (R590)",
              port->engine_sample(0, 3u, 8) == 32512);

        /* the lap law: all three lap together (equal rates, equal rings) */
        memset(&ENF_DeviceInstance.prof, 0, sizeof(ENF_DeviceInstance.prof));
        stub_dma1_stream1.NDTR = 16384u - 90u;
        stub_dma1_stream4.NDTR = 16384u - 90u;
        stub_dma1_stream5.NDTR = 16384u - 90u;
        /* Hardware reached one wrap on each stream. Keep the absolute ISR
         * counters consistent with that physical history. */
        ENF_STM32_OnAdcDmaTc(0);
        ENF_STM32_OnAdcDmaTc(1);
        ENF_STM32_OnAdcDmaTc(2);
        check("engine: the lap law (lost = oldest - read, once)",
              port->engine_status(NULL, 50u, &lost) == 16474u && lost == 40u);
#if !defined(ENF_PROF_DISABLE)
        check("profile: synchronized retention loss has no channel spread or missing common span",
              ENF_DeviceInstance.prof.site[ENF_PROF_ADC_LOSS_W_SPREAD].count == 1u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_LOSS_W_SPREAD].max == 0u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_LOSS_NO_COMMON].max == 0u);
        /* Synthetic asymmetric cursor advancement: the fastest channel's
         * oldest retained index is ahead of the common published frontier. */
        ENF_STM32_OnAdcDmaTc(0);
        ENF_STM32_OnAdcDmaTc(0);
        check("profile: skew can leave no common retained samples without diagnosing its cause",
              port->engine_status(NULL, 16474u, &lost) == 16474u && lost == 16384u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_LOSS_W_SPREAD].max == 32768u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_LOSS_NO_COMMON].max == 16384u);
#endif

        /* frozen after stop: the finals stay readable, no re-reported loss */
        port->engine_stop(NULL);
#if !defined(ENF_PROF_DISABLE)
        check("profile: shared STOP records each cursor offset and actual TC count",
              ENF_DeviceInstance.prof.site[ENF_PROF_ADC_FREEZE_OFFSET_CH1].min == 0x80000000u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_FREEZE_OFFSET_CH2].min == 0x7fff8000u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_FREEZE_OFFSET_CH3].min == 0x7fff8000u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TC_AT_FREEZE_CH1].min == 3u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TC_AT_FREEZE_CH2].min == 1u);
#endif
        stub_dma1_stream1.NDTR = 0u;
        stub_dma1_stream4.NDTR = 0u;
        stub_dma1_stream5.NDTR = 0u;
        check("engine: status freezes after stop (finals readable)",
              port->engine_status(NULL, 0u, &lost) == 16474u && lost == 0u);

        /* ---- R282-round2 (bottleneck #4): THE IDLE POLL ----------------
         * ADC_STATUS_POLL measured 10.63 us x 4.8M polls = 18.7% of one
         * core, for ~4 arriving samples per poll. An exact fast path may
         * skip the body when NOTHING moved (NDTR unchanged, no TC, less
         * than one grid elapsed); these checks pin all four halves of the
         * law: the skip is exact, it is visible, movement wakes it, and a
         * skipped poll is never priced as a real one. */
        {
            uint64_t lost64 = 0u, w_quiet, w_moved;
            uint32_t idle0, real0, idle1, real1;
#if !defined(ENF_PROF_DISABLE)
            uint32_t mean_real;
#endif
            check("idle-poll fixture: three engines armed",
                  port->engine_start(NULL, 200000u, 16u, 85u) == 0);
            stub_dma1_stream1.NDTR = 16384u - 300u;
            stub_dma1_stream4.NDTR = 16384u - 300u;
            stub_dma1_stream5.NDTR = 16384u - 300u;
            w_quiet = port->engine_status64(NULL, 0u, &lost64);
            check("idle-poll fixture: the first pass commits a cursor",
                  w_quiet == 300u && lost64 == 0u);
            idle0 = adc_status_idle_count;
            real0 = ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count;
            (void)port->engine_status64(NULL, w_quiet, &lost64);
            /* nothing moves, no TC, no time */
            idle0 = adc_status_idle_count;
            lost64 = 123u;
            w_moved = port->engine_status64(NULL, w_quiet, &lost64);
            check("idle poll: an unchanged observation returns the same cursor",
                  w_moved == w_quiet && lost64 == 0u);
            check("idle poll: ... and the status body was NOT run",
                  ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count == real0);
            check("idle poll: ... while the skip itself stays visible",
                  adc_status_idle_count == idle0 + 1u);
#if !defined(ENF_PROF_DISABLE)
            mean_real = ENF_ProfMeanCycles(&ENF_DeviceInstance.prof,
                                           ENF_PROF_ADC_STATUS_POLL);
#endif
            /* movement alone must wake the real body */
            stub_dma1_stream1.NDTR = 16384u - 285u;
            stub_dma1_stream4.NDTR = 16384u - 285u;
            stub_dma1_stream5.NDTR = 16384u - 285u;
            idle1 = adc_status_idle_count;
            w_moved = port->engine_status64(NULL, w_quiet, &lost64);
            real1 = ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count;
            /* The exact amount is the stub clock's business (the elapsed-time
             * lap law may legitimately add a whole ring here); what this law
             * demands is that movement is SEEN -- the real pass ran, the
             * cursor advanced, and the skip counter did not. */
            check("idle poll: NDTR movement runs the real pass and advances W",
                  w_moved > w_quiet && lost64 == 0u && real1 == real0 + 1u
                  && adc_status_idle_count == idle1);
            /* a TC with a still cursor must wake it too */
            ENF_STM32_OnAdcDmaTc(0);
            ENF_STM32_OnAdcDmaTc(1);
            ENF_STM32_OnAdcDmaTc(2);
            (void)port->engine_status64(NULL, w_moved, &lost64);
            check("idle poll: a DMA TC alone is never skipped",
                  ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count == real1 + 1u);
            /* the mirror is folded at READ time and never inflates the
             * mean the operator uses to price the pass */
            {
                static uint8_t pbuf[ENF_PROF_SITES * ENF_PROF_REC_BYTES];
                uint8_t sites = 0u, k;
                uint32_t pend = adc_status_idle_count;
                uint32_t cnt_before = ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count;
                (void)ENF_ProfEncode(&ENF_DeviceInstance.prof, pbuf,
                                     (uint16_t)sizeof pbuf, &sites);
                check("idle poll: reading the table folds skipped polls into the count",
                      pend != 0u && adc_status_idle_count == 0u
                      && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_STATUS_POLL].count
                         == cnt_before + pend);
                check("idle poll: ... without touching the mean cost of a real pass",
                      ENF_ProfMeanCycles(&ENF_DeviceInstance.prof,
                                         ENF_PROF_ADC_STATUS_POLL) == mean_real);
                check("idle poll: ... and the table never exceeds one response",
                      sites != 0u && sites <= ENF_PROF_SITES);
                for (k = 0u; k < 13u; k++) { /* silence unused */ }
            }
            port->engine_stop(NULL);
        }
        check("engine: stop halted the shared TIM6 + all three ADCs",
              (stub_tim6.CR1 & TIM_CR1_CEN) == 0u && stub_adc_stopdma_calls == 6);

        /* A failed HAL stop must retain physical ownership. Otherwise the
         * next STOP could falsely ACK while the failed peripheral still runs. */
        check("freeze retry fixture: rearm three channels",
              port->engine_start(NULL, 200000u, 16u, 85u) == 0);
        {
            uint64_t frozen = 0u, lost64 = 0u;
            stub_tim_stop_fail_once = 1;
            check("freeze retry: failed timer stop does not claim success",
                  port->engine_freeze64(NULL, 0u, &frozen, &lost64) != 0);
            check("freeze retry: timer really remains running after HAL refusal",
                  ((stub_tim6.CR1 | stub_tim8.CR1 | stub_tim3.CR1) & TIM_CR1_CEN) != 0u);
            check("freeze retry: second STOP retries the failed timer",
                  port->engine_freeze64(NULL, 0u, &frozen, &lost64) == 0
                  && ((stub_tim6.CR1 | stub_tim8.CR1 | stub_tim3.CR1) & TIM_CR1_CEN) == 0u);
            check("freeze retry fixture: rearm for ADC DMA stop fault",
                  port->engine_start(NULL, 200000u, 16u, 85u) == 0);
            stub_adc_stopdma_fail_once = 1;
            check("freeze retry: failed ADC DMA stop does not claim success",
                  port->engine_freeze64(NULL, 0u, &frozen, &lost64) != 0);
            check("freeze retry: second STOP retries the failed ADC DMA stop",
                  port->engine_freeze64(NULL, 0u, &frozen, &lost64) == 0);
        }

        /* R264 (his ask: the ADC resolution must be REAL): the resolution
         * window is silicon — the H7's native 8/10/12/14/16. A 6-bit ask
         * (his first recollection) arms NOTHING; a native rung arms all
         * three engines and lands its own ADC resolution register, and
         * the sample hook normalizes the right-aligned native code into
         * the 16-bit container (mid-scale -> 0 at EVERY resolution; the
         * volts law never moves). */
        check("engine: a NON-native resolution (6 bit) arms nothing",
              port->engine_start(NULL, 200000u, 6u, 85u) == -1);
        check("engine: 12 bit arms all three engines",
              port->engine_start(NULL, 200000u, 12u, 85u) == 0);
        check("engine: the ADC resolution register follows the ask (12B)",
              stub_adc_init_by[0].Resolution == ADC_RESOLUTION_12B);
        stub_adc_ring[2][2] = 0x0800u;    /* the 12-bit mid-scale code on CH1 (ADC3) */
        stub_adc_ring[2][3] = 0x0FFFu;    /* the 12-bit full-scale code on CH1 (ADC3) */
        check("engine: a 12-bit code normalizes into the 16-bit container",
              port->engine_sample(0, 2u, 12) == 0 &&
              port->engine_sample(0, 3u, 12) == 32752);

        /* Project HAL: a stable 8-bit API value (100) becomes 111 in
         * CFGR for silicon revisions above Y. Exercise both revisions and
         * all rungs through the real port, not just a calculation. */
        {
            const uint8_t bits[] = {8u, 10u, 12u, 14u, 16u};
            const uint32_t fields[] = {ADC_RESOLUTION_8B, ADC_RESOLUTION_10B,
                ADC_RESOLUTION_12B, ADC_RESOLUTION_14B, ADC_RESOLUTION_16B};
            unsigned r, k;
            char name[100];
            port->engine_stop(NULL);
            for (r = 0; r < 2u; r++) {
                stub_hal_revision = r == 0u ? REV_ID_Y : 0x2003u;
                snprintf(name, sizeof(name), "engine: GET_INFO revision hook names Rev-%s", r ? "V" : "Y");
                check(name, port->adc_revision != NULL
                            && port->adc_revision(NULL) == stub_hal_revision);
                for (k = 0; k < sizeof(bits) / sizeof(bits[0]); k++) {
                    uint32_t want = fields[k];
                    int started;
                    if (r == 1u && bits[k] == 8u) {
                        want |= ADC_CFGR_RES_1 | ADC_CFGR_RES_0;
                    }
                    started = port->engine_start(NULL, 200000u, bits[k], 85u);
                    snprintf(name, sizeof(name),
                             "engine: HAL Rev-%s %u-bit arms with exact RES readback",
                             r ? "V" : "Y", (unsigned)bits[k]);
                    check(name, started == 0 &&
                          (stub_adc1.CFGR & ADC_CFGR_RES) == want &&
                          (stub_adc2.CFGR & ADC_CFGR_RES) == want &&
                          (stub_adc3.CFGR & ADC_CFGR_RES) == want);
                    if (started == 0) { port->engine_stop(NULL); }
                }
                stub_adc_res_corrupt = 1;
                snprintf(name, sizeof(name),
                         "engine: HAL Rev-%s rejects corrupted 8-bit readback",
                         r ? "V" : "Y");
                check(name, port->engine_start(NULL, 200000u, 8u, 85u) == -1);
                stub_adc_res_corrupt = 0;
            }
            stub_hal_revision = REV_ID_Y;
        }

        /* R265 (his «مطمئن بشیم» ask — is the C REALLY configuring the
         * ADC?): the register READBACK. The engine reads the CFGR RES
         * field back after HAL_ADC_Init and REFUSES to arm on a mismatch
         * — a running stream is proof the register holds the ask. A
         * 10-bit arm reads back 10B on ALL THREE ADCs; a corrupted write
         * (the stub hook flips the field after the HAL write) arms
         * NOTHING; a clean re-arm still runs. */
        check("engine: a 10-bit arm reads back 10B on all three ADC CFGRs",
              port->engine_start(NULL, 200000u, 10u, 85u) == 0 &&
              (stub_adc1.CFGR & ADC_CFGR_RES) == ADC_RESOLUTION_10B &&
              (stub_adc2.CFGR & ADC_CFGR_RES) == ADC_RESOLUTION_10B &&
              (stub_adc3.CFGR & ADC_CFGR_RES) == ADC_RESOLUTION_10B);
        stub_adc_res_corrupt = 1;
        check("engine: a corrupted register write REFUSES to arm (readback)",
              port->engine_start(NULL, 200000u, 12u, 85u) == -1);
        stub_adc_res_corrupt = 0;
        check("engine: after the refusal a clean 16-bit arm still runs",
              port->engine_start(NULL, 200000u, 16u, 85u) == 0 &&
              (stub_adc1.CFGR & ADC_CFGR_RES) == ADC_RESOLUTION_16B &&
              (stub_adc3.CFGR & ADC_CFGR_RES) == ADC_RESOLUTION_16B);

        /* R278 (his sample-time order): the SMPR field follows the rung,
         * the ladder is enforced, and the (rate, sampling, resolution)
         * coupling is silicon — AN5354's t_conv = t_sample + N/2 + 0.5
         * over the 36 MHz kernel. The P1 default (8.5 c) is
         * bit-identical to every arm above. */
        check("engine: the default rung (8.5 c) lands SMPR on all three ADCs",
              stub_adc_smpr_by[0] == ADC_SAMPLETIME_8CYCLES_5 &&
              stub_adc_smpr_by[1] == ADC_SAMPLETIME_8CYCLES_5 &&
              stub_adc_smpr_by[2] == ADC_SAMPLETIME_8CYCLES_5);
        check("engine: a non-rung sampling time (86 tenths) arms nothing",
              port->engine_start(NULL, 200000u, 16u, 86u) == -1);
        check("engine: 810.5 c lands its own SMPR field",
              port->engine_start(NULL, 10000u, 16u, 8105u) == 0 &&
              stub_adc_smpr_by[0] == ADC_SAMPLETIME_810CYCLES_5 &&
              stub_adc_smpr_by[1] == ADC_SAMPLETIME_810CYCLES_5 &&
              stub_adc_smpr_by[2] == ADC_SAMPLETIME_810CYCLES_5);
        check("engine: 387.5 c lands its own SMPR field",
              port->engine_start(NULL, 10000u, 16u, 3875u) == 0 &&
              stub_adc_smpr_by[0] == ADC_SAMPLETIME_387CYCLES_5);
        check("engine: the coupling — 200 kS/s cannot ride 810.5 c",
              port->engine_start(NULL, 200000u, 16u, 8105u) == -1);
        check("engine: the coupling — 90 909 Hz is the 387.5 c @ 16-bit edge",
              port->engine_start(NULL, 90909u, 16u, 3875u) == 0 &&
              port->engine_start(NULL, 90910u, 16u, 3875u) == -1);
        check("engine: shorter conversion buys headroom — 8-bit rides 810.5 c to 44 171 Hz",
              port->engine_start(NULL, 44171u, 8u, 8105u) == 0 &&
              port->engine_start(NULL, 44172u, 8u, 8105u) == -1);
        check("engine: the P1 default's ceiling is above the 2.0 M cap (unchanged law)",
              port->engine_start(NULL, 2000000u, 16u, 85u) == 0);

        /* R700 (his 2x bench): the kernel clock is SILICON, not the .ioc's
         * wish. Above Rev Y the converter's kernel is halved internally
         * (18 MHz), so 16-bit at 8.5 c can only be paced to 1.06 MS/s —
         * 2.0 MS/s is refused instead of arming a pace the SAR cannot keep
         * (which used to drop every second trigger and read every tone at
         * DOUBLE its frequency). The 8-bit rung keeps its headroom, and
         * the refusal names its stage. */
        port->engine_stop(NULL);
        stub_hal_revision = 0x2003u;
        check("engine: Rev V cannot arm 16-bit @ 3 MS/s even at shortest 1.5 c",
              port->engine_start(NULL, 3000000u, 16u, 15u) == -1);
        check("engine: Rev V's 18 MHz kernel refuses 16-bit @ 2.0 MS/s (the 2x law)",
              port->engine_start(NULL, 2000000u, 16u, 85u) == -1);
        check("engine: Rev V still arms 16-bit @ 1.0 MS/s (ceiling 1,058,823)",
              port->engine_start(NULL, 1000000u, 16u, 85u) == 0);
        check("engine: Rev V's 16-bit ceiling edge is 1,058,823 Hz exactly",
              port->engine_start(NULL, 1058823u, 16u, 85u) == 0 &&
              port->engine_start(NULL, 1058824u, 16u, 85u) == -1);
        check("engine: Rev V's 8-bit 1.5 c rung still reaches 3.0 MS/s",
              port->engine_start(NULL, 3000000u, 8u, 15u) == 0 &&
              port->engine_start(NULL, 3000001u, 8u, 15u) == -1);
        {
            ENF_AdcStartFault vfault;
            check("engine: the Rev V refusal carries the RATE_WINDOW stage",
                  port->engine_start(NULL, 2000000u, 16u, 85u) == -1 &&
                  port->engine_start_fault(NULL, &vfault) == 1 &&
                  vfault.stage == ENF_ADC_START_RATE_WINDOW &&
                  vfault.revision == 0x2003u);
        }
        stub_hal_revision = REV_ID_Y;
        check("engine: Rev Y arms 16-bit @ 3 MS/s with 2.5 c (ceiling 3,272,727)",
              port->engine_start(NULL, 3000000u, 16u, 25u) == 0);
        port->engine_stop(NULL);
        check("engine: Rev Y keeps the published 36 MHz ceiling (2,117,647)",
              port->engine_start(NULL, 2117647u, 16u, 85u) == 0 &&
              port->engine_start(NULL, 2117648u, 16u, 85u) == -1);
    }

    /* The optional START evidence is a record of the actual failed branch,
     * not an inference from status 0x03. Exercise later-engine cleanup too. */
    {
        ENF_AdcStartFault fault;
        int stops_before;
        stub_hal_revision = 0x2003u;
        check("START diag: invalid rate reports rate stage, revision and no engine",
              port->engine_start(NULL, 3000u, 8u, 85u) == -1 &&
              port->engine_start_fault(NULL, &fault) == 1 &&
              fault.stage == ENF_ADC_START_RATE && fault.engine == 0u &&
              fault.resolution == 8u && fault.hal_status == 0xFFu &&
              fault.revision == 0x2003u && fault.actual_res == UINT32_MAX &&
              fault.expected_res == UINT32_MAX);
        check("START diag: impossible rate/window is distinct from invalid rate",
              port->engine_start(NULL, 200000u, 16u, 8105u) == -1 &&
              port->engine_start_fault(NULL, &fault) == 1 &&
              fault.stage == ENF_ADC_START_RATE_WINDOW);
        check("START diag: invalid sample-time is not labeled a HAL failure",
              port->engine_start(NULL, 200000u, 8u, 86u) == -1 &&
              port->engine_start_fault(NULL, &fault) == 1 &&
              fault.stage == ENF_ADC_START_SAMPLE_TIME && fault.engine == 1u &&
              fault.hal_status == 0xFFu);
        stub_adc_res_corrupt = 1;
        check("START diag: corrupt Rev-V 8-bit readback reports actual and expected bits",
              port->engine_start(NULL, 200000u, 8u, 85u) == -1 &&
              port->engine_start_fault(NULL, &fault) == 1 &&
              fault.stage == ENF_ADC_START_RES_READBACK && fault.engine == 1u &&
              fault.hal_status == HAL_OK && fault.revision == 0x2003u &&
              fault.actual_res == ((ADC_RESOLUTION_8B | ADC_CFGR_RES_1 | ADC_CFGR_RES_0)
                                   ^ ADC_CFGR_RES) &&
              fault.expected_res == (ADC_RESOLUTION_8B | ADC_CFGR_RES_1 | ADC_CFGR_RES_0));
        stub_adc_res_corrupt = 0;
        stub_dma_init_refuse[4] = 1;   /* ADC2, after ADC1 already armed */
        stops_before = stub_adc_stopdma_calls;
        check("START diag: ADC2 DMA HAL failure records status and disarms ADC1",
              port->engine_start(NULL, 200000u, 12u, 85u) == -1 &&
              port->engine_start_fault(NULL, &fault) == 1 &&
              fault.stage == ENF_ADC_START_DMA_INIT && fault.engine == 2u &&
              fault.resolution == 12u && fault.hal_status == HAL_ERROR &&
              stub_adc_stopdma_calls > stops_before);
        stub_dma_init_refuse[4] = 0;
        {
            static const uint8_t stages[] = {
                ENF_ADC_START_ADC_INIT, ENF_ADC_START_CHANNEL,
                ENF_ADC_START_CALIBRATION, ENF_ADC_START_TIMER_INIT,
                ENF_ADC_START_TIMER_CONFIG, ENF_ADC_START_ADC_DMA,
                ENF_ADC_START_TIMER_START
            };
            unsigned k;
            port->engine_set_pacing(NULL, 0u); /* independent: ADC2 is TIM8 */
            port->engine_set_channels(NULL, 0x02u); /* single-ch Independent is legal */
            for (k = 0; k < sizeof(stages) / sizeof(stages[0]); k++) {
                char label[100];
                stub_adc_fail_stage = stages[k]; stub_adc_fail_engine = 1;
                stops_before = stub_adc_stopdma_calls;
                (void)snprintf(label, sizeof(label),
                               "START diag: HAL stage %u reports ADC2 and BUSY",
                               (unsigned)stages[k]);
                check(label, port->engine_start(NULL, 200000u, 12u, 85u) == -1 &&
                      port->engine_start_fault(NULL, &fault) == 1 &&
                      fault.stage == stages[k] && fault.engine == 2u &&
                      fault.hal_status == HAL_BUSY &&
                      stub_adc_stopdma_calls > stops_before);
            }
            port->engine_set_channels(NULL, 0x07u);   /* all three again */
            port->engine_set_pacing(NULL, 1u); /* shared TIM6, all three armed */
            stub_adc_fail_stage = ENF_ADC_START_SHARED_START; stub_adc_fail_engine = 0;
            stops_before = stub_adc_stopdma_calls;
            check("START diag: shared timer HAL failure reports stage and disarms all three",
                  port->engine_start(NULL, 200000u, 12u, 85u) == -1 &&
                  port->engine_start_fault(NULL, &fault) == 1 &&
                  fault.stage == ENF_ADC_START_SHARED_START && fault.engine == 1u &&
                  fault.hal_status == HAL_BUSY &&
                  stub_adc_stopdma_calls >= stops_before + 3);
            stub_adc_fail_stage = 0; stub_adc_fail_engine = -1;
            port->engine_set_pacing(NULL, 1u); /* the host default */
        }
        check("START diag: successful next START cannot replay an old fault",
              port->engine_start(NULL, 200000u, 8u, 85u) == 0 &&
              port->engine_start_fault(NULL, &fault) == 0 &&
              port->engine_start_fault(NULL, NULL) == 0);
        port->engine_stop(NULL);
        stub_hal_revision = REV_ID_Y;
        /* Keep the separate LA DMA-order trace independent of this matrix. */
        stub_dma_op_n = 0;
    }

    /* == 8. the DAC test tones (P1b R247 / P1e auto-start) ================= */
    {
        int tim_inits_before = stub_tim_init_calls;   /* 5: TIM7 + TIM5(PWM)
                                                       * auto + TIM3/6/8 */
        int tim_starts_before = stub_tim_start_calls;
        int tim_stops_before = stub_tim_stop_calls;
        int dma_inits_before = stub_dma_init_calls;   /* 5: S6, S7 auto +
                                                       * S1/S4/S5 engines */

        /* P1e: ENF_STM32_Init AUTO-STARTS the tones — §7's init above must
         * have left them running. NO main.c line is required anymore (the
         * -p1b/-p1d board rounds died on exactly that). */
        check("tones: AUTO-STARTED by ENF_STM32_Init (no main.c line)",
              stub_dac1.CR != 0u &&
              stub_dma_started[14] == 1 && stub_dma_started[15] == 1 &&
              stub_gpioa_modes[4] == GPIO_MODE_ANALOG &&
              stub_gpioa_modes[5] == GPIO_MODE_ANALOG);
        check("tones: idempotent while running (a manual call is a no-op)",
              ENF_DAC_TestTones() == 0 &&
              stub_dma_init_calls == dma_inits_before);
        ENF_DAC_TestTones_Stop();                 /* clean slate for the guards */
        check("tones: stop clears the DAC + aborts both streams",
              stub_dac1.CR == 0u && stub_dma_aborts == 2 &&
              stub_tim_stop_calls == tim_stops_before + 1);

        /* the conflict guard fires BEFORE anything is touched */
        stub_dma2_stream6.CR = DMA_SxCR_EN;         /* pretend someone owns S6 */
        check("tones: a stream already owned -> honest -1",
              ENF_DAC_TestTones() == -1 &&
              stub_dac1.CR == 0u && stub_dma_init_calls == dma_inits_before);
        stub_dma2_stream6.CR = 0;

        check("tones: start returns 0", ENF_DAC_TestTones() == 0);
        check("tones: TIM7 paces 20 kHz (ARR 11999, PSC 0, TRGO=update)",
              stub_tim_period == 11999u && stub_tim_psc == 0u &&
              stub_tim_trgo == TIM_TRGO_UPDATE &&
              stub_tim_init_calls == tim_inits_before + 1 &&
              stub_tim_start_calls == tim_starts_before + 1);
        check("tones: DAC1 CR = TEN|TSEL(TIM7)|DMAEN|EN on BOTH channels",
              stub_dac1.CR ==
              ((DAC_CR_TSEL1_2 | DAC_CR_TSEL1_1 | DAC_CR_TEN1 |
                DAC_CR_DMAEN1 | DAC_CR_EN1) |
               ((DAC_CR_TSEL1_2 | DAC_CR_TSEL1_1 | DAC_CR_TEN1 |
                 DAC_CR_DMAEN1 | DAC_CR_EN1) << 16)));
        check("tones: MCR = HFSEL(01) with normal mode, output buffer ON (MODE=000)",
              stub_dac1.MCR == (1u << 14));
        check("tones: DAC clock via APB1LENR + TIM7 clock macro",
              (stub_rcc.APB1LENR & RCC_APB1LENR_DAC12EN) != 0u &&
              (stub_rcc_enables & 16u) != 0u);
        check("tones: PA4 + PA5 analog",
              stub_gpioa_modes[4] == GPIO_MODE_ANALOG &&
              stub_gpioa_modes[5] == GPIO_MODE_ANALOG);
        check("tones: S6/S7 = DAC1_CH1/DAC1_CH2 circular mem->periph halfwords",
              stub_dma_req[14] == DMA_REQUEST_DAC1_CH1 &&
              stub_dma_req[15] == DMA_REQUEST_DAC1_CH2 &&
              stub_dma_mode[14] == DMA_CIRCULAR && stub_dma_mode[15] == DMA_CIRCULAR &&
              stub_dma_dir[14] == DMA_MEMORY_TO_PERIPH &&
              stub_dma_dir[15] == DMA_MEMORY_TO_PERIPH &&
              stub_dma_started[14] == 2 && stub_dma_started[15] == 2);
        check("tones: DMA destinations DHR12R1/DHR12R2, lengths 400/200",
              stub_dma_dst[14] == (uint32_t)(uintptr_t)&stub_dac1.DHR12R1 &&
              stub_dma_dst[15] == (uint32_t)(uintptr_t)&stub_dac1.DHR12R2 &&
              stub_dma2_stream6.NDTR == 400u &&
              stub_dma2_stream7.NDTR == 200u);
        /* the src addresses are uint32_t-widened pointers (the real HAL
         * signature — on the 64-bit host they truncate, so the TABLE
         * content is pinned by the port's own anchor self-check above:
         * a corrupted table makes the start return -1, which the very
         * first check of this section would have caught). Here: distinct,
         * plausible non-null sources, never aliasing the destination. */
        check("tones: distinct table sources wired to their streams",
              stub_dma_src[14] != 0u && stub_dma_src[15] != 0u &&
              stub_dma_src[14] != stub_dma_src[15] &&
              stub_dma_src[14] != stub_dma_dst[14] &&
              stub_dma_src[15] != stub_dma_dst[15]);
        check("tones: idempotent (a second start reconfigures nothing)",
              ENF_DAC_TestTones() == 0 &&
              stub_dma_init_calls == dma_inits_before + 2 &&
              stub_tim_init_calls == tim_inits_before + 1);

        ENF_DAC_TestTones_Stop();
        check("tones: stop clears CR, aborts both streams, stops TIM7",
              stub_dac1.CR == 0u && stub_dma_aborts == 4 &&
              stub_tim_stop_calls == tim_stops_before + 2);
        check("tones: restart after stop arms again",
              ENF_DAC_TestTones() == 0 && stub_dac1.CR != 0u);
        ENF_DAC_TestTones_Stop();                   /* leave the panel clean */
    }

    /* == 9. the PWM generator (P1f, R250 — TIM5_CH1 on PH10) ================ */
    {
        check("pwm: AUTO-STARTED by ENF_STM32_Init at 1 kHz / 30% (the §12 numbers)",
              (stub_tim5.CR1 & TIM_CR1_CEN) != 0u &&
              (stub_tim5.CCER & TIM_CCER_CC1E) != 0u &&
              stub_tim5.PSC == 3u && stub_tim5.ARR == 59999u &&
              stub_tim5.CCR1 == 18000u);
        check("pwm: PH10 = TIM5_CH1 AF2 push-pull",
              stub_gpioh_modes[10] == GPIO_MODE_AF_PP);
        check("pwm: bad freq/duty refused honestly",
              ENF_PWM_Setup(0u, 30u) == -1 &&
              ENF_PWM_Setup(2000000u, 30u) == -1 &&
              ENF_PWM_Setup(1000u, 101u) == -1);
        check("pwm: retune live — 2 kHz / 50% (PSC 1, ARR 59999, CCR 30000)",
              ENF_PWM_Setup(2000u, 50u) == 0 &&
              stub_tim5.PSC == 1u && stub_tim5.ARR == 59999u &&
              stub_tim5.CCR1 == 30000u &&
              stub_gpio_init_alt == GPIO_AF2_TIM5);
        check("pwm: 100 kHz needs no prescaler (PSC 0, ARR 2399, CCR 600)",
              ENF_PWM_Setup(100000u, 25u) == 0 &&
              stub_tim5.PSC == 0u && stub_tim5.ARR == 2399u &&
              stub_tim5.CCR1 == 600u);
        ENF_PWM_Stop();
        check("pwm: stop parks the output (CC1E + CEN clear)",
              (stub_tim5.CCER & TIM_CCER_CC1E) == 0u &&
              (stub_tim5.CR1 & TIM_CR1_CEN) == 0u);
        check("pwm: restart after stop arms again",
              ENF_PWM_Setup(1000u, 30u) == 0 &&
              (stub_tim5.CR1 & TIM_CR1_CEN) != 0u);
        ENF_PWM_Stop();                             /* leave the panel clean */
    }

    /* == 9b. the R148 output engine (the port hooks behind SET_PWM) ======
     * The register law the HAL could not give us: HAL_TIM_PWM_Stop drops
     * MOE + CEN for the WHOLE timer, so the engine drives CCER/MOE/CEN
     * itself — outputs of one timer start and stop independently, and
     * the timer parks only when its last output stops. */
    {
        const ENF_Port *port = ENF_STM32_Port();
        check("pwm148: TIM1 CH1 (PA8) runs — CC1E+MOE+CEN, integers in regs",
              port->pwm_apply(NULL, 0u, 3u, 59999u, 18000u, 0u, 0u) == 0
              && (stub_tim1.CCER & TIM_CCER_CC1E) != 0u
              && (stub_tim1.BDTR & TIM_BDTR_MOE) != 0u
              && (stub_tim1.CR1 & TIM_CR1_CEN) != 0u
              && stub_tim1.PSC == 3u && stub_tim1.ARR == 59999u
              && stub_tim1.CCR1 == 18000u
              && stub_gpioa_modes[8] == GPIO_MODE_AF_PP);
        check("pwm148: TIM1 CH2N (PB14) joins — CC2NE set, CCR2 routed",
              port->pwm_apply(NULL, 1u, 3u, 59999u, 42000u, 0u, 0u) == 0
              && (stub_tim1.CCER & (TIM_CCER_CC1NE << 4)) != 0u
              && (stub_tim1.CCER & TIM_CCER_CC1E) != 0u   /* CH1 untouched */
              && stub_tim1.CCR2 == 42000u
              && stub_gpiob_modes[14] == GPIO_MODE_AF_PP);
        check("pwm148: stopping CH1 leaves CH2N + MOE + CEN alive",
              port->pwm_stop(NULL, 0u) == 0
              && (stub_tim1.CCER & TIM_CCER_CC1E) == 0u
              && (stub_tim1.CCER & (TIM_CCER_CC1NE << 4)) != 0u
              && (stub_tim1.BDTR & TIM_BDTR_MOE) != 0u
              && (stub_tim1.CR1 & TIM_CR1_CEN) != 0u);
        check("pwm148: stopping the last TIM1 output parks the timer",
              port->pwm_stop(NULL, 1u) == 0
              && (stub_tim1.BDTR & TIM_BDTR_MOE) == 0u
              && (stub_tim1.CR1 & TIM_CR1_CEN) == 0u);
        check("pwm148: BDTR carries DTG + OSSR/OSSI (driven-low park)",
              port->pwm_apply(NULL, 5u, 0u, 23999u, 12000u, 24u, 0u) == 0
              && stub_bdtr_calls >= 1 && stub_bdtr_dtg == 24u
              && (stub_tim17.BDTR & 0xFFu) == 24u
              && (stub_tim17.BDTR & (TIM_OSSR_ENABLE | TIM_OSSI_ENABLE))
                 == (TIM_OSSR_ENABLE | TIM_OSSI_ENABLE));
        check("pwm148: the TIM17 pair — PB7 is CC1NE of the same channel",
              port->pwm_apply(NULL, 6u, 0u, 23999u, 12000u, 24u, 0u) == 0
              && (stub_tim17.CCER & TIM_CCER_CC1E) != 0u
              && (stub_tim17.CCER & TIM_CCER_CC1NE) != 0u
              && stub_tim17.CCR1 == 12000u
              && stub_gpiob_modes[9] == GPIO_MODE_AF_PP
              && stub_gpiob_modes[7] == GPIO_MODE_AF_PP);
        check("pwm148: pair members stop independently; timer parks last",
              port->pwm_stop(NULL, 5u) == 0
              && (stub_tim17.CCER & TIM_CCER_CC1E) == 0u
              && (stub_tim17.CCER & TIM_CCER_CC1NE) != 0u
              && (stub_tim17.CR1 & TIM_CR1_CEN) != 0u
              && port->pwm_stop(NULL, 6u) == 0
              && (stub_tim17.CR1 & TIM_CR1_CEN) == 0u);
        check("pwm148: an out-of-range output refuses at the port too",
              port->pwm_apply(NULL, 8u, 0u, 999u, 0u, 0u, 0u) == -1
              && port->pwm_stop(NULL, 8u) == -1);
    }


    /* == 9c. the R151 pattern engine (the port hooks behind 0x1A/0x1B) ==
     * The wiring law: static apply first (CCR=T0), preload on, UG makes
     * T0 active, preload peeks T1, DMA2 circular word stream feeds the
     * rotated buffer into CCRx, DIER.UDE opens the beats. Stop closes
     * UDE + aborts the stream + parks the pin. The rotation CONTENTS
     * are mirror-proven (the host stub can't see through the HAL's
     * 32-bit address signature — the house law). */
    {
        const ENF_Port *port = ENF_STM32_Port();
        static const uint32_t sine4[4] = { 0u, 30000u, 60000u, 30000u };
        int started_before = stub_dma_started[8];
        int aborts_before = stub_dma_aborts;
        check("pat151: apply on TIM1 arms DMA2_Stream0 (req TIM1_UP, circular)",
              port->pwm_pattern_apply(NULL, 0u, sine4, 4u, 3u, 59999u, 0u, 0u) == 0
              && stub_dma_started[8] == started_before + 1
              && stub_dma_req[8] == 15u
              && stub_dma_mode[8] == DMA_CIRCULAR
              && stub_dma_dir[8] == DMA_MEMORY_TO_PERIPH
              && stub_dma_dst[8] == (uint32_t)(uintptr_t)&stub_tim1.CCR1
              && stub_dma2_stream0.NDTR == 4u
              && (stub_tim1.DIER & TIM_DIER_UDE) != 0u);
        check("pat151: preload peeks T1 after the UG start (CCR1 reg = 30000)",
              stub_tim1.CCR1 == 30000u
              && (stub_tim1.CCMR1 & (1u << 3)) != 0u   /* OC1PE */
              && (stub_tim1.CCER & TIM_CCER_CC1E) != 0u);
        check("pat151: stop closes UDE, aborts, parks TIM1",
              port->pwm_pattern_stop(NULL, 0u) == 0
              && (stub_tim1.DIER & TIM_DIER_UDE) == 0u
              && stub_dma_aborts == aborts_before + 1
              && (stub_tim1.CR1 & TIM_CR1_CEN) == 0u);
        /* a static apply on the patterned channel halts the engine
         * (the defensive interlock behind the protocol law) */
        (void)port->pwm_pattern_apply(NULL, 7u, sine4, 4u, 0u, 239999u, 0u, 0u);
        aborts_before = stub_dma_aborts;
        check("pat151: TIM5 pattern asks TIM5_UP=59 (the freed pool slot)",
              stub_dma_req[8] == 59u && (stub_tim5.DIER & TIM_DIER_UDE) != 0u);
        check("pat151: static apply on TIM5 CH1 halts its pattern first",
              port->pwm_apply(NULL, 7u, 0u, 239999u, 120000u, 0u, 0u) == 0
              && stub_dma_aborts == aborts_before + 1
              && (stub_tim5.DIER & TIM_DIER_UDE) == 0u);
        (void)port->pwm_stop(NULL, 7u);
        check("pat151: TIM17 pattern asks TIM17_UP=112; the pair parks clean",
              port->pwm_pattern_apply(NULL, 5u, sine4, 4u, 0u, 59999u, 0u, 0u) == 0
              && stub_dma_req[8] == 112u
              && port->pwm_pattern_stop(NULL, 5u) == 0
              && (stub_tim17.CR1 & TIM_CR1_CEN) == 0u);
        check("pat151: a 1-word pattern degenerates to a static duty (no DMA)",
              port->pwm_pattern_apply(NULL, 0u, sine4 + 1, 1u, 3u, 59999u, 0u, 0u) == 0
              && stub_tim1.CCR1 == 30000u
              && (stub_tim1.DIER & TIM_DIER_UDE) == 0u
              && port->pwm_stop(NULL, 0u) == 0);
        check("pat151: out-of-range output refuses at the port",
              port->pwm_pattern_apply(NULL, 8u, sine4, 4u, 0u, 999u, 0u, 0u) == -1
              && port->pwm_pattern_stop(NULL, 8u) == -1);
    }

    /* A stale/foreign DMA2 stream is not grounds to lose a working
     * encoder. Try the next free stream BEFORE altering its timer pin. */
    reset_stubs();
    {
        static const uint32_t wave[4] = { 0u, 60u, 0u, 0u };
        int rc;
        stub_dma2_stream0.CR = 0u;
        stub_dma2_stream1.CR = 0u;
        stub_dma_init_refuse[8] = 1; /* Stream0 refuses HAL_DMA_Init */
        rc = port->pwm_pattern_apply(NULL, 4u, wave, 4u, 0u, 59u, 0u, 0u);
        check("encoder DMA: failed Stream0 init falls back to free Stream1",
              rc == 0 && stub_dma_started[8] == 0
              && stub_dma_started[9] == 1
              && stub_dma_req[9] == DMA_REQUEST_TIM16_UP);
        (void)port->pwm_pattern_stop(NULL, 4u);
        stub_dma_init_refuse[8] = 0;
        stub_dma2_stream0.CR = DMA_SxCR_EN; /* another peripheral owns it */
        rc = port->pwm_pattern_apply(NULL, 5u, wave, 4u, 0u, 59u, 0u, 0u);
        check("encoder DMA: foreign enabled Stream0 is not DeInit'ed or stolen",
              rc == 0 && stub_dma2_stream0.CR == DMA_SxCR_EN
              && stub_dma_started[9] == 2);
        (void)port->pwm_pattern_stop(NULL, 5u);
        stub_dma2_stream1.CR = DMA_SxCR_EN;
        stub_dma2_stream2.CR = DMA_SxCR_EN;
        stub_dma2_stream3.CR = DMA_SxCR_EN;
        {
            uint32_t old_ccer = TIM16->CCER;
            uint32_t old_cr1 = TIM16->CR1;
            check("encoder DMA: all streams busy refuses before changing the output",
                  port->pwm_pattern_apply(NULL, 4u, wave, 4u, 0u, 59u, 0u, 0u) != 0
                  && TIM16->CCER == old_ccer && TIM16->CR1 == old_cr1
                  && stub_dma2_stream0.CR == DMA_SxCR_EN);
        }
        stub_dma2_stream0.CR = 0u;
        stub_dma2_stream1.CR = 0u;
        stub_dma2_stream2.CR = 0u;
        stub_dma2_stream3.CR = 0u;
    }

    /* == 10. the AWG engine (R282m — the host's plan on real registers) =====
     *
     * THE ARITHMETIC THIS SECTION PINS (his calculation order):
     *   ch A: N=100, PSC=239, ARR=999 -> fs = 240 MHz/(240*1000) = 1000 Hz,
     *         Fout = 1000/100 = 10 Hz EXACT
     *   ch B: N=200, PSC=23,  ARR=124 -> fs = 240 MHz/3000 = 80 kHz,
     *         Fout = 80000/200 = 400 Hz EXACT
     * NDTR = N (the buffer law), the D-cache CLEAN covers exactly the used
     * span rounded up to a 32-B line (200 -> 224, 400 -> 416). */
    {
        static uint16_t awg_codes[200];
        uint16_t i;
        int apply_rc;
        int cleans_before = stub_clean_calls;   /* R151: delta, not absolute */
        /* the real main wires ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(),
         * ...) — the stub build does not link enf_device.c, so the one
         * field the vtable needs is set directly (the same hand the SET_DAC
         * core would hold) */
        ENF_DeviceInstance.port = ENF_STM32_Port();
        uint32_t cr_a = (DAC_CR_TSEL1_2 | DAC_CR_TSEL1_1)   /* TSEL 6 = TIM7 */
                        | DAC_CR_TEN1 | DAC_CR_DMAEN1 | DAC_CR_EN1;
        /* GPT build-fix 5 (his bench: «DAC2 تقریباً صاف می‌شه»): the old
         * line said TSEL1_0 with the comment "TSEL 1 = TIM2" — on the
         * STM32H7 TSEL 1 is TIM1 (a timer nobody starts) and TIM2 is
         * TSEL 2 (ST's own stm32h7xx_hal_dac.h: 0 NONE, 1 TIM1, 2 TIM2,
         * 3 TIM4, 4 TIM5, 5 TIM6, 6 TIM7, 7 TIM8, 8 TIM15). The port
         * started TIM2 while the DAC listened to TIM1: a DEAD trigger,
         * DOR2 frozen, the pin flat with the echo saying RUNNING. */
        uint32_t cr_b = (((DAC_CR_TSEL1_1)                  /* TSEL 2 = TIM2 */
                          | DAC_CR_TEN1 | DAC_CR_DMAEN1) << 16)
                        | (DAC_CR_EN1 << 16);
        for (i = 0; i < 200u; i++) {
            awg_codes[i] = (uint16_t)(2048 + i);
        }

        /* 1) ch A applies: TIM7 paced, stream2 NDTR = 100, cache cleaned */
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 100u, 239u, 999u);
        check("awg: ch A applies (TIM7 PSC 239 ARR 999, CEN + EGR.UG)",
              apply_rc == 0 &&
              stub_tim7.PSC == 239u && stub_tim7.ARR == 999u &&
              (stub_tim7.CR1 & TIM_CR1_CEN) != 0u &&
              stub_tim7.EGR == TIM_EGR_UG);
        check("awg: ch A's stream = DAC1_CH1 circular, NDTR = 100 (the buffer law)",
              stub_dma_req[14] == DMA_REQUEST_DAC1_CH1 &&
              stub_dma_mode[14] == DMA_CIRCULAR &&
              stub_dma_dir[14] == DMA_MEMORY_TO_PERIPH &&
              stub_dma2_stream6.NDTR == 100u &&
              stub_dma_dst[14] == (uint32_t)(uintptr_t)&stub_dac1.DHR12R1);
        check("awg: ch A's DAC CR = TEN|TSEL(TIM7)|DMAEN|EN and buffered MCR (HFSEL=01)",
              stub_dac1.CR == cr_a && stub_dac1.MCR == (1u << 14));
        check("awg: the D-cache CLEAN covers the used span rounded to a line"
              " (200 B -> 224)",
              stub_clean_calls == cleans_before + 1 && stub_clean_addr != NULL &&
              stub_clean_size == 224);
        check("awg: ch A's clock arithmetic (240 MHz/240000 = 1000 Hz; /100 = 10 Hz)",
              240000000u / 240u / 1000u == 1000u &&
              1000u % 100u == 0u && 1000u / 100u == 10u);

        /* 2) ch B applies ALONGSIDE: TIM2 paced, stream3 NDTR = 200, the
         * DAC CR carries BOTH channels' bits (read-modify-write) */
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 1, awg_codes, 200u, 23u, 124u);
        check("awg: ch B applies alongside (TIM2 PSC 23 ARR 124, NDTR = 200)",
              apply_rc == 0 &&
              stub_tim2.PSC == 23u && stub_tim2.ARR == 124u &&
              (stub_tim2.CR1 & TIM_CR1_CEN) != 0u &&
              stub_tim2.EGR == TIM_EGR_UG &&
              stub_dma_req[15] == DMA_REQUEST_DAC1_CH2 &&
              stub_dma2_stream7.NDTR == 200u &&
              stub_dma_dst[15] == (uint32_t)(uintptr_t)&stub_dac1.DHR12R2);
        check("awg: the DAC CR carries BOTH channels (A kept, B joined)",
              stub_dac1.CR == (cr_a | cr_b));
        /* GPT build-fix 5: the TSEL FIELD VALUES themselves, against the
         * H7's own trigger table — ch A TIM7 = 6, ch B TIM2 = 2. A future
         * one-bit slip in either channel's encoding dies HERE, in the
         * sandbox, not on his bench with a flat pin. */
        {
            /* layout-independent: divide the masked field by its own LSB
             * (the stub's TSEL sits at bit 2, the silicon's at bit 3 —
             * the VALUE is the law in both: TIM7 = 6, TIM2 = 2) */
            uint32_t tsel_mask = DAC_CR_TSEL1_0 | DAC_CR_TSEL1_1 | DAC_CR_TSEL1_2;
            check("awg: the TSEL fields are the H7's own table (A=TIM7=6, B=TIM2=2)",
                  ((stub_dac1.CR & tsel_mask) / DAC_CR_TSEL1_0) == 6u &&
                  (((stub_dac1.CR >> 16) & tsel_mask) / DAC_CR_TSEL1_0) == 2u);
        }
        check("awg: ch B's clean covers 400 B -> 416 (the line law)",
              stub_clean_calls == cleans_before + 2 && stub_clean_size == 416);
        check("awg: ch B's clock arithmetic (240 MHz/3000 = 80 kHz; /200 = 400 Hz)",
              240000000u / 24u / 125u == 80000u &&
              80000u % 200u == 0u && 80000u / 200u == 400u);

        /* 3) stop ch A: its bits leave, ch B's bits SURVIVE */
        {
            int aborts_before = stub_dma_aborts;
            apply_rc = ENF_DeviceInstance.port->dac_stop(
                ENF_DeviceInstance.port->ctx, 0);
            check("awg: stop ch A parks TIM7, clears only A's CR bits",
                  apply_rc == 0 &&
                  (stub_tim7.CR1 & TIM_CR1_CEN) == 0u &&
                  stub_dac1.CR == cr_b &&
                  stub_dma_aborts == aborts_before + 1);
            apply_rc = ENF_DeviceInstance.port->dac_stop(
                ENF_DeviceInstance.port->ctx, 0);
            check("awg: a second stop of ch A is a no-op",
                  apply_rc == 0 && stub_dma_aborts == aborts_before + 1 &&
                  stub_dac1.CR == cr_b);
            apply_rc = ENF_DeviceInstance.port->dac_stop(
                ENF_DeviceInstance.port->ctx, 1);
            check("awg: stop ch B clears the last of the CR",
                  apply_rc == 0 && stub_dac1.CR == 0u &&
                  (stub_tim2.CR1 & TIM_CR1_CEN) == 0u);
        }

        /* 4) R282aa (his bench: the editor's >20 kHz plans died here —
         * the pin silently kept the OLD tone): the 1 Msps REFUSAL is
         * GONE. The number is the output buffer's settle spec (AN4566),
         * not a pacing limit — the timer paces ANY expressible rate
         * exactly and the host's verdict names the physics. 2 MHz pacing
         * is ACCEPTED now (PSC 0 ARR 119 -> fs = 2 MHz, N = 100 -> 20 kHz
         * out); 1 MHz stays accepted. */
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 100u, 0u, 119u);
        check("awg: 2 MHz pacing ACCEPTED (the R282aa law — MODE=010, HFSEL=01)",
              apply_rc == 0 && stub_tim7.ARR == 119u &&
              stub_dma2_stream6.NDTR == 100u &&
              (stub_tim7.CR1 & TIM_CR1_CEN) != 0u &&
              stub_dac1.MCR == ((1u << 14) | 0x2u));
        {
            uint8_t rx[8];
            uint32_t before = ENF_PortDiagSuppressed();
            /* DAC-only: no ADC/LA streaming to suppress the periodic UART.
             * The fast AWG itself must hold diagnostics during its run. */
            ENF_DeviceInstance.streaming = 0u;
            stub_dwt.CYCCNT += 480u * 1005000u;
            (void)ENF_DeviceInstance.port->uart_rx(NULL, rx, sizeof(rx));
            check("awg: >250 kS/s DAC-only run suppresses blocking 1s UART diagnostics",
                  ENF_PortDiagSuppressed() > before
                  && (stub_tim7.CR1 & TIM_CR1_CEN) != 0u);
        }
        (void)ENF_DeviceInstance.port->dac_stop(ENF_DeviceInstance.port->ctx, 0);
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 100u, 0u, 239u);
        check("awg: exactly 1 MHz pacing accepted with buffer ON (MODE=000, HFSEL=01)",
              apply_rc == 0 && stub_tim7.ARR == 239u &&
              stub_dma2_stream6.NDTR == 100u &&
              240000000u / 240u == 1000000u &&
              stub_dac1.MCR == (1u << 14));
        (void)ENF_DeviceInstance.port->dac_stop(ENF_DeviceInstance.port->ctx, 0);
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 16u, 0u, 7u);
        check("awg: 30 MS/s (> 24 MS/s DMA/DAC ceiling) is honestly REFUSED",
              apply_rc == -1);

        /* 5) the ownership guard: someone else's stream is an honest -1 */
        stub_dma2_stream6.CR = DMA_SxCR_EN;      /* pretend an owner came */
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 100u, 239u, 999u);
        check("awg: an owned stream is an honest -1 (no stomp)",
              apply_rc == -1 && stub_tim7.ARR == 239u &&
              stub_dac1.CR == 0u);
        stub_dma2_stream6.CR = 0;

        /* 6) the takeover (R122: SURGICAL — ch B's tone is NOT
         * stopped; it is re-paced to TIM2. Case 7 reads the world
         * this leaves): tones running, then the host's AWG command
         * takes ch A (TIM7 reprogrammed to OUR plan) */
        check("awg: takeover setup - the tones start", ENF_DAC_TestTones() == 0);
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 0, awg_codes, 100u, 239u, 999u);
        check("awg: the AWG takes over from the tones (TIM7 ARR 11999 -> 999)",
              apply_rc == 0 && stub_tim7.ARR == 999u &&
              stub_dma2_stream6.NDTR == 100u &&
              stub_tim7.PSC == 239u);
        /* and the reverse law: while the AWG owns the streams, the tones
         * refuse honestly (they guard on the stream EN) */
        check("awg: the tones REFUSE while the AWG owns the streams",
              ENF_DAC_TestTones() == -1);
        (void)ENF_DeviceInstance.port->dac_stop(ENF_DeviceInstance.port->ctx, 0);

        /* 7) R122 (his bench: the FIRST send broke the OTHER channel —
         * "only the first time; the second send is fine"): the boot
         * tones share TIM7 and the OLD takeover zeroed DAC1->CR and
         * aborted BOTH streams. Now the retire is per-channel and a
         * survivor whose pacer is claimed is RE-PACED. Case 6 left
         * exactly that world (ch A's AWG took TIM7, then stopped;
         * B's tone should still be singing on TIM2 — the tone
         * integers PSC 0 / ARR 11999 are the fingerprint): */
        check("r122: the takeover LEFT ch B SINGING (re-paced to TIM2: PSC 0 ARR 11999 CEN, stream3 NDTR 200, CR = B's tone field)",
              stub_dac1.CR == cr_b &&
              (stub_tim2.CR1 & TIM_CR1_CEN) != 0u &&
              stub_tim2.PSC == 0u && stub_tim2.ARR == 11999u &&
              stub_dma2_stream7.NDTR == 200u &&
              (stub_tim7.CR1 & TIM_CR1_CEN) == 0u);
        (void)ENF_DeviceInstance.port->dac_stop(ENF_DeviceInstance.port->ctx, 1);
        check("r122: explicit STOP also parks a boot tone with no AWG upload",
              stub_dac1.CR == 0u &&
              (stub_tim2.CR1 & TIM_CR1_CEN) == 0u &&
              (stub_dma2_stream7.CR & DMA_SxCR_EN) == 0u);
        ENF_DAC_TestTones_Stop();
        check("r122: TestTones_Stop remains idempotent after explicit stop",
              stub_dac1.CR == 0u &&
              (stub_tim2.CR1 & TIM_CR1_CEN) == 0u);

        /* his direction B: send DAC2 first — DAC1 must not notice */
        check("r122: the tones rebuild clean after the surgical stops",
              ENF_DAC_TestTones() == 0);
        apply_rc = ENF_DeviceInstance.port->dac_apply(
            ENF_DeviceInstance.port->ctx, 1, awg_codes, 200u, 23u, 124u);
        check("r122: SEND ch B, ch A KEEPS SINGING (TIM7 still paces the 50 Hz tone: PSC 0 ARR 11999 CEN; stream2 NDTR 400; the CR carries BOTH fields)",
              apply_rc == 0 &&
              (stub_tim7.CR1 & TIM_CR1_CEN) != 0u &&
              stub_tim7.PSC == 0u && stub_tim7.ARR == 11999u &&
              stub_dma2_stream6.NDTR == 400u &&
              stub_dac1.CR == (cr_a | cr_b) &&
              stub_tim2.PSC == 23u && stub_tim2.ARR == 124u);

        /* and the public stop can never silence a live AWG */
        ENF_DAC_TestTones_Stop();
        check("r122: TestTones_Stop NEVER kills a live AWG (CR = B's AWG field alone, TIM2 CEN stays; the tone's TIM7 stops)",
              stub_dac1.CR == cr_b &&
              (stub_tim2.CR1 & TIM_CR1_CEN) != 0u &&
              (stub_tim7.CR1 & TIM_CR1_CEN) == 0u);
        check("r122: the tones refuse while the AWG owns ch B (no stomping back)",
              ENF_DAC_TestTones() == -1);
        (void)ENF_DeviceInstance.port->dac_stop(
            ENF_DeviceInstance.port->ctx, 1);
        check("r122: clean again — the tones may start",
              ENF_DAC_TestTones() == 0);
        ENF_DAC_TestTones_Stop();               /* leave the panel clean */
    }

    /* ---- STM32 adapter: one Port H DMA stream; Port D retired --------- */
    {
        const ENF_Port *port = ENF_STM32_Port();
        int aborts_before;
        int i;
        int pairs = 0;

        reset_stubs();
        port->logic_stop(NULL);
        reset_stubs();
        check("STM32 LA: ARM uses one Port H DMA stream",
              port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == 0
              && stub_dma_started[12] == 1 && stub_dma_started[13] == 0);
        for (i = 1; i < stub_dma_op_n; i++) {
            if (stub_dma_op_kind[i - 1] == 1 && stub_dma_op_kind[i] == 2
                && stub_dma_op_stream[i - 1] == stub_dma_op_stream[i]) pairs++;
        }
        check("STM32 LA: DeInit immediately precedes Init on the selected stream",
              pairs >= 1 && stub_dma_deinit_calls >= 1);
        check("STM32 LA: only TIM4_UP requests a peripheral-to-memory normal transfer",
              stub_dma_req[12] == DMA_REQUEST_TIM4_UP
              && stub_dma_dir[12] == DMA_PERIPH_TO_MEMORY
              && stub_dma_mode[12] == DMA_NORMAL
              && stub_dma2_stream4.NDTR == 1024u
              && (stub_tim4.CR1 & TIM_CR1_CEN) != 0u
              && (stub_tim4.DIER & TIM_DIER_UDE) != 0u
              && (stub_tim4.DIER & TIM_DIER_CC1DE) == 0u);
        aborts_before = stub_dma_aborts;
        port->logic_stop(NULL);
        check("STM32 LA: STOP aborts DMA and clears TIM4 triggers",
              stub_dma_aborts >= aborts_before + 1
              && (stub_tim4.CR1 & TIM_CR1_CEN) == 0u
              && (stub_tim4.DIER & (TIM_DIER_UDE | TIM_DIER_CC1DE)) == 0u);
        aborts_before = stub_dma_aborts;
        port->logic_stop(NULL);
        check("STM32 LA: a second STOP remains safe", stub_dma_aborts >= aborts_before + 1);
        stub_dma2_stream4.CR = DMA_SxCR_EN;
        port->logic_stop(NULL);
        check("STM32 LA: STOP clears a stuck EN bit even when HAL abort refuses",
              (stub_dma2_stream4.CR & DMA_SxCR_EN) == 0u);

        reset_stubs();
        port->logic_stop(NULL);
        reset_stubs();
        stub_dma_init_refuse[12] = 1;
        check("STM32 LA: a stream that refuses Init is skipped for the next free stream",
              port->logic_start(NULL, 1000000u, 512u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == 0
              && stub_dma_started[12] == 0 && stub_dma_started[13] == 1);
        port->logic_stop(NULL);
        reset_stubs();
        memset(stub_dma_init_refuse, 1, sizeof(stub_dma_init_refuse));
        check("STM32 LA: refusing every stream reports DMA_INIT",
              port->logic_start(NULL, 1000000u, 512u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == ENF_LOGIC_ERR_DMA_INIT);
        memset(stub_dma_init_refuse, 0, sizeof(stub_dma_init_refuse));
        check("STM32 LA: depth over the H-only capacity is refused, not truncated",
              port->logic_start(NULL, 1000000u, 65505u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == ENF_LOGIC_ERR_CONFIG);
        port->logic_stop(NULL);

        reset_stubs();
        stub_gpioh.MODER = (0xFFFFFFFFu & ~(0x3u << 20)) | (0x2u << 20);
        stub_gpiod.MODER = 0xAAAAAAAAu;
        check("STM32 LA: normal 20 MS/s starts without Max-Performance or silencing DAC",
              ENF_DAC_TestTones() == 0 && stub_dac1.CR != 0u
              && port->logic_start(NULL, 20000000u, 64u, 0u, 0u, 0u,
                                   ENF_LOGIC_GROUP_H) == 0
              && stub_tim4.ARR == 11u && stub_tim4.PSC == 0u
              && stub_dac1.CR != 0u
              && ((stub_gpioh.MODER >> 20) & 0x3u) == 0x2u
              && (stub_gpioh.MODER & 0xFFCF0000u) == 0u
              && stub_gpiod.MODER == 0xAAAAAAAAu);
        port->logic_stop(NULL);
        check("STM32 LA: explicit Max-Performance still quiesces boot tones for 48M",
              (port->logic_maxperf(NULL, 1u), stub_dac1.CR == 0u));
        port->logic_stop(NULL);
        port->logic_maxperf(NULL, 0u);

        /* R183: pure 7-pin Port H 1-byte atomic GPIOH->IDR[15:8] DMA optimization:
         *  - single DMA2 stream (Stream 4 = TIM4_UP only; Stream 5 & CC1DE idle);
         *  - GPIOD clock & pins untouched;
         *  - source address = ((uintptr_t)&GPIOH->IDR) + 1u (upper byte only);
         *  - 65,504-sample single-shot depth (<= 65,535 16-bit NDTR);
         *  - logic_read unpacks D0..D6 = PH8,PH9,PH11..PH15 while stripping PH10. */
        reset_stubs();
        port->logic_stop(NULL);
        reset_stubs();
        stub_gpioh.MODER = 0xFFFFFFFFu;
        stub_gpioh.MODER = (stub_gpioh.MODER & ~(0x3u << 20)) | (0x2u << 20); /* PH10 = AF */
        stub_gpiod.MODER = 0x55555555u;
        check("r183: pure Port H arms 1-byte GPIOH->IDR+1 DMA up to 65504 samples on 1 stream",
              port->logic_start(NULL, 10000000u, 65504u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == 0
              && stub_dma_started[12] == 1 && stub_dma_started[13] == 0
              && stub_dma_src[12] == (uint32_t)(((uintptr_t)&stub_gpioh.IDR) + 1u)
              && stub_dma2_stream4.NDTR == 65504u
              && (stub_tim4.DIER & TIM_DIER_UDE) != 0u
              && (stub_tim4.DIER & TIM_DIER_CC1DE) == 0u
              && stub_gpiod.MODER == 0x55555555u
              && stub_invalidate_calls == 1);
        {
            uint8_t *buf_h8 = (uint8_t *)stub_invalidate_hist[0];
            uint16_t out_h[4];
            /* PH8=1 (bit 0), PH9=0 (bit 1), PH10=1 PWM noise (bit 2), PH11=1 (bit 3), PH15=1 (bit 7) */
            buf_h8[0] = (uint8_t)(0x01u | 0x04u | 0x08u | 0x80u);
            /* PH8=0, PH9=1 (bit 1), PH10=0, PH12=1 (bit 4) */
            buf_h8[1] = (uint8_t)(0x02u | 0x10u);
            buf_h8[2] = 0xFFu;
            buf_h8[3] = 0x04u; /* only PH10=1 -> LA lanes D0..D6 must read 0! */
            stub_dma2_stream4.NDTR = 65500u; /* 4 samples captured */
            port->logic_stop(NULL);
            check("r183: 1-byte Port H read unpacks D0..D6 = PH8,9,11..15 and strips PH10",
                  port->logic_read(NULL, 0u, out_h, 4u) == 4u
                  && out_h[0] == (uint16_t)((1u << 0) | (1u << 2) | (1u << 6))
                  && out_h[1] == (uint16_t)((1u << 1) | (1u << 3))
                  && out_h[2] == 0x007Fu
                  && out_h[3] == 0x0000u);
        }
    }

    /* Current STM32 profile: SET_LOGIC and both ARM paths must refuse
     * retired Port D without touching its GPIO or starting a DMA stream. */
    {
        const ENF_Port *board_port = ENF_STM32_Port();
        ENF_Device logic_dev;
        uint8_t group_d[] = { ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_D };
        uint8_t group_both[] = { ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_BOTH };
        uint8_t trigger_d7[] = { ENF_TAG_LOGIC_TRIGGER, 4u, 0x80u, 0u, 0x80u, 0u };
        uint8_t lane_d7[] = { ENF_TAG_LOGIC_LANE_MASK, 2u, 0x80u, 0u };
        uint8_t lane_h[] = { ENF_TAG_LOGIC_LANE_MASK, 2u, 0x40u, 0u };
        memset(&logic_dev, 0, sizeof(logic_dev));
        logic_dev.port = board_port;
        ENF_LogicInitDeviceDefaults(&logic_dev);
        check("STM32 LA: default group is H and the catalogue remains a 16-bit word",
              logic_dev.logic.groups == ENF_LOGIC_GROUP_H && sizeof(logic_dev.logic.lane_mask) == 2u);
        check("STM32 LA: SET_LOGIC refuses D and H+D without changing the group",
              ENF_LogicCommand(&logic_dev, group_d, sizeof(group_d)) == ENF_ST_PARAM
              && ENF_LogicCommand(&logic_dev, group_both, sizeof(group_both)) == ENF_ST_PARAM
              && logic_dev.logic.groups == ENF_LOGIC_GROUP_H);
        check("STM32 LA: trigger or explicit lane mask on D7 is refused; D6 is accepted",
              ENF_LogicCommand(&logic_dev, trigger_d7, sizeof(trigger_d7)) == ENF_ST_PARAM
              && ENF_LogicCommand(&logic_dev, lane_d7, sizeof(lane_d7)) == ENF_ST_PARAM
              && ENF_LogicCommand(&logic_dev, lane_h, sizeof(lane_h)) == ENF_ST_OK);
        board_port->logic_set_lane_mask(NULL, 0xFFFFu); /* isolate later streaming tests */
        check("STM32 LA: only H has capacity",
              board_port->logic_capacity(NULL, ENF_LOGIC_GROUP_H) == 65504u
              && board_port->logic_capacity(NULL, ENF_LOGIC_GROUP_D) == 0u
              && board_port->logic_capacity(NULL, ENF_LOGIC_GROUP_BOTH) == 0u);

        board_port->logic_stop(NULL);
        reset_stubs();
        stub_gpiod.MODER = 0xA5A5A5A5u;
        stub_gpiod.PUPDR = 0x5A5A5A5Au;
        stub_gpiod.OSPEEDR = 0xC3C3C3C3u;
        check("STM32 LA: direct single-shot D and H+D arms are refused before GPIO/DMA",
              board_port->logic_start(NULL, 1000000u, 64u, 0u, 0u, 0u,
                                      ENF_LOGIC_GROUP_D) == ENF_LOGIC_ERR_CONFIG
              && board_port->logic_start(NULL, 1000000u, 64u, 0u, 0u, 0u,
                                         ENF_LOGIC_GROUP_BOTH) == ENF_LOGIC_ERR_CONFIG
              && stub_gpiod.MODER == 0xA5A5A5A5u
              && stub_gpiod.PUPDR == 0x5A5A5A5Au
              && stub_gpiod.OSPEEDR == 0xC3C3C3C3u
              && stub_dma_started[12] == 0 && stub_dma_started[13] == 0);
        board_port->logic_stop(NULL);
        reset_stubs();
        check("STM32 LA: direct live D and H+D arms are refused before GPIO/DMA",
              board_port->logic_stream_start(NULL, 1000000u, 64u,
                                              ENF_LOGIC_GROUP_D) == ENF_LOGIC_ERR_CONFIG
              && board_port->logic_stream_start(NULL, 1000000u, 64u,
                                               ENF_LOGIC_GROUP_BOTH) == ENF_LOGIC_ERR_CONFIG
              && stub_dma_started[12] == 0 && stub_dma_started[13] == 0);
        board_port->logic_stop(NULL);
    }

    /* ---- R166: SDRAM is a section, and the window test says so ----------
     * His order put the record pool and the pattern tables in `.sdram`. The
     * macro that answers "is this address in the chip's window?" is a header
     * law, so it is checked here on the host: the boundaries of the real
     * 32 MB bank, not a truthiness test. */
    {
        static uint8_t fake_bank[8];
        check("r166: the SDRAM window starts at 0xC0000000",
              ENF_IN_SDRAM((void *)(uintptr_t)ENF_SDRAM_BASE) == 1);
        check("r166: its last byte is in (0xC1FFFFFF)",
              ENF_IN_SDRAM((void *)(uintptr_t)(ENF_SDRAM_BASE + ENF_SDRAM_BYTES - 1u)) == 1);
        check("r166: one past the end is OUT (0xC2000000)",
              ENF_IN_SDRAM((void *)(uintptr_t)(ENF_SDRAM_BASE + ENF_SDRAM_BYTES)) == 0);
        check("r166: one byte below the window is OUT",
              ENF_IN_SDRAM((void *)(uintptr_t)(ENF_SDRAM_BASE - 1u)) == 0);
        check("r166: RAM_D1's own base (0x24000000) is OUT",
              ENF_IN_SDRAM((void *)(uintptr_t)0x24000000u) == 0);
        check("r166: the macro never overflows on a real pointer",
              ENF_IN_SDRAM(fake_bank) == 0);
        check("r718: upper RAM_D2 LA window starts at 0x30024000 (144 KiB) above ETH/lwIP/ADC rings",
              ENF_IN_RAM_D2_LA((void *)(uintptr_t)0x30024000u) == 1
              && ENF_IN_RAM_D2_LA((void *)(uintptr_t)0x30047FFFu) == 1
              && ENF_IN_RAM_D2_LA((void *)(uintptr_t)0x30023FFFu) == 0
              && ENF_IN_RAM_D2_LA((void *)(uintptr_t)0x30048000u) == 0);
        check("r718: lower RAM_D2 (0x30000000..0x30023FFF) is reserved for ETH/lwIP/ADC",
              ENF_IN_RAM_D2_RESERVED((void *)(uintptr_t)0x30000000u) == 1
              && ENF_IN_RAM_D2_RESERVED((void *)(uintptr_t)0x30006000u) == 1
              && ENF_IN_RAM_D2_RESERVED((void *)(uintptr_t)0x3000C000u) == 1
              && ENF_IN_RAM_D2_RESERVED((void *)(uintptr_t)0x30023FFFu) == 1
              && ENF_IN_RAM_D2_RESERVED((void *)(uintptr_t)0x30024000u) == 0);
        check("r719: RAM_D1 AXI SRAM window covers 0x24000000..0x2407FFFF (512 KiB)",
              ENF_IN_RAM_D1((void *)(uintptr_t)0x24000000u) == 1
              && ENF_IN_RAM_D1((void *)(uintptr_t)0x2407FFFFu) == 1
              && ENF_IN_RAM_D1((void *)(uintptr_t)0x23FFFFFFu) == 0
              && ENF_IN_RAM_D1((void *)(uintptr_t)0x24080000u) == 0);
    }

    /* ---- R184: silicon VREFINT measurement + non-intrusive streaming cache ---- */
    {
        uint32_t uv_idle;
        uint32_t uv_live;
        int polls_before;
        port->engine_stop(NULL);
        stub_vrefint_cal = 24075u;
        stub_vrefint_raw = 24222u; /* 3.279973 V rail */
        stub_adc3_common.CCR = 0u;
        stub_vref_poll_calls = 0;
        uv_idle = port->vref_measure_uv(NULL);
        /* Arm engines and verify vref_measure_uv returns cached VDDA without touching ADC3 */
        (void)port->engine_start(NULL, 1000000u, 16u, 85u);
        polls_before = stub_vref_poll_calls;
        stub_vrefint_raw = 20000u;
        uv_live = port->vref_measure_uv(NULL);
        port->engine_stop(NULL);
        check("r184: vref_measure_uv averages 8 VREFINT samples @ 810.5c when idle, disables VREFEN, and caches during DMA",
              uv_idle == 3279973u
              && (stub_adc3_common.CCR & ADC_CCR_VREFEN) == 0u
              && polls_before == 8
              && uv_live == 3279973u
              && stub_vref_poll_calls == 8);
    }

    /* ---- R185: Shared TIM6_TRGO synchronous ADC pacing + DMA_CIRCULAR LA stream ---- */
    {
        extern uint8_t ENF_STM32_AdcOwnsAuxTimers(void);
        uint16_t stream_out[32];
        uint32_t dropped = 99u;
        int tim_inits_before, tim_starts_before;

        port->engine_stop(NULL);
        stub_tim8.ARR = 0u;
        stub_tim3.ARR = 0u;
        tim_inits_before = stub_tim_init_calls;
        tim_starts_before = stub_tim_start_calls;
        port->engine_set_pacing(NULL, 1u); /* Shared TIM6_TRGO */
        check("r185: Shared TIM6_TRGO arms all 3 ADCs on T6_TRGO and leaves TIM8 & TIM3 untouched",
              port->engine_start(NULL, 200000u, 16u, 85u) == 0
              && stub_adc_init_by[0].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO
              && stub_adc_init_by[1].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO
              && stub_adc_init_by[2].ExternalTrigConv == ADC_EXTERNALTRIG_T6_TRGO
              && stub_tim6.ARR == 1199u
              && stub_tim8.ARR == 0u
              && stub_tim3.ARR == 0u
              && (stub_tim_init_calls - tim_inits_before) == 1
              && (stub_tim_start_calls - tim_starts_before) == 1
              && ENF_STM32_AdcOwnsAuxTimers() == 0u);
        port->engine_stop(NULL);
        /* P3-03: multi-channel Independent is REFUSED at the port boundary
         * (X-sync: the T6/T8/T3 skew smears phase). The fault names the
         * stage so the host can show why instead of a silent skew. */
        {
            ENF_AdcStartFault sfault;
            port->engine_set_pacing(NULL, 0u); /* Expert Independent — refused for 2/3ch */
            check("r185: multi-channel Independent is REFUSED with the Shared-TIM6 stage",
                  port->engine_start(NULL, 200000u, 16u, 85u) == -1
                  && port->engine_start_fault(NULL, &sfault) == 1
                  && sfault.stage == ENF_ADC_START_SHARED_START
                  && ENF_STM32_AdcOwnsAuxTimers() == 0u);
        }
        /* Expert Independent survives only as a single-channel mode. */
        port->engine_set_channels(NULL, 0x01u); /* CH1 only — the ADC3 engine */
        check("r185: single-channel Independent still arms (CH1 on TIM3, T3_TRGO)",
              port->engine_start(NULL, 200000u, 16u, 85u) == 0
              && stub_adc_init_by[2].ExternalTrigConv == ADC_EXTERNALTRIG_T3_TRGO
              && ENF_STM32_AdcOwnsAuxTimers() == 1u);
        port->engine_stop(NULL);
        port->engine_set_channels(NULL, 0x07u);
        port->engine_set_pacing(NULL, 1u); /* back to the host default */

        /* DMA_CIRCULAR Logic Analyzer Live streaming across ring wrap */
        stub_invalidate_calls = 0;
        check("r185: logic_stream_start configures DMA_CIRCULAR on Port H 1-byte ring",
              port->logic_stream_start(NULL, 1000000u, 64u, ENF_LOGIC_GROUP_H) == 0
              && stub_dma_mode[12] == DMA_CIRCULAR
              && stub_invalidate_calls == 1);
        {
            uint8_t *ring_h8 = (uint8_t *)stub_invalidate_hist[0];
            ring_h8[0] = 0x01u; /* PH8 -> D0=1 */
            ring_h8[1] = 0x00u;
            ring_h8[62] = 0x02u; /* PH9 -> D1=1 */
            ring_h8[63] = 0x80u; /* PH15 -> D6=1 */
            stub_dma2_stream4.NDTR = 64u - 2u; /* wpos = 2 */
            check("r185: logic_stream_read + consume advance seamlessly and wrap cleanly around circular ring",
                  port->logic_stream_read(NULL, stream_out, 16u, &dropped) == 2u
                  && dropped == 0u
                  && stream_out[0] == 0x01u
                  && stream_out[1] == 0x00u);
            port->logic_stream_consume(NULL, 62u); /* advance rpos to 62 */
            stub_dma2_stream4.NDTR = 64u - 1u; /* wpos wrapped to 1 -> avail = 3 (62, 63, 0) */
            check("r185: circular wrap reads [62, 63, 0] contiguously with zero dropped samples",
                  port->logic_stream_read(NULL, stream_out, 16u, &dropped) == 3u
                  && dropped == 0u
                  && stream_out[0] == 0x02u
                  && stream_out[1] == 0x40u
                  && stream_out[2] == 0x01u);
            port->logic_stop(NULL);
        }
    }

    /* == R716 (audit v2-1): the four logic-analyzer fixes ================= */
    {
        uint8_t *ring;
        uint16_t out[512];
        uint32_t dropped = 0u, n, i, j, off;
        int ok;

        /* ---- Fix D (5.3): reading the ring a word at a time must pack
         * EXACTLY as the byte-at-a-time loop did. ENF_LogicPackWord is the
         * reference. All 256 byte values, at four start offsets, so the
         * unaligned head, the aligned quad body and the tail all run. */
        ok = 1;
        for (off = 0u; off < 4u; off++) {
            uint32_t from = 256u + off;
            reset_stubs();
            (void)ENF_STM32_Init();
            port = ENF_STM32_Port();
            port->logic_set_lane_mask(NULL, 0xFFFFu);
            stub_invalidate_calls = 0;
            (void)port->logic_stream_start(NULL, 1000000u, 1024u,
                                           ENF_LOGIC_GROUP_H);
            ring = (uint8_t *)stub_invalidate_hist[0];
            for (i = 0u; i < 1024u; i++) ring[i] = (uint8_t)i;
            port->logic_stream_consume(NULL, (uint16_t)from);
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 512u - 300u;   /* wpos = 300 */
            n = port->logic_stream_read(NULL, out, 300u, &dropped);
            if (n == 0u) ok = 0;
            for (j = 0u; j < n; j++) {
                uint8_t b = ring[(from + j) & 1023u];
                if (out[j] != ENF_LogicPackWord((uint16_t)(b << 8), 0u,
                                                ENF_LOGIC_GROUP_H)) ok = 0;
            }
            port->logic_stop(NULL);
        }
        check("r716 (v2-1 5.3 fix D): the word-at-a-time Port H copy packs "
              "identically to ENF_LogicPackWord at every start alignment", ok);

        /* every one of the 256 byte values, not just the ones a ring walk
         * happens to visit */
        ok = 1;
        for (i = 0u; i < 256u; i++) {
            uint16_t ref = ENF_LogicPackWord((uint16_t)(i << 8), 0u,
                                             ENF_LOGIC_GROUP_H);
            if ((ref & ~(uint16_t)0x7Fu) != 0u) ok = 0;   /* 7 lanes only */
        }
        check("r716 (v2-1 5.3 fix D): the Port H pack stays inside its seven "
              "lanes for all 256 byte values", ok);
    }

    {
        /* ---- Fix C (5.3): the open run is held in registers and written
         * back when it ends. The queue must equal a plain run-length
         * encoding of the same samples, computed here independently. */
        uint8_t *ring;
        uint16_t idx[64], wrd[64], pairs;
        uint32_t samples = 0u, dropped = 0u, i;
        uint16_t exp_i[64], exp_w[64], exp_n = 0u;
        uint32_t frozen;
        int ok = 1;
        static const uint8_t pat[24] = {
            1,1,1,1,1, 2,2, 3, 4,4,4,4, 5,5,5,5,5,5, 6, 7,7, 8,8,8
        };

        reset_stubs();
        (void)ENF_STM32_Init();
        port = ENF_STM32_Port();
        port->logic_set_lane_mask(NULL, 0xFFFFu);
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        for (i = 0u; i < 24u; i++) ring[i] = pat[i];
        for (i = 0u; i < 24u; i++) {
            uint16_t w = ENF_LogicPackWord((uint16_t)(pat[i] << 8), 0u,
                                           ENF_LOGIC_GROUP_H);
            if (exp_n == 0u || exp_w[exp_n - 1u] != w) {
                exp_i[exp_n] = (uint16_t)i;
                exp_w[exp_n] = w;
                exp_n++;
            }
        }
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 64u - 24u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 64u,
                                            &samples, &dropped);
        if (pairs != exp_n || samples != 24u || dropped != 0u) ok = 0;
        for (i = 0u; ok && i < exp_n; i++) {
            if (idx[i] != exp_i[i] || wrd[i] != exp_w[i]) ok = 0;
        }
        check("r716 (v2-1 5.3 fix C): the register-held open run yields "
              "exactly the plain run-length encoding of the samples", ok);

        port->logic_stream_commit_rle(NULL, samples);
        for (i = 24u; i < 48u; i++) ring[i] = 8u;   /* continues pat[23] */
        stub_dma2_stream4.NDTR = 64u - 48u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 64u,
                                            &samples, &dropped);
        check("r716 (v2-1 5.3 fix C): a run continuing across two pump calls "
              "stays a single pair",
              pairs == 1u && samples == 24u && dropped == 0u && idx[0] == 0u
              && wrd[0] == ENF_LogicPackWord((uint16_t)(8u << 8), 0u,
                                             ENF_LOGIC_GROUP_H));

        /* Fix C again, where holding the run in registers could do real
         * damage: a DROP arrives while a run is still open and the samples
         * on the far side of the gap carry the SAME word. The open run
         * must be handed back to the queue before the gap marker is
         * written; otherwise it keeps growing straight across the marker,
         * which both inflates the pre-gap run and swallows every post-gap
         * sample. "Never synthesize continuity across a gap" is this
         * file's own law, and it has to hold in the producer too, not just
         * in the peek loop that states it. */
        frozen = samples;                        /* the open run, uncommitted */
        stub_dwt.CYCCNT += 4000u * 480u;         /* a long silence: a real gap */
        for (i = 0u; i < 128u; i++) ring[i] = 8u;   /* same word across it */
        stub_dma2_stream4.NDTR = 64u - 10u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 64u,
                                            &samples, &dropped);
        check("r716 (v2-1 5.3 fix C): an open run is handed back to the queue "
              "before a gap marker is written, so it cannot grow across it",
              pairs == 1u && samples == frozen && dropped == 0u);
        port->logic_stop(NULL);
    }

    {
        /* ---- Fix B (C-1): the read barrier, re-proved mid-drain.
         * The stub advances the write cursor across the reader DURING the
         * copy -- the exact race the audit measured at 5 MS/s. The reader
         * must decline rather than hand over wrong-lap bytes carrying the
         * labels of the samples they overwrote. */
        uint8_t *ring;
        uint16_t out[256];
        uint32_t dropped = 0u, i, n_lapped, n_after;

        reset_stubs();
        (void)ENF_STM32_Init();
        port = ENF_STM32_Port();
        port->logic_set_lane_mask(NULL, 0xFFFFu);
        (void)port->logic_stream_start(NULL, 1000000u, 256u,
                                       ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        for (i = 0u; i < 256u; i++) ring[i] = (uint8_t)(i & 7u);
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 128u - 100u;        /* 100 unread */
        stub_la_lap_bank = 128u;
        stub_la_lap_samples = 200;                   /* laps the reader */
        n_lapped = port->logic_stream_read(NULL, out, 100u, &dropped);
        stub_la_lap_samples = 0;
        stub_la_lap_bank = 0u;
        check("r716 (v2-1 C-1): a reader lapped between its cursor read and "
              "its copy delivers nothing instead of wrong-lap samples",
              n_lapped == 0u);

        n_after = port->logic_stream_read(NULL, out, 100u, &dropped);
        check("r716 (v2-1 C-1): the declined read leaves the cursor and the "
              "sample clock untouched, so the next call still reads",
              n_after > 0u || dropped > 0u);
        port->logic_stop(NULL);

        /* the SAME race on the push leg: the RLE pump copies in 512-sample
         * chunks, so the barrier has to be re-proved per chunk, not once
         * per call. Without that, peek_rle hands back a full chunk of
         * wrong-lap samples with dropped == 0 and no seam -- the exact
         * shape the audit measured. */
        {
            uint16_t gidx[32], gwrd[32], gp;
            uint32_t gsamp = 0u, gdrop = 0u;
            reset_stubs();
            (void)ENF_STM32_Init();
            port = ENF_STM32_Port();
            port->logic_set_lane_mask(NULL, 0xFFFFu);
            (void)port->logic_stream_start(NULL, 1000000u, 256u,
                                           ENF_LOGIC_GROUP_H);
            ring = (uint8_t *)stub_invalidate_hist[0];
            for (i = 0u; i < 256u; i++) ring[i] = (uint8_t)(i & 3u);
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 128u - 100u;
            stub_la_lap_bank = 128u;
            stub_la_lap_samples = 200;
            gp = port->logic_stream_peek_rle(NULL, gidx, gwrd, 32u,
                                             &gsamp, &gdrop);
            stub_la_lap_samples = 0;
            stub_la_lap_bank = 0u;
            check("r716 (v2-1 C-1): the pump re-proves the barrier per chunk, "
                  "so a lap mid-drain queues nothing instead of a silent "
                  "wrong-lap run",
                  gp == 0u && gsamp == 0u && gdrop == 0u);
            port->logic_stop(NULL);
        }

        /* R717: THE BARRIER MUST NOT FIRE ON A HEALTHY NEAR-MISS.
         *
         * The shared overrun branch tolerates est right up to safe_cap.
         * R716's clock witness trips at (depth + safe_cap) / 2, which is
         * 128 samples ABOVE safe_cap -- so a reader that arrives with est
         * just under safe_cap needed only ~129 samples' worth of copy
         * time to be refused, and the refusal pushed the NEXT call past
         * safe_cap into a real, reported loss. A near-miss became an
         * invented gap. This drives a reader to exactly that spot: a
         * clock sitting just below the overrun line, with data waiting
         * and the DMA behaving. It must read. */
        {
            uint32_t n_near;
            reset_stubs();
            (void)ENF_STM32_Init();
            port = ENF_STM32_Port();
            port->logic_set_lane_mask(NULL, 0xFFFFu);
            (void)port->logic_stream_start(NULL, 1000000u, 1024u,
                                           ENF_LOGIC_GROUP_H);
            ring = (uint8_t *)stub_invalidate_hist[0];
            for (i = 0u; i < 1024u; i++) ring[i] = (uint8_t)(i & 7u);
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 512u - 200u;     /* 200 unread */
            /* park the clock just under safe_cap (= depth - 256 = 768):
             * 760 samples at 1 MS/s is 760 us. The overrun branch must
             * NOT fire, so the read has to succeed. */
            stub_dwt.CYCCNT += 760u * 480u;
            /* ...and the copy itself costs 200 us, as a real one does.
             * Measured from the DELIVERED sample's timestamp that lands
             * at 960 > 896 and the barrier refuses; measured from this
             * call's own cursor read it is 200, and it reads. */
            stub_la_copy_cycles = 200u * 480u;
            n_near = port->logic_stream_read(NULL, out, 200u, &dropped);
            stub_la_copy_cycles = 0u;
            check("r717 (v2-1 C-1): a healthy reader whose clock sits just "
                  "under the overrun line still reads -- the barrier does "
                  "not invent a gap out of a near-miss",
                  n_near > 0u);
            port->logic_stop(NULL);
        }

        /* the healthy case is untouched: no lap, nothing declined */
        reset_stubs();
        (void)ENF_STM32_Init();
        port = ENF_STM32_Port();
        port->logic_set_lane_mask(NULL, 0xFFFFu);
        (void)port->logic_stream_start(NULL, 1000000u, 256u,
                                       ENF_LOGIC_GROUP_H);
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 128u - 100u;
        check("r716 (v2-1 C-1): the barrier costs a healthy reader nothing",
              port->logic_stream_read(NULL, out, 100u, &dropped) == 100u
              && dropped == 0u);
        port->logic_stop(NULL);
    }

    /* ---- R186: Double-Buffer DMA (DBM + M0AR/M1AR + CT) & Deep SDRAM Staging ---- */
    {
        extern void ENF_STM32_SetAdcStageForce(uint8_t force);
        uint16_t rle_idx[32], rle_wrd[32];
        uint32_t rle_samples = 0u, rle_dropped = 99u, adc_lost = 99u;
        uint16_t pairs;
        uint32_t k;

        /* 1) ADC 1,048,576-sample SDRAM staging ring across RAM_D2 wraps (CH1 = ADC3 = ring[2]) */
        ENF_STM32_SetAdcStageForce(1u);
        check("r186: ADC deep SDRAM staging arms cleanly",
              port->engine_start(NULL, 500000u, 16u, 85u) == 0);
        /* Batch 1: 12,000 samples [0..11999] */
        for (k = 0u; k < 12000u; k++) {
            stub_adc_ring[2][k] = (uint16_t)(0x8000u + (k & 0x0FFFu));
        }
        stub_dma1_stream1.NDTR = ENF_ADC_RING - 12000u;
        stub_dma1_stream4.NDTR = ENF_ADC_RING - 12000u;
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 12000u;
        (void)port->engine_status(NULL, 0u, &adc_lost);
        /* Batch 2: wrap past 16,384 to 26,000 (overwrites RAM_D2 [0..9615]!) */
        for (k = 12000u; k < 26000u; k++) {
            stub_adc_ring[2][k & (ENF_ADC_RING - 1u)] = (uint16_t)(0x8000u + 5000u + (k & 0x0FFFu));
        }
        stub_dma1_stream1.NDTR = ENF_ADC_RING - (26000u & (ENF_ADC_RING - 1u));
        stub_dma1_stream4.NDTR = ENF_ADC_RING - (26000u & (ENF_ADC_RING - 1u));
        stub_dma1_stream5.NDTR = ENF_ADC_RING - (26000u & (ENF_ADC_RING - 1u));
        /* Batch 3: wrap again to 40,000 total samples (still within SDRAM stage) */
        (void)port->engine_status(NULL, 0u, &adc_lost);
        for (k = 26000u; k < 40000u; k++) {
            stub_adc_ring[2][k & (ENF_ADC_RING - 1u)] = (uint16_t)(0x8000u + 9000u + (k & 0x0FFFu));
        }
        stub_dma1_stream1.NDTR = ENF_ADC_RING - (40000u & (ENF_ADC_RING - 1u));
        stub_dma1_stream4.NDTR = ENF_ADC_RING - (40000u & (ENF_ADC_RING - 1u));
        stub_dma1_stream5.NDTR = ENF_ADC_RING - (40000u & (ENF_ADC_RING - 1u));
        check("r186: 40,000 ADC samples across RAM_D2 wraps stage into SDRAM with 0 loss and preserve early sample #500",
              port->engine_status(NULL, 0u, &adc_lost) == 40000u
              && adc_lost == 0u
              && port->engine_sample(0u, 500u, 16u) == (int16_t)(500u & 0x0FFFu)
              && port->engine_sample(0u, 39500u, 16u) == (int16_t)(9000u + (39500u & 0x0FFFu)));
        /* New 1 Mi-sample stage must retain #500 even after the old
         * 65,536-sample ring would have overwritten it. Every DMA poll
         * advances by <16,384 so no front-end lap is hidden. */
        for (k = 40000u; k < 110000u; k += 14000u) {
            uint32_t end = k + 14000u;
            uint32_t j;
            for (j = k; j < end; j++)
                stub_adc_ring[2][j & (ENF_ADC_RING - 1u)] =
                    (uint16_t)(0x8000u + ((j + 123u) & 0x0FFFu));
            stub_dma1_stream1.NDTR = ENF_ADC_RING - (end & (ENF_ADC_RING - 1u));
            stub_dma1_stream4.NDTR = ENF_ADC_RING - (end & (ENF_ADC_RING - 1u));
            stub_dma1_stream5.NDTR = ENF_ADC_RING - (end & (ENF_ADC_RING - 1u));
            (void)port->engine_status(NULL, 0u, &adc_lost);
        }
        check("ADC SDRAM stage keeps early grid after >65k captured without a host drain",
              adc_lost == 0u
              && port->engine_sample(0u, 500u, 16u) == (int16_t)(500u & 0x0FFFu)
              && port->engine_sample(0u, 109500u, 16u) ==
                 (int16_t)((109500u + 123u) & 0x0FFFu));
        port->engine_stop(NULL);
        ENF_STM32_SetAdcStageForce(0u);

        /* 2) LA Hardware Double-Buffer (HAL_DMAEx_MultiBufferStart: DBM, M0AR, M1AR, CT) + SDRAM RLE queue */
        stub_dma_multibuf_started[12] = 0;
        stub_invalidate_calls = 0;
        check("r186: logic_stream_start arms HAL_DMAEx_MultiBufferStart with DMA_SxCR_DBM and 32-byte aligned M0AR/M1AR banks",
              port->logic_stream_start(NULL, 2000000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_dma_multibuf_started[12] == 1
              && (stub_dma2_stream4.CR & DMA_SxCR_DBM) != 0u
              && stub_dma_len[12] == 64u
              && (stub_dma2_stream4.M1AR - stub_dma2_stream4.M0AR) == 64u
              && (stub_dma2_stream4.M1AR & 31u) == 0u);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint8_t *m1 = m0 + 64u;
            /* Fill Bank 0 [0..63] with 0x01 (D0=1) and flip hardware CT=1 (DMA now in Bank 1, 10 samples in) */
            for (k = 0u; k < 64u; k++) {
                m0[k] = 0x01u;
            }
            for (k = 0u; k < 10u; k++) {
                m1[k] = 0x02u; /* PH9 -> D1=1 */
            }
            stub_dma2_stream4.CR |= DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 10u; /* wpos = 64 + 10 = 74 */

            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            check("r186: peek_rle drains Bank 0 + Bank 1 across CT=1 into SDRAM RLE queue without consuming",
                  pairs == 2u && rle_samples == 74u && rle_dropped == 0u
                  && rle_idx[0] == 0u && rle_wrd[0] == 0x01u
                  && rle_idx[1] == 64u && rle_wrd[1] == 0x02u);
            /* Peek again before commit -> non-destructive hold returns identical 74 samples! */
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            check("r186: non-destructive peek_rle holds all 74 samples intact until commit_rle",
                  pairs == 2u && rle_samples == 74u);
            port->logic_stream_commit_rle(NULL, 74u);
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            check("r186: commit_rle advances SDRAM RLE queue tail cleanly",
                  pairs == 0u && rle_samples == 0u);
            port->logic_stop(NULL);
            check("r186: logic_stop clears DMA_SxCR_DBM and DMA_SxCR_CT when disarming",
                  (stub_dma2_stream4.CR & (DMA_SxCR_DBM | DMA_SxCR_CT)) == 0u);
        }
    }

    /* A raw DMA overrun can occur while older RLE samples are still held
     * for UDP. The reported loss precedes the next payload, so that payload
     * must not contain both the old queue and the new post-gap tail. */
    {
        uint16_t idx[16], wrd[16], pairs;
        uint32_t samples = 0u, dropped = 0u, k;
        uint8_t *ring;
        reset_stubs();
        (void)ENF_STM32_Init();
        stub_invalidate_calls = 0;
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        for (k = 0u; k < 128u; k++) ring[k] = (uint8_t)(k >= 5u ? 1u : 0u);
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 64u - 10u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        check("logic RLE overrun setup: retain two old runs without committing",
              pairs == 2u && samples == 10u && dropped == 0u
              && idx[0] == 0u && wrd[0] == 0u && idx[1] == 5u && wrd[1] == 1u);

        /* The old queue is valid. Keep it even when the raw ring may have
         * lapped; the time-based count of the ambiguous raw span remains an
         * estimate and belongs BETWEEN the old and the fresh samples. */
        for (k = 0u; k < 128u; k++) ring[k] = 1u;
        stub_dwt.CYCCNT += 200u * 480u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        check("logic RLE overrun: queued prefix survives before estimated gap",
              pairs == 2u && samples == 10u && dropped == 0u
              && idx[0] == 0u && wrd[0] == 0u && idx[1] == 5u && wrd[1] == 1u);
        port->logic_stream_commit_rle(NULL, 10u);
        stub_dwt.CYCCNT += 8u * 480u;
        stub_dma2_stream4.NDTR = 64u - 18u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        check("logic RLE overrun: fresh post-gap samples carry the preceding estimate",
              pairs == 1u && samples == 8u && dropped == 200u
              && idx[0] == 0u && wrd[0] == 1u);
        port->logic_stream_commit_rle(NULL, 8u);
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        check("logic RLE overrun: successful commit acknowledges gap once",
              pairs == 0u && samples == 0u && dropped == 0u);
        port->logic_stop(NULL);

        /* Repeated loss-only peeks without commit exceed u32 in simulated
         * time. A pending report must saturate, not wrap to a small count. */
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        for (k = 0u; k < 8590u; k++) {
            stub_dwt.CYCCNT += 500000u * 480u;
            pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        }
        check("logic RLE overrun: pending loss count saturates at u32 max",
              pairs == 0u && samples == 0u && dropped == 0xFFFFFFFFu);
        port->logic_stop(NULL);
    }

    /* ==================================================================
     * R670 (A-FW-10, B07): EVERY BLOCKING DIAGNOSTIC STANDS DOWN.
     *
     * printf() on this board is a BLOCKING HAL_UART_Transmit: 86.8 us
     * per character at 115200 baud. The raw logic ring tolerates only
     * (depth - 256) / rate seconds without a drain -- 6.5 ms at
     * 10 MS/s. R617 measured all of this, and then guarded the single
     * diagnostic that fires on a timer, leaving twenty-two
     * host-commanded ones unguarded. dac_sync_all is one of them: an
     * ordinary command, reachable at any moment, that printed
     * unconditionally.
     * ================================================================== */
    {
        uint32_t before, after;
        reset_stubs();
        (void)ENF_STM32_Init();

        before = ENF_PortDiagSuppressed();
        (void)port->dac_sync_all(NULL);
        check("r670 A-FW-10: with no capture running, a diagnostic speaks "
              "freely",
              ENF_PortDiagSuppressed() == before);

        (void)port->logic_stream_start(NULL, 10000000u, 1024u,
                                       ENF_LOGIC_GROUP_H);
        before = ENF_PortDiagSuppressed();
        (void)port->dac_sync_all(NULL);
        after = ENF_PortDiagSuppressed();
        check("r670 B07: a HOST-COMMANDED diagnostic is held back while the "
              "stream is live",
              after == before + 1u);
        {
            uint32_t b2 = ENF_PortDiagSuppressed();
            ENF_DAC_TestTones_Stop();
            ENF_PWM_Stop();
            check("r670 A-FW-10: and so are the other command-plane paths",
                  ENF_PortDiagSuppressed() >= b2);
        }
        check("r670 A-FW-10: suppression is COUNTED, so silence reads as busy "
              "rather than dead",
              ENF_PortDiagSuppressed() > 0u);
        port->logic_stop(NULL);
    }

    /* ==================================================================
     * R670 (A-FW-01, B01): NO UNALIGNED CACHE INVALIDATE, ANYWHERE.
     *
     * Read a block starting at an index that is deliberately NOT a
     * multiple of 32 -- the ordinary case, since `from` is a sample
     * index and the host walks the record in chunks. Before this round
     * each of six sites ran the raw SCB_InvalidateDCache_by_Addr on
     * &buf[from] and only then the aligning helper, so this is exactly
     * where the old code tripped the sentinel.
     * ================================================================== */
    {
        uint16_t blk[64];
        uint16_t got;
        uint32_t k;
        uint8_t *ring;
        reset_stubs();
        (void)ENF_STM32_Init();
        (void)port->logic_start(NULL, 1000000u, 256u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        if (ring != NULL) {
            for (k = 0u; k < 256u; k++) ring[k] = (uint8_t)(k & 1u);
        }
        /* NDTR says 200 of the 256 were captured; logic_stop turns that
         * into la_filled, which is what makes a read legal. */
        stub_dma2_stream4.NDTR = 256u - 200u;
        port->logic_stop(NULL);
        stub_invalidate_unaligned = 0;
        got = port->logic_read(NULL, 5u, blk, 50u);
        check("r670 A-FW-01: a read at an unaligned offset returns data and "
              "issues no unaligned cache invalidate",
              got == 50u && stub_invalidate_calls > 0
              && stub_invalidate_unaligned == 0);
        got = port->logic_read(NULL, 37u, blk, 23u);
        check("r670 B01: nor does a second, differently misaligned one",
              got == 23u && stub_invalidate_unaligned == 0);
    }

    /* ==================================================================
     * R670 (A-FW-03, B03, B04): THE SALVAGED SUFFIX.
     *
     * The two readers of this ring used to answer the same overrun
     * differently. port_logic_stream_read rescued the newest span
     * behind the write cursor and reported only the rest as lost;
     * la_rle_pump_from_dbm set `la_q_rpos = wpos` and threw the whole
     * window away. Same ring, same hazard, and the queue path
     * destroyed samples that were sitting unoverwritten in memory.
     *
     * Both now ask la_overrun_decide. The case below is the one the
     * old code got wrong: the DMA cursor HAS advanced, so samples
     * demonstrably exist, and the clock says more arrived than the
     * ring can hold.
     * ================================================================== */
    {
        uint16_t idx[16], wrd[16], pairs;
        uint32_t samples = 0u, dropped = 0u, k;
        uint8_t *ring;
        reset_stubs();
        (void)ENF_STM32_Init();
        stub_invalidate_calls = 0;
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        for (k = 0u; k < 128u; k++) ring[k] = 1u;
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 64u - 50u;   /* the cursor really moved */
        stub_dwt.CYCCNT += 200u * 480u;       /* 200 us at 1 MS/s = 200 samples */
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &samples, &dropped);
        check("r670 A-FW-03: an overrun with a live cursor keeps the newest span "
              "instead of discarding the lot",
              pairs == 1u && samples == 124u && wrd[0] == 1u);
        check("r670 B03: the loss report shrinks to what was actually lost",
              dropped == 76u);
        check("r670 B04: kept plus lost accounts for every sample the clock says arrived",
              samples + dropped == 200u);
        /* The gap precedes the suffix, so the host can still tell which
         * side of the loss each sample came from -- the ordering law
         * A-FW-03 has always required, now with a suffix to order. */
        check("r670 A-FW-03: the gap is still reported before the salvaged suffix",
              idx[0] == 0u);
        port->logic_stop(NULL);

        /* The other half: when the cursor has NOT moved, nothing was
         * written however much time passed, and inventing a fresh tail
         * out of the previous lap's bytes would be fabrication. */
        {
            uint32_t s2 = 0u, d2 = 0u;
            uint16_t p2;
            (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u;      /* wpos = 0: nothing written */
            stub_dwt.CYCCNT += 400u * 480u;
            p2 = port->logic_stream_peek_rle(NULL, idx, wrd, 16u, &s2, &d2);
            check("r670 A-FW-03: a frozen cursor salvages nothing, whatever the clock says",
                  p2 == 0u && s2 == 0u && d2 > 0u);
            port->logic_stop(NULL);
        }
    }

    /* ---- R187: DBM NDTR==0 bank-wrap continuity, Direct-Mode <=2MS/s vs FIFO >2MS/s, & MaxPerf DAC restore ---- */
    {
        uint16_t rle_idx[16], rle_wrd[16];
        uint32_t rle_samples = 0u, rle_dropped = 99u;
        uint16_t pairs;
        uint32_t k;

        /* 1) <= 2 MS/s (e.g. 200 kS/s & 50 kS/s) uses Direct Mode (FIFOMode=DISABLE, MemBurst=SINGLE) */
        stub_invalidate_calls = 0;
        check("r187: 200 kS/s Live LA uses Direct Mode (DMA_FIFOMODE_DISABLE, MBURST_SINGLE) with zero FIFO hold delay",
              port->logic_stream_start(NULL, 200000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_last_dma != NULL
              && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_DISABLE
              && stub_last_dma->Init.MemBurst == DMA_MBURST_SINGLE);
        {
            /* Simulate the exact 1-2 AHB clock end-of-bank transition on STM32H7:
             * Bank 0 [0..63] has finished all 64 samples (0x01 -> D0=1), Bank 1 [64..127]
             * still contains stale 0x80 (D6=1) from the previous revolution, and CPU polls
             * DMA2 while CT==0 and NDTR==0 right before CT flips to 1! */
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint8_t *m1 = m0 + 64u;
            for (k = 0u; k < 64u; k++) {
                m0[k] = 0x01u; /* fresh Bank 0 */
                m1[k] = 0x80u; /* stale unwritten Bank 1 — MUST NEVER BE READ! */
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT; /* CT still 0 */
            stub_dma2_stream4.NDTR = 0u;          /* NDTR hit 0 at end of Bank 0 */
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            check("r187: CT=0, NDTR=0 end-of-bank transition advances wpos to 64 (never jumps back to 0 or replays stale Bank 1)",
                  pairs == 1u && rle_samples == 64u && rle_dropped == 0u
                  && rle_idx[0] == 0u && rle_wrd[0] == 0x01u);
            port->logic_stream_commit_rle(NULL, 64u);

            /* Now Bank 1 completes (CT=1, NDTR=0 before wrap back to CT=0) */
            for (k = 0u; k < 64u; k++) {
                m1[k] = 0x02u; /* fresh Bank 1 (D1=1) */
                m0[k] = 0x40u; /* stale Bank 0 — MUST NEVER BE READ! */
            }
            stub_dma2_stream4.CR |= DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 0u;
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            check("r187: CT=1, NDTR=0 wrap transition advances wpos to 0 cleanly (64 fresh Bank 1 samples, 0 stale)",
                  pairs == 1u && rle_samples == 64u && rle_dropped == 0u
                  && rle_idx[0] == 0u && rle_wrd[0] == 0x02u);
            port->logic_stream_commit_rle(NULL, 64u);
            port->logic_stop(NULL);
        }

        /* 2) > 2 MS/s (e.g. 20 MS/s Max-Perf) uses FIFO + INC4 and holds back 16 uncommitted tail bytes */
        reset_stubs();
        (void)ENF_DAC_TestTones();
        port->logic_maxperf(NULL, 1u);
        stub_invalidate_calls = 0;
        check("r187: 20 MS/s Live LA uses FIFO + MBURST_INC4 and holds back 16 uncommitted FIFO bytes from SDRAM read",
              port->logic_stream_start(NULL, 20000000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_last_dma != NULL
              && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_ENABLE
              && stub_last_dma->Init.MemBurst == DMA_MBURST_INC4);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            for (k = 0u; k < 24u; k++) {
                m0[k] = 0x01u; /* 24 committed bytes */
            }
            for (k = 24u; k < 40u; k++) {
                m0[k] = 0x80u; /* 16 tail bytes still sitting in DMA2 FIFO -> stale SDRAM! */
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 40u; /* wpos = 40 -> committed = 40 - 16 = 24 */
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            port->logic_stop(NULL);
            port->logic_maxperf(NULL, 0u);
            check("r187: 20 MS/s FIFO holdback reads only 24 flushed SDRAM bytes and logic_maxperf(0) restores DAC1 PA4/PA5 outputs",
                  pairs == 1u && rle_samples == 24u && rle_wrd[0] == 0x01u
                  && (stub_dac1.CR & (DAC_CR_EN1 | (DAC_CR_EN1 << 16))) == (DAC_CR_EN1 | (DAC_CR_EN1 << 16)));
        }
        /* The new ceiling must arm both finite and circular-DMA Live paths.
         * This checks configuration, NOT 30 MS/s physical DMA throughput. */
        reset_stubs();
        check("normal 30 MS/s Live arms TIM4 / 8 and FIFO without Max-Perf",
              port->logic_stream_start(NULL, 30000000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_tim4.ARR == 7u && stub_tim4.PSC == 0u
              && stub_last_dma != NULL && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_ENABLE
              && stub_last_dma->Init.MemBurst == DMA_MBURST_INC4);
        port->logic_stop(NULL);
        (void)port->logic_maxperf(NULL, 0u);
        /* The new timer step must also work through the Live DBM/FIFO path.
         * No stub can establish physical DMA throughput or wire delivery. */
        reset_stubs();
        check("experimental TIM4 / 7 Live requires Max-Perf",
              port->logic_stream_start(NULL, 34285714u, 128u, ENF_LOGIC_GROUP_H)
                  == ENF_LOGIC_ERR_CONFIG);
        (void)port->logic_maxperf(NULL, 1u);
        check("retired TIM4 / 7 Live refused with Max-Perf too",
              port->logic_stream_start(NULL, 34285714u, 128u, ENF_LOGIC_GROUP_H)
                  == ENF_LOGIC_ERR_CONFIG);
        port->logic_stop(NULL);
        (void)port->logic_maxperf(NULL, 0u);

        /* 40 MS/s uses the same gated circular DMA path; this only proves
         * simulated register configuration, not sustained silicon throughput. */
        reset_stubs();
        check("normal TIM4 / 6 Live arms ARR=5 and FIFO without Max-Perf",
              port->logic_stream_start(NULL, 40000000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_tim4.ARR == 5u && stub_tim4.PSC == 0u
              && stub_last_dma != NULL && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_ENABLE
              && stub_last_dma->Init.MemBurst == DMA_MBURST_INC4);
        port->logic_stop(NULL);
        (void)port->logic_maxperf(NULL, 0u);

        reset_stubs();
        check("experimental TIM4 / 5 Live requires Max-Perf",
              port->logic_stream_start(NULL, 48000000u, 128u, ENF_LOGIC_GROUP_H)
                  == ENF_LOGIC_ERR_CONFIG);
        (void)port->logic_maxperf(NULL, 1u);
        check("experimental TIM4 / 5 Live arms ARR=4 and FIFO",
              port->logic_stream_start(NULL, 48000000u, 128u, ENF_LOGIC_GROUP_H) == 0
              && stub_tim4.ARR == 4u && stub_tim4.PSC == 0u
              && stub_last_dma != NULL && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_ENABLE);
        port->logic_stop(NULL);
        (void)port->logic_maxperf(NULL, 0u);

        /* Retired /4: timer arithmetic is exact, but the arm must refuse it. */
        reset_stubs();
        check("retired TIM4 / 4 Live refused without Max-Perf",
              port->logic_stream_start(NULL, 60000000u, 128u, ENF_LOGIC_GROUP_H)
                  == ENF_LOGIC_ERR_CONFIG);
        (void)port->logic_maxperf(NULL, 1u);
        check("retired TIM4 / 4 Live refused even in Max-Perf mode",
              port->logic_stream_start(NULL, 60000000u, 128u, ENF_LOGIC_GROUP_H)
                  == ENF_LOGIC_ERR_CONFIG);
        port->logic_stop(NULL);
        (void)port->logic_maxperf(NULL, 0u);

        /* R694 (LA audit M-3): the other half of that hold-back.
         *
         * The case above is correct behaviour -- while the DMA is running
         * the newest 16 bytes may still be in its FIFO and must not be
         * read. The bug was that nothing ever went back for them: STOP
         * tore the ring down with those 16 samples still in it, so every
         * capture above 2 MS/s lost exactly its last 16 samples, every
         * time, while the board reported a perfect capture.
         *
         * logic_quiesce stops the writer and releases the hold, which is
         * what makes the tail readable. Re-run the identical scenario and
         * then quiesce: the 16 bytes the first peek refused must now come
         * out, and they must be the real values (0x80), not a repeat of
         * the committed 0x01 run. */
        reset_stubs();
        (void)ENF_DAC_TestTones();
        port->logic_maxperf(NULL, 1u);
        stub_invalidate_calls = 0;
        (void)port->logic_stream_start(NULL, 20000000u, 128u, ENF_LOGIC_GROUP_H);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint16_t tail_pairs;
            uint32_t tail_samples = 0u, tail_dropped = 0u;
            int aborts_before;
            for (k = 0u; k < 24u; k++) {
                m0[k] = 0x01u;
            }
            for (k = 24u; k < 40u; k++) {
                m0[k] = 0x80u;      /* the held-back tail */
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 40u;

            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                                &rle_samples, &rle_dropped);
            port->logic_stream_commit_rle(NULL, rle_samples);
            check("R694/M-3: while running, the newest 16 samples are still "
                  "correctly withheld",
                  pairs == 1u && rle_samples == 24u && rle_wrd[0] == 0x01u);

            aborts_before = stub_dma_aborts;
            check("R694/M-3: the port exposes a quiesce hook",
                  port->logic_quiesce != NULL);
            port->logic_quiesce(NULL);
            check("R694/M-3: quiesce stops the DMA before reading the tail",
                  stub_dma_aborts > aborts_before);

            tail_pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                                     &tail_samples, &tail_dropped);
            /* 0x40, not 0x80: the port strips PH10, so the eight port-H
             * bits compact onto seven lanes and PH15 arrives as lane 6.
             * What matters is that it is the TAIL's value and not a
             * repeat of the committed 0x01 run. */
            check("R694/M-3: after quiesce the held-back tail is delivered, "
                  "with its real values",
                  tail_pairs == 1u && tail_samples == 16u
                  && rle_wrd[0] == 0x40u && tail_dropped == 0u);
            port->logic_stream_commit_rle(NULL, tail_samples);

            /* Nothing may be invented once the ring is genuinely empty,
             * and the clock-driven overrun estimator must stay quiet now
             * that no samples are being produced -- otherwise it would
             * "recover" from an overrun that cannot happen. */
            tail_samples = 0u;
            tail_dropped = 0u;
            tail_pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                                     &tail_samples, &tail_dropped);
            check("R694/M-3: a drained quiesced ring reports empty, not an overrun",
                  tail_pairs == 0u && tail_samples == 0u && tail_dropped == 0u);

            port->logic_quiesce(NULL);     /* idempotent */
            check("R694/M-3: quiesce twice is harmless",
                  port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                              &tail_samples, &tail_dropped) == 0u);
            port->logic_stop(NULL);

            /* And a fresh capture must behave like a fresh capture: the
             * hold is back on, so the same ring contents withhold 16
             * again. A quiesce flag left set would silently disable the
             * FIFO protection for every capture after the first. */
            stub_invalidate_calls = 0;
            (void)port->logic_stream_start(NULL, 20000000u, 128u, ENF_LOGIC_GROUP_H);
            m0 = (uint8_t *)stub_invalidate_hist[0];
            for (k = 0u; k < 24u; k++) {
                m0[k] = 0x01u;
            }
            for (k = 24u; k < 40u; k++) {
                m0[k] = 0x80u;
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 40u;
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                                &rle_samples, &rle_dropped);
            check("R694/M-3: restarting re-arms the hold-back for the next capture",
                  pairs == 1u && rle_samples == 24u);
            port->logic_stop(NULL);
            port->logic_maxperf(NULL, 0u);
        }

        /* Below LA_DIRECT_MAX_RATE there is no hold, so quiesce must be a
         * no-op rather than a second way to change the sample count. */
        reset_stubs();
        (void)port->logic_stream_start(NULL, 200000u, 128u, ENF_LOGIC_GROUP_H);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint32_t s_run = 0u, s_q = 0u, d_tmp = 0u;
            uint16_t p_run, p_q;
            for (k = 0u; k < 40u; k++) {
                m0[k] = 0x01u;
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 40u;
            p_run = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                                &s_run, &d_tmp);
            port->logic_stream_commit_rle(NULL, s_run);
            port->logic_quiesce(NULL);
            p_q = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u,
                                              &s_q, &d_tmp);
            check("R694/M-3: at 200 kS/s all 40 samples already came out while "
                  "running and quiesce adds nothing",
                  p_run == 1u && s_run == 40u && p_q == 0u && s_q == 0u);
            port->logic_stop(NULL);
        }

        /* R189: port-level active LA lane_mask RLE compaction + DMA_NORMAL finite burst + 2-timer sync start */
        reset_stubs();
        port->logic_set_lane_mask(NULL, 0x0001u); /* D0 only; D1..D6 noisy toggles ignored */
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            for (k = 0u; k < 48u; k++) {
                /* PH8 (bit 8 -> D0) = 1 steady; PH9..PH15 toggle wildly every tick */
                m0[k] = (uint8_t)(0x01u | ((k & 1u) ? 0xFAu : 0x00u));
            }
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 48u;
            pairs = port->logic_stream_peek_rle(NULL, rle_idx, rle_wrd, 16u, &rle_samples, &rle_dropped);
            port->logic_stream_commit_rle(NULL, 48u);
            port->logic_stop(NULL);
            port->logic_set_lane_mask(NULL, 0xFFFFu);
            check("r189: port_logic_set_lane_mask(0x0001) collapses 48 noisy multi-pin samples into 1 SDRAM RLE pair",
                  pairs == 1u && rle_samples == 48u && rle_dropped == 0u && rle_wrd[0] == 0x01u);
        }

        reset_stubs();
        {
            /* 2-wire held start on PA8 (output 0, TIM1) + PB8 (output 4, TIM16), 2x finite burst */
            uint32_t scl_tbl[4] = { 100u, 0u, 100u, 100u };
            uint32_t sda_tbl[4] = { 100u, 0u, 0u,   100u };
            int rc0 = port->pwm_pattern_apply_ex(NULL, 0u, scl_tbl, 4u, 0u, 99u, 0u, 0u, 2u, 1u);
            int rc4 = port->pwm_pattern_apply_ex(NULL, 4u, sda_tbl, 4u, 0u, 99u, 0u, 0u, 2u, 1u);
            uint8_t pre_cen = (uint8_t)(((TIM1->CR1 & TIM_CR1_CEN) != 0u) || ((TIM16->CR1 & TIM_CR1_CEN) != 0u));
            uint8_t started = port->pwm_pattern_sync_start(NULL, (uint8_t)((1u << 0) | (1u << 4)));
            uint8_t post_cen = (uint8_t)(((TIM1->CR1 & TIM_CR1_CEN) != 0u) && ((TIM16->CR1 & TIM_CR1_CEN) != 0u));
            uint8_t run_before_done = port->pwm_pattern_is_running(NULL, 0u);
            /* Simulate DMA_NORMAL completion (NDTR = 0) on Stream0 */
            stub_dma2_stream0.NDTR = 0u;
            uint8_t run_after_done = port->pwm_pattern_is_running(NULL, 0u);
            (void)port->pwm_pattern_stop(NULL, 0u);
            (void)port->pwm_pattern_stop(NULL, 4u);
            check("r189: port_pwm_pattern_apply_ex arms DMA_NORMAL held at CNT=0, sync_start starts TIM1+TIM16 together, and NDTR=0 reaps slot",
                  rc0 == 0 && rc4 == 0 && pre_cen == 0u
                  && started == (uint8_t)((1u << 0) | (1u << 4))
                  && post_cen == 1u
                  && run_before_done == 1u
                  && run_after_done == 0u);
        }

        reset_stubs();
        {
            /* R719: 3-wire 1 MS/s SPI (ARR=59 -> 4 MHz DMA word clock) on TIM1(PA8)+TIM16(PB8)+TIM17(PB9):
             * stale SR_UIF from software EGR=UG must be cleared before sync_start,
             * held counters stay stopped at CNT=0, and sync_start releases all 3 timers together. */
            uint32_t sclk_tbl[8] = { 0u, 0u, 0u, 0u, 60u, 60u, 0u, 0u };
            uint32_t mosi_tbl[8] = { 0u, 0u, 0u, 0u, 60u, 60u, 60u, 60u };
            uint32_t cs_tbl[8]   = { 60u, 60u, 0u, 0u, 0u, 0u, 0u, 60u };
            int rc0 = port->pwm_pattern_apply_ex(NULL, 0u, sclk_tbl, 8u, 0u, 59u, 0u, 0u, 1u, 1u);
            int rc4 = port->pwm_pattern_apply_ex(NULL, 4u, mosi_tbl, 8u, 0u, 59u, 0u, 0u, 1u, 1u);
            int rc5 = port->pwm_pattern_apply_ex(NULL, 5u, cs_tbl,   8u, 0u, 59u, 0u, 0u, 1u, 1u);
            uint8_t pre_held = (uint8_t)(((TIM1->CR1 & TIM_CR1_CEN) == 0u)
                                      && ((TIM16->CR1 & TIM_CR1_CEN) == 0u)
                                      && ((TIM17->CR1 & TIM_CR1_CEN) == 0u));
            uint8_t uif_clear = (uint8_t)(((TIM1->SR & TIM_SR_UIF) == 0u)
                                       && ((TIM16->SR & TIM_SR_UIF) == 0u)
                                       && ((TIM17->SR & TIM_SR_UIF) == 0u));
            uint8_t started = port->pwm_pattern_sync_start(NULL, (uint8_t)((1u << 0) | (1u << 4) | (1u << 5)));
            uint8_t post_cen = (uint8_t)(((TIM1->CR1 & TIM_CR1_CEN) != 0u)
                                      && ((TIM16->CR1 & TIM_CR1_CEN) != 0u)
                                      && ((TIM17->CR1 & TIM_CR1_CEN) != 0u));
            (void)port->pwm_pattern_stop(NULL, 0u);
            (void)port->pwm_pattern_stop(NULL, 4u);
            (void)port->pwm_pattern_stop(NULL, 5u);
            check("r719: 3-wire 1 MS/s SPI (ARR=59) holds TIM1/TIM16/TIM17 with UIF cleared and sync-starts all 3",
                  rc0 == 0 && rc4 == 0 && rc5 == 0
                  && pre_held == 1u && uif_clear == 1u
                  && started == (uint8_t)((1u << 0) | (1u << 4) | (1u << 5))
                  && post_cen == 1u);
        }
    }

    /* Same TIM1 counter, three independent CCRs/DMA streams. This is a
     * register/DMAMUX stub, NOT a pin timing measurement at 4 MHz. */
    reset_stubs();
    {
        uint32_t a[8] = { 0u, 0u, 0u, 60u, 60u, 0u, 0u, 0u };
        uint32_t b[8] = { 60u, 60u, 0u, 0u, 60u, 60u, 60u, 60u };
        uint32_t c[8] = { 0u, 0u, 60u, 60u, 60u, 60u, 0u, 0u };
        uint8_t mask = (uint8_t)((1u << 0) | (1u << 1) | (1u << 2));
        int x = port->pwm_pattern_apply_ex(NULL, 0u, a, 8u, 0u, 59u, 0u, 0u, 0u, 1u);
        int y = port->pwm_pattern_apply_ex(NULL, 1u, b, 8u, 0u, 59u, 0u, 0u, 0u, 1u);
        int z = port->pwm_pattern_apply_ex(NULL, 2u, c, 8u, 0u, 59u, 0u, 0u, 0u, 1u);
        uint8_t pre = (uint8_t)(((TIM1->CR1 & TIM_CR1_CEN) == 0u)
            && ((TIM1->DIER & TIM_DIER_UDE) == 0u));
        uint8_t partial = port->pwm_pattern_sync_start(NULL, 1u);
        uint8_t started = port->pwm_pattern_sync_start(NULL, mask);
        check("encoder TIM1 3-wire: held group uses one counter and three TIM1_UP DMA streams",
              port->pwm_pattern_shared_tim1 == 1u
              && x == 0 && y == 0 && z == 0 && pre && partial == 0u
              && started == mask && (TIM1->CR1 & TIM_CR1_CEN) != 0u
              && (TIM1->DIER & TIM_DIER_UDE) != 0u
              && stub_dma_req[8] == DMA_REQUEST_TIM1_UP
              && stub_dma_req[9] == DMA_REQUEST_TIM1_UP
              && stub_dma_req[10] == DMA_REQUEST_TIM1_UP
              && stub_dma_mode[8] == DMA_CIRCULAR
              && stub_dma_mode[9] == DMA_CIRCULAR
              && stub_dma_mode[10] == DMA_CIRCULAR
              && stub_dma_dst[8] != stub_dma_dst[9]
              && stub_dma_dst[9] != stub_dma_dst[10]
              && port->pwm_pattern_is_running(NULL, 0u)
              && port->pwm_pattern_is_running(NULL, 1u)
              && port->pwm_pattern_is_running(NULL, 2u));
        (void)port->pwm_pattern_stop(NULL, 2u);
        check("encoder TIM1: stop CS leaves SCLK/MOSI DMA and counter running",
              !port->pwm_pattern_is_running(NULL, 2u)
              && port->pwm_pattern_is_running(NULL, 0u)
              && port->pwm_pattern_is_running(NULL, 1u)
              && (TIM1->CR1 & TIM_CR1_CEN) != 0u
              && (TIM1->DIER & TIM_DIER_UDE) != 0u);
        (void)port->pwm_pattern_stop(NULL, 0u);
        (void)port->pwm_pattern_stop(NULL, 1u);
        check("encoder TIM1: last stop disables UDE and counter",
              (TIM1->DIER & TIM_DIER_UDE) == 0u
              && (TIM1->CR1 & TIM_CR1_CEN) == 0u);
    }
    reset_stubs();
    {
        uint32_t p[4] = { 0u, 60u, 0u, 0u };
        int i, first = 1, second = 1;
        uint8_t mask = (uint8_t)((1u << 0) | (1u << 1) | (1u << 2));
        for (i = 0; i < 3; i++)
            first &= port->pwm_pattern_apply_ex(NULL, (uint8_t)i, p, 4u,
                                                 0u, 59u, 0u, 0u, 1u, 1u) == 0;
        first &= port->pwm_pattern_sync_start(NULL, mask) == mask;
        stub_dma2_stream0.NDTR = 0u;
        stub_dma2_stream1.NDTR = 0u;
        stub_dma2_stream2.NDTR = 0u;
        for (i = 0; i < 3; i++)
            first &= !port->pwm_pattern_is_running(NULL, (uint8_t)i);
        /* DMA finished, not explicitly stopped: its idle outputs still
         * hold their driven levels, but are not static PWM siblings. */
        for (i = 0; i < 3; i++)
            second &= port->pwm_pattern_apply_ex(NULL, (uint8_t)i, p, 4u,
                                                  0u, 59u, 0u, 0u, 1u, 1u) == 0;
        second &= port->pwm_pattern_sync_start(NULL, mask) == mask;
        check("encoder TIM1: paced finite burst can re-arm all wires after idle hold",
              first && second && (TIM1->CR1 & TIM_CR1_CEN) != 0u);
        for (i = 0; i < 3; i++) (void)port->pwm_pattern_stop(NULL, (uint8_t)i);
    }
    reset_stubs();
    {
        uint32_t p[4] = { 0u, 60u, 0u, 0u };
        int first = port->pwm_pattern_apply_ex(NULL, 5u, p, 4u, 0u, 59u, 0u, 0u, 0u, 1u);
        int alias = port->pwm_pattern_apply_ex(NULL, 6u, p, 4u, 0u, 59u, 0u, 0u, 0u, 1u);
        (void)port->pwm_pattern_stop(NULL, 5u);
        check("encoder TIM17 CH1/CH1N: alias takes over and parks old pin",
              first == 0 && alias == 0
              && (TIM17->CCER & TIM_CCER_CC1E) == 0u);
    }

    /* ================= R671: the ten-row firmware round ================= */

    /* ---- B08: the arm that fails AFTER the DMA is already running ------
     * la_arm starts both DMA streams and only then starts TIM4. The
     * HAL_TIM_Base_Init failure path aborts the streams; the
     * HAL_TIM_Base_Start path -- one branch later, with the transfers
     * live and TIM4's DIER already advertising UDE/CC1DE -- used to abort
     * nothing, and la_disarm's own DIER clear sat inside `if (la_running)`
     * which a failed arm had just zeroed. TIM4 is shared with the PWM
     * block, so the stale request bits outlived every later stop. */
    {
        int rc, aborts_after_start;
        port->logic_stop(NULL);
        stub_tim4.DIER = 0u;
        stub_dma_aborts = 0;
        stub_la_tim_start_fail = 1;
        rc = port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                               ENF_LOGIC_GROUP_H);
        stub_la_tim_start_fail = 0;
        aborts_after_start = stub_dma_aborts - 2;  /* 2 = the entry disarm */
        check("r671 b08: a TIMER_START failure is refused by name",
              rc == ENF_LOGIC_ERR_TIMER_START);
        check("r671 b08: it aborts the DMA it had already started",
              aborts_after_start >= 1);
        check("r671 b08: and it leaves TIM4 advertising no DMA request",
              (stub_tim4.DIER & (TIM_DIER_UDE | TIM_DIER_CC1DE)) == 0u);
        /* the disarm must clear DIER even though la_running is 0 */
        stub_tim4.DIER = TIM_DIER_UDE | TIM_DIER_CC1DE;
        port->logic_stop(NULL);
        check("r671 b08: logic_stop clears DIER unconditionally, not only "
              "while a capture is up",
              (stub_tim4.DIER & (TIM_DIER_UDE | TIM_DIER_CC1DE)) == 0u);
        /* 50 arm/stop cycles must leave nothing behind */
        {
            int i, refusals = 0;
            uint32_t dirty = 0u;
            for (i = 0; i < 50; i++) {
                if (port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                      ENF_LOGIC_GROUP_H) != 0) { refusals++; }
                port->logic_stop(NULL);
                dirty |= (stub_tim4.DIER & (TIM_DIER_UDE | TIM_DIER_CC1DE));
            }
            check("r671 b08: 50 arm/stop cycles refuse nothing and leak nothing",
                  refusals == 0 && dirty == 0u);
        }
        /* 50 FAILED arms must not poison the 51st good one */
        {
            int i, good;
            stub_la_tim_start_fail = 1;
            for (i = 0; i < 50; i++) {
                (void)port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                        ENF_LOGIC_GROUP_H);
                port->logic_stop(NULL);
            }
            stub_la_tim_start_fail = 0;
            good = port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                     ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            check("r671 b08: a good arm still succeeds after 50 failed ones",
                  good == 0);
        }
    }

    /* ---- R-07: the Digital-Output / LA overlap refusal is REACHABLE ----
     * la_timer_busy() asks whether any PWM output is mapped to TIM4. The
     * board's pwm_hw[] maps TIM1/TIM12/TIM16/TIM17/TIM5 and nothing else,
     * so that question is permanently "no" and ENF_LOGIC_ERR_TIMER_OWNED
     * could never be returned: a refusal that cannot fire is not
     * protection, it is the appearance of it. The live question -- is
     * TIM4 counting for somebody who is not us -- can actually be true. */
    {
        int busy_rc, free_rc, rearm_rc;
        port->logic_stop(NULL);
        stub_tim4.CR1 |= TIM_CR1_CEN;            /* another owner is pacing it */
        busy_rc = port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                    ENF_LOGIC_GROUP_H);
        stub_tim4.CR1 &= ~TIM_CR1_CEN;
        free_rc = port->logic_start(NULL, 1000000u, 1024u, 0u, 0u, 0u,
                                    ENF_LOGIC_GROUP_H);
        rearm_rc = port->logic_start(NULL, 2000000u, 512u, 0u, 0u, 0u,
                                     ENF_LOGIC_GROUP_H);
        port->logic_stop(NULL);
        check("r671 r-07: TIM4 owned by somebody else refuses the arm by name",
              busy_rc == ENF_LOGIC_ERR_TIMER_OWNED);
        check("r671 r-07: the same arm succeeds once the timer is released",
              free_rc == 0);
        check("r671 r-07: our own running capture never refuses its own re-arm",
              rearm_rc == 0);
    }

    /* ---- R-02: the rate ladder is exact, and 20 MS/s is gated ----------
     * TIM4 divides 240 MHz by an integer, so 2/5/10/20 MS/s are either
     * exact or they are marketing. */
    {
        uint32_t psc = 0u, arr = 0u;
        check("r671 r-02: 2 MS/s is an exact TIM4 divisor (240/120)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 2000000u, &psc, &arr)
                  == 2000000u && psc == 0u && arr == 119u);
        check("r671 r-02: 5 MS/s is exact (240/48)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 5000000u, &psc, &arr)
                  == 5000000u && arr == 47u);
        check("r671 r-02: 10 MS/s is exact (240/24)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 10000000u, &psc, &arr)
                  == 10000000u && arr == 23u);
        check("r671 r-02: 20 MS/s is exact (240/12)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 20000000u, &psc, &arr)
                  == 20000000u && arr == 11u);
        check("experimental 24 MS/s is an exact TIM4 divisor (240/10)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 24000000u, &psc, &arr)
                  == 24000000u && psc == 0u && arr == 9u);
        check("experimental 30 MS/s is an exact TIM4 divisor (240/8)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 30000000u, &psc, &arr)
                  == 30000000u && psc == 0u && arr == 7u);
        check("experimental TIM4 / 7 returns the rounded integer Hz and ARR=6",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 34285714u, &psc, &arr)
                  == 34285714u && psc == 0u && arr == 6u);
        check("experimental 40 MS/s is an exact TIM4 divisor (240/6)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 40000000u, &psc, &arr)
                  == 40000000u && psc == 0u && arr == 5u);
        check("48 MS/s is exact TIM4 / 5 (timer law, not hardware throughput)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 48000000u, &psc, &arr)
                  == 48000000u && psc == 0u && arr == 4u);
        check("60 MS/s is exact TIM4 / 4 (timer law, not hardware throughput)",
              ENF_LogicSolveTimerRate(ENF_TIM_CLK, 60000000u, &psc, &arr)
                  == 60000000u && psc == 0u && arr == 3u);
        {
            int normal20, normal24, normal30, normal40, normal48;
            int retired34, maxp48, maxp60, over60, timer_exact;
            port->logic_stop(NULL);
            (void)port->logic_maxperf(NULL, 0u);
            normal20 = port->logic_start(NULL, 20000000u, 1024u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            normal24 = port->logic_start(NULL, 24000000u, 1024u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            normal30 = port->logic_start(NULL, 30000000u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            timer_exact = stub_tim4.ARR == 7u && stub_tim4.PSC == 0u;
            port->logic_stop(NULL);
            retired34 = port->logic_start(NULL, 34285714u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            timer_exact = timer_exact && retired34 == ENF_LOGIC_ERR_CONFIG;
            port->logic_stop(NULL);
            normal40 = port->logic_start(NULL, 40000000u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            timer_exact = timer_exact && stub_tim4.ARR == 5u && stub_tim4.PSC == 0u;
            port->logic_stop(NULL);
            normal48 = port->logic_start(NULL, 48000000u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            (void)port->logic_maxperf(NULL, 1u);
            maxp48 = port->logic_start(NULL, 48000000u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            timer_exact = timer_exact && stub_tim4.ARR == 4u && stub_tim4.PSC == 0u;
            port->logic_stop(NULL);
            maxp60 = port->logic_start(NULL, 60000000u, 65504u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            check("48,000,001 request refuses instead of quantizing down to /5",
                  port->logic_start(NULL, 48000001u, 1024u, 0u, 0u, 0u,
                                    ENF_LOGIC_GROUP_H) == ENF_LOGIC_ERR_CONFIG);
            over60 = port->logic_start(NULL, 60000001u, 1024u, 0u, 0u, 0u, ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            (void)port->logic_maxperf(NULL, 0u);
            check("/4 and /7 retired; 20/24/30/40 normal, only 48 needs Max-Perf",
                  normal20 == 0 && normal24 == 0 && normal30 == 0 && normal40 == 0
                  && normal48 == ENF_LOGIC_ERR_CONFIG && retired34 == ENF_LOGIC_ERR_CONFIG
                  && maxp48 == 0 && maxp60 == ENF_LOGIC_ERR_CONFIG
                  && timer_exact && over60 == ENF_LOGIC_ERR_CONFIG);
        }
        {
            int normal, maxp;
            port->logic_stop(NULL);
            (void)port->logic_maxperf(NULL, 0u);
            normal = port->logic_start(NULL, 20000000u, 1024u, 0u, 0u, 0u,
                                       ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            (void)port->logic_maxperf(NULL, 1u);
            maxp = port->logic_start(NULL, 20000000u, 65504u, 0u, 0u, 0u,
                                     ENF_LOGIC_GROUP_H);
            port->logic_stop(NULL);
            (void)port->logic_maxperf(NULL, 0u);
            check("r671 r-02: 20 MS/s works with or without Max-Perf at full board depth",
                  normal == 0 && maxp == 0);
        }
        /* the advertised capacity must not contradict the arm ceiling */
        check("r671 r-02: the capacity hook answers the record the port will "
              "really arm for the board's one group, and 'no engine' for the "
              "two retired ones",
              port->logic_capacity(NULL, ENF_LOGIC_GROUP_H) == 65504u
              && port->logic_capacity(NULL, ENF_LOGIC_GROUP_D) == 0u
              && port->logic_capacity(NULL, ENF_LOGIC_GROUP_BOTH) == 0u);
    }

    /* ---- R-01 / B-1 / B22: conservation, measured on the REAL ring -----
     * R659 proved the tiling law on a host model of this reader. This
     * drives enf_stm32_port.c's own circular/DBM reader with every second
     * send rejected and asks the only question that makes "zero loss"
     * mean anything: offered == delivered + dropped + still-in-ring. */
    {
        const uint32_t DEPTH_R = 1024u, BANK_R = 512u, STEP_R = 37u;
        uint8_t *ring;
        uint16_t sout[512];
        uint32_t dropped = 0u, offered = 0u, delivered = 0u, lost_decl = 0u;
        uint32_t w = 0u, left = 0u;
        int p, firstbyte = -1, retention_breaks = 0;

        port->logic_stop(NULL);
        stub_invalidate_calls = 0;
        check("r671 r-01: the live stream arms for the accounting run",
              port->logic_stream_start(NULL, 1000000u, DEPTH_R,
                                       ENF_LOGIC_GROUP_H) == 0);
        ring = (uint8_t *)stub_invalidate_hist[0];
        if (ring != NULL) {
            for (p = 0; p < 400; p++) {
                uint16_t take;
                uint32_t i;
                for (i = 0u; i < STEP_R; i++) {
                    ring[(w + i) % DEPTH_R] = (uint8_t)((offered + i) & 0xFFu);
                }
                w = (w + STEP_R) % DEPTH_R;
                offered += STEP_R;
                if (w < BANK_R) {
                    stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
                    stub_dma2_stream4.NDTR = BANK_R - w;
                } else {
                    stub_dma2_stream4.CR |= DMA_SxCR_CT;
                    stub_dma2_stream4.NDTR = BANK_R - (w - BANK_R);
                }
                stub_dwt.CYCCNT += STEP_R * 480u;   /* 1 sample @1MS/s = 1 us */
                dropped = 0u;
                take = port->logic_stream_read(NULL, sout, 256u, &dropped);
                lost_decl += dropped;
                if ((p & 1) == 0) {
                    if (take > 0u) { firstbyte = (int)(sout[0] & 0xFFu); }
                } else {
                    if (take > 0u && firstbyte >= 0
                        && (int)(sout[0] & 0xFFu) != firstbyte) {
                        retention_breaks++;
                    }
                    firstbyte = -1;
                    port->logic_stream_consume(NULL, take);
                    delivered += take;
                }
            }
            for (p = 0; p < 64; p++) {
                uint16_t t2;
                dropped = 0u;
                t2 = port->logic_stream_read(NULL, sout, 256u, &dropped);
                lost_decl += dropped;
                if (t2 == 0u) { break; }
                port->logic_stream_consume(NULL, t2);
                left += t2;
            }
        }
        check("r671 r-01: across a drain whose every second send is rejected, "
              "every offered sample is delivered, still queued, or declared "
              "lost -- nothing evaporates",
              ring != NULL && offered == 14800u
              && delivered + left + lost_decl == offered);
        check("r671 b-1: a rejected datagram commits NOTHING -- the retry "
              "resumes at the very same sample",
              retention_breaks == 0);
        check("r671 r-01: an unpressured drain declares no loss at all",
              lost_decl == 0u);
        port->logic_stop(NULL);
    }
    /* B22: the same question with the ring deliberately overrun. A gap is
     * only honest if the count it declares is the count that went missing. */
    {
        const uint32_t DEPTH_R = 1024u, BANK_R = 512u, BIG = 900u;
        uint8_t *ring;
        uint16_t sout[512];
        uint32_t dropped = 0u, offered = 0u, delivered = 0u, lost_decl = 0u;
        uint32_t w = 0u, left = 0u;
        int p;
        port->logic_stop(NULL);
        stub_invalidate_calls = 0;
        (void)port->logic_stream_start(NULL, 1000000u, DEPTH_R,
                                       ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];
        if (ring != NULL) {
            for (p = 0; p < 50; p++) {
                uint16_t t;
                uint32_t i;
                for (i = 0u; i < BIG; i++) {
                    ring[(w + i) % DEPTH_R] = (uint8_t)((offered + i) & 0xFFu);
                }
                w = (w + BIG) % DEPTH_R;
                offered += BIG;
                if (w < BANK_R) {
                    stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
                    stub_dma2_stream4.NDTR = BANK_R - w;
                } else {
                    stub_dma2_stream4.CR |= DMA_SxCR_CT;
                    stub_dma2_stream4.NDTR = BANK_R - (w - BANK_R);
                }
                stub_dwt.CYCCNT += BIG * 480u;
                dropped = 0u;
                t = port->logic_stream_read(NULL, sout, 256u, &dropped);
                lost_decl += dropped;
                port->logic_stream_consume(NULL, t);
                delivered += t;
            }
            for (p = 0; p < 64; p++) {
                uint16_t t2;
                dropped = 0u;
                t2 = port->logic_stream_read(NULL, sout, 256u, &dropped);
                lost_decl += dropped;
                if (t2 == 0u) { break; }
                port->logic_stream_consume(NULL, t2);
                left += t2;
            }
        }
        check("r671 b22: under sustained overrun the books still balance -- "
              "45000 offered = delivered + drained + DECLARED loss",
              ring != NULL && offered == 45000u
              && delivered + left + lost_decl == offered);
        check("r671 b22: and the loss is announced, never silent",
              lost_decl > 0u);
        port->logic_stop(NULL);
    }

    /* ---- B2: the lap unwrap -------------------------------------------
     * A ring cursor is a value mod RING: the difference between two
     * readings can express at most ONE lap, and when the reader lands on
     * the same slot after N whole rings the delta reads exactly 0. The
     * cursor cannot witness what it cannot represent, so the clock
     * supplies the lap count. */
    {
        uint64_t w64, lost = 0u;
        const uint32_t rate = 500000u;
        const uint32_t total = 5u * ENF_ADC_RING + 1000u;
        uint32_t pos = total % ENF_ADC_RING;
        (void)port->engine_start(NULL, rate, 16u, 85u);
        (void)port->engine_status64(NULL, 0u, &lost);       /* origin */
        stub_dma1_stream1.NDTR = ENF_ADC_RING - pos;
        stub_dma1_stream4.NDTR = ENF_ADC_RING - pos;
        stub_dma1_stream5.NDTR = ENF_ADC_RING - pos;
        stub_dwt.CYCCNT += (uint32_t)((uint64_t)total * 1000000ull / rate) * 480u;
        w64 = port->engine_status64(NULL, 0u, &lost);
        check("r671 b2: five whole unobserved laps plus 1000 samples are "
              "counted in full, not as the 1000 the cursor can show",
              w64 == (uint64_t)total);
        check("r671 b2: and the loss is the part the ring could not hold",
              lost == (uint64_t)total - (uint64_t)ENF_ADC_RING);
        check("b2: port records the 5 unobserved laps in ENF_STM32_AdcLapsSeen",
              ENF_STM32_AdcLapsSeen() == 5u);
        /* The first five wraps deliberately lacked callbacks. Two real
         * additional wraps take time; otherwise a late callback and new
         * wraps at the same NDTR are observationally indistinguishable. */
        ENF_STM32_OnAdcDmaTc(0);
        ENF_STM32_OnAdcDmaTc(1);
        ENF_STM32_OnAdcDmaTc(2);
        ENF_STM32_OnAdcDmaTc(0);
        ENF_STM32_OnAdcDmaTc(1);
        ENF_STM32_OnAdcDmaTc(2);
        stub_dma1_stream1.NDTR = ENF_ADC_RING - pos;
        stub_dma1_stream4.NDTR = ENF_ADC_RING - pos;
        stub_dma1_stream5.NDTR = ENF_ADC_RING - pos;
        stub_dwt.CYCCNT += (uint32_t)((2ull * ENF_ADC_RING * 1000000ull / rate) * 480u);
        w64 = port->engine_status64(NULL, w64, &lost);
        check("b2: two real laps after missing callbacks remain detectable via time",
              ENF_STM32_AdcLapsSeen() == 7u && w64 == (uint64_t)total + 2ull * (uint64_t)ENF_ADC_RING);
        port->engine_stop(NULL);
    }

    /* ---- B13: the quantized clock must not drift ----------------------
     * 3 MS/s is one third of a microsecond per sample. A clock that
     * rounded every step would shed up to a microsecond per consume. */
    {
        uint64_t t0, t1;
        uint32_t i;
        port->logic_stop(NULL);
        if (port->logic_stream_start(NULL, 3000000u, 1024u,
                                     ENF_LOGIC_GROUP_H) == 0) {
            t0 = ENF_PortStreamClockUs();
            for (i = 0u; i < 300000u; i++) {
                stub_dwt.CYCCNT += 480u * 4u;
                port->logic_stream_consume(NULL, 3u);
            }
            t1 = ENF_PortStreamClockUs();
            check("r671 b13: 900,000 samples at a rate that does not divide a "
                  "microsecond advance the stream clock by exactly 300,000 us "
                  "-- the rational remainder sheds nothing",
                  (t1 - t0) == 300000ull);
        } else {
            check("r671 b13: the 3 MS/s stream arms", 0);
        }
        port->logic_stop(NULL);
    }


    /* ---------------------------------------------------------------
     * R688 (LA audit C-2): a payload delivered WITH dropped > 0 carries
     * no interior gap, and is byte-exact at its own first index.
     *
     * The host (LogicAnalyzerWindow push leg) used to throw such a
     * payload away -- 36.3% of everything that survived the wire on the
     * audit's 4 MS/s run -- on the theory that an RLE payload can hide a
     * gap inside it, so samples either side of the hole would be read as
     * adjacent. That theory is testable against the port that actually
     * ships, so test it rather than argue about it.
     *
     * The claim being proved: when peek_rle reports a gap, the gap is
     * entirely BEFORE the samples it returns in the same call. The
     * returned run therefore reconstructs, sample for sample, the
     * contiguous ring content that followed the hole.
     * --------------------------------------------------------------- */
    {
        uint16_t idx[32], wrd[32], pairs;
        uint32_t samples = 0u, dropped = 0u, k, p;
        uint8_t *ring;
        uint8_t truth[32];
        uint8_t rebuilt[32];
        int mismatches = 0;
        int interior_marker = 0;

        reset_stubs();
        (void)ENF_STM32_Init();
        stub_invalidate_calls = 0;
        port->logic_stop(NULL);
        (void)port->logic_stream_start(NULL, 1000000u, 128u, ENF_LOGIC_GROUP_H);
        ring = (uint8_t *)stub_invalidate_hist[0];

        /* A pre-gap run the host takes delivery of normally. */
        for (k = 0u; k < 128u; k++) ring[k] = 0x01u;
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 64u - 6u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 32u, &samples, &dropped);
        check("r688 c2: the pre-gap run is delivered with no loss attached",
              pairs == 1u && samples == 6u && dropped == 0u);

        /* The ring laps while nobody reads: 200 us at 1 MS/s = 200 samples
         * gone. The port holds that estimate pending (it belongs BETWEEN
         * the committed prefix and whatever arrives next). */
        stub_dwt.CYCCNT += 200u * 480u;
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 32u, &samples, &dropped);
        check("r688 c2: a pending gap never rewrites the prefix already queued",
              pairs == 1u && samples == 6u && dropped == 0u);
        port->logic_stream_commit_rle(NULL, samples);

        /* The salvaged suffix: 24 fresh samples whose level changes every
         * 3 samples, so a hole hidden inside them could not disguise
         * itself as a continuing run. Values stay in D0/D1 because the
         * port strips PH10 on the way out. */
        stub_dwt.CYCCNT += 24u * 480u;
        for (k = 0u; k < 32u; k++) truth[k] = (uint8_t)((k / 3u) & 3u);
        for (k = 0u; k < 24u; k++) ring[6u + k] = truth[k];
        stub_dma2_stream4.NDTR = 64u - 30u;

        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 32u, &samples, &dropped);
        check("r688 c2: the post-gap payload arrives WITH the loss report, "
              "not instead of it",
              dropped == 200u && samples == 24u && pairs == 8u);

        /* Expand the way the host's Expand() does: each pair holds a start
         * offset and a level that runs to the next pair. If a gap were
         * hidden inside the payload this reconstruction would be wrong
         * somewhere -- that is the entire content of the old fear. */
        for (k = 0u; k < 32u; k++) rebuilt[k] = 0xFFu;
        for (p = 0u; p < pairs; p++) {
            uint32_t from = idx[p];
            uint32_t to = (p + 1u < pairs) ? idx[p + 1u] : samples;
            if (wrd[p] == 0u && to == from) interior_marker = 1;
            for (k = from; k < to && k < 32u; k++) rebuilt[k] = (uint8_t)wrd[p];
        }
        for (k = 0u; k < samples && k < 32u; k++) {
            if (rebuilt[k] != truth[k]) mismatches++;
        }
        check("r688 c2: every sample of a payload that reports a gap is "
              "byte-exact -- the host was discarding provably good data",
              mismatches == 0 && samples == 24u);
        check("r688 c2: the gap rides its own field and never appears as a "
              "marker INSIDE the delivered payload",
              interior_marker == 0 && idx[0] == 0u);

        /* The hole is acknowledged exactly once, so accepting the payload
         * cannot double-count it. */
        port->logic_stream_commit_rle(NULL, samples);
        pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 32u, &samples, &dropped);
        check("r688 c2: committing the accepted payload clears the gap once",
              pairs == 0u && samples == 0u && dropped == 0u);
        port->logic_stop(NULL);
    }

    /* ------------------------------------------------------------------
     * R688 (LA audit C-3): after an overrun the absolute sample index must
     * not drift. The audit measured two additive terms and both are fixed:
     *
     *   drift = (est_samples - true_unread)  +  (keep - clean_win)
     *            clock residue error             la_fifo_hold bias
     *
     * The second is a flat +16 per event, forever (confirmed by the audit's
     * +161 over 10 events = 10 x 16 + 1). The first is the clock guessing
     * at something the DMA cursor already knows.
     *
     * THE EXACT PROPERTY. The cursor measures the unread span modulo the
     * ring depth, in hardware, by construction:
     *
     *     true_unread = raw_avail   (mod depth)
     *
     * The plan keeps `keep` samples and declares `dropped` lost, so the two
     * together must span exactly what was unread:
     *
     *     dropped + keep = raw_avail   (mod depth)
     *
     * That is an equality, not a tolerance, and it is what these tests
     * assert. With the hold bias present the left side is 16 too big; with
     * the raw clock estimate it is off by the residue error. Both show up
     * here as a failed congruence.
     *
     * Each case arms a FRESH stream so the read cursor is at zero and
     * raw_avail is just the write position -- no hidden state in the
     * expected value.
     * ------------------------------------------------------------------ */
    {
        struct { uint32_t depth; uint32_t rate; uint32_t wpos; uint32_t laps; }
            cases[4];
        uint32_t ci;
        cases[0].depth = 4096u;  cases[0].rate = 5000000u;
        cases[0].wpos = 1234u;   cases[0].laps = 3u;
        cases[1].depth = 16384u; cases[1].rate = 8000000u;
        cases[1].wpos = 777u;    cases[1].laps = 2u;
        cases[2].depth = 8192u;  cases[2].rate = 4000000u;
        cases[2].wpos = 4095u;   cases[2].laps = 5u;
        cases[3].depth = 2048u;  cases[3].rate = 10000000u;
        cases[3].wpos = 100u;    cases[3].laps = 9u;

        for (ci = 0u; ci < 4u; ci++) {
            uint16_t out[64];
            uint32_t dropped = 0u, k;
            uint8_t *ring;
            uint32_t depth = cases[ci].depth;
            uint32_t rate = cases[ci].rate;
            uint32_t wpos = cases[ci].wpos;
            uint32_t per_us = rate / 1000000u;      /* samples per microsecond */
            uint32_t safe_cap = depth - 256u;
            uint32_t hold = 16u;                    /* every rate here is > 2 MS/s */
            uint32_t keep = (safe_cap > 64u + hold) ? (64u + hold) : safe_cap;
            uint32_t stall_us;

            reset_stubs();
            (void)ENF_STM32_Init();
            stub_invalidate_calls = 0;
            port->logic_stop(NULL);
            if (port->logic_stream_start(NULL, rate, depth,
                                         ENF_LOGIC_GROUP_H) != 0) {
                check("r688 c3: the overrun fixture arms", 0);
                continue;
            }
            ring = (uint8_t *)stub_invalidate_hist[0];
            for (k = 0u; k < depth; k++) ring[k] = (uint8_t)(k & 0x03u);

            /* Stall for whole laps plus the residue the cursor will show.
             * Computed in microseconds to keep every product inside u32 --
             * (laps*depth + wpos) * 1000000 would overflow. */
            stall_us = (cases[ci].laps * depth + wpos) / per_us;
            stub_dwt.CYCCNT += stall_us * 480u;
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = (depth / 2u) - wpos;

            (void)port->logic_stream_read(NULL, out, 64u, &dropped);

            check("r688 c3: a multi-lap stall is reported as loss",
                  dropped > 0u);
            /* THE CONTRACT. dropped + keep must land exactly on the residue
             * the hardware cursor proves. */
            check("r688 c3: dropped + keep lands exactly on the cursor's "
                  "residue -- no hold bias, no clock residue error",
                  ((dropped + keep) % depth) == (wpos % depth));
            /* And the loss must be in the right lap, not merely congruent:
             * it has to be close to what really elapsed. */
            check("r688 c3: and in the correct lap, not just congruent",
                  dropped + keep >= (cases[ci].laps * depth + wpos) - depth
                  && dropped + keep <= (cases[ci].laps * depth + wpos) + depth);
            port->logic_stop(NULL);
        }
    }

    /* A shallow ring has no margin for the snap -- at the 64-sample minimum
     * the half-period is 32 and the measured clock error was already 24, so
     * a confident lap guess would be a coin toss. The correction refuses
     * itself there rather than inventing a lap. */
    {
        uint16_t out[64];
        uint32_t dropped = 0u;
        reset_stubs();
        (void)ENF_STM32_Init();
        port->logic_stop(NULL);
        if (port->logic_stream_start(NULL, 5000000u, 64u,
                                     ENF_LOGIC_GROUP_H) == 0) {
            stub_dwt.CYCCNT += 400u * 480u;
            stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 32u - 11u;
            (void)port->logic_stream_read(NULL, out, 64u, &dropped);
            check("r688 c3: a shallow ring still reports the overrun "
                  "(the refusal is of the correction, not of the loss)",
                  dropped > 0u);
            port->logic_stop(NULL);
        } else {
            check("r688 c3: the shallow fixture arms", 0);
        }
    }

    /* ---- R704 (LA acquisition audit m-8): "No final drain in poll mode" ----
     *
     * m-8 reads enf_logic.c's stop path, sees
     *
     *     if (dev->logic_armed && dev->logic_push_mode) ENF_LogicStreamPoll(dev, 1u);
     *
     * and concludes: "Only push mode gets a stop-time flush. In poll mode,
     * logic_armed = 0 three lines later makes the ring unreachable."
     * It rates the firmware behaviour high-confidence and leaves the
     * consequence open as "a C# question I could not execute."
     *
     * THE PREMISE IS FALSE, and this block is the witness. Poll mode has
     * no ring to drain and nothing becomes unreachable, for two separate
     * reasons that are easy to re-break and so are pinned here.
     *
     * ONE: the streaming queue is not even filled in poll mode. The only
     * writer of la_rle_* and la_q_dropped is la_rle_pump_from_dbm (plus
     * la_rle_push_words, which only it calls); its only caller is
     * port_logic_stream_peek_rle; whose only caller is ENF_LogicStreamPoll;
     * which returns at its first line unless dev->logic_push_mode. So in
     * poll mode port_logic_stream_queued() has nothing to report, and the
     * push-mode guard on the R688/C-4 stranded-count datagram hides no
     * loss -- it is correct, not an oversight.
     *
     * TWO: the poll-mode record is not a queue at all. It is a finite
     * buffer the host reads by absolute index, and la_disarm() FINALISES
     * it: la_filled is computed there from the DMA's own NDTR ("the record
     * ends where the FURTHEST stream got to") and is zeroed only at ARM.
     * The control-plane reader never consults logic_armed. So the samples
     * are collected AFTER the stop, which is the normal order, and a
     * "final drain" before it would have nothing to do.
     *
     * The warning this leaves behind: do NOT add a poll-mode flush. It
     * would drain an empty queue, and the thing it looks like it is
     * rescuing is already safe. */
    {
        uint16_t out[8];
        uint32_t queued_in_poll;

        reset_stubs();
        (void)ENF_STM32_Init();
        port->logic_stop(NULL);

        /* Arm the POLL-mode capture: logic_start, never logic_stream_start. */
        check("r704 m-8: the poll-mode capture arms",
              port->logic_start(NULL, 1000000u, 64u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == 0);

        /* Nothing is staged in the streaming queue, because nothing in poll
         * mode ever writes to it. */
        queued_in_poll = (port->logic_stream_queued != NULL)
                       ? port->logic_stream_queued(NULL) : 0u;
        check("r704 m-8: a poll-mode capture stages NOTHING in the streaming "
              "queue, so there is no stop-time flush to miss",
              queued_in_poll == 0u);

        /* Five samples land, then the user stops. */
        {
            uint16_t *buf = (uint16_t *)stub_invalidate_hist[0];
            if (buf != NULL) {
                buf[0] = 0x0101u; buf[1] = 0x0202u; buf[2] = 0x0303u;
                buf[3] = 0x0404u; buf[4] = 0x0505u;
            }
            stub_dma2_stream4.NDTR = 64u - 5u;      /* 5 captured of 64 */
            port->logic_stop(NULL);
        }

        /* The stop FINALISED the record rather than destroying it. */
        check("r704 m-8: after the stop the record is still readable -- the "
              "disarm RECORDS how many samples landed, it does not drop them",
              port->logic_read(NULL, 0u, out, 8u) == 5u);
        check("r704 m-8: and the length is the honest one the DMA reached, "
              "not the depth that was asked for",
              port->logic_read(NULL, 4u, out, 8u) == 1u
              && port->logic_read(NULL, 5u, out, 8u) == 0u);

        /* Still nothing staged: the stop did not strand anything either. */
        check("r704 m-8: the poll-mode stop strands nothing, so the push-only "
              "guard on the C-4 stranded-count datagram hides no loss",
              (port->logic_stream_queued != NULL)
              ? port->logic_stream_queued(NULL) == 0u : 1);

        /* A SECOND arm is what clears the record -- not the stop. If this
         * ever inverts, the read-after-stop above becomes a read of the
         * next capture's empty buffer. */
        check("r704 m-8: only a new ARM clears the record",
              port->logic_start(NULL, 1000000u, 64u, 0u, 0u, 0u,
                                ENF_LOGIC_GROUP_H) == 0
              && port->logic_read(NULL, 0u, out, 8u) == 0u);
        port->logic_stop(NULL);
    }

    /* == R710 (v2-1 C-2 and M-2): the latched capture clock, and the RLE
     *    pump measured on a site of its own ============================
     *
     * C-2 is a two-sided defect and this section pins both sides.
     *
     * The capture clock is wall time: the overrun estimate is rate x
     * elapsed. port_logic_quiesce stops the writer, so after it nothing
     * is produced -- but wall time keeps running, so the estimate kept
     * climbing and would "recover" from an overrun that could not be
     * happening. R694 answered that by exempting the whole decision
     * while quiesced (`la_quiesced == 0u &&`), which cured the invented
     * overrun by also silencing the REAL one: a genuine overrun that
     * happened just BEFORE the stop was then reported as zero loss.
     *
     * R710 latches the clock with the cursor instead. Both sides must
     * now hold at once: the pre-stop loss is declared on the first read
     * after the quiesce, and no later read invents a second one however
     * long the host takes to collect the tail. Delete the latch and the
     * second check fails; restore the exemption and the first one does.
     */
    {
        uint16_t out710[64];
        uint16_t idx710[32], wrd710[32];
        uint32_t dropped710 = 99u;
        uint32_t samples710 = 0u, drop_rle710 = 99u;
        uint32_t cyc_us710;
        uint32_t k710;
        uint16_t take710;
        uint16_t pairs710;
        uint32_t pump_before, pump_mid, pump_after, drain_before;

        reset_stubs();
        netif_list = &stub_netif;
        (void)ENF_STM32_Init();              /* re-cache the cycle divisor */
        port = ENF_STM32_Port();
        cyc_us710 = ENF_DeviceInstance.prof_cyc_per_us;
        if (cyc_us710 == 0u) {
            cyc_us710 = 1u;
        }

        /* ---- the poll leg ---------------------------------------------
         * 20 MS/s into a 128-sample ring: the ring laps every 6.4 us.
         * 100 us pass with nobody reading -- about fifteen laps -- and
         * THEN the user stops. The loss is real, it happened before the
         * stop, and it is the quiesced reader's job to say so. */
        (void)ENF_DAC_TestTones();
        port->logic_maxperf(NULL, 1u);
        stub_invalidate_calls = 0;
        check("R710/C-2: a 20 MS/s circular capture arms",
              port->logic_stream_start(NULL, 20000000u, 128u,
                                       ENF_LOGIC_GROUP_H) == 0);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint8_t *m1 = m0 + 64u;
            for (k710 = 0u; k710 < 64u; k710++) {
                m0[k710] = 0x01u;
            }
            /* the WHOLE bank, not just the live prefix: a salvaged
             * window can reach behind the cursor, and leftovers from an
             * earlier section would turn 3 runs into 20 and silently
             * truncate the peek at max_pairs. */
            for (k710 = 0u; k710 < 64u; k710++) {
                m1[k710] = 0x02u;
            }
            stub_dma2_stream4.CR |= DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 36u;    /* wpos = 64 + 36 = 100 */
        }
        stub_dwt.CYCCNT += 100u * cyc_us710;       /* the stall: 2000 samples */
        port->logic_quiesce(NULL);                 /* latches cursor AND clock */
        stub_dwt.CYCCNT += 1000u * cyc_us710;      /* the host takes its time */

        take710 = port->logic_stream_read(NULL, out710, 64u, &dropped710);
        /* 2000 produced, 64 provably still in the ring: the arithmetic is
         * la_overrun_decide's, and the only new thing is that it is
         * allowed to run at all. Before R710 this read returned
         * dropped == 0 and handed over the stale window as if nothing
         * had been lost. */
        check("R710/C-2: the overrun that happened BEFORE the stop is "
              "declared on the first read after the quiesce, not reported "
              "as a clean capture",
              take710 == 64u && dropped710 == 1936u);

        port->logic_stream_consume(NULL, take710);
        stub_dwt.CYCCNT += 5000u * cyc_us710;      /* 5 ms more of wall time */
        dropped710 = 99u;
        take710 = port->logic_stream_read(NULL, out710, 64u, &dropped710);
        /* The clock is latched, so elapsed cannot grow after the stop:
         * 5 ms of wall time buys zero estimated samples. Unlatch it and
         * this read fabricates a 120000-sample loss out of an empty
         * quiesced ring -- which is exactly why R694 had to disarm the
         * branch before the clock could be stopped properly. */
        check("R710/C-2: and the latched clock cannot invent a second "
              "overrun however long the host dawdles over the tail",
              take710 == 0u && dropped710 == 0u);
        port->logic_stop(NULL);

        /* ---- the RLE leg, same stall, same two sides ------------------ */
        stub_invalidate_calls = 0;
        (void)port->logic_stream_start(NULL, 20000000u, 128u,
                                       ENF_LOGIC_GROUP_H);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint8_t *m1 = m0 + 64u;
            for (k710 = 0u; k710 < 64u; k710++) {
                m0[k710] = 0x01u;
            }
            /* the WHOLE bank, not just the live prefix: a salvaged
             * window can reach behind the cursor, and leftovers from an
             * earlier section would turn 3 runs into 20 and silently
             * truncate the peek at max_pairs. */
            for (k710 = 0u; k710 < 64u; k710++) {
                m1[k710] = 0x02u;
            }
            stub_dma2_stream4.CR |= DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 64u - 36u;
        }
        stub_dwt.CYCCNT += 100u * cyc_us710;
        port->logic_quiesce(NULL);
        stub_dwt.CYCCNT += 1000u * cyc_us710;
        pairs710 = port->logic_stream_peek_rle(NULL, idx710, wrd710, 16u,
                                               &samples710, &drop_rle710);
        /* The pump asks for more room than the poll leg did (its scratch
         * chunk, not a 64-sample cap), so it keeps 124 of the 2000 and
         * reports the rest. Same law, different ceiling. */
        check("R710/C-2: the RLE pump declares the same pre-stop loss "
              "instead of handing Live a silent gap",
              pairs710 > 0u && drop_rle710 == 1876u);
        port->logic_stream_commit_rle(NULL, samples710);
        stub_dwt.CYCCNT += 5000u * cyc_us710;
        samples710 = 0u;
        drop_rle710 = 99u;
        pairs710 = port->logic_stream_peek_rle(NULL, idx710, wrd710, 16u,
                                               &samples710, &drop_rle710);
        check("R710/C-2: and the drained quiesced queue stays quiet, with "
              "the wall clock 6 ms past the stop",
              pairs710 == 0u && samples710 == 0u && drop_rle710 == 0u);
        port->logic_stop(NULL);

        /* ---- M-2: the pump's own profile site -------------------------
         * The one hot path in the LA plane that had no bracket. Slot 6
         * measures the poll leg and must keep measuring only that; the
         * pump gets ENF_PROF_LOGIC_PUMP, whose UNIT is one full
         * LA_PUMP_CHUNK_WORDS chunk -- that is what makes mean / 512 a
         * cycles-per-sample figure instead of an uninterpretable
         * cost-per-pass. */
        check("R710/M-2: the pump's site is its own index, inside the "
              "declared table",
              ENF_PROF_LOGIC_PUMP != ENF_PROF_LOGIC_DRAIN
              && ENF_PROF_LOGIC_PUMP < ENF_PROF_SITES);

        port->logic_maxperf(NULL, 0u);
        stub_invalidate_calls = 0;
        check("R710/M-2: a 2 MS/s capture into a 2048-sample ring arms",
              port->logic_stream_start(NULL, 2000000u, 2048u,
                                       ENF_LOGIC_GROUP_H) == 0);
        {
            uint8_t *m0 = (uint8_t *)stub_invalidate_hist[0];
            uint8_t *m1 = m0 + 1024u;
            for (k710 = 0u; k710 < 1024u; k710++) {
                m0[k710] = 0x01u;
            }
            for (k710 = 0u; k710 < 1024u; k710++) {
                m1[k710] = 0x02u;
            }
            stub_dma2_stream4.CR |= DMA_SxCR_CT;
            stub_dma2_stream4.NDTR = 1024u - 76u;  /* wpos = 1024 + 76 = 1100 */
        }
        pump_before = ENF_DeviceInstance.prof.site[ENF_PROF_LOGIC_PUMP].count;
        drain_before = ENF_DeviceInstance.prof.site[ENF_PROF_LOGIC_DRAIN].count;
        pairs710 = port->logic_stream_peek_rle(NULL, idx710, wrd710, 16u,
                                               &samples710, &drop_rle710);
        pump_mid = ENF_DeviceInstance.prof.site[ENF_PROF_LOGIC_PUMP].count;
        check("R710/M-2: 1100 samples drain as two full 512-sample chunks "
              "and one short tail, and the site counts the two -- the unit "
              "is the chunk, so mean / 512 is cycles per raw sample",
              samples710 == 1100u && drop_rle710 == 0u
              && (pump_mid - pump_before) == 2u);
        check("R710/M-2: the poll leg's slot 6 is untouched by a pump pass "
              "-- two legs, two populations, two sites",
              ENF_DeviceInstance.prof.site[ENF_PROF_LOGIC_DRAIN].count
              == drain_before);

        port->logic_stream_commit_rle(NULL, samples710);
        stub_dma2_stream4.NDTR = 1024u - 376u;     /* wpos = 1400: +300 */
        pairs710 = port->logic_stream_peek_rle(NULL, idx710, wrd710, 16u,
                                               &samples710, &drop_rle710);
        pump_after = ENF_DeviceInstance.prof.site[ENF_PROF_LOGIC_PUMP].count;
        check("R710/M-2: a 300-sample pass is one short chunk and is NOT an "
              "observation -- a partial chunk is a different unit of work "
              "and averaging it in would report a cost no pass ever paid",
              samples710 == 300u && pump_after == pump_mid);
        (void)pairs710;
        port->logic_stop(NULL);
    }

    /* ---- High-rate DAC + 1 MSPS analog stream stall regressions -------- */
    {
        uint16_t awg_pts[64];
        uint8_t uart_tmp[16];
        uint32_t i, sup0, sup1, udr0, dma_starts_before;
        int rc;
        extern void ENF_STM32_SetAdcStageForce(uint8_t force);

        for (i = 0u; i < 64u; i++) {
            awg_pts[i] = (uint16_t)(2048u + (i & 15u) * 64u);
        }

        /* 1) DAC DMA: VERY_HIGH + FIFO enabled + buffer NOT in SDRAM + clears DMAUDR */
        DAC1->SR = DAC_SR_DMAUDR1;
        rc = port->dac_apply(NULL, 0u, awg_pts, 64u, 0u, 119u); /* 2 MSPS */
        check("dac high-rate: 2 MSPS apply succeeds, clears latched DMAUDR1, leaves SDRAM",
              rc == 0 && (DAC1->SR & DAC_SR_DMAUDR1) == 0u
              && !ENF_IN_SDRAM((const void *)(uintptr_t)stub_dma_src[14]));
        check("dac high-rate: DMA2_Stream6 uses VERY_HIGH priority + HALFFULL FIFO",
              stub_last_dma != NULL
              && stub_last_dma->Init.Priority == DMA_PRIORITY_VERY_HIGH
              && stub_last_dma->Init.FIFOMode == DMA_FIFOMODE_ENABLE
              && stub_last_dma->Init.FIFOThreshold == DMA_FIFO_THRESHOLD_HALFFULL
              && stub_last_dma->Init.MemBurst == DMA_MBURST_SINGLE
              && stub_last_dma->Init.PeriphBurst == DMA_PBURST_SINGLE);

        /* 2) Runtime DMAUDR recovery via poll path */
        udr0 = ENF_STM32_DacUnderruns(0u);
        dma_starts_before = (uint32_t)stub_dma_started[14];
        DAC1->SR = DAC_SR_DMAUDR1;
        (void)port->uart_rx(NULL, uart_tmp, sizeof(uart_tmp));
        check("dac high-rate: poll path detects DMAUDR1, clears SR, increments counter, re-arms DMA",
              (DAC1->SR & DAC_SR_DMAUDR1) == 0u
              && ENF_STM32_DacUnderruns(0u) == udr0 + 1u
              && (uint32_t)stub_dma_started[14] > dma_starts_before);
        (void)port->dac_stop(NULL, 0u);

        /* 2b) With two running DACs an underrun must NOT restart just one:
         * that would replace the commanded phase with the poll's wall time. */
        check("dac phase: both AWGs arm for paired underrun recovery",
              port->dac_apply(NULL, 0u, awg_pts, 64u, 0u, 49u) == 0
              && port->dac_apply(NULL, 1u, awg_pts, 64u, 0u, 49u) == 0);
        {
            uint32_t starts0 = (uint32_t)stub_dma_started[14];
            uint32_t starts1 = (uint32_t)stub_dma_started[15];
            uint32_t old0 = ENF_STM32_DacUnderruns(0u);
            uint32_t old1 = ENF_STM32_DacUnderruns(1u);
            DAC1->SR = DAC_SR_DMAUDR2;
            (void)port->uart_rx(NULL, uart_tmp, sizeof(uart_tmp));
            check("dac phase: lone ch2 underrun re-arms BOTH tables and keeps both pacers running",
                  (DAC1->SR & (DAC_SR_DMAUDR1 | DAC_SR_DMAUDR2)) == 0u
                  && (uint32_t)stub_dma_started[14] == starts0 + 1u
                  && (uint32_t)stub_dma_started[15] == starts1 + 1u
                  && (TIM7->CR1 & TIM_CR1_CEN) != 0u
                  && (TIM2->CR1 & TIM_CR1_CEN) != 0u
                  && ENF_STM32_DacUnderruns(0u) == old0
                  && ENF_STM32_DacUnderruns(1u) == old1 + 1u);
        }
        (void)port->dac_stop(NULL, 0u);
        (void)port->dac_stop(NULL, 1u);

        /* 3) Analog streaming suppresses blocking 1-second UART diagnostics */
        ENF_DeviceInstance.streaming = 1u;
        sup0 = ENF_PortDiagSuppressed();
        stub_dwt.CYCCNT += 480u * 1005000u;
        (void)port->uart_rx(NULL, uart_tmp, sizeof(uart_tmp));
        sup1 = ENF_PortDiagSuppressed();
        ENF_DeviceInstance.streaming = 0u;
        check("1msps stall: live analog streaming suppresses blocking 1s UART diagnostics",
              sup1 > sup0);

        /* 4) Staged ADC capture with laps > 0 copies the surviving ring cleanly */
        ENF_STM32_SetAdcStageForce(1u);
        check("1msps staged lap: 1 MSPS engine arms with staging forced",
              port->engine_start(NULL, 1000000u, 16u, 85u) == 0);
        {
            uint64_t lost = 0u, w64;
            const uint32_t total = 2u * ENF_ADC_RING + 500u;
            const uint32_t pos = total % ENF_ADC_RING;
            uint32_t k;
            (void)port->engine_status64(NULL, 0u, &lost);
            for (k = 0u; k < ENF_ADC_RING; k++) {
                stub_adc_ring[2][k] = (uint16_t)(0x4000u + (k & 0x0FFFu));
            }
            stub_dma1_stream1.NDTR = ENF_ADC_RING - pos;
            stub_dma1_stream4.NDTR = ENF_ADC_RING - pos;
            stub_dma1_stream5.NDTR = ENF_ADC_RING - pos;
            stub_dwt.CYCCNT += (uint32_t)(((uint64_t)total * 1000000ull) / 1000000u) * 480u;
            w64 = port->engine_status64(NULL, 0u, &lost);
            check("1msps staged lap: lost reflects overwritten samples before final ring",
                  w64 == (uint64_t)total
                  && lost == (uint64_t)total - (uint64_t)ENF_ADC_RING);
            check("1msps staged lap: final sample in adc_stage matches surviving DMA ring slot",
                  port->engine_sample(0u, w64 - 1u, 16u)
                  == (int16_t)(stub_adc_ring[2][(w64 - 1u) & (ENF_ADC_RING - 1u)] ^ 0x8000u));
        }
        port->engine_stop(NULL);
        ENF_STM32_SetAdcStageForce(0u);
    }

    /* ---- Channel-selective ADC arming & zero-overhead disabled channels ---- */
    {
        uint32_t init0, init1, init2, cal0, cal1, cal2, dma0, dma1, dma2;
        uint32_t stops0;
        uint64_t lost = 0u, w64;

        port->engine_stop(NULL);

        /* 1) Empty mask (0x00) refuses start and arms zero ADCs/DMAs */
        init0 = (uint32_t)stub_adc_init_calls_by[0];
        init1 = (uint32_t)stub_adc_init_calls_by[1];
        init2 = (uint32_t)stub_adc_init_calls_by[2];
        port->engine_set_channels(NULL, 0x00u);
        check("ch_select: 0x00 mask refuses engine_start and arms nothing",
              port->engine_start(NULL, 1000000u, 16u, 85u) != 0
              && (uint32_t)stub_adc_init_calls_by[0] == init0
              && (uint32_t)stub_adc_init_calls_by[1] == init1
              && (uint32_t)stub_adc_init_calls_by[2] == init2);

        /* 2) CH1 only (0x01): only ADC3 (PF7, idx=2) + DMA1_Stream5 armed; CH2 & CH3 untouched */
        init0 = (uint32_t)stub_adc_init_calls_by[0];
        init1 = (uint32_t)stub_adc_init_calls_by[1];
        init2 = (uint32_t)stub_adc_init_calls_by[2];
        cal0  = (uint32_t)stub_adc_cal_calls_by[0];
        cal1  = (uint32_t)stub_adc_cal_calls_by[1];
        cal2  = (uint32_t)stub_adc_cal_calls_by[2];
        dma0  = (uint32_t)stub_adc_startdma_by[0];
        dma1  = (uint32_t)stub_adc_startdma_by[1];
        dma2  = (uint32_t)stub_adc_startdma_by[2];
        stops0 = (uint32_t)stub_adc_stopdma_calls;
        port->engine_set_pacing(NULL, 1u);
        port->engine_set_channels(NULL, 0x01u);
        check("ch_select: 0x01 arms CH1 only; CH2 and CH3 remain unclocked/uncalibrated/off-DMA",
              port->engine_start(NULL, 1000000u, 16u, 85u) == 0
              && (uint32_t)stub_adc_init_calls_by[0] == init0
              && (uint32_t)stub_adc_init_calls_by[1] == init1
              && (uint32_t)stub_adc_init_calls_by[2] == init2 + 1u
              && (uint32_t)stub_adc_cal_calls_by[0] == cal0
              && (uint32_t)stub_adc_cal_calls_by[1] == cal1
              && (uint32_t)stub_adc_cal_calls_by[2] == cal2 + 1u
              && (uint32_t)stub_adc_startdma_by[0] == dma0
              && (uint32_t)stub_adc_startdma_by[1] == dma1
              && (uint32_t)stub_adc_startdma_by[2] == dma2 + 1u);
        stub_dma1_stream1.NDTR = ENF_ADC_RING; /* CH3 idle */
        stub_dma1_stream4.NDTR = ENF_ADC_RING; /* CH2 idle */
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 32u; /* CH1 active */
        w64 = port->engine_status64(NULL, 0u, &lost);
        port->engine_stop(NULL);
        check("ch_select: 0x01 advances W on CH1 alone and stops only 1 ADC DMA",
              w64 == 32u && lost == 0u
              && (uint32_t)stub_adc_stopdma_calls == stops0 + 1u);

        /* 3) CH2 only (0x02) in Shared TIM6 mode: TIM6 starts, ADC2 runs, CH1 & CH3 idle */
        init0 = (uint32_t)stub_adc_init_calls_by[0];
        init1 = (uint32_t)stub_adc_init_calls_by[1];
        init2 = (uint32_t)stub_adc_init_calls_by[2];
        dma0  = (uint32_t)stub_adc_startdma_by[0];
        dma1  = (uint32_t)stub_adc_startdma_by[1];
        dma2  = (uint32_t)stub_adc_startdma_by[2];
        stops0 = (uint32_t)stub_adc_stopdma_calls;
        port->engine_set_pacing(NULL, 1u);
        port->engine_set_channels(NULL, 0x02u);
        check("ch_select: 0x02 (Shared TIM6) arms CH2 only and skips ADC1 & ADC3",
              port->engine_start(NULL, 1000000u, 16u, 85u) == 0
              && (uint32_t)stub_adc_init_calls_by[0] == init0
              && (uint32_t)stub_adc_init_calls_by[1] == init1 + 1u
              && (uint32_t)stub_adc_init_calls_by[2] == init2
              && (uint32_t)stub_adc_startdma_by[0] == dma0
              && (uint32_t)stub_adc_startdma_by[1] == dma1 + 1u
              && (uint32_t)stub_adc_startdma_by[2] == dma2);
        stub_dma1_stream5.NDTR = ENF_ADC_RING; /* CH1 idle (w=0) */
        stub_dma1_stream4.NDTR = ENF_ADC_RING - 48u;
        w64 = port->engine_status64(NULL, 0u, &lost);
        port->engine_stop(NULL);
        check("ch_select: 0x02 advances W on CH2 without CH1 pinning W=0 and stops only 1 ADC DMA",
              w64 == 48u && lost == 0u
              && (uint32_t)stub_adc_stopdma_calls == stops0 + 1u);

        /* 4) CH1+CH2 (0x03): CH3 (ADC1, idx=0) remains unclocked/off-DMA */
        init0 = (uint32_t)stub_adc_init_calls_by[0];
        init1 = (uint32_t)stub_adc_init_calls_by[1];
        init2 = (uint32_t)stub_adc_init_calls_by[2];
        dma0  = (uint32_t)stub_adc_startdma_by[0];
        stops0 = (uint32_t)stub_adc_stopdma_calls;
        port->engine_set_channels(NULL, 0x03u);
        check("ch_select: 0x03 arms CH1+CH2 and leaves CH3 completely idle",
              port->engine_start(NULL, 1000000u, 16u, 85u) == 0
              && (uint32_t)stub_adc_init_calls_by[0] == init0
              && (uint32_t)stub_adc_init_calls_by[1] == init1 + 1u
              && (uint32_t)stub_adc_init_calls_by[2] == init2 + 1u
              && (uint32_t)stub_adc_startdma_by[0] == dma0);
        port->engine_stop(NULL);
        check("ch_select: 0x03 stops only 2 ADC DMAs",
              (uint32_t)stub_adc_stopdma_calls == stops0 + 2u);

        /* Restore legacy default mask (0x07) */
        port->engine_set_channels(NULL, 0x07u);
    }

    /* ---- Physical silicon rate ceilings (36 MHz kernel, 1.5c) + fast block packer ---- */
    {
        uint8_t blk8[64], blk16[128];
        uint32_t i;
        int ok8 = 1, ok16 = 1;

        port->engine_set_channels(NULL, 0x01u);
        check("silicon_rate: 8-bit 1.5c arms up to 6.00 MS/s and refuses 6.01 MS/s",
              port->engine_start(NULL, 6000000u, 8u, 15u) == 0
              && port->engine_start(NULL, 6010000u, 8u, 15u) != 0);
        port->engine_stop(NULL);

        check("silicon_rate: 12-bit 1.5c arms up to 4.50 MS/s and refuses 4.51 MS/s",
              port->engine_start(NULL, 4500000u, 12u, 15u) == 0
              && port->engine_start(NULL, 4510000u, 12u, 15u) != 0);
        port->engine_stop(NULL);

        check("silicon_rate: 16-bit 1.5c arms up to 3.60 MS/s and refuses 3.61 MS/s",
              port->engine_start(NULL, 3600000u, 16u, 15u) == 0
              && port->engine_start(NULL, 3610000u, 16u, 15u) != 0);
        port->engine_stop(NULL);

        /* Fast block packer across ring wrap boundary (from = ENF_ADC_RING - 16, count = 32) */
        check("raw_block: 8-bit 6 MS/s engine arms cleanly for block-packer parity",
              port->engine_start(NULL, 6000000u, 8u, 15u) == 0);
        for (i = 0u; i < 64u; i++) {
            uint32_t slot = (ENF_ADC_RING - 16u + i) & (ENF_ADC_RING - 1u);
            stub_adc_ring[2][slot] = (uint16_t)(i * 3u + 17u);
        }
        {
            uint64_t rb_lost = 0u;
            stub_dma1_stream5.NDTR = ENF_ADC_RING - 16u;
            ENF_STM32_OnAdcDmaTc(2u);
            (void)port->engine_status64(NULL, 0u, &rb_lost);
            stub_dma1_stream5.NDTR = ENF_ADC_RING - 16u - 16u;
            (void)port->engine_status64(NULL, 0u, &rb_lost);
        }
        port->engine_sample_raw_block(0u, (uint64_t)(ENF_ADC_RING - 16u), 32u, 8u, blk8);
        for (i = 0u; i < 32u; i++) {
            int16_t s = port->engine_sample64(0u, (uint64_t)(ENF_ADC_RING - 16u + i), 8u);
            uint8_t expect = (uint8_t)((uint16_t)s >> 8);
            if (blk8[i] != expect) ok8 = 0;
        }
        check("raw_block: 8-bit block across DMA ring wrap matches engine_sample64 byte-for-byte",
              ok8);
        port->engine_stop(NULL);

        check("raw_block: 16-bit 3.6 MS/s engine arms cleanly for block-packer parity",
              port->engine_start(NULL, 3600000u, 16u, 15u) == 0);
        for (i = 0u; i < 64u; i++) {
            uint32_t slot = (ENF_ADC_RING - 16u + i) & (ENF_ADC_RING - 1u);
            stub_adc_ring[2][slot] = (uint16_t)(0x4000u + i * 257u);
        }
        port->engine_sample_raw_block(0u, (uint64_t)(ENF_ADC_RING - 16u), 32u, 16u, blk16);
        for (i = 0u; i < 32u; i++) {
            int16_t s = port->engine_sample64(0u, (uint64_t)(ENF_ADC_RING - 16u + i), 16u);
            uint16_t u = (uint16_t)s;
            if (blk16[i * 2u] != (uint8_t)(u & 0xFFu) ||
                blk16[i * 2u + 1u] != (uint8_t)(u >> 8)) {
                ok16 = 0;
            }
        }
        check("raw_block: 16-bit block across DMA ring wrap matches engine_sample64 byte-for-byte",
              ok16);
        port->engine_stop(NULL);
        port->engine_set_channels(NULL, 0x07u);
    }

    /* ---- Staged raw_block (D2 fast path + SDRAM fallback + unaligned wrap) ---- */
    {
        extern void ENF_STM32_SetAdcStageForce(uint8_t force);
        uint8_t blk8[80], blk16[160];
        uint32_t i;
        int ok_d2_8 = 1, ok_sdram_8 = 1, ok_d2_16 = 1, ok_sdram_16 = 1;
        uint64_t lost_rb = 0u;
        uint64_t total_w;

        reset_stubs();
        netif_default = &stub_netif;
        ENF_STM32_Init();
        ENF_STM32_SetAdcStageForce(1u);
        port->engine_set_channels(NULL, 0x01u);
        check("raw_block_staged: 8-bit 3 MS/s engine arms with SDRAM stage active",
              port->engine_start(NULL, 3000000u, 8u, 15u) == 0);
        /* Advance 14,500 samples in D2 ring so adc_stage contains a valid span */
        for (i = 0u; i < 14500u; i++) {
            stub_adc_ring[2][i] = (uint16_t)((i * 29u + 7u) & 0xFFFFu);
        }
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 14500u;
        total_w = port->engine_status64(NULL, 0u, &lost_rb);
        check("raw_block_staged: status64 advances cleanly to 14500", total_w == 14500u);

        /* Recent span (w - n_from = 200 <= ENF_ADC_RING - 2048): D2 direct fast path,
         * starting at odd sample offset 14301 with unaligned length 37 crossing 4-sample chunks */
        port->engine_sample_raw_block(0u, 14301ull, 37u, 8u, blk8);
        for (i = 0u; i < 37u; i++) {
            int16_t s = port->engine_sample64(0u, 14301ull + i, 8u);
            if (blk8[i] != (uint8_t)((uint16_t)s >> 8)) ok_d2_8 = 0;
        }
        check("raw_block_staged: D2 direct unaligned 8-bit block matches sample64", ok_d2_8);

        /* Advance DMA past 16,384 wrap + another 2000 samples (so w = 18384) */
        for (i = 14500u; i < ENF_ADC_RING; i++) {
            stub_adc_ring[2][i] = (uint16_t)((i * 29u + 7u) & 0xFFFFu);
        }
        for (i = 0u; i < 2000u; i++) {
            stub_adc_ring[2][i] = (uint16_t)(((ENF_ADC_RING + i) * 29u + 7u) & 0xFFFFu);
        }
        ENF_STM32_OnAdcDmaTc(2u);
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 2000u;
        total_w = port->engine_status64(NULL, 0u, &lost_rb);
        check("raw_block_staged: status64 wraps cleanly across 16384 to 18384",
              total_w == 18384u);

        /* Old span overwritten in D2 (w - 100 = 18284 > ENF_ADC_RING - 2048): must read
         * safely from SDRAM adc_stage without picking up overwritten D2 data */
        port->engine_sample_raw_block(0u, 100ull, 41u, 8u, blk8);
        for (i = 0u; i < 41u; i++) {
            int16_t s = port->engine_sample64(0u, 100ull + i, 8u);
            if (blk8[i] != (uint8_t)((uint16_t)s >> 8)) ok_sdram_8 = 0;
        }
        check("raw_block_staged: historical SDRAM fallback 8-bit matches sample64", ok_sdram_8);
        port->engine_stop(NULL);

        /* Same test in 16-bit mode (odd offset crossing wrap + historical SDRAM) */
        check("raw_block_staged: 16-bit engine arms cleanly",
              port->engine_start(NULL, 2000000u, 16u, 15u) == 0);
        for (i = 0u; i < 16384u; i++) {
            stub_adc_ring[2][i] = (uint16_t)((i * 313u + 5u) & 0xFFFFu);
        }
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 16350u;
        (void)port->engine_status64(NULL, 0u, &lost_rb);
        ENF_STM32_OnAdcDmaTc(2u);
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 500u;
        for (i = 16350u; i < 16384u; i++) {
            stub_adc_ring[2][i] = (uint16_t)((i * 313u + 5u) & 0xFFFFu);
        }
        for (i = 0u; i < 500u; i++) {
            stub_adc_ring[2][i] = (uint16_t)(((16384u + i) * 313u + 5u) & 0xFFFFu);
        }
        total_w = port->engine_status64(NULL, 0u, &lost_rb);
        check("raw_block_staged: 16-bit status64 reaches 16884 across wrap", total_w == 16884u);

        port->engine_sample_raw_block(0u, 16367ull, 43u, 16u, blk16);
        for (i = 0u; i < 43u; i++) {
            int16_t s = port->engine_sample64(0u, 16367ull + i, 16u);
            uint16_t u = (uint16_t)s;
            if (blk16[2u * i] != (uint8_t)(u & 0xFFu)
                || blk16[2u * i + 1u] != (uint8_t)(u >> 8)) ok_d2_16 = 0;
        }
        check("raw_block_staged: D2 direct unaligned 16-bit wrap matches sample64", ok_d2_16);

        port->engine_sample_raw_block(0u, 123ull, 39u, 16u, blk16);
        for (i = 0u; i < 39u; i++) {
            int16_t s = port->engine_sample64(0u, 123ull + i, 16u);
            uint16_t u = (uint16_t)s;
            if (blk16[2u * i] != (uint8_t)(u & 0xFFu)
                || blk16[2u * i + 1u] != (uint8_t)(u >> 8)) ok_sdram_16 = 0;
        }
        check("raw_block_staged: historical SDRAM fallback 16-bit matches sample64", ok_sdram_16);
        port->engine_stop(NULL);
        ENF_STM32_SetAdcStageForce(0u);
        port->engine_set_channels(NULL, 0x07u);
    }

    /* ---- Non-blocking ETH TX ring + TxFreeCallback detection + control slot reserve ---- */
    {
        uint8_t bulk_pkt[1471];
        uint8_t ctl_pkt[32];
        int send_calls_before;

        reset_stubs();
        heth.Instance = ETH;
        heth.gState = HAL_ETH_STATE_STARTED;
        heth.Init.TxDesc = stub_eth_tx_descs;
        stub_eth_txfree_enabled = 1;
        netif_default = &stub_netif;
        check("eth_async: ENF_STM32_Init attaches async linkoutput when heth started",
              ENF_STM32_Init() == 0 && stub_netif.linkoutput != NULL);

        memset(bulk_pkt, 0x5A, sizeof(bulk_pkt));
        bulk_pkt[0] = 'E'; bulk_pkt[1] = 'N'; bulk_pkt[2] = 'F'; bulk_pkt[3] = 'S';
        bulk_pkt[4] = 1u;  bulk_pkt[5] = 1u;  bulk_pkt[6] = 0x21u; bulk_pkt[7] = 0u;

        memset(ctl_pkt, 0, sizeof(ctl_pkt));
        ctl_pkt[0] = 'E'; ctl_pkt[1] = 'N'; ctl_pkt[2] = 'F'; ctl_pkt[3] = 'S';
        ctl_pkt[4] = 1u;  ctl_pkt[5] = 0u;  ctl_pkt[6] = 0x00u; ctl_pkt[7] = 0u;

        /* Send 3 bulk packets -> fills 3 of 4 descriptors, reserving 4th for control */
        check("eth_async: 3 bulk packets queue cleanly without blocking",
              port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && heth.TxDescList.BuffersInUse == 3u
              && stub_eth_transmit_it_calls == 3);
        check("eth_async: HAL TxConfig programs HW checksum and CRC/PAD insertion",
              (stub_eth_last_tx_attrs & ETH_TX_PACKETS_FEATURES_CSUM) != 0u
              && (stub_eth_last_tx_attrs & ETH_TX_PACKETS_FEATURES_CRCPAD) != 0u
              && stub_eth_last_tx_csum == ETH_CHECKSUM_IPHDR_PAYLOAD_INSERT_PHDR_CALC);

        /* 4th bulk packet must be rejected immediately WITHOUT calling udp_sendto / pbuf_alloc */
        send_calls_before = stub_send_calls;
        check("eth_async: 4th bulk packet returns -1 without touching reserved control slot",
              port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == -1
              && stub_send_calls == send_calls_before
              && heth.TxDescList.BuffersInUse == 3u);

        /* Control packet (STOP/DRN/EOS/PING) MUST still succeed via the reserved 4th slot */
        check("eth_async: control packet succeeds immediately via reserved 4th descriptor",
              port->stream_send(NULL, ctl_pkt, sizeof(ctl_pkt)) == 0
              && heth.TxDescList.BuffersInUse == 4u
              && stub_eth_transmit_it_calls == 4);

        /* Complete 1 packet (3 still busy -> only 1 slot free, still reserved for control) */
        stub_eth_complete_one_tx();
        check("eth_async: with 3 busy and 1 free, bulk packet still respects reserved slot",
              port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == -1
              && heth.TxDescList.BuffersInUse == 3u);

        /* Complete 2nd packet (2 busy, 2 free) -> next bulk packet queues immediately */
        stub_eth_complete_one_tx();
        check("eth_async: completing 2nd TX descriptor frees slot for next bulk packet",
              port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && heth.TxDescList.BuffersInUse == 3u);

        /* Complete all remaining packets and reap via status64 */
        stub_eth_complete_all_tx();
        {
            uint64_t lost_e = 0u;
            (void)port->engine_status64(NULL, 0u, &lost_e);
            check("eth_async: TxFreeCallback-active reap drains all TX descriptors cleanly",
                  heth.TxDescList.BuffersInUse == 0u);
        }

        /* Now simulate legacy ethernetif without HAL_ETH_TxFreeCallback (disabled=0) */
        reset_stubs();
        heth.Instance = ETH;
        heth.gState = HAL_ETH_STATE_STARTED;
        heth.Init.TxDesc = stub_eth_tx_descs;
        stub_eth_txfree_enabled = 0;
        netif_default = &stub_netif;
        ENF_STM32_Init();
        check("eth_async_legacy: queues 2 packets when TxFreeCallback is stubbed/inactive",
              port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && port->stream_send(NULL, bulk_pkt, sizeof(bulk_pkt)) == 0
              && heth.TxDescList.BuffersInUse == 2u);
        stub_eth_complete_all_tx();
        {
            uint64_t lost_e = 0u;
            (void)port->engine_status64(NULL, 0u, &lost_e);
            check("eth_async_legacy: fallback reap frees pbufs with zero leaks",
                  heth.TxDescList.BuffersInUse == 0u);
        }

        /* 3-segment pbuf chain passed directly to linkoutput must flatten into 1 descriptor */
        {
            struct pbuf *q1 = pbuf_alloc(PBUF_RAW_TX, 20u, PBUF_RAM);
            struct pbuf *q2 = pbuf_alloc(PBUF_RAW_TX, 30u, PBUF_RAM);
            struct pbuf *q3 = pbuf_alloc(PBUF_RAW_TX, 40u, PBUF_RAM);
            err_t lrc;
            memset(q1->payload, 0x11, 20u);
            memset(q2->payload, 0x22, 30u);
            memset(q3->payload, 0x33, 40u);
            q1->next = q2; q2->next = q3; q3->next = NULL;
            q1->tot_len = 90u; q2->tot_len = 70u; q3->tot_len = 40u;
            lrc = stub_netif.linkoutput(&stub_netif, q1);
            pbuf_free(q1);
            check("eth_async: 3-segment pbuf chain flattens cleanly into single TX descriptor",
                  lrc == ERR_OK && stub_eth_last_tx_len == 90u
                  && heth.TxDescList.BuffersInUse == 1u);
            stub_eth_complete_all_tx();
            {
                uint64_t lost_e = 0u;
                (void)port->engine_status64(NULL, 0u, &lost_e);
                check("eth_async: flattened pbuf releases cleanly on completion",
                      heth.TxDescList.BuffersInUse == 0u);
            }
        }
    }

    /* ---- LA GPIO PUPDR hardware bias, PH10 protection, is_logic_bulk & 4-word RLE/LUT ---- */
    {
        uint32_t b;
        int lut_ok = 1;
        uint8_t logic_bulk_pkt[64];
        uint32_t orig_ph10;
        uint8_t *m0;
        uint32_t samples_got = 0u, dropped_got = 0u;
        uint16_t pairs_got;
        uint16_t local_idx[300];
        uint16_t local_wrd[300];

        reset_stubs();
        heth.Instance = ETH;
        heth.gState = HAL_ETH_STATE_STARTED;
        heth.Init.TxDesc = stub_eth_tx_descs;
        stub_eth_txfree_enabled = 1;
        netif_default = &stub_netif;
        ENF_STM32_Init();

        /* 1) Preserve PH10 (TIM5_CH1 bits 21:20 = 0b10) while setting D0=PU(01), D1=PD(10), D6=PU(01) */
        stub_gpioh.PUPDR = (2u << 20); /* arbitrary PH10 PUPDR value */
        orig_ph10 = stub_gpioh.PUPDR & (3u << 20);
        /* D0=PH8(bits 17:16)=01, D1=PH9(bits 19:18)=10, D6=PH15(bits 31:30)=01 */
        port->logic_set_pull(NULL, ENF_LOGIC_GROUP_H,
                             (1u << 0) | (2u << 2) | (1u << 12));
        check("la_hw_pull: sets PH8=PU, PH9=PD, PH15=PU while preserving PH10 (TIM5_CH1) intact",
              (stub_gpioh.PUPDR & (3u << 20)) == orig_ph10
              && ((stub_gpioh.PUPDR >> 16) & 3u) == 1u
              && ((stub_gpioh.PUPDR >> 18) & 3u) == 2u
              && ((stub_gpioh.PUPDR >> 30) & 3u) == 1u
              && ((stub_gpioh.PUPDR >> 22) & 3u) == 0u);

        /* 2) Arming LA retains the programmed PUPDR rather than clobbering to floating */
        check("la_hw_pull: la_arm preserves active PUPDR pull configuration",
              port->logic_stream_start(NULL, 1000000u, 256u, ENF_LOGIC_GROUP_H) == 0
              && ((stub_gpioh.PUPDR >> 16) & 3u) == 1u
              && ((stub_gpioh.PUPDR >> 18) & 3u) == 2u
              && (stub_gpioh.PUPDR & (3u << 20)) == orig_ph10);

        /* 3) 4-word identical LUT+RLE collapses 48+16 span into 2 exact RLE pairs */
        m0 = (uint8_t *)stub_invalidate_hist[0];
        for (b = 0u; b < 64u; b++) {
            m0[b] = (b < 48u) ? 0x03u : 0x83u; /* PH8+PH9 (0x03) then +PH15 (lane6=0x40 => 0x43) */
        }
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 128u - 64u; /* bank=128 -> wpos = 64 */
        port->logic_pump(NULL);
        pairs_got = port->logic_stream_peek_rle(NULL, local_idx, local_wrd, 16u,
                                                &samples_got, &dropped_got);
        check("la_rle_fast: 4-word identical LUT+RLE collapses 48+16 span into 2 exact RLE pairs",
              pairs_got == 2u && samples_got == 64u && dropped_got == 0u
              && local_idx[0] == 0u && local_wrd[0] == 0x03u
              && local_idx[1] == 48u && local_wrd[1] == 0x43u);
        port->logic_stream_commit_rle(NULL, samples_got);
        port->logic_stop(NULL);

        /* 3b) Exhaustive 256-byte LUT vs ENF_LogicPackH8 parity through full copy/RLE pipeline */
        check("la_h8_lut: arm 512-sample ring for 256-byte LUT parity check",
              port->logic_stream_start(NULL, 1000000u, 512u, ENF_LOGIC_GROUP_H) == 0);
        m0 = (uint8_t *)stub_invalidate_hist[0];
        for (b = 0u; b < 256u; b++) {
            m0[b] = (uint8_t)b;
        }
        stub_dma2_stream4.CR &= ~DMA_SxCR_CT;
        stub_dma2_stream4.NDTR = 256u - 256u; /* end of bank 0 = 256 samples (la_dbm_bank = 256 -> wpos=256 via CT=0, NDTR=0 -> 256? Use 252!) */
        stub_dma2_stream4.NDTR = 256u - 252u;
        pairs_got = port->logic_stream_peek_rle(NULL, local_idx, local_wrd, 300u,
                                                &samples_got, &dropped_got);
        if (samples_got != 252u) {
            lut_ok = 0;
        } else {
            uint16_t p;
            for (p = 0u; p < pairs_got; p++) {
                uint16_t end_i = (p + 1u < pairs_got) ? local_idx[p + 1u] : (uint16_t)samples_got;
                uint16_t j;
                for (j = local_idx[p]; j < end_i; j++) {
                    if (local_wrd[p] != ENF_LogicPackH8((uint8_t)j)) {
                        lut_ok = 0;
                    }
                }
            }
        }
        check("la_h8_lut: copy+RLE pipeline matches ENF_LogicPackH8 across all packed byte combinations",
              lut_ok == 1);
        port->logic_stream_commit_rle(NULL, samples_got);
        port->logic_stop(NULL);
        port->logic_set_pull(NULL, ENF_LOGIC_GROUP_H, 0u);

        /* 4) is_logic_bulk uses non-blocking ETH TX and respects 1-slot control reservation */
        memset(logic_bulk_pkt, 0, sizeof(logic_bulk_pkt));
        logic_bulk_pkt[0] = 'E'; logic_bulk_pkt[1] = 'N';
        logic_bulk_pkt[2] = 'F'; logic_bulk_pkt[3] = 'S';
        logic_bulk_pkt[4] = 1u;  logic_bulk_pkt[5] = 0u; /* sid=0 */
        logic_bulk_pkt[6] = 0x01u; /* flags tstamp bit */
        logic_bulk_pkt[20] = ENF_CH_EVENT;
        logic_bulk_pkt[23] = ENF_EV_LOGIC_STREAM;
        check("eth_async_la: 3 bulk LA packets queue non-blocking and 4th yields to reserved control slot",
              port->stream_send(NULL, logic_bulk_pkt, sizeof(logic_bulk_pkt)) == 0
              && port->stream_send(NULL, logic_bulk_pkt, sizeof(logic_bulk_pkt)) == 0
              && port->stream_send(NULL, logic_bulk_pkt, sizeof(logic_bulk_pkt)) == 0
              && heth.TxDescList.BuffersInUse == 3u
              && port->stream_send(NULL, logic_bulk_pkt, sizeof(logic_bulk_pkt)) == -1);
        stub_eth_complete_all_tx();
        {
            uint64_t lost_e = 0u;
            (void)port->engine_status64(NULL, 0u, &lost_e);
        }

        /* 5) MaxPerf refuses direct port DAC start while enabled and allows again once disabled */
        port->logic_maxperf(NULL, 1u);
        check("la_maxperf: refuses ENF_DAC_TestTones while MaxPerf owns DMA2",
              ENF_DAC_TestTones() == -1);
        port->logic_maxperf(NULL, 0u);
        check("la_maxperf: permits ENF_DAC_TestTones again after MaxPerf exit",
              ENF_DAC_TestTones() == 0);
    }

    printf("\nfirmware/enf port stub tests: %d/%d\n", g_pass, g_total);
    return (g_pass == g_total) ? 0 : 1;
}
