#!/bin/sh
# Known failing regression, intentionally separate from the passing MDMA suite.
# Runs the actual port with fake HAL; exit 1 means the bug is reproduced.
# It does not model MCU interrupt timing, cache, buses or physical samples.
set -eu
cd "$(dirname "$0")"
mkdir -p build
CC="${CC:-cc}"
mapping='-DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1 -DENF_ADC_MDMA_HANDLE_CH2=fake_stage_handle2 -DENF_ADC_MDMA_HANDLE_CH3=fake_stage_handle3'
# shellcheck disable=SC2086
"$CC" -std=c99 -Wall -Wextra -Werror -O2 -fno-pie -no-pie -ffunction-sections -fdata-sections -Wl,--gc-sections \
    -DENF_ADC_STAGE_USE_MDMA -DENF_TEST_DWT_AUTO -DENF_TEST_ADC_TC_REPRO $mapping \
    -Istubs -I.. -I../../../libs/FFT_lib/include \
    test_mdma_host.c stubs/stub_impl.c ../enf_prof.c -lm -o build/repro_adc_delayed_tc
./build/repro_adc_delayed_tc
