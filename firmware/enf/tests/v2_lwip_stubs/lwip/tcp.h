#ifndef TEST_LWIP_TCP_H
#define TEST_LWIP_TCP_H
#include <stdint.h>
typedef uint16_t u16_t;
typedef int8_t err_t;
#define ERR_OK 0
#define ERR_MEM -1
#define ERR_ABRT -13
#define ERR_CLSD -15
#define ERR_VAL -6
struct pbuf;
struct tcp_pcb;
typedef err_t (*tcp_recv_fn)(void*,struct tcp_pcb*,struct pbuf*,err_t);
typedef err_t (*tcp_sent_fn)(void*,struct tcp_pcb*,u16_t);
typedef err_t (*tcp_poll_fn)(void*,struct tcp_pcb*);
typedef void (*tcp_err_fn)(void*,err_t);
struct tcp_pcb { void *arg;tcp_recv_fn recv;tcp_sent_fn sent;tcp_poll_fn poll;tcp_err_fn err;
    u16_t sndbuf;unsigned aborted,recved,writes;uint8_t wire[4096];unsigned wire_len;const void *last_pointer;unsigned bad_flags;};
void tcp_arg(struct tcp_pcb*,void*);
void tcp_recv(struct tcp_pcb*,tcp_recv_fn);
void tcp_sent(struct tcp_pcb*,tcp_sent_fn);
void tcp_err(struct tcp_pcb*,tcp_err_fn);
void tcp_poll(struct tcp_pcb*,tcp_poll_fn,uint8_t);
u16_t tcp_sndbuf(struct tcp_pcb*);
err_t tcp_write(struct tcp_pcb*,const void*,u16_t,uint8_t);
err_t tcp_output(struct tcp_pcb*);
void tcp_recved(struct tcp_pcb*,u16_t);
void tcp_abort(struct tcp_pcb*);
#endif
