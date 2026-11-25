/* Portable product firmware with fake engines and TX; not hardware. */
#define ENF_STOP_PROBE_MAIN previous_stop_fixture_main
#include "../AdcStopDrainProbe/stop_test.c"

static ENF_Port test_port;
static unsigned dac_stops, pat_stops, dac_applies, dac_syncs, pat_applies, pat_syncs, pwm_applies, mode_on, mode_off;
static unsigned logic_starts, logic_stream_starts;
static int dac_fail, pat_fail, dac_apply_failure, pat_apply_failure;
static unsigned last_pat_hold;
static int test_dac_stop(void *c, uint8_t ch) { (void)c; dac_stops++; return dac_fail == (int)ch ? -1 : 0; }
static int test_pat_stop(void *c, uint8_t ch) { (void)c; pat_stops++; return pat_fail == (int)ch ? -1 : 0; }
static int test_dac_apply(void *c,uint8_t ch,const uint16_t *v,uint16_t n,uint16_t p,uint16_t a)
{ (void)c;(void)ch;(void)v;(void)n;(void)p;(void)a;dac_applies++;return dac_apply_failure ? -1 : 0; }
static int test_dac_sync(void *c) { (void)c;dac_syncs++;return 1; }
static int test_pat_apply(void *c,uint8_t o,const uint32_t *v,uint16_t n,uint16_t p,uint32_t a,uint8_t d,uint8_t i)
{ (void)c;(void)o;(void)v;(void)n;(void)p;(void)a;(void)d;(void)i;pat_applies++;return pat_apply_failure ? -1 : 0; }
static int test_pat_apply_ex(void *c,uint8_t o,const uint32_t *v,uint16_t n,uint16_t p,uint32_t a,uint8_t d,uint8_t i,uint16_t repeat,uint8_t hold)
{ (void)c;(void)o;(void)v;(void)n;(void)p;(void)a;(void)d;(void)i;(void)repeat;pat_applies++;last_pat_hold=hold;return pat_apply_failure ? -1 : 0; }
static uint8_t test_pat_sync(void *c,uint8_t m) { (void)c;pat_syncs++;return m; }
static int test_pwm_apply(void *c,uint8_t o,uint16_t p,uint32_t a,uint32_t r,uint8_t d,uint8_t i)
{ (void)c;(void)o;(void)p;(void)a;(void)r;(void)d;(void)i;pwm_applies++;return 0; }
static void test_mode(void *c,uint8_t on) { (void)c;if(on) mode_on++;else mode_off++; }
static int test_logic_start(void *c,uint32_t rate,uint32_t depth,uint16_t mask,uint16_t value,uint16_t pre,uint16_t groups)
{ (void)c;(void)rate;(void)depth;(void)mask;(void)value;(void)pre;(void)groups;logic_starts++;return 0; }
static int test_logic_stream_start(void *c,uint32_t rate,uint32_t depth,uint16_t groups)
{ (void)c;(void)rate;(void)depth;(void)groups;logic_stream_starts++;return 0; }
static int output_fault(void)
{
#ifdef PROBE_HAS_OUTPUT_FAULT
    return device.output_quiesce_fault != 0u;
#else
    return 0;
#endif
}
static void fresh_case(uint8_t streaming)
{
    init_case(0u,1u); device.streaming=streaming; test_port=freeze_port;
    test_port.dac_stop=test_dac_stop; test_port.dac_apply=test_dac_apply; test_port.dac_sync_all=test_dac_sync;
    test_port.pwm_pattern_stop=test_pat_stop; test_port.pwm_pattern_apply=test_pat_apply;
    test_port.pwm_pattern_sync_start=test_pat_sync; test_port.pwm_apply=test_pwm_apply; test_port.logic_maxperf=test_mode;
    test_port.logic_start=test_logic_start; test_port.logic_stream_start=test_logic_stream_start;
    device.port=&test_port; dac_fail=pat_fail=-1; dac_apply_failure=pat_apply_failure=0; last_pat_hold=99u;
    dac_stops=pat_stops=dac_applies=dac_syncs=pat_applies=pat_syncs=pwm_applies=mode_on=mode_off=0u;
    logic_starts=logic_stream_starts=0u;
}
static int response_is(uint8_t cmd,uint8_t seq,uint8_t status)
{
    unsigned n=0u,i;
    for(i=0;i<packets_count;i++) if(lengths[i]>=18u && packets[i][12]==ENF_CH_CTL_RESPONSE
       && packets[i][15]==(uint8_t)(cmd|0x80u) && packets[i][16]==seq && packets[i][17]==status) n++;
    return n==1u;
}
static int eos_after(uint8_t cmd,uint8_t seq,uint8_t status)
{
    unsigned a=0u,e=0u,i;
    for(i=0;i<packets_count;i++) {
        if(lengths[i]>=18u && packets[i][12]==ENF_CH_CTL_RESPONSE && packets[i][15]==(uint8_t)(cmd|0x80u)
           && packets[i][16]==seq && packets[i][17]==status) a=i+1u;
        if(lengths[i]>=15u && packets[i][5]==9u && packets[i][12]==ENF_CH_END_OF_SESSION) e=i+1u;
    }
    return a>0u && e>a && !device.eos_pending;
}
static const uint8_t dac_plan[]={ENF_TAG_DAC_CHANNEL,1,0,ENF_TAG_DAC_POINTS,2,16,0,
    ENF_TAG_DAC_PSC,2,0,0,ENF_TAG_DAC_ARR,2,99,0};
