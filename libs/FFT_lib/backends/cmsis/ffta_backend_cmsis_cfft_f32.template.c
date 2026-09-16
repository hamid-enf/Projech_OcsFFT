/*
 * CMSIS CFFT F32 backend template for complex/IQ pipelines.
 *
 * Intended production path:
 * - Use arm_cfft_f32 or arm_cfft_instance_f32 tables.
 * - Convert interleaved CMSIS data to/from FFTA_Complex32 arrays at backend boundary.
 * - Keep scaling convention identical to the project DFT contract:
 *      forward: no 1/N
 *      inverse: 1/N applied after inverse if CMSIS path does not apply it.
 */
