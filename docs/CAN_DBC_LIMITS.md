# CAN DBC bit-width correction and limits (2026-10-27)

This is a narrow correctness fix, not completion of Phase 4. In the previous
implementation C# masked a 64-bit shift count: signed Intel `0|64@1-` decoded
raw `5` as `4`, `-1` as `-2`, and `Int64.MinValue` as `Int64.MaxValue`.
Unsigned 64-bit values with bit 63 set were shown as negative. Truncating a
wide raw value to `int` could also attach an unrelated `VAL_` label.

The decoder now extracts into an unsigned accumulator, sign-extends fields of
1–63 bits, and interprets signed 64-bit fields directly. The existing
`CanDecodedSignal.RawValue` API is a signed `long`: an **unsigned** raw value
above `Int64.MaxValue` is explicitly refused, rather than returning a wrong
negative number. Smaller unsigned values and signed 64-bit values are retained
exactly as raw integers; scaled `PhysicalValue` is a `double` and can have
normal floating-point rounding. `VAL_` lookup is limited to values representable
by its existing `int` keys; large values do not alias a truncated label.

DBC Motorola start bits name the most-significant bit in sawtooth byte order.
Bounds now use the actual message length and the appropriate endian ordering;
a valid `7|64@0-` field no longer fails the incorrect `start + length` test.
The UI reports an invalid/short/unsupported frame rather than letting its
argument error escape, skips such log entries and negative/non-finite explicit timestamps before
retaining the timeline, and replaces rather than appends the retained log when
a new log is loaded.
This UI behavior was exercised only through extracted methods and fake
controls/dialogs, **not** in a Windows/WPF build.

## Simple multiplexing (Phase 4.1, partial)

A classic message can now contain one selector `M`, zero or more exact-value
`mN` variants, and ordinary signals. The selector may appear after the variants;
it is decoded first. Only branches whose non-negative decimal `N` equals the
selector's decoded raw value are emitted. Common signals and the selector are
always emitted; an unlisted selector value emits **only** those. An inactive
branch is not extracted at all. Both Intel and Motorola bit ordering and signed
selector fields are supported. For a signed selector, a negative raw value
matches no `mN` branch. Selector scale must currently be 1 and offset 0; a
selector needing other scaling is explicitly refused rather than guessed.

Orphan variants, duplicate selectors/names, impossible `mN` values, identifiers
above `Int64.MaxValue`, nested `mNM` and actual extended `SG_MUL_VAL_ ...`
statements are refused. Actual `SIG_VALTYPE_ ...` statements are also refused
(even explicit integer type 0), so an IEEE-float signal is not misread as an
integer. Namespace declarations without arguments remain accepted. These are
intentional subset limits, not full DBC support.

Classic message payloads remain limited to eight bytes; extended multiplexing,
CAN-FD DBC/live watch, full unsigned 64-bit raw representation and broader DBC
grammar remain open. The separate wire decoder is not evidence of
DBC/CAN-FD completion.

## Reproducible probe

With a .NET 10 SDK:

```text
dotnet run --project tools/CanDbcProbe -c Release
```

The probe compiles the actual Core parser/decoder and compares 12,800 seeded
Intel/Motorola fields of widths 1–64 against a separate `BigInteger` oracle;
it also checks that an out-of-range `VAL_` label is not aliased. In the local
Linux/.NET Core 3.1 limited harness it passed **12,800/12,800**, including
48 deliberately refused unsigned overflows. Existing and new CAN Core test
cases passed **23/23** in that harness. The extracted UI/fake-control checks
passed **5/5**; no Windows full self-test, physical CAN bus or board test was
performed.

### Optional independent mux comparison

In addition to the built-in self-test, an optional comparison against `cantools`
constructs its own DBC fixtures and compares 16,000 frame results for all 16
selector/data endian and signedness combinations. It requires a .NET 10 SDK
and the optional Python dependency (tested with `cantools==45.1.0`):

```text
dotnet build tools/CanDbcProbe -c Release
python -m pip install cantools==45.1.0
python tools/CanDbcProbe/compare_cantools.py dotnet tools/CanDbcProbe/bin/Release/net10.0/CanDbcProbe.dll
```

The local Linux/.NET Core 3.1 harness compiled the actual parser/decoder: the
independent comparison passed **16,000/16,000**, the full CAN section of a
synthetic Core self-test passed **81/81**, and extracted UI methods with fake
controls passed **9/9**. These are not a Windows/WPF build, live CAN, or board
test. The reproducible manual fixture is `docs/fixtures/simple_mux.dbc`; the
corresponding numbered card is in [`TEST_QUEUE.md`](TEST_QUEUE.md).
