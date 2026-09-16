# CMSIS-DSP Backend Design

This folder is reserved for optimized STM32 backends.

Planned production backends:

- `ffta_backend_cmsis_rfft_f32.c`
  - `arm_rfft_fast_f32`
  - real input, one-sided standard `FFTA_Complex32` output through adapter
- `ffta_backend_cmsis_cfft_f32.c`
  - `arm_cfft_f32`
  - complex IQ / frequency translation / analytic-signal path
- `ffta_backend_cmsis_rfft_q31.c`
  - Q31 fixed-point path
- `ffta_backend_cmsis_rfft_q15.c`
  - Q15 fixed-point path

Important rule: CMSIS packed RFFT layout must not leak into higher modules. The backend must convert it to the project-standard `FFTA_Complex32` or fixed-point complex spectrum representation.
