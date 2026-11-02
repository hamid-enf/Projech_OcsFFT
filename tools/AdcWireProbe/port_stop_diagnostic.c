/* Known-gap diagnostic against the actual STM32 port and fake HAL.
 * No physical timer, DMA, cache, interrupts, ADC or board is exercised.
 * Exit 1 is EXPECTED while STOP loses a cursor advance in this fixture. */
#include "../../firmware/enf/enf_stm32_port.c"
#include <stdio.h>
#include <stdlib.h>
extern int32_t stub_invalidate_calls;

/* Link-only stubs: abort if an unrelated vtable entry is ever exercised. */
int ENF_FftEngineTick(ENF_Device *dev) { (void)dev; abort(); }
uint8_t ENF_LogicGroupValid(uint16_t groups) { (void)groups; abort(); }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t groups)
{ (void)h; (void)d; (void)groups; abort(); }
uint32_t ENF_LogicSolveTimerRate(uint32_t clk, uint32_t req, uint32_t *psc, uint32_t *arr)
{ (void)clk; (void)req; (void)psc; (void)arr; abort(); }

static unsigned checks, failures;
static void check(const char *name, int ok)
{
    checks++;
    printf("%s %s\n", ok ? "PASS" : "FAIL", name);
    if (!ok) failures++;
}

static void position(uint32_t pos)
{
    unsigned i;
    for (i = 0; i < 3u; i++)
        enf_eng[i].hdma.Instance->NDTR = ENF_ADC_RING - pos;
}

/* mode 0: final NDTR observed before stop, no more fake progress (control).
 * mode 1: NDTR advances since last poll; mode 2: NDTR advances AFTER a
 * proposed final live poll but BEFORE stop. Each is intentionally explicit:
 * a pre-stop poll alone cannot close the poll/stop window. */
static void scenario(uint8_t staged, uint8_t shared, int mode)
{
    unsigned i, n;
    uint64_t w, lost;
    uint32_t expected = mode == 2 ? 130u : 123u;
    memset(enf_eng, 0, sizeof(enf_eng));
    memset(stub_adc_ring, 0, sizeof(stub_adc_ring));
    memset(adc_stage, 0, sizeof(adc_stage));
    adc_stage_on = staged;
    adc_shared_tim6 = shared;
    stub_invalidate_calls = 0;
    for (i = 0; i < 3u; i++) {
        enf_eng[i].running = 1u;
        enf_eng[i].w = 100u;
        enf_eng[i].prev_pos = 100u;
        enf_eng[i].hdma.Instance = enf_hw[i].stream;
        enf_eng[i].hadc.Instance = enf_hw[i].adc;
        enf_eng[i].hadc.DMA_Handle = &enf_eng[i].hdma;
        enf_eng[i].htim.Instance = enf_hw[i].tim;
        for (n = 100u; n < expected; n++)
            stub_adc_ring[i][n] = (uint16_t)(0x9000u + i * 0x100u + n);
    }
    position(100u);
    w = port_engine_status64(NULL, 100u, &lost);
    check("initial cursor is observed without fabricated loss", w == 100u && lost == 0u);
    position(123u);
    if (mode != 1) {
        w = port_engine_status64(NULL, 100u, &lost);
        check("a live poll observes and stages its simulated prefix", w == 123u && lost == 0u
              && (!staged || adc_stage[0][122] == stub_adc_ring[0][122]));
    }
    if (mode == 2) position(130u); /* progress in the pre-poll -> stop window */
    port_engine_stop(NULL);
    w = port_engine_status64(NULL, 100u, &lost);
    check("the fake stop actually disarmed all three engines",
          !enf_eng[0].running && !enf_eng[1].running && !enf_eng[2].running);
    if (mode == 0) {
        check("control: observed final cursor survives freeze", w == expected);
        check("control: observed staging tail survives freeze", !staged
              || adc_stage[0][expected - 1u] == stub_adc_ring[0][expected - 1u]);
    } else {
        /* This assertion is intentionally red until the port has a proven
         * freeze/snapshot contract. Stubs keep NDTR readable; they do NOT
         * model how real HAL stop or in-flight conversions behave. */
        check("STOP must preserve the latest simulated NDTR cursor", w == expected);
        printf("KNOWN PORT STOP GAP: staged=%u shared=%u mode=%d ndtr_cursor=%u frozen=%llu\n",
               (unsigned)staged, (unsigned)shared, mode, (unsigned)expected,
               (unsigned long long)w);
        if (staged)
            check("STOP must copy the simulated tail into staging", adc_stage[0][expected - 1u] == stub_adc_ring[0][expected - 1u]);
    }
}

int main(void)
{
    uint8_t staged, shared;
    int mode;
    for (staged = 0; staged <= 1; staged++)
        for (shared = 0; shared <= 1; shared++)
            for (mode = 0; mode <= 2; mode++) scenario(staged, shared, mode);
    printf("Port STOP diagnostic: %u passed / %u failed; fake HAL, not board\n",
           checks - failures, failures);
    return failures ? 1 : 0;
}
