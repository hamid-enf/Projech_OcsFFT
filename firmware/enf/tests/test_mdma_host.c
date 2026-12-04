/* Compile the ACTUAL STM32 adapter with a fake MDMA HAL. No STM32 timing,
 * bus, cache coherence, interrupt preemption, or physical sampling is modeled.
 * -no-pie keeps static ring addresses representable by the H7's uint32 ABI. */
#include <stdio.h>
#include <string.h>
#include <stdint.h>
#include "stubs/mdma.h"
#include "../enf_stm32_port.c"

/* Test handles are deliberately NOT the owner's reserved Channel0. */
MDMA_HandleTypeDef fake_stage_handle1, fake_stage_handle2, fake_stage_handle3;
MDMA_Channel_TypeDef stub_mdma_reserved_channel0;
static MDMA_Channel_TypeDef fake_channel[3];
static struct { uint32_t src, dst, bytes; } transfer[3];
static int starts, aborts, reject_start, reject_abort;
static int pass, total;
static uint32_t fake_dwt_step;
static int fake_after_timer_stop, fake_stop_dwt_reads;
static int fake_advance_read, fake_dwt_reads;
extern uint32_t stub_adc_cal_cycle_advance;
static void owner_callback(MDMA_HandleTypeDef *h) { (void)h; }
DWT_Type *stub_mdma_get_dwt(void)
{
    if (fake_advance_read && ++fake_dwt_reads == fake_advance_read)
        stub_dwt.CYCCNT += 480u * 6000u;
    if (fake_after_timer_stop && (TIM6->CR1 & TIM_CR1_CEN) == 0u) {
        if (fake_stop_dwt_reads++ > 0) stub_dwt.CYCCNT += 480u * 6000u;
    } else stub_dwt.CYCCNT += fake_dwt_step;
    return &stub_dwt;
}

/* Sanitizer metadata retains unrelated port vtable functions at -O1. These
 * stand-ins are never invoked by the MDMA tests, and do not model FFT/LA. */
int ENF_FftEngineTick(ENF_Device *d) { (void)d; return 0; }
uint8_t ENF_LogicGroupValid(uint16_t g) { (void)g; return 0; }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t g)
{ (void)h; (void)d; (void)g; return 0; }
uint32_t ENF_LogicPollGapMaxUs(const ENF_Device *d) { (void)d; return 0; }
uint32_t ENF_LogicSolveTimerRate(uint32_t clk, uint32_t rate, uint32_t *psc, uint32_t *arr)
{ (void)clk; (void)rate; (void)psc; (void)arr; return 0; }

static void check(const char *name, int ok)
{
    total++; if (ok) pass++; else printf("FAIL %s\n", name);
}

HAL_StatusTypeDef HAL_MDMA_Start_IT(MDMA_HandleTypeDef *h, uint32_t src,
                                   uint32_t dst, uint32_t bytes, uint32_t blocks)
{
    int i = adc_stage_mdma_index(h);
    if (reject_start || i < 0 || blocks != 1u) return HAL_ERROR;
    transfer[i].src = src; transfer[i].dst = dst; transfer[i].bytes = bytes;
    h->State = HAL_MDMA_STATE_BUSY; h->Instance->CCR |= MDMA_CCR_EN; starts++;
    return HAL_OK;
}
HAL_StatusTypeDef HAL_MDMA_Abort(MDMA_HandleTypeDef *h)
{
    aborts++;
    if (reject_abort) return HAL_ERROR;
    h->State = HAL_MDMA_STATE_READY; h->Instance->CCR &= ~MDMA_CCR_EN;
    return HAL_OK;
}
static void complete(int ch, int fail)
{
    MDMA_HandleTypeDef *h = adc_stage_mdma_handles[ch];
    if (!fail) memcpy((void *)(uintptr_t)transfer[ch].dst,
                      (const void *)(uintptr_t)transfer[ch].src, transfer[ch].bytes);
    h->State = HAL_MDMA_STATE_READY; h->Instance->CCR &= ~MDMA_CCR_EN;
    if (fail) h->XferErrorCallback(h); else h->XferCpltCallback(h);
}
static void setup(void)
{
    int i;
    memset(adc_stage_mdma_jobs, 0, sizeof adc_stage_mdma_jobs);
    memset(enf_eng, 0, sizeof enf_eng);
    memset((void *)adc_tc_laps, 0, sizeof adc_tc_laps);
    memset(adc_tc_laps_prev, 0, sizeof adc_tc_laps_prev);
    memset(&ENF_DeviceInstance.prof, 0, sizeof ENF_DeviceInstance.prof);
    memset(adc_stage, 0xA5, sizeof adc_stage);
    memset(fake_channel, 0, sizeof fake_channel);
    starts = aborts = reject_start = reject_abort = 0;
    fake_dwt_step = 0u; fake_after_timer_stop = fake_stop_dwt_reads = 0;
    fake_advance_read = fake_dwt_reads = 0;
    cyc_per_us = 480u; DWT->CYCCNT = 1000u;
    for (i = 0; i < 3; i++) {
        unsigned k; MDMA_HandleTypeDef *h = adc_stage_mdma_handles[i];
        memset(h, 0, sizeof *h); h->Instance = &fake_channel[i]; h->State = HAL_MDMA_STATE_READY;
        h->Init.Request = MDMA_REQUEST_SW; h->Init.TransferTriggerMode = MDMA_BLOCK_TRANSFER;
        h->Init.Priority = MDMA_PRIORITY_HIGH; h->Init.Endianness = MDMA_LITTLE_ENDIANNESS_PRESERVE;
        h->Init.SourceInc = MDMA_SRC_INC_HALFWORD; h->Init.DestinationInc = MDMA_DEST_INC_HALFWORD;
        h->Init.SourceDataSize = MDMA_SRC_DATASIZE_HALFWORD; h->Init.DestDataSize = MDMA_DEST_DATASIZE_HALFWORD;
        h->Init.DataAlignment = MDMA_DATAALIGN_RIGHT; h->Init.SourceBurst = MDMA_SOURCE_BURST_4BEATS;
        h->Init.DestBurst = MDMA_DEST_BURST_4BEATS; h->Init.BufferTransferLength = 32u;
        for (k = 0; k < ENF_ADC_RING; k++) stub_adc_ring[i][k] = (uint16_t)(k * 17u + i * 11u);
        enf_eng[i].rate_hz = 3000000u;
    }
    adc_stage_mdma_bind();
}
static int begin(int ch, uint32_t from, uint32_t n)
{
    return adc_stage_mdma_begin(ch, from, n, from+n, (from+n)&(ENF_ADC_RING-1u),
                                123u, adc_tc_laps[ch], DWT->CYCCNT, 2400000u, 0u, 0u);
}
static int exact(int ch, uint32_t from, uint32_t n)
{
    uint32_t i;
    for (i = 0; i < n; i++)
        if (adc_stage[ch][(from+i)&ENF_ADC_STAGE_MASK] != enf_hw[ch].ring[(from+i)&(ENF_ADC_RING-1u)]) return 0;
    return 1;
}
/* Exact pre-instrumentation predicate, for equivalence against the new
 * bitmask implementation across invalid combinations and edge lengths. */
