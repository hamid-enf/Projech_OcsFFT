#!/bin/sh
# Linux fake-HAL test of the actual optional MDMA port implementation.
# 32-bit HAL addresses require a non-PIE binary with low static addresses;
# the test refuses to pass if the host places its buffers above 4 GiB.
# This models neither MCU interrupts nor real cache/bus timing.
set -eu
cd "$(dirname "$0")"
mkdir -p build
CC="${CC:-cc}"
common='-std=c99 -Wall -Wextra -Werror -fno-pie -no-pie -ffunction-sections -fdata-sections -Wl,--gc-sections -DENF_ADC_STAGE_USE_MDMA -DENF_TEST_DWT_AUTO -Istubs -I.. -I../../../libs/FFT_lib/include'
# Intentional word splitting for compiler flags.
# shellcheck disable=SC2086
"$CC" $common -O2 test_mdma_host.c stubs/stub_impl.c ../enf_prof.c -lm -o build/test_mdma_host
./build/test_mdma_host
# Sanitizers are mandatory here; do not silently skip them.
# shellcheck disable=SC2086
"$CC" $common -O1 -g -fsanitize=address,undefined test_mdma_host.c stubs/stub_impl.c ../enf_prof.c -lm -o build/test_mdma_host_asan
./build/test_mdma_host_asan
# The optional profile-off variant must compile too.
"$CC" -std=c99 -Wall -Wextra -Werror -O2 -DENF_ADC_STAGE_USE_MDMA -DENF_PROF_DISABLE \
    -Istubs -I.. -I../../../libs/FFT_lib/include -c ../enf_stm32_port.c -o build/test_mdma_profile_off.o
echo 'MDMA enabled / profiler disabled: port compile OK (fake HAL)'
