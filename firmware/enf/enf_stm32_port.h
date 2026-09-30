/*
 * enf_stm32_port.h — the STM32H743 + lwIP adapter for the ENF library.
 *
 * THE ONLY FILE in firmware/enf/ that touches HAL or lwIP (static check
 * #95 enforces it): the library itself stays pure portable C. ENF passes
 * his handles in here; the library never sees them.
 *
 * Bring-up (all called from main.c USER CODE blocks — see README.md):
 *   ENF_STM32_Init();                 after MX_LWIP_Init()
 *   port = ENF_STM32_Port();          the ENF_Port for ENF_Init
 *
 * The adapter never references Cube-generated globals (no gnetif — that
 * symbol is not declared in any header): the netif is found through lwIP's
 * own registry (netif_default / netif_list). The whole file is ALSO
 * type-checked on the host against the fake headers in tests/stubs/
 * (tests/run.sh, test_port_stub) — the R243a lesson: a board-only file
 * still gets compiled before it reaches the board.
 */

#ifndef ENF_STM32_PORT_H
#define ENF_STM32_PORT_H

#include "enf.h"

#ifdef __cplusplus
extern "C" {
#endif

/* Create the UDP socket, start the UART DMA reception, start the µs clock.
 * Call once after MX_LWIP_Init() + MX_USART1_UART_Init(). */
int ENF_STM32_Init(void);

/* PHY hardware reset (LAN8720A nRST on PB10): LOW 500 ms -> HIGH -> 2 s
 * boot wait. Call BEFORE MX_LWIP_Init() — the proven bring-up order (the
 * T2_TestLwIP recipe, R243b). Returns 0. */
int ENF_STM32_PhyReset(void);

/* P1b bring-up scaffolding (R247 — NOT protocol; the R211 protocol DAC
 * replaces it later): start the two analog test tones so the ADC has a
 * reference without a signal generator. PA4 = DAC1_OUT1 -> 50 Hz sine,
 * PA5 = DAC1_OUT2 -> 100 Hz sine (both ~2.81 Vpp at VDDA 3.3 V, output
 * buffer ON). Wire PA4 (or PA5) -> PA3 with one jumper and capture.
 * Idempotent; returns 0 on success, -1 if a DMA1 stream2/3 or the DAC is
 * already owned by someone else (and prints a "DBG dac: REFUSED" line so
 * a refused start is never silent again — the -p1b board round). On
 * success it prints a one-line boot self-report ("DBG dac: CR=... SR=...
 * DOR1=... DOR2=... S2=... S3=... TIM7...") — read it with the terminal
 * open: DOR1/DOR2 are the LIVE outputs, the S2/S3 cursors must have
 * stepped off 400/200. From -p1d the state is ALSO printed once per
 * second from the poll path (the boot line is missed whenever the
 * terminal opens after boot), and the capture tool echoes these lines
 * into its report — every capture run then answers by itself which
 * build is on the chip and what the DAC is doing. Call once from main.c USER CODE 2, after
 * ENF_STM32_Init(). ENF_DAC_TestTones_Stop() turns them off (e.g. to test
 * the finger-on-PA3 mains hum instead). */
int  ENF_DAC_TestTones(void);
void ENF_DAC_TestTones_Stop(void);

/* The port the library is wired to (valid after ENF_STM32_Init). */
const ENF_Port *ENF_STM32_Port(void);

/* The one ENF_Device instance (ENF_Init fills it). */
extern ENF_Device ENF_DeviceInstance;

#ifdef __cplusplus
}
#endif

#endif /* ENF_STM32_PORT_H */