static int old_config_predicate(const MDMA_HandleTypeDef *h)
{
    uint32_t src, dst;
    if (!h || !h->Instance || h->State != HAL_MDMA_STATE_READY) return 0;
    src = adc_stage_mdma_burst_bytes(h->Init.SourceBurst, 0);
    dst = adc_stage_mdma_burst_bytes(h->Init.DestBurst, 1);
    return h->Init.Request == MDMA_REQUEST_SW
        && h->Init.TransferTriggerMode == MDMA_BLOCK_TRANSFER
        && (h->Init.Priority == MDMA_PRIORITY_HIGH || h->Init.Priority == MDMA_PRIORITY_VERY_HIGH)
        && h->Init.Endianness == MDMA_LITTLE_ENDIANNESS_PRESERVE
        && h->Init.SourceInc == MDMA_SRC_INC_HALFWORD && h->Init.DestinationInc == MDMA_DEST_INC_HALFWORD
        && h->Init.SourceDataSize == MDMA_SRC_DATASIZE_HALFWORD && h->Init.DestDataSize == MDMA_DEST_DATASIZE_HALFWORD
        && h->Init.DataAlignment == MDMA_DATAALIGN_RIGHT && src >= 8u && dst >= 8u
        && h->Init.BufferTransferLength >= src && h->Init.BufferTransferLength >= dst
        && (h->Init.BufferTransferLength % src) == 0 && (h->Init.BufferTransferLength % dst) == 0
        && h->Init.BufferTransferLength <= 128u;
}

