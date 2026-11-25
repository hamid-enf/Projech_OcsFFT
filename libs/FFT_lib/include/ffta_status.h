#ifndef FFTA_STATUS_H
#define FFTA_STATUS_H

#ifdef __cplusplus
extern "C" {
#endif

typedef enum {
    FFTA_OK = 0,
    FFTA_ERR_NULL,
    FFTA_ERR_BAD_CONFIG,
    FFTA_ERR_UNSUPPORTED,
    FFTA_ERR_SIZE,
    FFTA_ERR_NUMERIC,
    FFTA_ERR_NO_MEMORY,
    FFTA_ERR_NOT_INITIALIZED
} FFTA_Status;

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STATUS_H */
