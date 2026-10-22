# R167 — «'LogicBlock' does not contain a definition for 'Samples'»

**Version:** 0.1.269
**From:** his live `dotnet build` log (both `-c Debug` and `-p:EnableNet10=true`)
**One real error. It is fixed, and the class behind it is now guarded.**

---

## 1. The error, honestly

```
EnfDevice.Logic.cs(164,27): error CS1061: 'LogicBlock' does not contain a
definition for 'Samples' and no accessible extension method 'Samples' ...
```

The compiler is right. In `LogicBlock`:

```csharp
public readonly LogicBlockHeader Header;                 // <- the counts live here
public List<KeyValuePair<ushort, ushort>> Pairs { get; }  // the runs
public ushort[] Expand()                                  // the span
```

`Samples` is a field of `LogicBlockHeader`:

```csharp
public sealed class LogicBlockHeader
{
    public int Seq, Flags, Pairs;
    public uint First, Samples, RateHz;
}
```

So the record pull meant **one hop too shallow**. Fixed:

```csharp
if (block.Header.Samples == 0) break;
```

That is the whole compile fix. Both builds now have one error fewer and nothing
else in the log was ever an error (the six `SYSLIB0051`/`CA1416` lines are
warnings that exist in this tree too — the triage tool lists them separately).

## 2. Why no guard saw it

Every guard this repo had assumes the member **exists**:

| round | shape | what it proves |
|---|---|---|
| R162 | CS0136 | one local name, one scope |
| R164 | CS0111 | one member, one *declaration* |
| R165 | CS7036/CS1501 | a call fits a declaration's **arity** |
| R167 | CS1061 | the member **exists at all** ← this round |

Four shapes of the same disease: a solution of 321 files where each file
compiles alone and the types do not. The first three are guarded; the fourth
was not.

## 3. The guard — and the honest story of building it

`tools/cs_member_model.py` builds a model of the project's own types (members,
base chain, extension methods — partial types merged across files) and then
checks every `local.Member` whose local has a known project type.

It stays **silent** wherever it cannot be sure:

* the receiver's static type is not a project type (framework surface is not
  ours to model);
* any base in the chain leaves the project (a `Window`, an `Exception`… could
  contribute any member);
* an extension method of that name exists anywhere in the project;
* the name is declared twice in one scope, or reused in an enclosing scope;
* `ToString`, `Equals`, `GetHashCode`, `GetType`.

**The calibration is the important part.** The first draft reported **4,533**
"problems" on this solution. Then **243**. Then **57**. Then **0** — and only
then was it worth wiring in. What the false alarms taught, in order:

| false alarm | cause | cure |
|---|---|---|
| 900+ | `typeof(Type)`, casts and `new Type()` read as declarations | anchor a declaration at a statement boundary |
| 243 | a file-wide scope: `line` was a `string` in one method and a `LimitLine` in another | judge inside the declaration's own block |
| 57 | multi-line signatures (`public IReadOnlyList<Profile> Profiles` then `{` on the next line) missed | scan the body linearly, not line by line |
| 57 | `public ConfigStore(string path = null)` — the `=` inside a parameter list read as a field initializer, desynchronising the whole scan (which is why `MarkDirty` and `Save` were "missing" from `ConfigStore`) | count `(`/`<`/`[` depth before treating `=` as a terminator |
| 26 | comma-separated field lists (`public bool HasOutput, HasPsc, HasArr;`) captured only the last name | split declarators at top-level commas |

A guard that cries wolf on a 321-file WPF solution is worse than none, so the
final check is: **silent on the whole tree, and it still fires on his line**.
The mirror proves the second half by restoring `block.Samples` *inside the real
tree*:

```
mirror_r167_member_exists: 14/14
   HIS BUG is caught, in the real tree   ->  LogicBlock.Samples
   the corrected line                    ->  (nothing)
   the whole solution (321 files)        ->  (nothing)
```

and it keeps the noisy shapes quiet on purpose: a project base, a framework
base, an extension method, enum values, `object`'s four, a partial type split
across files, and a name reused in two scopes — while a *sibling* type's
member is still caught (this guard is not only about his line).

## 4. His second ask, again: RAM_D1

The SDRAM section landed in R166 (96 KB record pool + 64 KB pattern tables).
This round adds the **AWG's 16 KB table pool** — the same DMA-read idiom, the
same cache law (the CPU fills the table and cleans the span before the DMA
starts), so it takes the same section:

| | used | of 512 KB | free |
|---|---:|---:|---:|
| before (R163 card) | 478.33 KB | 93.42 % | 33.67 KB |
| after R166 | 318.33 KB | 62.17 % | 193.67 KB |
| after R167 | **302.33 KB** | **59.05 %** | **209.67 KB** |

Reminder of the one step left, and it stays his decision: the on-board FFT
arena (~194 KB at the 8192 ceiling) has its own DTCM recipe
(`ENF_FFT_ARENA_DTCM`, `ENF_FFT_MAX_LOG2=12`) which would take RAM_D1 to about
**24 %** and cap the FFT at 4096 points. It changes what the instrument can
measure, so it is not flipped silently.

## 5. Batteries

| battery | result |
|---|---|
| `tools/static_checks.py` | **433 / 433** |
| `firmware/enf` host tests | 232 / 232 |
| FFTA parity (both backends) | 27 / 27 |
| `firmware/enf` port stub tests | 144 / 144 |
| `mirror_r167_member_exists.py` | **14 / 14** |
| `mirror_r166_sdram_section.py` | **39 / 39** (176 KB ledger) |
| `triage_log.py` on his new log | the CS1061 was a real location, in a real file |

## 6. What is still not proven

The C# side cannot be compiled in this sandbox (`dotnet` is not installed), so
the fix is reasoned and mirrored, not compiler-verified — the next build is
his. The firmware side compiles and runs on the host (the batteries above),
and the SDRAM placement still awaits its boot line on the board.