int main(void)
{
    int c;
    check("test process has 32-bit-addressable host rings and SDRAM fake",
          (uintptr_t)stub_adc_ring <= UINT32_MAX && (uintptr_t)adc_stage + sizeof adc_stage <= UINT32_MAX);
    check("STOP cursor offsets use signed biased values and saturate safely",
          adc_freeze_biased_offset(100u,100u)==0x80000000u
          && adc_freeze_biased_offset(98u,100u)==0x7ffffffeu
          && adc_freeze_biased_offset(102u,100u)==0x80000002u
          && adc_freeze_biased_offset(UINT64_MAX,0u)==UINT32_MAX
          && adc_freeze_biased_offset(0u,UINT64_MAX)==0u);
    setup(); check("three valid handles bind", adc_stage_mdma_ready == 1u);
    {
        MDMA_HandleTypeDef h = *adc_stage_mdma_handles[0];
        uint32_t sb[] = {0,11,12,13,14,15};
        uint32_t db[] = {0,21,22,23,24,25};
        unsigned a, b, len, mask; int agree = 1;
        check("null config has explicit instance bit", adc_stage_mdma_config_errors(NULL) == 1u);
        for (a=0; a<6; a++) for (b=0; b<6; b++) for (len=0;len<=130;len++) {
            h.Init.SourceBurst=sb[a]; h.Init.DestBurst=db[b]; h.Init.BufferTransferLength=len;
            if (adc_stage_mdma_config_valid(&h) != old_config_predicate(&h)) agree=0;
        }
        check("bitmask and old predicate agree for 4716 burst/length combinations", agree);
        h = *adc_stage_mdma_handles[0];
        for (mask=0;mask<10;mask++) {
            MDMA_HandleTypeDef x=h;
            switch(mask) {
            case 0: x.State=0; break; case 1: x.Init.Request=0; break;
            case 2: x.Init.TransferTriggerMode=0; break; case 3: x.Init.Priority=0; break;
            case 4: x.Init.Endianness=0; break; case 5: x.Init.SourceInc=0; break;
            case 6: x.Init.DestinationInc=0; break; case 7: x.Init.SourceDataSize=0; break;
            case 8: x.Init.DestDataSize=0; break; default: x.Init.DataAlignment=0; break;
            }
            if (adc_stage_mdma_config_valid(&x) != old_config_predicate(&x)
                || adc_stage_mdma_config_errors(&x) != (2u << mask)) agree=0;
        }
        check("individual config error bits match and preserve existing refusal", agree);
    }
    adc_stage_mdma_handles[2]->Init.Priority = 0u;
    adc_stage_mdma_bind(); check("one invalid channel disables all", adc_stage_mdma_ready == 0u);
    setup();
    for (c=0;c<3;c++) {
        adc_stage_mdma_handles[c]->XferCpltCallback=owner_callback;
        adc_stage_mdma_handles[c]->XferErrorCallback=owner_callback;
    }
    stub_mdma_reserved_channel0.CCR=0xabcdef01u;
    adc_stage_mdma_handles[2]->Instance=MDMA_Channel0;
    adc_stage_mdma_bind();
    check("reserved Channel0 rejects bind before writing ANY callbacks",
          adc_stage_mdma_ready==0u && adc_stage_mdma_binding_errors(2)==16384u
          && adc_stage_mdma_handles[0]->XferCpltCallback==owner_callback
          && adc_stage_mdma_handles[1]->XferErrorCallback==owner_callback
          && adc_stage_mdma_handles[2]->XferCpltCallback==owner_callback
          && stub_mdma_reserved_channel0.CCR==0xabcdef01u && starts==0 && aborts==0);
    setup();
    for (c=0;c<3;c++) adc_stage_mdma_handles[c]->XferCpltCallback=owner_callback;
    adc_stage_mdma_handles[2]->Instance=adc_stage_mdma_handles[1]->Instance;
    adc_stage_mdma_bind();
    check("alias peripheral rejected before writing any callback",
          adc_stage_mdma_ready==0u && adc_stage_mdma_binding_errors(1)==32768u
          && adc_stage_mdma_binding_errors(2)==32768u
          && adc_stage_mdma_handles[0]->XferCpltCallback==owner_callback
          && adc_stage_mdma_handles[2]->XferCpltCallback==owner_callback);
    setup(); adc_stage_mdma_handles[0]->Instance=MDMA_Channel0;
    check("reserved channel cannot be started even after stale ready", begin(0,0u,512u)==0 && starts==0
          && adc_stage_mdma_ready==0u && stub_mdma_reserved_channel0.CCR==0xabcdef01u);
    setup(); check("source wrap transfer starts before reserved abort test",begin(0,ENF_ADC_RING-128u,512u));
    adc_stage_mdma_handles[0]->Instance=MDMA_Channel0;
    check("reserved channel never aborted or inspected as an active job",
          adc_stage_mdma_abort_pending()==-1 && aborts==0 && stub_mdma_reserved_channel0.CCR==0xabcdef01u);
    adc_stage_mdma_finish_callback(adc_stage_mdma_handles[0],0u);
    check("reserved channel never starts second segment from callback", starts==1 && adc_stage_mdma_jobs[0].failed!=0u);
    adc_stage_mdma_handles[0]->Instance=&fake_channel[0];
    for (c=0;c<3;c++) {
        setup();
        check("asynchronous aligned/unaligned job accepted", begin(c, 3u, 515u) == 1);
        check("no premature cursor publication", enf_eng[c].w == 0u && adc_stage_mdma_jobs[c].busy);
        adc_stage_mdma_reap(c);
        check("no completion means cursor stays put", enf_eng[c].w == 0u);
        DWT->CYCCNT += 500u; complete(c, 0);
        check("callback alone cannot publish", enf_eng[c].w == 0u);
        adc_stage_mdma_reap(c);
        check("reap publishes bit-exact prefix/bulk/tail", enf_eng[c].w == 518u && exact(c,3u,515u));
        check("copy does not touch adjacent samples", adc_stage[c][2] == 0xA5A5u && adc_stage[c][518] == 0xA5A5u);
    }
    setup();
    adc_stage_force = 1u; adc_ch_mask = 1u;
    check("actual engine START emits ready mode and three config masks",
          port_engine_start(NULL, 200000u, 8u, 85u) == 0
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].count == 1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_CFG_CH1].count == 1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_CFG_CH3].max == 0u);
    {
        uint64_t w=999u, lost=999u;
        check("STOP with no pending MDMA completes through real port", port_engine_freeze64(NULL,0,&w,&lost) == 0);
    }
    setup(); adc_stage_force=1u; adc_ch_mask=1u;
    adc_stage_mdma_ready=0u;
    adc_stage_mdma_handles[1]->Init.Priority=0u;
    check("actual engine START identifies unavailable and bad channel",
          port_engine_start(NULL,200000u,8u,85u) == 0
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 2u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_CFG_CH2].min == 16u);
    { uint64_t w=0,lost=0; check("CPU fallback STOP succeeds", port_engine_freeze64(NULL,0,&w,&lost) == 0); }
    setup(); check("source wrap job starts", begin(0, ENF_ADC_RING-128u, 512u));
    check("wrap requires two segments", adc_stage_mdma_jobs[0].segment_count == 2u);
    complete(0,0); check("first callback starts second without publish", starts == 2 && !adc_stage_mdma_jobs[0].done && enf_eng[0].w == 0u);
    complete(0,0); adc_stage_mdma_reap(0);
    check("two segments exact across source wrap", exact(0,ENF_ADC_RING-128u,512u) && enf_eng[0].w == ENF_ADC_RING+384u);
    {
        uint32_t r=0x92b33491u; unsigned k; int all=1;
        for (k=0; k<256; k++) {
            uint32_t from, n; int ch;
            setup(); r = r*1664525u + 1013904223u; ch=(int)(r%3u);
            r = r*1664525u + 1013904223u;
            from = (k%2u == 0u) ? ENF_ADC_STAGE_RING - (r%9000u) : r % ENF_ADC_STAGE_RING;
            r = r*1664525u + 1013904223u; n = 272u + r % (8192u-272u+1u);
            if (!begin(ch,from,n)) { all=0; break; }
            while (!adc_stage_mdma_jobs[ch].done) complete(ch,0);
            adc_stage_mdma_reap(ch);
            if (enf_eng[ch].w != (uint64_t)from+n || !exact(ch,from,n)
                || adc_stage[ch][(from-1u)&ENF_ADC_STAGE_MASK] != 0xA5A5u
                || adc_stage[ch][(from+n)&ENF_ADC_STAGE_MASK] != 0xA5A5u) { all=0; break; }
        }
        check("256 deterministic spans across three channels and stage/source wrap are exact with untouched neighbors", all);
    }
    setup(); check("second-segment failure test starts", begin(0, ENF_ADC_RING-128u, 512u));
    reject_start=1; complete(0,0); adc_stage_mdma_reap(0);
    check("second-segment refusal invalidates the complete span", !adc_stage_mdma_ready
          && enf_eng[0].stage_valid_from == ENF_ADC_RING+384u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_ERROR].count == 1u);
    /* Actual status -> deferred wrap copy -> delayed TC -> reap. The
     * conservative TC guard must invalidate the copy, but the callback must
     * not advance the source cursor by a second ring after reap. */
    setup(); adc_stage_force=1u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("delayed TC MDMA fixture starts", port_engine_start(NULL,200000u,8u,85u) == 0 && adc_stage_mdma_ready);
    {
        uint64_t lost=0u, w;
        enf_eng[0].w=ENF_ADC_RING-400u;
        enf_eng[0].prev_pos=ENF_ADC_RING-400u;
        stub_dma1_stream5.NDTR=ENF_ADC_RING-100u;
        w=port_engine_status64(NULL,ENF_ADC_RING-400u,&lost);
        check("MDMA defers publication across observed wrap", w==ENF_ADC_RING-400u && adc_stage_mdma_jobs[0].busy);
        while (!adc_stage_mdma_jobs[0].done) complete(0,0);
        ENF_STM32_OnAdcDmaTc(0);
        w=port_engine_status64(NULL,ENF_ADC_RING-400u,&lost);
        check("delayed TC conservatively invalidates staged copy without extra lap",
              w==ENF_ADC_RING+100u && lost==500u && !adc_stage_mdma_ready);
        stub_dma1_stream5.NDTR=ENF_ADC_RING-101u;
        w=port_engine_status64(NULL,ENF_ADC_RING+100u,&lost);
        check("after reap cursor resumes at correct physical index", w==ENF_ADC_RING+101u && lost==0u);
    }
    port_engine_stop(NULL);
    setup(); check("post-completion TC test starts", begin(0,0u,512u));
    complete(0,0); adc_tc_laps[0]++; adc_stage_mdma_reap(0);
    check("TC after completion but before reap still conservatively rejects", !adc_stage_mdma_ready
          && enf_eng[0].stage_valid_from == 512u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_TC].count == 1u);
    setup(); check("small span uses CPU fallback", !begin(0,0u,255u) && starts == 0);
    check("oversized span uses CPU fallback", !begin(0,0u,8193u) && starts == 0);
    check("insufficient source margin refuses job", !adc_stage_mdma_begin(0,0,512,512,512,0,0,1000,479999,0,0));
    setup(); reject_start=1;
    check("start refusal disables MDMA without publishing", !begin(0,0,512) && !adc_stage_mdma_ready && enf_eng[0].w == 0
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_START_FAIL].count == 1u);
    setup(); check("injected DMA error starts", begin(0,0,512)); complete(0,1); adc_stage_mdma_reap(0);
    check("error invalidates span and disables MDMA", enf_eng[0].stage_valid_from == 512 && enf_eng[0].w == 512 && !adc_stage_mdma_ready
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_ERROR].count == 1u);
    setup(); check("injected TC starts", begin(0,0,512)); adc_tc_laps[0]++; complete(0,0); adc_stage_mdma_reap(0);
    check("TC across job conservatively invalidates span", enf_eng[0].stage_valid_from == 512 && !adc_stage_mdma_ready
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_TC].count == 1u);
    setup(); check("slow job starts", begin(0,0,512)); DWT->CYCCNT += 1200000; complete(0,0); adc_stage_mdma_reap(0);
    check("half-margin limit invalidates span", enf_eng[0].stage_valid_from == 512 && !adc_stage_mdma_ready
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_MARGIN].count == 1u);
    setup(); check("guard-rearm fixture starts", begin(0,0,512));
    adc_tc_laps[0]++; complete(0,0); adc_stage_mdma_reap(0);
    check("guard failure leaves old span invalid, only later rearm eligible",
          !adc_stage_mdma_ready && adc_stage_mdma_guard_rearm && enf_eng[0].stage_valid_from == 512u);
    memset(&ENF_DeviceInstance.prof, 0, sizeof ENF_DeviceInstance.prof);
    adc_stage_force=1u; adc_ch_mask=1u;
    check("new START revalidates handles and rearms after guard without repairing old run",
          port_engine_start(NULL,200000u,8u,85u) == 0 && adc_stage_mdma_ready
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_REARM].count == 1u);
    { uint64_t w=0,lost=0; check("rearmed session stops", port_engine_freeze64(NULL,0,&w,&lost) == 0); }
    setup(); check("two-channel fault ordering fixture starts", begin(0,0,512) && begin(1,0,512));
    adc_tc_laps[0]++; complete(0,0); adc_stage_mdma_reap(0);
    complete(1,1); adc_stage_mdma_reap(1);
    check("later hardware error cancels earlier guard rearm", !adc_stage_mdma_guard_rearm && !adc_stage_mdma_ready);
    memset(&ENF_DeviceInstance.prof, 0, sizeof ENF_DeviceInstance.prof);
    adc_stage_force=1u; adc_ch_mask=1u;
    check("new START does not rearm hardware errors", port_engine_start(NULL,200000u,8u,85u) == 0
          && !adc_stage_mdma_ready && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 2u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_REARM].count == 0u);
    { uint64_t w=0,lost=0; check("fault-fallback session stops", port_engine_freeze64(NULL,0,&w,&lost) == 0); }
    setup(); check("reverse fault ordering fixture starts", begin(0,0,512) && begin(1,0,512));
    complete(0,1); adc_stage_mdma_reap(0);
    adc_tc_laps[1]++; complete(1,0); adc_stage_mdma_reap(1);
    check("later guard cannot cancel earlier hardware fault", !adc_stage_mdma_guard_rearm && !adc_stage_mdma_ready);
    setup(); check("invalid config rebind fixture starts", begin(0,0,512));
    adc_tc_laps[0]++; complete(0,0); adc_stage_mdma_reap(0);
    adc_stage_mdma_handles[2]->Init.Priority=0u;
    memset(&ENF_DeviceInstance.prof, 0, sizeof ENF_DeviceInstance.prof);
    adc_stage_force=1u; adc_ch_mask=1u;
    check("new START refuses guard rearm if any Cube channel is invalid",
          port_engine_start(NULL,200000u,8u,85u) == 0 && !adc_stage_mdma_ready
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_MODE].min == 2u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_CFG_CH3].min == 16u
          && ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_GUARD_REARM].count == 0u);
    { uint64_t w=0,lost=0; check("invalid-config fallback session stops", port_engine_freeze64(NULL,0,&w,&lost) == 0); }
    setup(); check("pending job starts", begin(1,0,512)); DWT->CYCCNT += 480000; adc_stage_mdma_reap(1); adc_stage_mdma_reap(1);
    check("pending threshold counted exactly once", ENF_DeviceInstance.prof.site[ENF_PROF_MDMA_PENDING_CH2].count == 1u && enf_eng[1].w == 0u);
    check("safe abort invalidates pending span", adc_stage_mdma_abort_pending() == 0 && aborts == 1 && enf_eng[1].stage_valid_from == 512 && !adc_stage_mdma_ready);
    setup(); check("unsafe abort test starts", begin(0,0,512)); reject_abort=1;
    check("failed abort retains job and unpublished cursor", adc_stage_mdma_abort_pending() == -1 && adc_stage_mdma_jobs[0].busy && enf_eng[0].w == 0);
    setup(); check("guard then abort failure fixture starts", begin(0,0,512) && begin(1,0,512));
    adc_tc_laps[0]++; complete(0,0); adc_stage_mdma_reap(0);
    reject_abort=1;
    check("failed abort revokes rearm granted by another channel's guard",
          adc_stage_mdma_guard_rearm && adc_stage_mdma_abort_pending() == -1
          && !adc_stage_mdma_guard_rearm && adc_stage_mdma_jobs[1].busy);
    /* Deterministic virtual cycle-counter advancement exercises the actual
     * STOP wait and abort, without a timing race or real MDMA interrupt. */
    setup(); adc_stage_force=1u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("STOP timeout fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    check("STOP timeout fixture starts pending MDMA", begin(0,0,512));
    {
        uint64_t w=0x11111111u, lost=0x22222222u; int before=stub_adc_stopdma_calls;
        fake_dwt_step=4800000u;
        check("STOP safely aborts timed-out job, refuses unverified finals and tears down source",
              port_engine_freeze64(NULL,0,&w,&lost) == -1 && aborts == 1
              && stub_adc_stopdma_calls == before+1 && w == 0x11111111u && lost == 0x22222222u
              && !adc_stage_mdma_guard_rearm);
        fake_dwt_step=0u;
    }
    setup(); adc_stage_force=1u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("unsafe STOP fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    check("unsafe STOP fixture starts pending MDMA", begin(0,0,512));
    {
        uint64_t w=0x11111111u, lost=0x22222222u; int before=stub_adc_stopdma_calls;
        reject_abort=1; fake_dwt_step=4800000u;
        check("STOP abort failure keeps source running and never publishes finals",
              port_engine_freeze64(NULL,0,&w,&lost) == -1 && aborts == 1
              && stub_adc_stopdma_calls == before && enf_eng[0].running
              && adc_stage_mdma_jobs[0].busy && w == 0x11111111u && lost == 0x22222222u);
        fake_dwt_step=0u;
    }
    /* Calibration and arming are not samples: even with a long setup,
     * all three sample clocks start only at the shared timer enable. */
    setup(); adc_stage_force=0u; adc_ch_mask=7u; adc_shared_tim6=1u;
    cyc_base=0u; cyc_last=stub_dwt.CYCCNT;
    stub_adc_cal_cycle_advance=480u * 3000u; /* 3 ms per calibration */
    check("long-calibration shared START", port_engine_start(NULL,3000000u,8u,15u) == 0);
    stub_adc_cal_cycle_advance=0u;
    stub_dwt.CYCCNT += 480u * 100u;
    stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-300u;
    {
        uint64_t lost=0u, w=port_engine_status64(NULL,0u,&lost);
        printf("long shared START w=%llu cursors=%llu/%llu/%llu lost=%llu\n",
            (unsigned long long)w, (unsigned long long)enf_eng[0].w,
            (unsigned long long)enf_eng[1].w, (unsigned long long)enf_eng[2].w,
            (unsigned long long)lost);
        check("setup time never invents ADC laps at shared start", w==300u && lost==0u
              && enf_eng[0].w==300u && enf_eng[1].w==300u && enf_eng[2].w==300u);
    }
    port_engine_stop(NULL);

    /* STOP turns the shared timer off, then takes time to drain MDMA and
     * sample channels. Once stopped, elapsed wall time is not ADC progress. */
    setup(); adc_stage_force=0u; adc_ch_mask=7u; adc_shared_tim6=1u;
    cyc_base=0u; cyc_last=stub_dwt.CYCCNT;
    check("slow STOP fixture starts", port_engine_start(NULL,3000000u,8u,15u) == 0);
    adc_stage_mdma_ready=0u;
    stub_dwt.CYCCNT += 480u*100u;
    stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-300u;
    {
        uint64_t lost=0u,w=port_engine_status64(NULL,0u,&lost), frozen=0u;
        check("slow STOP baseline three equal cursors",w==300u && lost==0u);
        /* Each DWT read advances 6 ms, longer than one ring at 3 MS/s;
         * the frozen NDTR represents NO further ADC conversions. */
        fake_after_timer_stop=1; fake_stop_dwt_reads=0;
        check("STOP does not count time spent after timer halt as ADC laps",
              port_engine_freeze64(NULL,w,&frozen,&lost)==0 && frozen==300u && lost==0u
              && enf_eng[0].w==300u && enf_eng[1].w==300u && enf_eng[2].w==300u);
        printf("slow STOP: frozen=%llu cursors=%llu/%llu/%llu lost=%llu\n",(unsigned long long)frozen,
              (unsigned long long)enf_eng[0].w,(unsigned long long)enf_eng[1].w,
              (unsigned long long)enf_eng[2].w,(unsigned long long)lost);
        fake_after_timer_stop=0;
    }

    /* A failed ADC stop must preserve the timer-halt epoch across a later
     * recovery STOP, rather than using the retry's wall-clock time. */
    setup(); adc_stage_force=0u; adc_ch_mask=1u; adc_shared_tim6=1u;
    cyc_base=0u; cyc_last=stub_dwt.CYCCNT;
    check("STOP retry fixture starts", port_engine_start(NULL,3000000u,8u,15u) == 0);
    adc_stage_mdma_ready=0u;
    stub_dwt.CYCCNT += 480u*100u; stub_dma1_stream5.NDTR=ENF_ADC_RING-300u;
    {
        extern int stub_adc_stopdma_fail_once;
        uint64_t lost=0u, frozen=0u, w=port_engine_status64(NULL,0u,&lost);
        stub_adc_stopdma_fail_once=1;
        check("failed ADC STOP retains ownership and halt time",
              port_engine_freeze64(NULL,w,&frozen,&lost)==-1 && enf_eng[0].running);
        stub_dwt.CYCCNT += 480u*20000u;
        check("STOP retry does not invent laps while the timer was off",
              port_engine_freeze64(NULL,w,&frozen,&lost)==0 && frozen==300u && lost==0u);
    }

    /* A missing TC callback and identical modulo NDTR cannot prove that the
     * D2 DMA ring did not lap while the CPU was stalled. The stage is the
     * previously committed reference, deliberately different from D2. */
    setup(); adc_stage_force=1u; adc_ch_mask=1u; adc_shared_tim6=1u;
    cyc_base=0u; cyc_last=stub_dwt.CYCCNT;
    check("raw direct elapsed fixture starts", port_engine_start(NULL,3000000u,8u,15u)==0);
    adc_stage_mdma_ready=0u; adc_stage_on=1u;
    enf_eng[0].w=300u; enf_eng[0].prev_pos=300u; enf_eng[0].stage_valid_from=0u;
    stub_dma1_stream5.NDTR=ENF_ADC_RING-300u;
    stub_adc_ring[2][100]=20u; adc_stage[0][100]=40u;
    {
        uint8_t out=0;
        port_engine_sample_raw_block(0u,100u,1u,8u,&out);
        check("raw direct uses fresh D2 when time and NDTR are safe",out==(20u^0x80u));
        stub_dwt.CYCCNT += 480u*6000u;
        port_engine_sample_raw_block(0u,100u,1u,8u,&out);
        check("raw direct falls back after unobserved full lap with identical NDTR",out==(40u^0x80u));
        enf_eng[0].last_us=port_now_us(NULL);
        fake_dwt_reads=0; fake_advance_read=3; /* after prof start and pre-check */
        port_engine_sample_raw_block(0u,100u,1u,8u,&out);
        check("raw direct falls back if copying is delayed for a full lap",out==(40u^0x80u));
        fake_advance_read=0;
    }

    /* ADC overrun evidence must not disappear behind a pending MDMA job. */
    setup(); adc_stage_force=1u; adc_ch_mask=1u; adc_shared_tim6=1u;
    cyc_base=0u; cyc_last=stub_dwt.CYCCNT;
    check("OVR pending-MDMA fixture starts",port_engine_start(NULL,3000000u,8u,15u)==0);
    check("OVR pending-MDMA job starts",begin(0,0u,512u));
    stub_dwt.CYCCNT += 480u*2500u;
    enf_hw[0].adc->ISR |= ADC_FLAG_OVR;
    {
        uint64_t lost=0;
        (void)port_engine_status64(NULL,0u,&lost);
        check("OVR is captured and cleared while MDMA remains pending",
              adc_ovr_latch_observations[0]==1u && !(enf_hw[0].adc->ISR & ADC_FLAG_OVR)
              && adc_stage_mdma_jobs[0].busy
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_OVR_CH1_MS].count==1u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_OVR_CH1_MS].min==2u);
        (void)port_engine_status64(NULL,0u,&lost);
        check("OVR is counted once per observed latch",adc_ovr_latch_observations[0]==1u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_OVR_CH1_MS].count==1u);
    }
    adc_stage_mdma_abort_pending();

    /* A real unobserved set of wraps must still report loss. The new
     * absolute-TC arithmetic must not merely suppress delayed callbacks. */
    setup(); adc_stage_force=0u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("multi-lap fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    stub_dma1_stream5.NDTR=ENF_ADC_RING-300u;
    ENF_STM32_OnAdcDmaTc(0); ENF_STM32_OnAdcDmaTc(0); ENF_STM32_OnAdcDmaTc(0);
    {
        uint64_t lost=0u, w=port_engine_status64(NULL,0u,&lost);
        check("genuine unobserved TC laps still report loss",
              w==3ull*ENF_ADC_RING+300u && lost==2ull*ENF_ADC_RING+300u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TC_EXTRA].count>0u);
    }
    port_engine_stop(NULL);

    /* TC saturation is a lower bound only. It must neither wrap to zero
     * nor drag a longer-running cursor backward or invent another lap. */
    setup(); adc_stage_force=0u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("saturated TC fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    {
        uint64_t lost=0u, w, base=(uint64_t)UINT32_MAX*ENF_ADC_RING+100u;
        adc_tc_laps[0]=UINT32_MAX; adc_tc_laps_prev[0]=UINT32_MAX;
        enf_eng[0].w=base; enf_eng[0].prev_pos=100u;
        stub_dma1_stream5.NDTR=ENF_ADC_RING-101u;
        ENF_STM32_OnAdcDmaTc(0);
        w=port_engine_status64(NULL,base,&lost);
        check("saturated TC stays saturated while NDTR advances monotonically",
              adc_tc_laps[0]==UINT32_MAX && w==base+1u && lost==0u);
    }
    port_engine_stop(NULL);

    /* NDTR can reload before its TC interrupt handler runs. A poll that
     * sees the wrap must not count that same delayed interrupt as a second
     * whole ring on the next poll. */
    setup(); adc_stage_force=0u; adc_ch_mask=1u; adc_shared_tim6=0u;
    check("delayed TC fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    {
        uint64_t lost=0u, before, after, delayed;
        stub_dma1_stream5.NDTR = 4u;
        before = port_engine_status64(NULL,0u,&lost);
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 2u;
        after = port_engine_status64(NULL,before,&lost);
        ENF_STM32_OnAdcDmaTc(0);
        stub_dma1_stream5.NDTR = ENF_ADC_RING - 3u;
        delayed = port_engine_status64(NULL,after,&lost);
        printf("delayed TC observed before=%llu after=%llu delayed=%llu lost=%llu\n",
            (unsigned long long)before,(unsigned long long)after,
            (unsigned long long)delayed,(unsigned long long)lost);
        check("a delayed TC callback is not a second ADC ring", before == ENF_ADC_RING - 4u
              && after == ENF_ADC_RING + 2u && delayed == ENF_ADC_RING + 3u && lost == 0u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TC_COVERED].count > 0u);
        port_engine_stop(NULL);
    }
    /* Repeat delayed callbacks on only CH1 with three synchronized ADCs and
     * the real stage retention. The hardware cursors move in lockstep. */
    setup(); adc_stage_force=1u; adc_ch_mask=7u; adc_shared_tim6=1u;
    check("three-channel delayed TC fixture starts ADC", port_engine_start(NULL,200000u,8u,85u) == 0);
    adc_stage_mdma_ready=0u; /* synchronous stage copy; isolate cursor math */
    {
        uint64_t w=0u, lost=0u, max_lost=0u; int n;
        for (n=0; n<70; n++) {
            stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=4u;
            w=port_engine_status64(NULL,w,&lost); if(lost>max_lost)max_lost=lost;
            stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-2u;
            ENF_STM32_OnAdcDmaTc(1); ENF_STM32_OnAdcDmaTc(2);
            w=port_engine_status64(NULL,w,&lost); if(lost>max_lost)max_lost=lost;
            ENF_STM32_OnAdcDmaTc(0);
            stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-3u;
            w=port_engine_status64(NULL,w,&lost); if(lost>max_lost)max_lost=lost;
        }
        printf("three-channel delayed TC: CH1=%llu CH2=%llu CH3=%llu max_reported_lost=%llu\n",
            (unsigned long long)enf_eng[0].w,(unsigned long long)enf_eng[1].w,
            (unsigned long long)enf_eng[2].w,(unsigned long long)max_lost);
        check("synchronized physical cursors never diverge on delayed TC callbacks",
              enf_eng[0].w == enf_eng[1].w && enf_eng[1].w == enf_eng[2].w && max_lost == 0u);
        port_engine_stop(NULL);
    }
    /* Synchronized physical NDTR may nevertheless straddle a software
     * elapsed-time rounding threshold on one channel. Characterize this
     * unresolved ambiguity; never silently normalize it away. */
    setup(); ENF_ProfReset(&ENF_DeviceInstance.prof);
    adc_stage_force=0u; adc_ch_mask=7u; adc_shared_tim6=1u;
    check("elapsed ambiguity fixture starts", port_engine_start(NULL,3000000u,8u,15u)==0);
    {
        uint64_t lost=0u, w;
        stub_dwt.CYCCNT += 480u*5400u;
        stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-16200u;
        w=port_engine_status64(NULL,0u,&lost);
        check("shared NDTR baseline aligned", w==16200u && !lost);
        /* Same physical progression for all three channels, but CH2's
         * previous timestamp is one microsecond older. */
        enf_eng[1].last_us -= 1u;
        stub_dwt.CYCCNT += 480u*5461u;
        stub_dma1_stream5.NDTR=stub_dma1_stream4.NDTR=stub_dma1_stream1.NDTR=ENF_ADC_RING-16201u;
        w=port_engine_status64(NULL,16200u,&lost);
        printf("ambiguity w=%llu cursors=%llu/%llu/%llu times=%u/%u/%u counts=%u/%u/%u\n", (unsigned long long)w, (unsigned long long)enf_eng[0].w, (unsigned long long)enf_eng[1].w, (unsigned long long)enf_eng[2].w, ENF_DeviceInstance.prof.site[48].min, ENF_DeviceInstance.prof.site[49].min, ENF_DeviceInstance.prof.site[50].min, ENF_DeviceInstance.prof.site[48].count, ENF_DeviceInstance.prof.site[49].count, ENF_DeviceInstance.prof.site[50].count);
        check("one-us threshold ambiguity recorded per affected channel",
              enf_eng[1].w == enf_eng[0].w + ENF_ADC_RING
              && enf_eng[2].w == enf_eng[0].w
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TIME_EXTRA_CH2].count==1u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TIME_EXTRA_CH2].min==10u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TIME_EXTRA_CH1].count==0u
              && ENF_DeviceInstance.prof.site[ENF_PROF_ADC_TIME_EXTRA_CH3].count==0u);
        port_engine_stop(NULL);
    }
    /* Poll timestamps describe observed latches, not physical latch times.
     * The high-level counter can span runs; these profile rows cannot. */
    setup(); ENF_ProfReset(&ENF_DeviceInstance.prof);
    adc_stage_force=0u; adc_ch_mask=7u; adc_shared_tim6=1u;
    check("DAC observation fixture starts",port_engine_start(NULL,3000000u,8u,15u)==0);
    ENF_DeviceInstance.streaming=1u;
    awg_on[0]=1u; awg_on[1]=0u; awg_points[0]=0u; stub_dac1.SR=DAC_SR_DMAUDR1|DAC_SR_DMAUDR2;
    stub_dwt.CYCCNT += 480u*12500u; dac_poll_recover();
    printf("DAC epoch=%llu now=%llu valid=%u ms=%u/%u counts=%u/%u\n", (unsigned long long)adc_profile_epoch_us, (unsigned long long)port_now_us(NULL), adc_profile_epoch_valid, ENF_DeviceInstance.prof.site[51].min, ENF_DeviceInstance.prof.site[52].min, ENF_DeviceInstance.prof.site[51].count, ENF_DeviceInstance.prof.site[52].count);
    check("DAC underrun observations use common ADC epoch",
          ENF_DeviceInstance.prof.site[ENF_PROF_DAC_UNDERRUN_CH1_MS].count==1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_DAC_UNDERRUN_CH1_MS].min==12u
          && ENF_DeviceInstance.prof.site[ENF_PROF_DAC_UNDERRUN_CH2_MS].count==1u
          && ENF_DeviceInstance.prof.site[ENF_PROF_DAC_UNDERRUN_CH2_MS].min==12u);
    ENF_DeviceInstance.streaming=0u; stub_dac1.SR=0u; port_engine_stop(NULL);
    printf("MDMA HOST ADAPTER: %d/%d (fake HAL, not a board test)\n",pass,total);
    return pass == total ? 0 : 1;
}