static const uint8_t dac_stop[]={ENF_TAG_DAC_CHANNEL,1,0,ENF_TAG_DAC_ENABLE,1,0};
static const uint8_t dac_sync[]={ENF_TAG_DAC_SYNC,1,1};
static const uint8_t dac_last[]={0,0,1,0,42,0};
static const uint8_t pat_plan[]={ENF_TAG_PWM_OUTPUT,1,0,ENF_TAG_PAT_POINTS,2,2,0,
    ENF_TAG_PWM_PSC,2,0,0,ENF_TAG_PWM_ARR,4,99,0,0,0};
static const uint8_t pat_stop[]={ENF_TAG_PWM_OUTPUT,1,0,ENF_TAG_PWM_ENABLE,1,0};
static const uint8_t pat_hold_plan[]={ENF_TAG_PWM_OUTPUT,1,0,ENF_TAG_PAT_POINTS,2,2,0,
    ENF_TAG_PWM_PSC,2,0,0,ENF_TAG_PWM_ARR,4,99,0,0,0,ENF_TAG_PAT_HOLD,1,1};
static const uint8_t pat_hold_plan1[]={ENF_TAG_PWM_OUTPUT,1,1,ENF_TAG_PAT_POINTS,2,2,0,
    ENF_TAG_PWM_PSC,2,0,0,ENF_TAG_PWM_ARR,4,99,0,0,0,ENF_TAG_PAT_HOLD,1,1};
static const uint8_t pat_first[]={0,0,1,0,25,0,0,0};
static const uint8_t pat_last[]={0,0,1,0,42,0,0,0};
static const uint8_t pat_complete[]={0,0,2,0,25,0,0,0,42,0,0,0};
static const uint8_t pwm_run[]={ENF_TAG_PWM_OUTPUT,1,0,ENF_TAG_PWM_PSC,2,0,0,
    ENF_TAG_PWM_ARR,4,99,0,0,0,ENF_TAG_PWM_CCR,4,50,0,0,0};
static const uint8_t hi_on[]={ENF_TAG_LOGIC_RATE,4,0,0x2d,0x31,1, ENF_TAG_LOGIC_GROUP,1,ENF_LOGIC_GROUP_H,
    ENF_TAG_LOGIC_MAXPERF,1,1};
