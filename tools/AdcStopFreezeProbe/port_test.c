/* STM32 STOP observed-prefix contract under a fake HAL, not real hardware. */
#include "../../firmware/enf/enf_stm32_port.c"
#include <stdio.h>
#include <stdlib.h>

/* The linker wrapper observes ordering and models one conversion completing
 * AFTER the NDTR snapshot. This is a deliberately limited behavioral model. */
static unsigned checks, failures, order_tracking, order_errors, late_inject;
static unsigned fail_timer_call, fail_adc_call, timer_calls, adc_calls;
void __real_SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t size);
HAL_StatusTypeDef __real_HAL_ADC_Stop_DMA(ADC_HandleTypeDef *adc);
HAL_StatusTypeDef __real_HAL_TIM_Base_Stop(TIM_HandleTypeDef *timer);
HAL_StatusTypeDef __wrap_HAL_TIM_Base_Stop(TIM_HandleTypeDef *timer)
{
    HAL_StatusTypeDef status = __real_HAL_TIM_Base_Stop(timer);
    timer_calls++;
    return fail_timer_call == timer_calls ? HAL_BUSY : status;
}
void __wrap_SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t size)
{
    if (order_tracking && ((TIM6->CR1 & TIM_CR1_CEN) != 0u ||
        (adc_shared_tim6 == 0u && ((TIM8->CR1 | TIM3->CR1) & TIM_CR1_CEN) != 0u)))
        order_errors++;
    __real_SCB_InvalidateDCache_by_Addr(addr, size);
}
HAL_StatusTypeDef __wrap_HAL_ADC_Stop_DMA(ADC_HandleTypeDef *adc)
{
    if (late_inject) {
        unsigned i;
        late_inject = 0u;
        for (i = 0; i < 3u; i++) {
            enf_eng[i].hdma.Instance->NDTR = ENF_ADC_RING - 124u;
            stub_adc_ring[i][123] = (uint16_t)(0xA000u + i);
        }
    }
    {
        HAL_StatusTypeDef status = __real_HAL_ADC_Stop_DMA(adc);
        adc_calls++;
        return fail_adc_call == adc_calls ? HAL_BUSY : status;
    }
}

/* Link-only entries referenced by the full port's vtable. */
int ENF_FftEngineTick(ENF_Device *dev) { (void)dev; abort(); }
uint8_t ENF_LogicGroupValid(uint16_t groups) { (void)groups; abort(); }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t groups)
{ (void)h; (void)d; (void)groups; abort(); }
uint32_t ENF_LogicSolveTimerRate(uint32_t c, uint32_t r, uint32_t *p, uint32_t *a)
{ (void)c; (void)r; (void)p; (void)a; abort(); }

static void check(const char *name, int ok)
{
    checks++;
    if (!ok) { failures++; fprintf(stderr, "FAIL %s\n", name); }
}

static uint16_t pattern(unsigned ch, uint64_t n)
{ return (uint16_t)(0x8000u | ((n * 43u + ch * 331u) & 0x7FFFu)); }

static void setup(uint8_t staged, uint8_t shared, uint64_t from, uint32_t count)
{
    unsigned ch, i;
    memset(enf_eng, 0, sizeof(enf_eng));
    memset(stub_adc_ring, 0, sizeof(stub_adc_ring));
    memset(adc_stage, 0, sizeof(adc_stage));
    adc_stage_on = staged; adc_shared_tim6 = shared;
    TIM6->CR1 = TIM_CR1_CEN; TIM8->CR1 = shared ? 0u : TIM_CR1_CEN;
    TIM3->CR1 = shared ? 0u : TIM_CR1_CEN;
    order_tracking = order_errors = late_inject = 0u;
    fail_timer_call = fail_adc_call = timer_calls = adc_calls = 0u;
    for (ch = 0; ch < 3u; ch++) {
        enf_eng[ch].running = 1u;
        enf_eng[ch].w = from;
        enf_eng[ch].prev_pos = (uint32_t)from & (ENF_ADC_RING - 1u);
        enf_eng[ch].hdma.Instance = enf_hw[ch].stream;
        enf_eng[ch].hdma.Instance->NDTR = ENF_ADC_RING - ((uint32_t)(from + count) & (ENF_ADC_RING - 1u));
        enf_eng[ch].hadc.Instance = enf_hw[ch].adc;
        enf_eng[ch].hadc.DMA_Handle = &enf_eng[ch].hdma;
        enf_eng[ch].htim.Instance = enf_hw[ch].tim;
        for (i = 0; i < count; i++)
            stub_adc_ring[ch][(uint32_t)(from + i) & (ENF_ADC_RING - 1u)] = pattern(ch, from + i);
    }
}

