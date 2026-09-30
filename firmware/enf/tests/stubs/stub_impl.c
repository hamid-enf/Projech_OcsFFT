/*
 * stub_impl.c — the fake HAL/lwIP behaviours for the host adapter test.
 * The globals below are the test's control panel: the test pokes them,
 * calls the adapter through its port vtable, and asserts what the stubs
 * observed. No real hardware — LAW-T.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "stm32h7xx_hal.h"
#include "usart.h"
#include "lwip.h"

/* ---- P1: the ADC engine fakes (R246) — the shapes
 * stm32h7xx_hal.h declares; the test panel records what the
 * port did. */

ADC_TypeDef        stub_adc1;
DMA_Stream_TypeDef stub_dma1_stream1;
TIM_TypeDef        stub_tim6;
uint16_t           stub_adc_ring[16384];
uint32_t           stub_rcc_enables;
int                stub_gpio_init_calls;
GPIO_TypeDef      *stub_gpio_init_port;
uint16_t           stub_gpio_init_pin;
uint32_t           stub_gpio_init_mode;
int                stub_adc_init_calls, stub_adc_cal_calls;
int                stub_adc_startdma_calls, stub_adc_stopdma_calls;
uint32_t           stub_adc_chan, stub_adc_dma_len;
ADC_InitTypeDef    stub_adc_init;
DMA_HandleTypeDef *stub_last_dma;
int                stub_tim_init_calls, stub_tim_start_calls, stub_tim_stop_calls;
uint32_t           stub_tim_period, stub_tim_psc, stub_tim_trgo;

void HAL_GPIO_Init(GPIO_TypeDef *port, GPIO_InitTypeDef *g)
{
    stub_gpio_init_calls++;
    stub_gpio_init_port = port;
    stub_gpio_init_pin = g->Pin;
    stub_gpio_init_mode = g->Mode;
}