static const uint8_t lo_off[]={ENF_TAG_LOGIC_RATE,4,0x40,0x42,0x0f,0, ENF_TAG_LOGIC_MAXPERF,1,0};
static void stage_tables(void)
{
    device.dac.ch[0].configured=1u; device.dac.ch[0].points=16u; device.dac.ch[0].received=15u;
    device.pwm.pat[0].configured=1u; device.pwm.pat[0].points=2u; device.pwm.pat[0].received=1u;
    device.pwm.pat[0].arr=99u; device.pwm.pat_staging_output=0u;
}
static void successful_transition(void)
{
    uint8_t on=1u; fresh_case(1u);
    device.dac.ch[0].running=device.dac.ch[1].running=1u;
    device.pwm.pat[0].running=1u; device.pwm.pat[1].hold_start=1u;
#ifdef PROBE_HAS_OUTPUT_FAULT
    device.pwm.pat[1].hardware_owned=1u; /* model an already applied held pattern */
#endif
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,10,&on,1);
    check("successful entry freezes ADC and stops DAC and DMA patterns", response_is(ENF_CMD_LOGIC_MAXPERF,10,ENF_ST_OK)
          && freeze_calls==1u && device.logic.maxperf && !device.streaming && dac_stops==2u && pat_stops==2u
          && !device.dac.ch[0].running && !device.dac.ch[1].running && !device.pwm.pat[0].running
          && !device.pwm.pat[1].hold_start && mode_on==1u && !output_fault());
    check("successful entry submits observed tail and EOS", tail_is_exact(0u,1u,12u,100u,123u)
          && eos_after(ENF_CMD_LOGIC_MAXPERF,10,ENF_ST_OK));
}
static void refused_restarts(void)
{
    uint8_t on=1u,off=0u,mask=1u,pk[]={'P','K',ENF_PACKED_RAW_VERSION,12u},started=99u;
    unsigned before; fresh_case(0u); stage_tables();
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,11,&on,1);
    check("setup MAXPERF is active", response_is(ENF_CMD_LOGIC_MAXPERF,11,ENF_ST_OK) && device.logic.maxperf);
    before=engine_starts; ENF_CtlDispatch(&device,ENF_CMD_START,12,NULL,0);
    check("MAXPERF refuses ADC START before touching the engine", response_is(ENF_CMD_START,12,ENF_ST_BUSY)
          && engine_starts==before && !device.streaming && device.sid==9u);
    ENF_CtlDispatch(&device,ENF_CMD_START,13,pk,sizeof(pk));
    check("MAXPERF also refuses packed ADC START", response_is(ENF_CMD_START,13,ENF_ST_BUSY) && engine_starts==before);
    check("direct DAC plan is refused while active", ENF_DacCommand(&device,dac_plan,sizeof(dac_plan))==ENF_ST_BUSY
          && device.dac.ch[0].received==15u);
    check("direct DAC final chunk is refused without consuming data", ENF_DacDataCommand(&device,dac_last,sizeof(dac_last))==ENF_ST_BUSY
          && device.dac.ch[0].received==15u && dac_applies==0u);
    check("direct DAC sync is refused", ENF_DacCommand(&device,dac_sync,sizeof(dac_sync))==ENF_ST_BUSY && dac_syncs==0u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_DAC_DATA,14,dac_last,sizeof(dac_last));
    check("wire DAC final chunk is refused", response_is(ENF_CMD_SET_DAC_DATA,14,ENF_ST_BUSY) && dac_applies==0u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_DAC,28,dac_plan,sizeof(dac_plan));
    check("wire DAC plan is refused", response_is(ENF_CMD_SET_DAC,28,ENF_ST_BUSY) && device.dac.ch[0].received==15u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_DAC,29,dac_sync,sizeof(dac_sync));
    check("wire DAC sync is refused", response_is(ENF_CMD_SET_DAC,29,ENF_ST_BUSY) && dac_syncs==0u);
    check("DAC stop remains allowed", ENF_DacCommand(&device,dac_stop,sizeof(dac_stop))==ENF_ST_OK);
    check("direct PWM pattern plan is refused", ENF_PwmPatternCommand(&device,pat_plan,sizeof(pat_plan))==ENF_ST_BUSY
          && device.pwm.pat[0].received==1u);
    check("direct PWM pattern final chunk is refused without consuming data", ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_BUSY
          && device.pwm.pat[0].received==1u && pat_applies==0u);
    check("direct PWM synchronized start is refused", ENF_PwmSyncStartCommand(&device,&mask,1,&started)==ENF_ST_BUSY
          && pat_syncs==0u && started==0u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_PWM_PATTERN_DATA,15,pat_last,sizeof(pat_last));
    check("wire PWM pattern final chunk is refused", response_is(ENF_CMD_SET_PWM_PATTERN_DATA,15,ENF_ST_BUSY) && pat_applies==0u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_PWM_PATTERN,30,pat_plan,sizeof(pat_plan));
    check("wire PWM pattern plan is refused", response_is(ENF_CMD_SET_PWM_PATTERN,30,ENF_ST_BUSY) && device.pwm.pat[0].received==1u);
    ENF_CtlDispatch(&device,ENF_CMD_PWM_SYNC_START,31,&mask,1);
    check("wire PWM synchronized start is refused", response_is(ENF_CMD_PWM_SYNC_START,31,ENF_ST_BUSY) && pat_syncs==0u);
    check("PWM pattern stop remains allowed", ENF_PwmPatternCommand(&device,pat_stop,sizeof(pat_stop))==ENF_ST_OK);
    check("static timer PWM remains available as a non-DMA source", ENF_PwmCommand(&device,pwm_run,sizeof(pwm_run))==ENF_ST_OK && pwm_applies==1u);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,16,&off,1);
    check("explicit OFF leaves exclusive mode", response_is(ENF_CMD_LOGIC_MAXPERF,16,ENF_ST_OK) && !device.logic.maxperf && mode_off==1u);
    check("after OFF staged DAC completes with unchanged final data", ENF_DacDataCommand(&device,dac_last,sizeof(dac_last))==ENF_ST_OK
          && dac_applies==1u && device.dac.ch[0].table[15]==42u);
    check("after OFF staged PWM pattern completes", ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_OK
          && pat_applies==1u && device.pwm.pat_table[1]==42u);
    check("after OFF a new pattern plan remains valid on a capable fake output", ENF_PwmPatternCommand(&device,pat_plan,sizeof(pat_plan))==ENF_ST_OK
          && device.pwm.pat[0].received==0u);
    ENF_CtlDispatch(&device,ENF_CMD_START,17,NULL,0);
    check("after OFF ADC can start normally", response_is(ENF_CMD_START,17,ENF_ST_OK) && engine_starts==before+1u && device.streaming);
}
static void output_failures(void)
{
    uint8_t on=1u,off=0u; unsigned calls;
    fresh_case(1u); device.dac.ch[0].running=device.dac.ch[1].running=1u;
    device.pwm.pat[0].running=1u; dac_fail=0;
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,20,&on,1);
    check("failed DAC stop returns BUSY and preserves unknown running state", response_is(ENF_CMD_LOGIC_MAXPERF,20,ENF_ST_BUSY)
          && device.dac.ch[0].running && !device.logic.maxperf && mode_on==0u && output_fault());
    check("failed output stop still attempts other competing stops", dac_stops==2u && pat_stops==1u
          && !device.dac.ch[1].running && !device.pwm.pat[0].running);
    check("ADC EOS still follows failed mode response", freeze_calls==1u && tail_is_exact(0u,1u,12u,100u,123u)
          && eos_after(ENF_CMD_LOGIC_MAXPERF,20,ENF_ST_BUSY));
    calls=dac_stops; ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,20,&on,1);
    check("BUSY retry is cached without repeating output stops", dac_stops==calls && !device.eos_pending);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,21,&on,1);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,22,&off,1);
    check("output fault sticks across explicit ON and OFF", response_is(ENF_CMD_LOGIC_MAXPERF,21,ENF_ST_BUSY)
          && response_is(ENF_CMD_LOGIC_MAXPERF,22,ENF_ST_BUSY) && mode_on==0u && mode_off==0u);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,23,hi_on,sizeof(hi_on));
    check("output fault rejects inline ON too", response_is(ENF_CMD_SET_LOGIC,23,ENF_ST_BUSY) && !device.logic.maxperf);
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,24,lo_off,sizeof(lo_off));
    check("ordinary same-mode LA config remains available", response_is(ENF_CMD_SET_LOGIC,24,ENF_ST_OK));
    ENF_CtlDispatch(&device,ENF_CMD_START,40,NULL,0);
    check("output fault refuses ADC START without touching the engine", response_is(ENF_CMD_START,40,ENF_ST_BUSY) && engine_starts==0u);
    check("output fault refuses direct finite LA ARM", ENF_LogicArm(&device)==ENF_ST_BUSY && logic_starts==0u);
    check("output fault refuses direct live LA ARM", ENF_LogicStreamArm(&device)==ENF_ST_BUSY && logic_stream_starts==0u);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_ARM,41,NULL,0);
    check("output fault refuses wire finite LA ARM", response_is(ENF_CMD_LOGIC_ARM,41,ENF_ST_BUSY) && logic_starts==0u);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_STREAM_ARM,42,NULL,0);
    check("output fault refuses wire live LA ARM", response_is(ENF_CMD_LOGIC_STREAM_ARM,42,ENF_ST_BUSY) && logic_stream_starts==0u);
    /* A recovered callback must not mask a missing sticky-fault gate. */
    dac_fail=-1;
    check("output fault refuses direct DAC plan", ENF_DacCommand(&device,dac_plan,sizeof(dac_plan))==ENF_ST_BUSY);
    check("output fault refuses direct pattern plan", ENF_PwmPatternCommand(&device,pat_plan,sizeof(pat_plan))==ENF_ST_BUSY);
    check("output fault also refuses static PWM retune", ENF_PwmCommand(&device,pwm_run,sizeof(pwm_run))==ENF_ST_BUSY && pwm_applies==0u);
    check("output fault still allows a parked PWM stop", ENF_PwmCommand(&device,pat_stop,sizeof(pat_stop))==ENF_ST_OK);
    dac_fail=-1;
    check("failed output may be stopped but fault stays sticky", ENF_DacCommand(&device,dac_stop,sizeof(dac_stop))==ENF_ST_OK
          && !device.dac.ch[0].running && output_fault());
    fresh_case(0u); device.pwm.pat[0].running=1u; device.pwm.pat[1].hold_start=1u; pat_fail=0;