static void matrix(uint8_t staged, uint8_t shared, uint64_t from, uint32_t n)
{
    unsigned ch, i;
    uint64_t lost = 999u, w;
    int exact = 1, aborts;
    setup(staged, shared, from, n);
    aborts = stub_adc_stopdma_calls;
    order_tracking = 1u;
    {
        int ok = port_engine_freeze64(NULL, from, &w, &lost);
        order_tracking = 0u;
        check("stop snapshots the full observed common 64-bit prefix", ok == 0 && w == from + n && lost == 0u);
    }
    check("all relevant timers stop before cache invalidation", order_errors == 0u
          && (TIM6->CR1 & TIM_CR1_CEN) == 0u && (shared || (((TIM8->CR1 | TIM3->CR1) & TIM_CR1_CEN) == 0u)));
    check("all three ADC DMA engines are stopped", !enf_eng[0].running && !enf_eng[1].running && !enf_eng[2].running);
    check("all three DMA abort calls are made", stub_adc_stopdma_calls == aborts + 3);
    for (ch = 0; ch < 3u; ch++) for (i = 0; i < n; i++) {
        uint64_t at = from + i;
        if (port_engine_sample64((uint8_t)ch, at, 16u) != (int16_t)(pattern(ch, at) ^ 0x8000u)) exact = 0;
    }
    check("each channel retains the exact sampled prefix", exact);
    w = port_engine_status64(NULL, from, &lost);
    check("later frozen status does not move the cursor", w == from + n && lost == 0u);
}

static void observed_loss(uint8_t staged, uint8_t shared)
{
    uint64_t lost = 999u, w, base = (staged ? ENF_ADC_STAGE_RING : ENF_ADC_RING) + 20u;
    setup(staged, shared, base, 4u);
    int ok = port_engine_freeze64(NULL, 0u, &w, &lost);
    check("stop reports already-observed overwritten prefix", ok == 0 && w == base + 4u && lost == 24u);
}

static void late_conversion(void)
{
    uint64_t lost = 999u, w;
    setup(1u, 1u, 100u, 23u);
    late_inject = 1u;
    int ok = port_engine_freeze64(NULL, 100u, &w, &lost);
    /* This intentionally injects data after the last snapshot. Reporting the
     * 123 observed samples is correct; treating 124 as established is not. */
    check("late in-flight conversion remains an explicit unknown", ok == 0 && w == 123u && lost == 0u
          && enf_eng[0].hdma.Instance->NDTR == ENF_ADC_RING - 124u
          && adc_stage[0][123] == 0u && stub_adc_ring[0][123] == 0xA000u);
}

static void injected_errors(void)
{
    uint64_t w, lost;
    int ok;
    setup(1u, 0u, 100u, 23u);
    fail_timer_call = 2u; w = 0xAAu; lost = 0xBBu;
    ok = port_engine_freeze64(NULL, 100u, &w, &lost);
    check("timer HAL failure is reported without publishing a cursor", ok != 0 && w == 0xAAu && lost == 0xBBu);
    check("all timer and DMA stops are attempted after timer failure", timer_calls == 3u && adc_calls == 3u);
    setup(1u, 0u, 100u, 23u);
    fail_adc_call = 2u; w = 0xCCu; lost = 0xDDu;
    ok = port_engine_freeze64(NULL, 100u, &w, &lost);
    check("ADC HAL failure is reported without publishing a cursor", ok != 0 && w == 0xCCu && lost == 0xDDu);
    check("all timer and DMA stops are attempted after ADC failure", timer_calls == 3u && adc_calls == 3u);
}

int main(void)
{
    uint8_t staged, shared;
    for (staged = 0; staged <= 1; staged++) for (shared = 0; shared <= 1; shared++) {
        matrix(staged, shared, 100u, 23u);
        matrix(staged, shared, 0xFFFFFFFCull, 8u);
        observed_loss(staged, shared);
    }
    late_conversion();
    injected_errors();
    printf("STOP FREEZE PREFIX: %u passed / %u failed; fake HAL; post-snapshot tail remains unknown\n",
           checks - failures, failures);
    return failures ? 1 : 0;
}
