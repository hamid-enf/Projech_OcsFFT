# Plot callback timing control-flow probe

`run_linux.py --dotnet <path> --csc <path> --runtime-dir <path>` compiles the
actual `NativeScopeChart.RenderPlot` method with fake drawing and the real
handoff timing state. It checks skipped tiny plots, successful callback,
coalesced handoffs, overlay-only repaint, a drawing exception, and explicit
cancellation. It is not a WPF build, rendering fidelity, GPU presentation or
Windows performance test. See `tools/RawV2ScopeProbe/README.md` for the manual
Windows workbench procedure.
