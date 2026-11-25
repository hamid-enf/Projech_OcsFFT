# R171.2 — the ARM says which call refused (0.1.275)

His bench, after the R171.1 flash (the flash is the last version — settled):

```
Capture -> "LOGIC_ARM refused: status 0x06 (overrun)"
Live    -> the same, and the chart stays empty
```

`0x06` was **four different faults wearing one code**: the Port H stream's
init, its start, the Port D stream's init/start, and the pace timer's
init/start. Nothing on the screen could point at a call, so every fix was a
guess. This round ends the guessing and removes the wedge behind it.

## 1. Nine port codes, one status each

| code | meaning | status |
|---|---|---|
| `-1` CONFIG | rate / depth / groups / period | `0x03` PARAM |
| `-2` TIMER_OWNED | TIM4 is a PWM output right now | `0x04` ORDER |
| `-9` STREAM_BUSY | every free DMA2 stream is a running pattern's | `0x04` ORDER |
| `-3` DMA_INIT | H stream: `HAL_DMA_Init` | `0x06` OVERRUN |
| `-4` DMA_START | H stream: `HAL_DMA_Start` | `0x06` OVERRUN |
| `-5` DMA_D_INIT | D stream: `HAL_DMA_Init` | `0x06` OVERRUN |
| `-6` DMA_D_START | D stream: `HAL_DMA_Start` | `0x06` OVERRUN |
| `-7` TIMER_INIT | `HAL_TIM_Base_Init` | `0x06` OVERRUN |
| `-8` TIMER_START | `HAL_TIM_Base_Start` | `0x06` OVERRUN |

The device keeps the raw code in `ENF_Device.logic_refusal` and a refused
`LOGIC_ARM` answers with a two-byte body:

```
[0x01 version][int8 code]
```

A successful ARM carries **no** body, so an older host still reads it
correctly. `EnfDevice.ArmLogic` turns the code into a sentence that names the
call ("the Port D DMA stream would not INITIALISE"), and the Logic Analyzer
prints that sentence instead of `status 0x06`.

## 2. The transfer path follows the HAL's own source

Read from ST's `stm32h7xx_hal_dma.c`, not guessed:

* `HAL_DMA_Init` **waits for the stream's EN bit to be 0** and answers
  `HAL_ERROR` on timeout — an enabled stream can never be initialised;
* `HAL_DMA_Abort` returns `HAL_ERROR` **without touching EN** when
  `hdma->State` is not `HAL_DMA_STATE_BUSY`. A disarm that only aborts
  therefore never frees a stream a dead run left *READY-but-ENABLED* — this
  was the wedge;
* `HAL_DMA_DeInit` disables the stream **unconditionally**
  (`__HAL_DMA_DISABLE` before any state test); it is the one call that always
  frees it.

So the port now:

1. takes every candidate from a clean handle — `memset`, `HAL_DMA_DeInit`,
   hand-cleared EN, configure, `HAL_DMA_Init` (`la_stream_init`);
2. **skips a candidate that still refuses** and tries the next free DMA2
   stream (preference: `Stream4`, `Stream5`, then `Stream0..3` — the four a
   running pattern may own are filtered out by `la_stream_taken`);
3. clears EN **by hand on both streams in `la_disarm`**, because the abort
   alone does not;
4. never lets the pattern engine take a stream a running capture holds, and
   never steals a running pattern's.

## 3. What the bench will say next time

Whatever the board answers now names the call. The likely readings:

* `the Port H/D DMA stream would not INITIALISE` on **every** stream → the
  DMA2 clock or a bus-level problem, not a stream conflict;
* `... would not START` → the retry is impossible (the handle's state),
  and the next round looks at `DMA_SetConfig`;
* `the pace timer would not INITIALISE/START` → TIM4 belongs to something
  the .ioc started.

## 4. The window stops guessing

The old "0x06 is the transfer path — flash R170b… it is not the flash's
age" text is gone. If the board named the step, the window says so; if it
did not, it says the flash predates R171.2. Nothing else is inferred.
