# Fixed-Point Q31/Q15 Backend Design

Planned production path for STM32 devices without FPU:

- Explicit Q-format per stage
- Saturating arithmetic
- Deterministic rounding mode
- Block scaling or stage scaling policy
- Twiddle tables generated from the same source as C#/Python/MATLAB reference fixed-point tests
- LSB-based golden vector validation

Phase-2 only defines the public precision enum and the backend extension point. Kernels are intentionally deferred to the fixed-point phase because they require a separate numerical contract.
