#!/bin/sh
# Linux fake-HAL test of the actual optional MDMA port implementation.
# 32-bit HAL addresses require a non-PIE binary with low static addresses;
# the test refuses to pass if the host places its buffers above 4 GiB.
# This models neither MCU interrupts nor real cache/bus timing.
set -eu
cd "$(dirname "$0")"
mkdir -p build
CC="${CC:-cc}"
mapping='-DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1 -DENF_ADC_MDMA_HANDLE_CH2=fake_stage_handle2 -DENF_ADC_MDMA_HANDLE_CH3=fake_stage_handle3'
common="-std=c99 -Wall -Wextra -Werror -fno-pie -no-pie -ffunction-sections -fdata-sections -Wl,--gc-sections -DENF_ADC_STAGE_USE_MDMA -DENF_TEST_DWT_AUTO $mapping -Istubs -I.. -I../../../libs/FFT_lib/include"
# Intentional word splitting for compiler flags.
# shellcheck disable=SC2086
"$CC" $common -O2 test_mdma_host.c stubs/stub_impl.c ../enf_prof.c -lm -o build/test_mdma_host
./build/test_mdma_host
# Sanitizers are mandatory here; do not silently skip them.
# shellcheck disable=SC2086
"$CC" $common -O1 -g -fsanitize=address,undefined test_mdma_host.c stubs/stub_impl.c ../enf_prof.c -lm -o build/test_mdma_host_asan
./build/test_mdma_host_asan
# The optional profile-off variant must compile too.
# shellcheck disable=SC2086
"$CC" -std=c99 -Wall -Wextra -Werror -O2 -DENF_ADC_STAGE_USE_MDMA -DENF_PROF_DISABLE $mapping \
    -Istubs -I.. -I../../../libs/FFT_lib/include -c ../enf_stm32_port.c -o build/test_mdma_profile_off.o
# Missing ownership mapping must fail at compile time (rather than falling
# back to the owner's Channel0). Compiled-out default must still compile.
if "$CC" -std=c99 -O2 -DENF_ADC_STAGE_USE_MDMA -Istubs -I.. -I../../../libs/FFT_lib/include \
    -c ../enf_stm32_port.c -o build/test_mdma_missing_map.o 2>build/test_mdma_missing_map.log; then
    echo 'FAIL MDMA enabled with no explicit ownership mapping'; exit 1
fi
grep -q 'ADC stage MDMA requires three explicit' build/test_mdma_missing_map.log
# Every incomplete assignment must also fail, even if the feature flag has
# value zero: the contract uses defined(), not the numeric value of the flag.
for flags in \
    '-DENF_ADC_STAGE_USE_MDMA=0' \
    '-DENF_ADC_STAGE_USE_MDMA -DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1' \
    '-DENF_ADC_STAGE_USE_MDMA -DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1 -DENF_ADC_MDMA_HANDLE_CH2=fake_stage_handle2' \
    '-DENF_ADC_STAGE_USE_MDMA -DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1 -DENF_ADC_MDMA_HANDLE_CH3=fake_stage_handle3' \
    '-DENF_ADC_STAGE_USE_MDMA -DENF_ADC_MDMA_HANDLE_CH2=fake_stage_handle2 -DENF_ADC_MDMA_HANDLE_CH3=fake_stage_handle3'; do
    # shellcheck disable=SC2086
    if "$CC" -std=c99 -O2 $flags -Istubs -I.. -I../../../libs/FFT_lib/include \
        -c ../enf_stm32_port.c -o build/test_mdma_incomplete.o 2>build/test_mdma_incomplete.log; then
        echo "FAIL MDMA accepted incomplete mapping: $flags"; exit 1
    fi
    grep -q 'ADC stage MDMA requires three explicit' build/test_mdma_incomplete.log
done
echo 'MDMA incomplete mappings and defined-to-zero flag rejected'
"$CC" -std=c99 -Wall -Wextra -Werror -O2 -Istubs -I.. -I../../../libs/FFT_lib/include \
    -c ../enf_stm32_port.c -o build/test_mdma_compiled_out.o
echo 'MDMA compiled-out works; missing explicit mapping rejected'
echo 'MDMA enabled / profiler disabled: port compile OK (fake HAL)'
