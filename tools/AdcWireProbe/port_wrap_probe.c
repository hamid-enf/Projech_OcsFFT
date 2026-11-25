/* Exercise the actual STM32 port's private cursor/NDTR/ring code against
 * the repo's fake HAL in the same translation unit. No real MCU/DMA/IRQ. */
#include "../../firmware/enf/enf_stm32_port.c"
#include <stdio.h>
#include <stdlib.h>

/* ASan can retain the unrelated vtable's unused sections. Fail loudly if a
 * test ever calls these link-only stubs; this probe covers ADC status only. */
int ENF_FftEngineTick(ENF_Device *dev) { (void)dev; abort(); }
uint8_t ENF_LogicGroupValid(uint16_t groups) { (void)groups; abort(); }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t groups)
{ (void)h; (void)d; (void)groups; abort(); }
uint32_t ENF_LogicSolveTimerRate(uint32_t clk, uint32_t req, uint32_t *psc, uint32_t *arr)
{ (void)clk; (void)req; (void)psc; (void)arr; abort(); }

static unsigned checks, failures;
static void check_port(const char *label, int condition)
{
    checks++;
    if (!condition) { failures++; fprintf(stderr, "FAIL %s\n", label); }
}

static uint16_t raw_at(unsigned ch, uint64_t n)
{
    return (uint16_t)(0x8000u + ((uint32_t)n * 31u + ch * 199u) % 0x7000u);
}

static void scenario(uint8_t staged)
{
    const uint64_t base = (1ull << 32) - 500u;
    const uint32_t offsets[3] = {0u, 100u, 50u};
    const uint32_t delta[3] = {700u, 650u, 850u};
    uint64_t cap = staged ? ENF_ADC_STAGE_RING : ENF_ADC_RING;
    uint64_t lost = 0u, w, oldest, from = base - cap + 400u;
    uint32_t lost32;
    unsigned ch, j;
    memset(enf_eng, 0, sizeof(enf_eng));
    memset(stub_adc_ring, 0, sizeof(stub_adc_ring));
    memset(adc_stage, 0, sizeof(adc_stage));
    adc_stage_on = staged;
    for (ch = 0; ch < 3u; ch++) {
        uint64_t begin = base + offsets[ch];
        uint32_t pos = (uint32_t)(begin & (ENF_ADC_RING - 1u));
        enf_eng[ch].w = begin;
        enf_eng[ch].prev_pos = pos;
        enf_eng[ch].running = 1u;
        enf_eng[ch].hdma.Instance = enf_hw[ch].stream;
        for (j = 0; j < delta[ch]; j++)
            stub_adc_ring[ch][(uint32_t)(begin + j) & (ENF_ADC_RING - 1u)] = raw_at(ch, begin + j);
        enf_eng[ch].hdma.Instance->NDTR = ENF_ADC_RING - ((pos + delta[ch]) & (ENF_ADC_RING - 1u));
    }
    w = port_engine_status64(NULL, from, &lost);
    oldest = base + 900u - cap;
    check_port("slowest wide channel paces after one 32-bit carry", w == base + 700u);
    check_port("fastest channel's wide oldest reports exact ring loss", lost == oldest - from);
    check_port("all three channel write cursors preserve separate carries",
               enf_eng[0].w == base + 700u && enf_eng[1].w == base + 750u
               && enf_eng[2].w == base + 900u);
    for (ch = 0; ch < 3u; ch++)
        check_port("wide sample selects same staged/direct slot across wrap",
                   port_engine_sample64((uint8_t)ch, base + 600u, 16u)
                     == (int16_t)(raw_at(ch, base + 600u) ^ 0x8000u));
    w = port_engine_status64(NULL, oldest, &lost);
    check_port("no new NDTR movement reports no repeated loss", w == base + 700u && lost == 0u);
    w = port_engine_status(NULL, 0u, &lost32);
    check_port("old status slot keeps low-word ABI and low-range loss",
               w == (uint32_t)(base + 700u) && lost32 == (uint32_t)oldest);
    for (ch = 0; ch < 3u; ch++) enf_eng[ch].w += 2u * cap;
    w = port_engine_status(NULL, 0u, &lost32);
    check_port("old status saturates loss too wide for its ABI", lost32 == UINT32_MAX);
    for (ch = 0; ch < 3u; ch++) enf_eng[ch].running = 0u;
    w = port_engine_status64(NULL, 0u, &lost);
    check_port("frozen status preserves wide final and does not re-report loss",
               w == base + 700u + 2u * cap && lost == 0u);
}

int main(void)
{
    scenario(0u);
    scenario(1u);
    printf("STM32 fake-HAL cross-wrap: %u/%u passed\n", checks - failures, checks);
    return failures ? 1 : 0;
}
