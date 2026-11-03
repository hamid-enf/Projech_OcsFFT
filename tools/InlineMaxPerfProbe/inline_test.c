/* Portable product control + fake engine, LA, DAC, PWM and TX. Not a board. */
#define ENF_STOP_PROBE_MAIN observed_stop_fixture_main
#include "../AdcStopDrainProbe/stop_test.c"

static ENF_Port inline_port;
static unsigned dac_stops, pwm_stops, logic_stops, maxperf_on, maxperf_off, mask_updates;
static unsigned competing_calls_while_adc_active;
static int inline_dac_stop(void *ctx, uint8_t ch) { (void)ctx; (void)ch; dac_stops++; if (device.streaming) competing_calls_while_adc_active++; return 0; }
static int inline_pwm_stop(void *ctx, uint8_t out) { (void)ctx; (void)out; pwm_stops++; if (device.streaming) competing_calls_while_adc_active++; return 0; }
static void inline_logic_stop(void *ctx) { (void)ctx; logic_stops++; }
static void inline_maxperf(void *ctx, uint8_t on) { (void)ctx; if(on) { maxperf_on++; if (device.streaming) competing_calls_while_adc_active++; } else maxperf_off++; }
static void inline_mask(void *ctx, uint16_t mask) { (void)ctx; (void)mask; mask_updates++; }
static const uint8_t hi_on[] = {
    ENF_TAG_LOGIC_RATE, 4u, 0x00u, 0x2Du, 0x31u, 0x01u,
    ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
    ENF_TAG_LOGIC_MAXPERF, 1u, 1u
};
static const uint8_t lo_off[] = {
    ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
    ENF_TAG_LOGIC_MAXPERF, 1u, 0u
};
static const uint8_t bad_depth_on[] = {
    ENF_TAG_LOGIC_DEPTH, 4u, 5u, 0u, 0u, 0u,
    ENF_TAG_LOGIC_MAXPERF, 1u, 1u
};
static const uint8_t hi_off[] = {
    ENF_TAG_LOGIC_RATE, 4u, 0x00u, 0x2Du, 0x31u, 0x01u,
    ENF_TAG_LOGIC_MAXPERF, 1u, 0u
};
static const uint8_t lane_update[] = { ENF_TAG_LOGIC_LANE_MASK, 2u, 3u, 0u };
static void fresh(uint8_t streaming)
{
    init_case(0u,1u); inline_port=freeze_port;
    inline_port.dac_stop=inline_dac_stop; inline_port.pwm_pattern_stop=inline_pwm_stop;
    inline_port.logic_stop=inline_logic_stop; inline_port.logic_maxperf=inline_maxperf;
    inline_port.logic_set_lane_mask=inline_mask; device.port=&inline_port;
    device.streaming=streaming; device.dac.ch[0].running=1u;
    device.pwm.pat[0].running=1u; device.pwm.pat[1].hold_start=1u;
#ifdef PROBE_HAS_OUTPUT_FAULT
    device.pwm.pat[1].hardware_owned=1u; /* held pattern already applied */
#endif
    dac_stops=pwm_stops=logic_stops=maxperf_on=maxperf_off=mask_updates=0u;
    competing_calls_while_adc_active=0u;
}
static int ack(uint8_t cmd, uint8_t seq, uint8_t st)
{
    unsigned i; int found=0;
    for (i=0u;i<packets_count;i++)
        if (lengths[i]>=18u && packets[i][5]==0u && packets[i][12]==ENF_CH_CTL_RESPONSE
            && packets[i][15]==(uint8_t)(cmd|0x80u) && packets[i][16]==seq && packets[i][17]==st) found++;
    return found==1;
}
static int emitted_eos_after_ack(uint8_t cmd, uint8_t seq)
{
    unsigned i, ai=0u, ei=0u;
    for(i=0u;i<packets_count;i++) {
        if(lengths[i]>=18u && packets[i][12]==ENF_CH_CTL_RESPONSE && packets[i][15]==(uint8_t)(cmd|0x80u)
           && packets[i][16]==seq && packets[i][17]==ENF_ST_OK) ai=i+1u;
        if(lengths[i]>=15u && packets[i][5]==9u && packets[i][12]==ENF_CH_END_OF_SESSION) ei=i+1u;
    }
    return ai>0u && ei>ai && !device.eos_pending;
}
static void transition_on(void)
{
    unsigned before;
    fresh(1u); device.logic_armed=1u; device.logic_push_mode=1u;
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,10u,hi_on,sizeof(hi_on));
    check("inline ON freezes observed ADC prefix before config", freeze_calls==1u && !device.streaming
          && tail_is_exact(0u,1u,12u,100u,123u) && device.produced==123u && device.sent==123u);
    check("inline ON quiesces DAC PWM and armed LA", dac_stops==1u && pwm_stops==2u && logic_stops==1u
          && !device.dac.ch[0].running && !device.pwm.pat[0].running && !device.pwm.pat[1].hold_start
          && !device.logic_armed && maxperf_on==1u && !competing_calls_while_adc_active);
    check("inline ON keeps 20 MS/s config and successful response", ack(ENF_CMD_SET_LOGIC,10u,ENF_ST_OK)
          && device.logic.maxperf==1u && device.logic.rate_hz==20000000u && device.logic.groups==ENF_LOGIC_GROUP_H);
    check("inline ON submits EOS for ended SID after response", emitted_eos_after_ack(ENF_CMD_SET_LOGIC,10u));
    before=packets_count; ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,10u,hi_on,sizeof(hi_on));
    check("inline ON retry neither repeats hardware actions nor EOS", packets_count==before+1u
          && freeze_calls==1u && maxperf_on==1u && dac_stops==1u && pwm_stops==2u
          && mask_updates==1u && !device.eos_pending);
}
static void invalid_transaction(void)
{
    fresh(1u); device.cfg.resolution=14u; device.cfg.channels=3u; device.packed_raw=1u;
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,9u,hi_on,sizeof(hi_on));
    check("inline ON preserves frozen packed 14-bit two-channel tail", freeze_calls==1u
          && ack(ENF_CMD_SET_LOGIC,9u,ENF_ST_OK) && tail_is_exact(1u,3u,14u,100u,123u)
          && device.sent==123u && emitted_eos_after_ack(ENF_CMD_SET_LOGIC,9u));
    fresh(1u); ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,11u,bad_depth_on,sizeof(bad_depth_on));
    check("invalid inline ON is refused before any hardware change", ack(ENF_CMD_SET_LOGIC,11u,ENF_ST_PARAM)
          && device.streaming && !freeze_calls && !dac_stops && !pwm_stops && !maxperf_on
          && device.dac.ch[0].running && device.pwm.pat[0].running && !device.logic.maxperf);
}
static void inline_off(void)
{
    uint8_t on=1u; fresh(1u); ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,12u,&on,1u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,13u,lo_off,sizeof(lo_off));
    check("inline OFF calls the same hardware release path", ack(ENF_CMD_SET_LOGIC,13u,ENF_ST_OK)
          && device.logic.maxperf==0u && device.logic.rate_hz==1000000u && maxperf_off==1u);
    fresh(0u); ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,14u,&on,1u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,15u,hi_off,sizeof(hi_off));
    check("invalid inline OFF leaves prior MAXPERF enabled", ack(ENF_CMD_SET_LOGIC,15u,ENF_ST_PARAM)
          && device.logic.maxperf==1u && maxperf_off==0u);
}
static void same_mode(void)
{
    uint8_t on=1u; fresh(0u); ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,16u,&on,1u);
    device.logic_armed=1u; device.logic_push_mode=1u; logic_stops=0u; mask_updates=0u;
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,17u,lane_update,sizeof(lane_update));
    check("same-mode lane update preserves the active LA stream", ack(ENF_CMD_SET_LOGIC,17u,ENF_ST_OK)
          && device.logic_armed && device.logic_push_mode && logic_stops==0u && mask_updates==1u
          && device.logic.lane_mask==3u && maxperf_on==1u);
}
static void failures(void)
{
    uint8_t off=0u; fresh(1u); freeze_failure=1u;
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,18u,hi_on,sizeof(hi_on));
    check("inline freeze failure returns BUSY without config or output changes", ack(ENF_CMD_SET_LOGIC,18u,ENF_ST_BUSY)
          && freeze_calls==1u && device.engine_freeze_fault && !device.streaming && !device.logic.maxperf
          && !dac_stops && !pwm_stops && !maxperf_on && reads==0u && !device.eos_pending);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,19u,&off,1u);
    check("faulted MAXPERF OFF does not restore competing outputs", ack(ENF_CMD_LOGIC_MAXPERF,19u,ENF_ST_BUSY)
          && maxperf_off==0u && device.engine_freeze_fault);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,20u,lo_off,sizeof(lo_off));
    check("normal-mode SET_LOGIC remains available after ADC fault", ack(ENF_CMD_SET_LOGIC,20u,ENF_ST_OK)
          && !device.logic.maxperf && device.engine_freeze_fault);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_ARM,21u,NULL,0u);
    check("normal LA remains armable after ADC fault", ack(ENF_CMD_LOGIC_ARM,21u,ENF_ST_OK)
          && logic_start_calls==1u && device.logic_armed);
}