HAL_StatusTypeDef HAL_ADC_Init(ADC_HandleTypeDef *hadc)
{
    stub_adc_init_calls++;
    stub_adc_init = hadc->Init;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_ConfigChannel(ADC_HandleTypeDef *hadc,
                                        ADC_ChannelConfTypeDef *sConfig)
{
    (void)hadc;
    stub_adc_chan = sConfig->Channel;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADCEx_Calibration_Start(ADC_HandleTypeDef *hadc,
                                              uint32_t SingleDiff)
{
    (void)hadc; (void)SingleDiff;
    stub_adc_cal_calls++;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_Start_DMA(ADC_HandleTypeDef *hadc, uint32_t *pData,
                                    uint32_t Length)
{
    (void)pData;
    stub_adc_startdma_calls++;
    stub_adc_dma_len = Length;
    if (hadc->DMA_Handle != NULL) {
        ((DMA_HandleTypeDef *)hadc->DMA_Handle)->Instance->NDTR = Length;
    }
    return HAL_OK;
}

HAL_StatusTypeDef HAL_ADC_Stop_DMA(ADC_HandleTypeDef *hadc)
{
    (void)hadc;
    stub_adc_stopdma_calls++;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_DMA_Init(DMA_HandleTypeDef *hdma)
{
    stub_last_dma = hdma;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_Base_Init(TIM_HandleTypeDef *htim)
{
    stub_tim_init_calls++;
    stub_tim_period = htim->Init.Period;
    stub_tim_psc = htim->Init.Prescaler;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_Base_Start(TIM_HandleTypeDef *htim)
{
    (void)htim;
    stub_tim_start_calls++;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIM_Base_Stop(TIM_HandleTypeDef *htim)
{
    (void)htim;
    stub_tim_stop_calls++;
    return HAL_OK;
}

HAL_StatusTypeDef HAL_TIMEx_MasterConfigSynchronization(
    TIM_HandleTypeDef *htim, TIM_MasterConfigTypeDef *sMasterConfig)
{
    (void)htim;
    stub_tim_trgo = sMasterConfig->MasterOutputTrigger;
    return HAL_OK;
}


/* ---- CMSIS / HAL globals ------------------------------------------------- */

CoreDebug_Type stub_coredebug;
DWT_Type       stub_dwt;
RCC_TypeDef    stub_rcc;                   /* D1CFGR: the CPU prescaler */
uint32_t       SystemCoreClock = 240000000u;  /* the BUS value — as measured */
uint32_t       stub_hclk_freq = 240000000u;   /* what the H7 HAL's GetHCLK returns */
uint32_t       stub_sysclk_freq = 480000000u; /* SYSCLK: the standard 480 MHz config */

/* The real one decodes SYSCLK from the RCC registers (PLL1 M/N/P) — the
 * c_k basis. The fake reads the panel. */
uint32_t HAL_RCC_GetSysClockFreq(void)
{
    return stub_sysclk_freq;
}

/* The real H7 implementation computes common = SYSCLK >> D1CPRE (that IS
 * c_k, written into SystemCoreClock as a side effect) but RETURNS
 * SystemD2Clock = c_k >> HPRE — the BUS clock. The fake is faithful to
 * the RETURN (the trap), not the side effect. */
uint32_t HAL_RCC_GetHCLKFreq(void)
{
    return stub_hclk_freq;
}

/* ---- UART: record what HAL_UART_Receive_DMA armed ------------------------ */

UART_HandleTypeDef huart1;
static DMA_Stream_TypeDef dma_stream;
static DMA_HandleTypeDef  dma_handle = { .Instance = &dma_stream };

uint8_t  *stub_uart_buf;          /* the DMA destination buffer */
uint16_t  stub_uart_buf_size;
int       stub_uart_armed;        /* HAL_UART_Receive_DMA call count */

HAL_StatusTypeDef HAL_UART_Receive_DMA(UART_HandleTypeDef *huart,
                                       uint8_t *pData, uint16_t Size)
{
    if (huart == NULL || pData == NULL || Size == 0) {
        return HAL_ERROR;
    }
    huart->hdmarx = &dma_handle;
    stub_uart_buf = pData;
    stub_uart_buf_size = Size;
    stub_uart_armed++;
    dma_stream.NDTR = Size;       /* the counter starts full */
    return HAL_OK;
}

/* ---- cache maintenance: observe the invalidates --------------------------- */

int32_t   stub_invalidate_calls;
uint32_t *stub_invalidate_addr;
int32_t   stub_invalidate_size;

void SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize)
{
    stub_invalidate_calls++;
    stub_invalidate_addr = addr;
    stub_invalidate_size = dsize;
}

/* ---- GPIO + tick: observe the PHY reset sequence -------------------------- */

GPIO_TypeDef stub_gpioa, stub_gpiob, stub_gpioc;

uint32_t     stub_tick;
uint32_t     stub_tick_at_write[8];      /* HAL_GetTick() at each write */
GPIO_TypeDef *stub_gpio_port_at_write[8];
uint16_t     stub_gpio_pin_at_write[8];
GPIO_PinState stub_gpio_state_at_write[8];
int          stub_gpio_writes;

void HAL_GPIO_WritePin(GPIO_TypeDef *port, uint16_t pin, GPIO_PinState state)
{
    if (stub_gpio_writes < 8) {
        stub_tick_at_write[stub_gpio_writes] = stub_tick;
        stub_gpio_port_at_write[stub_gpio_writes] = port;
        stub_gpio_pin_at_write[stub_gpio_writes] = pin;
        stub_gpio_state_at_write[stub_gpio_writes] = state;
    }
    stub_gpio_writes++;
}

void HAL_Delay(uint32_t Delay)
{
    stub_tick += Delay;               /* fake time, no real sleep */
}

uint32_t HAL_GetTick(void)
{
    return stub_tick;
}

/* ---- lwIP: capture what the adapter sent ---------------------------------- */

const ip_addr_t ip_addr_any;

struct netif *netif_list;
struct netif *netif_default;
struct netif  stub_netif;

int        stub_netif_set_addr_calls;
ip4_addr_t stub_netif_ip, stub_netif_nm, stub_netif_gw;

int        stub_alloc_fail;       /* test: make pbuf_alloc fail */
int        stub_send_result = ERR_OK;   /* test: make udp_sendto fail */

uint16_t   stub_bind_port;
int        stub_bind_calls;

uint8_t    stub_sent_bytes[2048];
uint16_t   stub_sent_len;
ip4_addr_t stub_sent_ip;
u8_t       stub_sent_ip_type;     /* must be IPADDR_TYPE_V4 (dual-stack law) */
uint16_t   stub_sent_port;
int        stub_send_calls;

int ip4addr_aton(const char *cp, ip4_addr_t *addr)
{
    unsigned a, b, c, d;
    if (cp == NULL || addr == NULL) {
        return 0;
    }
    if (sscanf(cp, "%u.%u.%u.%u", &a, &b, &c, &d) != 4) {
        return 0;
    }
    if (a > 255u || b > 255u || c > 255u || d > 255u) {
        return 0;
    }
    IP4_ADDR(addr, a, b, c, d);   /* network order, like the real one */
    return 1;
}

void netif_set_addr(struct netif *netif, const ip4_addr_t *ipaddr,
                    const ip4_addr_t *netmask, const ip4_addr_t *gw)
{
    (void)netif;
    stub_netif_set_addr_calls++;
    stub_netif_ip = *ipaddr;
    stub_netif_nm = *netmask;
    stub_netif_gw = *gw;
}

struct pbuf *pbuf_alloc(pbuf_layer layer, u16_t length, pbuf_type type)
{
    struct pbuf *p;
    (void)layer; (void)type;
    if (stub_alloc_fail) {
        return NULL;
    }
    p = (struct pbuf *)malloc(sizeof(struct pbuf) + length);
    if (p == NULL) {
        return NULL;
    }
    p->next = NULL;
    p->payload = (uint8_t *)p + sizeof(struct pbuf);
    p->len = length;
    p->tot_len = length;
    return p;
}

u8_t pbuf_free(struct pbuf *p)
{
    free(p);
    return 1;
}

struct udp_pcb *udp_new(void)
{
    static struct udp_pcb pcb;    /* one socket — enough for the adapter */
    return &pcb;
}

err_t udp_bind(struct udp_pcb *pcb, const ip_addr_t *ipaddr, u16_t port)
{
    (void)ipaddr;
    pcb->local_port = port;
    stub_bind_calls++;
    stub_bind_port = port;
    return ERR_OK;
}

err_t udp_sendto(struct udp_pcb *pcb, struct pbuf *p,
                 const ip_addr_t *dst_ip, u16_t dst_port)
{
    (void)pcb;
    stub_send_calls++;
    if (p->len <= sizeof(stub_sent_bytes)) {
        memcpy(stub_sent_bytes, p->payload, p->len);
        stub_sent_len = p->len;
    }
    /* dual-stack strictness: the adapter MUST have built a V4 address */
    stub_sent_ip_type = dst_ip->type;
    stub_sent_ip = dst_ip->u_addr.ip4;
    stub_sent_port = dst_port;
    return (err_t)stub_send_result;
}
