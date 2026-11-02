/* Exercise the actual optional STM32 CRC adapter against a deliberately small
 * fake HAL. The real Cube header is compiled separately by run_port_hal.py.
 * This is not peripheral, ARM execution, timing or board evidence. */
#include "../../firmware/enf/tests/stubs/stm32h7xx_hal.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* Shape and constants named by the H743 HAL. This fake is a behavior fixture,
 * not an ABI replacement; cross-object controls use the user's actual header. */
typedef struct {
    uint8_t DefaultPolynomialUse, DefaultInitValueUse;
    uint32_t GeneratingPolynomial, CRCLength, InitValue;
    uint32_t InputDataInversionMode, OutputDataInversionMode;
} CRC_InitTypeDef;
typedef struct {
    void *Instance;
    CRC_InitTypeDef Init;
    uint32_t InputDataFormat;
} CRC_HandleTypeDef;
#define DEFAULT_POLYNOMIAL_DISABLE ((uint8_t)1u)
#define DEFAULT_INIT_VALUE_DISABLE ((uint8_t)1u)
#define CRC_POLYLENGTH_16B 0x08u
#define CRC_INPUTDATA_INVERSION_BYTE 0x20u
#define CRC_OUTPUTDATA_INVERSION_ENABLE 0x80u
#define CRC_INPUTDATA_FORMAT_BYTES 1u
static uint32_t crc_register_fixture;
#define CRC ((void *)&crc_register_fixture)
static unsigned clock_calls, init_calls, calc_calls;
static int force_init_failure, corrupt_call, config_valid;
#define __HAL_RCC_CRC_CLK_ENABLE() (clock_calls++)
HAL_StatusTypeDef HAL_CRC_Init(CRC_HandleTypeDef *handle);
uint32_t HAL_CRC_Calculate(CRC_HandleTypeDef *handle, uint32_t *buffer, uint32_t length);

#define ENF_CRC_HW 1
#include "../../firmware/enf/enf_stm32_port.c"

/* ASan can retain unrelated vtable sections. These are link-only and must
 * never be called in this CRC fixture. */
int ENF_FftEngineTick(ENF_Device *dev) { (void)dev; abort(); }
uint8_t ENF_LogicGroupValid(uint16_t groups) { (void)groups; abort(); }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t groups)
{ (void)h; (void)d; (void)groups; abort(); }
uint32_t ENF_LogicSolveTimerRate(uint32_t clk, uint32_t req, uint32_t *psc, uint32_t *arr)
{ (void)clk; (void)req; (void)psc; (void)arr; abort(); }

static uint16_t oracle(const uint8_t *p, size_t n)
{
    uint16_t c = 0xffffu;
    size_t i;
    for (i = 0; i < n; i++) {
        unsigned bit;
        c ^= p[i];
        for (bit = 0; bit < 8u; bit++)
            c = (c & 1u) ? (uint16_t)((c >> 1) ^ 0xa001u) : (uint16_t)(c >> 1);
    }
    return c;
}
HAL_StatusTypeDef HAL_CRC_Init(CRC_HandleTypeDef *handle)
{
    init_calls++;
    config_valid = handle->Instance == CRC
        && handle->Init.DefaultPolynomialUse == DEFAULT_POLYNOMIAL_DISABLE
        && handle->Init.DefaultInitValueUse == DEFAULT_INIT_VALUE_DISABLE
        && handle->Init.GeneratingPolynomial == 0x8005u
        && handle->Init.CRCLength == CRC_POLYLENGTH_16B
        && handle->Init.InitValue == 0xffffu
        && handle->Init.InputDataInversionMode == CRC_INPUTDATA_INVERSION_BYTE
        && handle->Init.OutputDataInversionMode == CRC_OUTPUTDATA_INVERSION_ENABLE
        && handle->InputDataFormat == CRC_INPUTDATA_FORMAT_BYTES;
    return force_init_failure || !config_valid ? HAL_ERROR : HAL_OK;
}
uint32_t HAL_CRC_Calculate(CRC_HandleTypeDef *handle, uint32_t *buffer, uint32_t length)
{
    uint16_t result;
    (void)handle;
    calc_calls++;
    result = oracle((const uint8_t *)(const void *)buffer, length);
    return corrupt_call == (int)calc_calls ? (uint32_t)(result ^ 1u) : result;
}
static unsigned checks, failures;
static void check(const char *name, int ok)
{
    checks++;
    if (!ok) { failures++; fprintf(stderr, "FAIL %s\n", name); }
}
static void reset_fake(void)
{
    memset(&hwcrc, 0, sizeof(hwcrc));
    hwcrc_ok = 0; clock_calls = init_calls = calc_calls = 0;
    force_init_failure = corrupt_call = config_valid = 0;
}
int main(void)
{
    uint8_t data[260];
    const size_t sizes[] = {0u, 1u, 2u, 3u, 4u, 5u, 31u, 255u};
    unsigned i;
    for (i = 0; i < sizeof(data); i++) data[i] = (uint8_t)(i * 57u + 11u);

    reset_fake(); enf_crc_hw_init();
    check("real-HAL field values arm hardware only after both CRC vectors", clock_calls == 1u
          && init_calls == 1u && calc_calls == 2u && config_valid && hwcrc_ok);
    for (i = 0; i < sizeof(sizes)/sizeof(sizes[0]); i++) {
        unsigned before = calc_calls;
        check("hardware path matches independent CRC for varied unaligned payload lengths",
              ENF_Crc16(data + 1u, sizes[i]) == oracle(data + 1u, sizes[i])
              && calc_calls == before + (sizes[i] ? 1u : 0u));
    }

    reset_fake(); force_init_failure = 1; enf_crc_hw_init();
    check("HAL init failure keeps the software fallback", !hwcrc_ok && calc_calls == 0u
          && ENF_Crc16(data + 1u, 31u) == oracle(data + 1u, 31u) && calc_calls == 0u);
    reset_fake(); corrupt_call = 1; enf_crc_hw_init();
    check("first boot vector mismatch keeps the software fallback", !hwcrc_ok && calc_calls == 2u
          && ENF_Crc16(data + 1u, 31u) == oracle(data + 1u, 31u) && calc_calls == 2u);
    reset_fake(); corrupt_call = 2; enf_crc_hw_init();
    check("second boot vector mismatch keeps the software fallback", !hwcrc_ok && calc_calls == 2u
          && ENF_Crc16(data + 1u, 31u) == oracle(data + 1u, 31u) && calc_calls == 2u);
    printf("STM32 CRC fake-HAL guard: %u/%u passed (not hardware)\n", checks - failures, checks);
    return failures ? 1 : 0;
}