static void validation_and_legacy(void)
{
    const uint8_t bad_bool[] = { ENF_TAG_LOGIC_MAXPERF,1u,2u };
    const uint8_t bad_len[] = { ENF_TAG_LOGIC_MAXPERF,2u,1u,0u };
    const uint8_t malformed[] = { ENF_TAG_LOGIC_MAXPERF,2u,1u };
    const uint8_t duplicated[] = { ENF_TAG_LOGIC_MAXPERF,1u,0u,ENF_TAG_LOGIC_MAXPERF,1u,1u };
    fresh(1u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,30u,bad_bool,sizeof(bad_bool));
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,31u,bad_len,sizeof(bad_len));
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,32u,malformed,sizeof(malformed));
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,33u,NULL,0u);
    check("malformed and invalid inline requests never quiesce", ack(ENF_CMD_SET_LOGIC,30u,ENF_ST_PARAM)
          && ack(ENF_CMD_SET_LOGIC,31u,ENF_ST_BAD_LEN) && ack(ENF_CMD_SET_LOGIC,32u,ENF_ST_BAD_LEN)
          && ack(ENF_CMD_SET_LOGIC,33u,ENF_ST_BAD_LEN) && device.streaming && !freeze_calls
          && !dac_stops && !pwm_stops && !maxperf_on && !device.logic.maxperf);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,34u,duplicated,sizeof(duplicated));
    check("legacy duplicate TLV final value uses one safe transition", ack(ENF_CMD_SET_LOGIC,34u,ENF_ST_OK)
          && freeze_calls==1u && maxperf_on==1u && !device.streaming && device.logic.maxperf);

    fresh(1u); inline_port=legacy_port; inline_port.dac_stop=inline_dac_stop;
    inline_port.pwm_pattern_stop=inline_pwm_stop; inline_port.logic_maxperf=inline_maxperf;
    device.port=&inline_port;
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,35u,hi_on,sizeof(hi_on));
    check("old no-freeze port still follows legacy stop and ends SID", ack(ENF_CMD_SET_LOGIC,35u,ENF_ST_OK)
          && engine_stops==1u && !freeze_calls && !device.streaming && maxperf_on==1u
          && emitted_eos_after_ack(ENF_CMD_SET_LOGIC,35u));

    fresh(0u); ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,36u,hi_on,sizeof(hi_on));
    check("inline ON while ADC idle still stops output engines without EOS", ack(ENF_CMD_SET_LOGIC,36u,ENF_ST_OK)
          && !freeze_calls && dac_stops==1u && pwm_stops==2u && maxperf_on==1u
          && !device.eos_pending && packets_count==1u);
}
static void fault_from_active_mode(void)
{
    uint8_t off=0u;
    fresh(1u); device.logic.maxperf=1u; device.logic.rate_hz=20000000u; freeze_failure=1u;
    ENF_CtlDispatch(&device,ENF_CMD_STOP,40u,NULL,0u);
    check("setup: STOP failure while MAXPERF was active is sticky", ack(ENF_CMD_STOP,40u,ENF_ST_BUSY)
          && device.engine_freeze_fault && device.logic.maxperf==1u && !device.streaming);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,41u,lo_off,sizeof(lo_off));
    check("inline OFF refuses a faulted active mode without callback", ack(ENF_CMD_SET_LOGIC,41u,ENF_ST_BUSY)
          && device.logic.maxperf==1u && device.logic.rate_hz==20000000u && maxperf_off==0u);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,42u,&off,1u);
    check("explicit OFF refuses a faulted active mode without callback", ack(ENF_CMD_LOGIC_MAXPERF,42u,ENF_ST_BUSY)
          && device.logic.maxperf==1u && maxperf_off==0u);
}
static void direct_api(void)
{
    uint8_t st; fresh(1u); st=ENF_LogicCommand(&device,hi_on,sizeof(hi_on));
    check("direct config API cannot bypass MAXPERF transition", st==ENF_ST_ORDER
          && device.streaming && !freeze_calls && !device.logic.maxperf && !maxperf_on);
    st=ENF_LogicCommand(&device,lo_off,sizeof(lo_off));
    check("direct config API retains same-mode legacy configuration", st==ENF_ST_OK && !device.logic.maxperf);
}
int main(void)
{
    assertions=errors=0u;
    transition_on(); invalid_transaction(); inline_off(); same_mode(); failures();
    validation_and_legacy(); fault_from_active_mode(); direct_api();
    printf("INLINE MAXPERF: %u passed / %u failed; fake ports/TX only\n", assertions-errors, errors);
    return errors ? 1 : 0;
}
