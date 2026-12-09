# ENF OcsFFT — STM32H7 Ethernet Bring-Up (the complete recipe)

> **Born on the bench, 2026-09-29.** Five independent faults hid between
> "CubeMX project generated" and "the link is alive" — each one found with
> evidence, each one fixed, all verified on real hardware (ping green).
> Scope: **STM32H743 + LAN8720A (RMII) + lwIP raw API (NO_SYS=1)** — the
> same pattern applies to any H7 board with an external PHY.
>
> خلاصهٔ فارسی: پنج خطای مستقل پشت سر هم. اگر برد اترنت ندارد، از
> چک‌لیست زیر به ترتیب برو؛ علامت هر خطا جدول آخر است.

---

## THE CHECKLIST — do these in order, verify each step

### Step 0 — the Cube config (once) + verify the GENERATION

RMII pins (PA1 REF_CLK, PA2 MDIO, PA7 CRS_DV, PC1 MDC, PC4 RXD0,
PC5 RXD1, PB11 TX_EN, PG13 TXD0, PG14 TXD1) · ETH interrupt ON ·
**PB10 = GPIO output `ETH_RST`** (the PHY's nRST) · LWIP middleware ON ·
static IP, DHCP off · USART for the console.

⚠️ **Verify the generated code actually contains the pin map** — open the
project and search for `HAL_ETH_MspInit`. CubeMX sometimes fails to
generate it (it did for our v0.1 template): the pins never reach their
AF11 function and the link LEDs stay dark forever. If missing, either
regenerate or write it yourself in USER CODE 0 (clocks +
`__HAL_RCC_GPIOx_CLK_ENABLE` + the nine pins as `GPIO_MODE_AF_PP`,
`GPIO_SPEED_FREQ_VERY_HIGH`, `GPIO_AF11_ETH` + `HAL_NVIC_EnableIRQ`).

### Step 1 — the MPU region over D2 SRAM (CubeMX → CORTEX_M7)

One region: **Base `0x30000000`, 512 KB**, with EXACTLY:

| Field | Value | Why |
|---|---|---|
| Type Ext Field (TEX) | **Level 1** | Level 0 + not-shareable = **Strongly-Ordered** = device memory — **every unaligned access faults**. lwIP parses headers with naturally unaligned word reads → the first received frame raises a silent UNALIGNED HardFault. |
| Is Shareable | **Yes** | required with TEX1 for the coherent-DMA pattern |
| Is Cacheable | No | the ETH DMA descriptors/RX pool/heap live here |
| Is Bufferable | No | idem |

This is where `.RxDecripSection`/`.TxDecripSection`/`.Rx_PoolSection`
and the lwIP heap live — Normal non-cacheable memory, D-cache can stay
ON everywhere else. **The single most expensive trap of the whole
bring-up** (it hangs silently; see the toolkit below).

### Step 2 — `LWIP/Target/lwipopts.h` (two edits)

**(a) The heap pointer must not collide with the RX pool.** The
CubeMX default `LWIP_RAM_HEAP_POINTER 0x30004000` sits ~2.8 KB INSIDE
`.Rx_PoolSection` (ETH_RX_BUFFER_CNT × ~1552 B starting at
`0x300000C0` ends ≈ `0x300049C0`). First traffic corrupts the heap →
silent hang. Set:

```c
#define LWIP_RAM_HEAP_POINTER 0x30006000
```

**(b) The memory sizes block** — inside `/* USER CODE BEGIN 1 */` at the
end of the file (survives regeneration; the heap-pointer line does NOT —
re-apply it after every regen):

```c
/* R284: the window sizes below were 8192/8192 until this round, and 8192 was
 * not a generous default -- it WAS the bulk-transfer ceiling. 8192 bytes in
 * flight over the bench's measured ~1.1 ms round trip is ~59 Mbps, and three
 * channels at 2.4 MS/s RAW-8 with ~3% framing need ~59.3. Zero margin: the
 * stage filled at 2,875 samples/s of drift and the firmware stopped the ADC on
 * its own 3/4 retention mark (that stop is gone as of R284, but a ceiling is a
 * ceiling). 32 KiB over the same RTT is ~238 Mbps, i.e. 4x the load.
 *
 * In-flight bytes are not free: they are heap. MEM_SIZE carries the TCP
 * retransmission queue (TCP_SND_BUF), so it must grow with it, and
 * MEMP_NUM_TCP_SEG / TCP_SND_QUEUELEN must hold SND_BUF/TCP_MSS segments.
 * 32768/1460 = 23 segments in flight; 32 queue slots and 64 segments leave
 * the accounting non-tight. PBUF_POOL carries the RECEIVE path (control
 * commands), so it is raised with the MTU rate, not with the window.
 *
 * The firmware reports both numbers (TELEM TXBUF capacity + the boot line
 * "TCP window ..."), so a bench can prove from its own log which build it is
 * running instead of trusting this file. */
#define MEM_SIZE (48*1024)
#define MEMP_NUM_PBUF 32
#define MEMP_NUM_UDP_PCB 8
#define MEMP_NUM_TCP_PCB 24
#define MEMP_NUM_TCP_PCB_LISTEN 8
#define MEMP_NUM_TCP_SEG 64
#define MEMP_NUM_SYS_TIMEOUT 16
#define PBUF_POOL_SIZE 64
#define TCP_WND 32768
#define TCP_SND_BUF 32768
#define TCP_SND_QUEUELEN 32
#define TCP_MSS 1460
#define CHECKSUM_BY_HARDWARE 1
#define ARP_QUEUEING 1
```

**(c) the heap must actually hold the window.** `MEM_SIZE` is the pool that
`tcp_write(pcb, ..., TCP_WRITE_FLAG_COPY)` copies each record into until it is
ACKed, so it can never be smaller than `TCP_SND_BUF` — a 32 KiB window with a
16 KiB heap just moves the ceiling from the window to the heap. 48 KiB leaves
16 KiB of slack for pbufs and control. It is taken from RAM_D2 at
`LWIP_RAM_HEAP_POINTER` (step 2a): confirm on the map file that the heap's
48 KiB ends before the next RAM_D2 tenant, and keep the runtime print below —
it is the only thing that proves the layout on the actual board.

### Step 3 — `main.c` init order (USER CODE 2)

In CubeMX first: *Project Manager → Advanced Settings → LWIP →
uncheck "Generate Call Initialization"* (we call it ourselves, after
the PHY is alive). Then, in USER CODE 2, in THIS order:

```c
ENF_STM32_PhyReset();      /* or: nRST LOW 500 ms -> HIGH -> 2 s wait   */
MX_LWIP_Init();            /* configures MAC + lwIP (needs PHY's MDIO/REF_CLK) */
if (HAL_ETH_Start_IT(&heth) != HAL_OK) { Error_Handler(); }  /* starts the MAC+DMA — the app's job */
/* ... your stack/library init ... */
```

**Why the order:** while nRST is asserted the PHY outputs no REF_CLK
and ignores MDIO — every ETH access before the reset sequence is dead.
`MX_LWIP_Init` configures but never STARTS the MAC (bare-metal Cube
layout) — the start call is yours. And the PHY needs ~2 s after release
for its 25 MHz oscillator/PLL + auto-negotiation: do not shorten the
500/2000 ms constants.

### Step 4 — `while (1)` (USER CODE WHILE)

```c
while (1)
{
    MX_LWIP_Process();     /* EVERY iteration — the RX IRQ only QUEUES frames;
                              delivery to lwIP (ARP/ICMP/UDP answers) happens HERE */
    /* your polling (ENF_Poll, ...) */
}
```

Without it: LEDs ON, ping to the board times out (no ARP replies ever
sent).

### Step 5 — the PC side

Static IP **192.168.137.1 / 255.255.255.0** on the Ethernet adapter
(`ncpa.cpl`) · direct cable · link LEDs on both ends · firewall allows
your tool's UDP port.

### Step 6 — the smoke test

```
ping 192.168.137.2
```
Replies with TTL=255 → the whole stack (PHY → MAC → DMA → lwIP → ICMP)
is alive. THEN run the real tool.

---

## THE SEVEN TRAPS — symptom → cause → fix

| # | Symptom | Root cause | Fix |
|---|---|---|---|
| 1 | Link LEDs dark, nothing at all | ETH pin map never generated (no `HAL_ETH_MspInit` in the build) | Step 0 — verify the generation |
| 2 | Link LEDs dark | PHY never released from reset (nRST pin configured, never driven) | Step 3 — the reset sequence |
| 3 | LEDs ON, nothing works | MAC/DMA never started (`MX_LWIP_Init` does not start them) | Step 3 — `HAL_ETH_Start_IT` |
| 4 | LEDs ON, ping to board times out | `MX_LWIP_Process()` never called (RX IRQ queues, never delivers) | Step 4 |
| 5 | **Silent hang seconds after boot, console frozen, no error** | **D2 MPU region Strongly-Ordered (TEX0/not-shareable) → first frame's unaligned header read = HardFault → print-free `while(1)` handler, SysTick dead** | Step 1 — TEX Level 1 + Shareable |
| 6 | Silent hang / corruption on first traffic | lwIP heap inside the ETH RX pool (`0x30004000` default) | Step 2a |
| 7 | Works, then breaks after a Cube regen | Heap-pointer line is Cube-generated (no USER-CODE protection, no CubeMX setting) | Re-apply Step 2a after every regen |
| 8 | Everything green (ping!), but the app never sees commands/data a DMA writes into its buffer — silent, forever | **D-cache coherence**: the buffer sits in cacheable memory (e.g. `.bss` in AXI SRAM 0x24000000); the DMA writes main memory, the CPU keeps reading its STALE cache line | Invalidate before every CPU read (`SCB_InvalidateDCache_by_Addr`, buffer 32-byte aligned, size a multiple of 32) — or put the buffer in a non-cacheable MPU region (that's exactly why the lwIP heap + ETH descriptors live at 0x30000000). Applies to UART RX rings, ADC DMA buffers, SPI — ANY DMA-written buffer |

Traps 5, 6 and 8 are the cruel ones: **all three are completely
silent** — no fault print, no error, things just quietly don't work
(trap 8 even leaves ping green!). That's what the toolkit below is for.

---

## THE DEBUGGING TOOLKIT (reusable on any project)

### The fault printers (install FIRST on any new board)

Stock Cube fault handlers are `while(1)` with no output — a fault looks
exactly like a hang. In `Core/Src/stm32h7xx_it.c`, inside the existing
USER CODE blocks:

```c
/* USER CODE BEGIN 0 */
static void DBG_FaultReport(const char *kind)
{
  uint32_t lr;
  volatile uint32_t *sf;
  __ASM volatile ("mov %0, lr" : "=r" (lr));
  sf = (lr & 4UL) ? (volatile uint32_t *)__get_PSP() : (volatile uint32_t *)__get_MSP();
  printf("\r\n!!! %s !!!\r\n", kind);
  printf("CFSR=%08lX HFSR=%08lX BFAR=%08lX MMFAR=%08lX\r\n",
         (unsigned long)SCB->CFSR, (unsigned long)SCB->HFSR,
         (unsigned long)SCB->BFAR, (unsigned long)SCB->MMFAR);
  if (sf != 0) {
    printf("PC=%08lX LR=%08lX XPSR=%08lX\r\n",
           (unsigned long)sf[6], (unsigned long)sf[5], (unsigned long)sf[7]);
  }
  for (volatile uint32_t d = 0; d < 300000; d++) { __NOP(); }
  while (1) { }
}
/* USER CODE END 0 */
```

One line in each handler's `/* ... _IRQn 0 */` block:
`DBG_FaultReport("NMI")` / `"HARDFAULT"` / `"MEMMANAGE"` /
`"BUSFAULT"` / `"USAGEFAULT"`.

**Decoding the two registers that matter:**
- `HFSR` bit 30 (`0x40000000`) = FORCED — escalated to HardFault.
- `CFSR` upper byte = UFSR: bit 24 of CFSR (`0x01000000`) = **UNALIGNED**
  → strongly-ordered memory + an unaligned access (trap 5).
- `CFSR` bits 8..15 = MMFSR (MemManage), bits 16..23 = BFSR (BusFault);
  a real bad pointer usually shows here with `BFAR`/`MMFAR` holding the
  address.

### The runtime self-print (prove your memory layout on the target)

```c
extern u8_t memp_memory_RX_POOL_base[];
printf("heap=%08lX pool=%08lX-%08lX %s\r\n",
       (unsigned long)LWIP_RAM_HEAP_POINTER,
       (unsigned long)memp_memory_RX_POOL_base,
       (unsigned long)(memp_memory_RX_POOL_base + 12u*1552u),
       (LWIP_RAM_HEAP_POINTER >= (uint32_t)(memp_memory_RX_POOL_base + 12u*1552u)) ? "OK" : "COLLIDE");
```

### The bring-up ladder

printf rungs before every init call + around the first loop iterations.
Golden rule: **a printf AFTER the suspected call, not only before** —
the last line printed names the call that never returned. And always
`Clean Project` before flashing a header-only change (incremental
builds miss them).

### The smoke-test order

LEDs → ping → your tool. Never debug your protocol before ping is
green: ping proves PHY, MAC, DMA, descriptors, MPU, heap, lwIP and
ICMP in one shot.
