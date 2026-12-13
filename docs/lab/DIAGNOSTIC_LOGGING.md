# Circuit Laboratory diagnostic output

Optimization work is paused for owner build/runtime triage. The reported
CS0019 in BoardMoveIndexOptimizationTests was corrected by using PinId.Equals
for route endpoints instead of an unavailable == operator. This is a source
repair, not a claim that the solution now builds.

## During manual testing

1. Open Circuit Laboratory. A distinct local diagnostic session starts as soon
   as the window's controls have initialized.
2. Use **LOG** on the right toolbar to open the diagnostic output dock. It can
   float or expand like the existing report dock.
3. The minimum displayed level is selectable: Debug, Info, Warning, Error.
   This is a display filter; file logging retains every emitted level.
4. Reproduce the problem. The log contains UTC timestamp, monotonic session
   sequence, severity, operation/function, thread ID and bounded detail.
5. **Export recent log** exports all levels from the recent in-memory buffer,
   irrespective of the current display filter. For earlier events, use the
   automatic file whose full path appears in the log header.
6. Send the relevant log with the build error or reproduction steps. Review it
   before sharing: report excerpts, selected object IDs, local paths, error
   messages and exception stacks may contain private project information.

Automatic files live under:

`%LOCALAPPDATA%\OcsFFT\Logs\CircuitLab\lab-<UTC time>-<session ID>.log`

Each window gets a separate file. Writes are flushed per diagnostic event to
help preserve the last operation before an unexpected exit (not a guarantee
against OS/power loss). No network upload, background telemetry, full project
serialization or waveform dump is added. Files are not automatically deleted;
remove old session files when no longer needed.

## Coverage and limits

- Session header: application/build/runtime/OS/CPU and portable SIMD capability.
- Operation-start breadcrumbs in XAML click handlers, plus button action
  identifiers, labels and selected component/epoch.
- Changes to simulation report output: length and first 768 characters.
- Network compilation start/end: counts, ambient, rejected seats and refusal.
- Runtime invalidation reason, start settings, completion and explicit fault.
- Named caught exceptions in non-static CircuitLabWindow methods: handler name,
  source line, exception type/message, inner exceptions and stack, bounded.
  This includes analysis, file operations, instrument configuration, geometry,
  board edits and runtime handlers. Expected invalid-input exceptions may also
  appear as Error; this is diagnostic evidence, not blame or proof of a bug.
- Dispatcher unhandled exceptions are observed and logged while the window is
  open, without setting Handled or changing the existing crash policy.

This is not a trace of every statement, drag frame, sample or solver iteration.
Generic button click observation can occur after its handler; explicit operation
start breadcrumbs identify XAML click handlers before they execute their body.
Caught exception records and compile/runtime start records provide more context.
Constructor failures before diagnostics initialization, process termination,
unobserved worker failures and native crashes are not comprehensively covered.
Cancellation without a named exception remains visible through existing report
summaries/runtime invalidation where available, not a guaranteed cancellation
record for every discarded task. No inference of user misuse is made.

Memory retains newest 1500 entries and at most 512 Ki characters of entry text;
individual messages and exception details are truncated and newlines escaped.
A file stops at 8 MiB per session; memory logging continues and the header
reports the limit. Disk errors leave memory output usable and report file status.
Logging uses locked bounded storage; file appends are synchronous at diagnostic
events, not per solver sample. The diagnostic dock refreshes at most once per
second while visible. Exception handling/solver acceptance policy is unchanged.

## Verification status

Added and registered an unexecuted App self-test for memory-only level filtering,
escaping, concurrent writer sequence/version accounting, bounded retention and
idempotent disposal/late worker writes. It does not create diagnostic files.
Filesystem failure handling, WPF dock behavior, crash capture, Windows file
creation and the complete solution build still require owner execution.
The agent ran source syntax/XML/member/definite-assignment/whitespace checks
only, not build, CI, executable tests or tools/static_checks.py.
