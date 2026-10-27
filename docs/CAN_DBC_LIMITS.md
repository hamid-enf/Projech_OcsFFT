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

Both standard multiplex markers `M`/`mN` and actual extended
`SG_MUL_VAL_ ...` statements are still explicitly refused. Merely declaring
`SG_MUL_VAL_` in an `NS_` list is not a multiplex statement. Classic message
payloads remain limited to eight bytes; CAN-FD DBC/live watch, full unsigned
64-bit raw representation, multiplex decoding and broader DBC grammar remain
open. The separate wire decoder is not evidence of DBC/CAN-FD completion.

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
