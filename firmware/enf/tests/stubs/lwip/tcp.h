/*
 * lwip/tcp.h — HOST-TEST STUB (lwIP 2.1 raw API shapes).
 */
#ifndef STUB_LWIP_TCP_H
#define STUB_LWIP_TCP_H

#include "lwip/arch.h"
#include "lwip/err.h"
#include "lwip/ip_addr.h"
#include "lwip/pbuf.h"

struct tcp_pcb;
typedef err_t (*tcp_accept_fn)(void *arg, struct tcp_pcb *newpcb, err_t err);
typedef err_t (*tcp_recv_fn)(void *arg, struct tcp_pcb *pcb,
                             struct pbuf *p, err_t err);
typedef void (*tcp_err_fn)(void *arg, err_t err);
typedef err_t (*tcp_poll_fn)(void *arg, struct tcp_pcb *pcb);

struct tcp_pcb {
    u16_t local_port;
    u16_t snd_buf;
    void *callback_arg;
    tcp_accept_fn accept;
    tcp_recv_fn recv;
    tcp_err_fn err;
    tcp_poll_fn poll;
    u8_t poll_interval;
    u8_t is_listen;
};

/* R282-round2: the production board's documented lwipopts.h sets TCP_SND_BUF
 * to 8192 (docs/ETH_BRINGUP.md Step 2b). The bench on af6a942 measured that
 * value AS the bulk-transfer ceiling (8192 B / 59 Mbps = 1.11 ms per
 * round-trip), so the port now REPORTS it in the TXBUF telemetry and this
 * constant lives HERE ONLY -- the port source must never re-declare it
 * (test_port_stub.c proves it does not). When the real lwipopts.h is raised,
 * this number and the documented block move together. */
#define TCP_SND_BUF 8192u
#define TCP_WND 8192u
#define TCP_WRITE_FLAG_COPY 0x01u

struct tcp_pcb *tcp_new(void);
err_t tcp_bind(struct tcp_pcb *pcb, const ip_addr_t *ipaddr, u16_t port);
struct tcp_pcb *tcp_listen(struct tcp_pcb *pcb);
void tcp_accept(struct tcp_pcb *pcb, tcp_accept_fn accept);
void tcp_arg(struct tcp_pcb *pcb, void *arg);
void tcp_recv(struct tcp_pcb *pcb, tcp_recv_fn recv);
void tcp_err(struct tcp_pcb *pcb, tcp_err_fn err);
void tcp_poll(struct tcp_pcb *pcb, tcp_poll_fn poll, u8_t interval);
void tcp_nagle_disable(struct tcp_pcb *pcb);
u16_t tcp_sndbuf(const struct tcp_pcb *pcb);
err_t tcp_write(struct tcp_pcb *pcb, const void *data, u16_t len, u8_t apiflags);
err_t tcp_output(struct tcp_pcb *pcb);
void tcp_recved(struct tcp_pcb *pcb, u16_t len);
err_t tcp_close(struct tcp_pcb *pcb);
void tcp_abort(struct tcp_pcb *pcb);

/* Test-only controls exposed by stub_impl.c. */
extern struct tcp_pcb *stub_tcp_listener;
extern struct tcp_pcb *stub_tcp_peer;
extern int stub_tcp_bind_calls;
extern u16_t stub_tcp_bind_port;
extern int stub_tcp_listen_calls;
extern int stub_tcp_accept_calls;
extern int stub_tcp_write_calls;
extern int stub_tcp_output_calls;
extern int stub_tcp_send_result;
extern int stub_tcp_output_result;
extern u16_t stub_tcp_sndbuf_bytes;
extern u8_t stub_tcp_sent_bytes[2048];
extern u16_t stub_tcp_sent_len;
int stub_tcp_accept_client(void);

#endif /* STUB_LWIP_TCP_H */