#ifdef PROBE_HAS_OUTPUT_FAULT
    device.pwm.pat[1].hardware_owned=1u;
#endif
    ENF_CtlDispatch(&device,ENF_CMD_SET_LOGIC,25,hi_on,sizeof(hi_on));
    check("failed pattern stop returns BUSY and preserves its running state", response_is(ENF_CMD_SET_LOGIC,25,ENF_ST_BUSY)
          && device.pwm.pat[0].running && !device.pwm.pat[1].hold_start && !device.logic.maxperf && output_fault());
    fresh_case(0u); device.dac.ch[0].running=1u; test_port.dac_stop=NULL;
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,26,&on,1);
    check("missing DAC stop hook cannot produce MAXPERF success", response_is(ENF_CMD_LOGIC_MAXPERF,26,ENF_ST_BUSY)
          && device.dac.ch[0].running && output_fault() && !mode_on);
    fresh_case(0u); device.pwm.pat[0].hold_start=1u; test_port.pwm_pattern_stop=NULL;
#ifdef PROBE_HAS_OUTPUT_FAULT
    device.pwm.pat[0].hardware_owned=1u;
#endif
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,27,&on,1);
    check("missing pattern stop hook cannot produce MAXPERF success", response_is(ENF_CMD_LOGIC_MAXPERF,27,ENF_ST_BUSY)
          && device.pwm.pat[0].hold_start && output_fault() && !mode_on);
}
static void replacement_and_partial_plans(void)
{
    uint8_t on=1u,off=0u;
    /* The held hardware survives a new, non-held staging plan. */
    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex;
    check("held pattern fixture arms before replacement", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_OK && last_pat_hold==1u);
    check("new plan can be staged while old pattern is held", ENF_PwmPatternCommand(&device,pat_plan,sizeof(pat_plan))==ENF_ST_OK
          && !device.pwm.pat[0].running && !device.pwm.pat[0].hold_start);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,32,&on,1);
    check("MAXPERF stops old held hardware even after a replacement plan", response_is(ENF_CMD_LOGIC_MAXPERF,32,ENF_ST_OK)
          && pat_stops==1u && mode_on==1u);

    /* Purely staged, incomplete held plan has not armed hardware yet. */
    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex; test_port.pwm_pattern_stop=NULL;
    check("staged held plan fixture accepts its first word", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_first,sizeof(pat_first))==ENF_ST_OK);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,33,&on,1);
    check("MAXPERF retains an unarmed incomplete held plan without stop hook", response_is(ENF_CMD_LOGIC_MAXPERF,33,ENF_ST_OK)
          && device.pwm.pat[0].hold_start && device.pwm.pat[0].received==1u && pat_stops==0u);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,34,&off,1);
    check("after OFF incomplete plan still applies held", response_is(ENF_CMD_LOGIC_MAXPERF,34,ENF_ST_OK)
          && ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_OK && last_pat_hold==1u);

    /* An older running pattern must be stopped but the new held plan kept. */
    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex;
    check("running old pattern fixture arms", ENF_PwmPatternCommand(&device,pat_plan,sizeof(pat_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_OK && last_pat_hold==0u);
    check("new held plan stages while older pattern runs", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_first,sizeof(pat_first))==ENF_ST_OK);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,35,&on,1);
    check("MAXPERF stops old running output but retains new held request", response_is(ENF_CMD_LOGIC_MAXPERF,35,ENF_ST_OK)
          && pat_stops==1u && !device.pwm.pat[0].running && device.pwm.pat[0].hold_start);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,36,&off,1);
    check("after OFF replacement data still applies held", response_is(ENF_CMD_LOGIC_MAXPERF,36,ENF_ST_OK)
          && ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_OK && last_pat_hold==1u);

    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex;
    check("other-output staging fixture arms held hardware", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_OK
          && ENF_PwmPatternCommand(&device,pat_hold_plan1,sizeof(pat_hold_plan1))==ENF_ST_OK);
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,38,&on,1);
    check("staging another output cannot preserve a stale old held state", response_is(ENF_CMD_LOGIC_MAXPERF,38,ENF_ST_OK)
          && pat_stops==1u && !device.pwm.pat[0].hold_start && device.pwm.pat[1].hold_start);

    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex;
    check("sync replacement fixture holds old and stages new", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_OK
          && ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_first,sizeof(pat_first))==ENF_ST_OK);
    {
        uint8_t mask=1u,started=0u;
        check("sync of old hardware preserves a new pending hold", ENF_PwmSyncStartCommand(&device,&mask,1,&started)==ENF_ST_OK
              && started==1u && device.pwm.pat[0].running && device.pwm.pat[0].hold_start);
    }
    check("completion stops synced old hardware and applies the new held plan", ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_OK
          && pat_stops==1u && last_pat_hold==1u && !device.pwm.pat[0].running);

    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex;
    check("static replacement fixture holds old and stages new", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_OK
          && ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_first,sizeof(pat_first))==ENF_ST_OK);
    check("static retune halts held hardware without erasing pending hold", ENF_PwmCommand(&device,pwm_run,sizeof(pwm_run))==ENF_ST_OK
          && pat_stops==1u && device.pwm.pat[0].hold_start);
    check("completion after static retune still applies the held plan", ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_OK
          && last_pat_hold==1u);
}
static void failed_output_reconfiguration(void)
{
    uint8_t on=1u;
    fresh_case(0u); device.dac.ch[0].running=1u; dac_fail=0;
    check("DAC reconfiguration stop failure is BUSY and remains owned", ENF_DacCommand(&device,dac_plan,sizeof(dac_plan))==ENF_ST_BUSY
          && device.dac.ch[0].running && output_fault());
    ENF_CtlDispatch(&device,ENF_CMD_LOGIC_MAXPERF,37,&on,1);
    check("failed DAC reconfiguration cannot be hidden from MAXPERF", response_is(ENF_CMD_LOGIC_MAXPERF,37,ENF_ST_BUSY)
          && !device.logic.maxperf && mode_on==0u);
    fresh_case(0u); stage_tables(); dac_apply_failure=1;
    check("failed DAC apply leaves a sticky unknown output", ENF_DacDataCommand(&device,dac_last,sizeof(dac_last))==ENF_ST_PARAM && output_fault());
    check("DAC stop is attempted even after an uncertain apply", ENF_DacCommand(&device,dac_stop,sizeof(dac_stop))==ENF_ST_OK
          && dac_stops==1u && output_fault());
    fresh_case(0u); stage_tables(); pat_apply_failure=1;
    check("failed pattern apply leaves a sticky unknown output", ENF_PwmPatternDataCommand(&device,pat_last,sizeof(pat_last))==ENF_ST_PARAM && output_fault());
    check("pattern stop is attempted even after an uncertain apply", ENF_PwmPatternCommand(&device,pat_stop,sizeof(pat_stop))==ENF_ST_OK
          && pat_stops==1u && output_fault());
    fresh_case(0u); test_port.pwm_pattern_apply_ex=test_pat_apply_ex; pat_apply_failure=1;
    check("failed held apply also leaves a sticky unknown output", ENF_PwmPatternCommand(&device,pat_hold_plan,sizeof(pat_hold_plan))==ENF_ST_OK
          && ENF_PwmPatternDataCommand(&device,pat_complete,sizeof(pat_complete))==ENF_ST_PARAM && output_fault());
    check("held apply failure can still be stopped without clearing the latch", ENF_PwmPatternCommand(&device,pat_stop,sizeof(pat_stop))==ENF_ST_OK
          && pat_stops==1u && output_fault());
    fresh_case(0u); device.dac.ch[0].running=1u; dac_fail=0;
    check("failed ordinary DAC STOP preserves unknown ownership", ENF_DacCommand(&device,dac_stop,sizeof(dac_stop))==ENF_ST_PARAM
          && device.dac.ch[0].running && output_fault());
    fresh_case(0u); device.pwm.pat[0].running=1u; pat_fail=0;
    check("failed ordinary pattern STOP preserves unknown ownership", ENF_PwmPatternCommand(&device,pat_stop,sizeof(pat_stop))==ENF_ST_PARAM
          && device.pwm.pat[0].running && output_fault());
}
int main(void)
{
    assertions=errors=0u; successful_transition(); refused_restarts(); output_failures();
    replacement_and_partial_plans(); failed_output_reconfiguration();
    printf("MAXPERF INTERLOCK: %u passed / %u failed; fake ports and TX only\n",assertions-errors,errors);
    return errors?1:0;
}
