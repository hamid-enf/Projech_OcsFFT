/* Host-only MDMA HAL model. Numeric values need only be distinct in this
 * fake; this header is never used by the Cube firmware build. */
#ifndef ENF_TEST_MDMA_H
#define ENF_TEST_MDMA_H
#include "stm32h7xx_hal.h"
#define __DMB() ((void)0)
#define MDMA_REQUEST_SW 1u
#define MDMA_BLOCK_TRANSFER 2u
#define MDMA_PRIORITY_HIGH 3u
#define MDMA_PRIORITY_VERY_HIGH 4u
#define MDMA_LITTLE_ENDIANNESS_PRESERVE 5u
#define MDMA_SRC_INC_HALFWORD 6u
#define MDMA_DEST_INC_HALFWORD 7u
#define MDMA_SRC_DATASIZE_HALFWORD 8u
#define MDMA_DEST_DATASIZE_HALFWORD 9u
#define MDMA_DATAALIGN_RIGHT 10u
#define MDMA_SOURCE_BURST_4BEATS 11u
#define MDMA_SOURCE_BURST_8BEATS 12u
#define MDMA_SOURCE_BURST_16BEATS 13u
#define MDMA_SOURCE_BURST_32BEATS 14u
#define MDMA_SOURCE_BURST_64BEATS 15u
#define MDMA_DEST_BURST_4BEATS 21u
#define MDMA_DEST_BURST_8BEATS 22u
#define MDMA_DEST_BURST_16BEATS 23u
#define MDMA_DEST_BURST_32BEATS 24u
#define MDMA_DEST_BURST_64BEATS 25u
#define HAL_MDMA_STATE_READY 1u
#define HAL_MDMA_STATE_BUSY 2u
#define MDMA_CCR_EN 1u
typedef struct { uint32_t CCR; } MDMA_Channel_TypeDef;
/* A separate fake peripheral address reserved for the owner's Channel0. */
extern MDMA_Channel_TypeDef stub_mdma_reserved_channel0;
#define MDMA_Channel0 (&stub_mdma_reserved_channel0)
typedef struct {
    uint32_t Request, TransferTriggerMode, Priority, Endianness;
    uint32_t SourceInc, DestinationInc, SourceDataSize, DestDataSize;
    uint32_t DataAlignment, SourceBurst, DestBurst, BufferTransferLength;
} MDMA_InitTypeDef;
typedef struct MDMA_HandleTypeDef {
    MDMA_Channel_TypeDef *Instance;
    MDMA_InitTypeDef Init;
    uint32_t State;
    void (*XferCpltCallback)(struct MDMA_HandleTypeDef *);
    void (*XferErrorCallback)(struct MDMA_HandleTypeDef *);
} MDMA_HandleTypeDef;
HAL_StatusTypeDef HAL_MDMA_Start_IT(MDMA_HandleTypeDef *h, uint32_t src,
                                   uint32_t dst, uint32_t bytes, uint32_t blocks);
HAL_StatusTypeDef HAL_MDMA_Abort(MDMA_HandleTypeDef *h);
#endif
