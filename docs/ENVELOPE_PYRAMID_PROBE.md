> **به‌روزرسانی PYR-C1..C8:** wrapper مالک `CapturePyramidView` اکنون seam تایپ‌شده، ترتیب extrema، بودجهٔ payload و لغو کپی را در Core محافظه‌کارانه بررسی می‌کند؛ هنوز به Scope/WPF وصل نیست و بودجهٔ آن سقف کل RAM نیست. نتایج و هشدار کم‌شماری LOH در counter این runtime: [`PYRAMID_CAPTURE_BUDGET_SEAMS_2026-10-29.md`](PYRAMID_CAPTURE_BUDGET_SEAMS_2026-10-29.md). متن پایین تاریخی است.

> **به‌روزرسانی بعدی CAP-D78..D85:** نمای تنک تأییدشدهٔ فایل/مرجع اکنون فقط برای seamهای اعلام‌شده و nonfinite مشاهده‌شده محافظت محافظه‌کارانه دارد؛ preview فوری همچنان تأییدنشده و هشداردهنده است. هرم به renderer وصل نشده است. جزئیات [`FILE_SPARSE_SEAMS_2026-10-29.md`](FILE_SPARSE_SEAMS_2026-10-29.md). متن پایین وضعیت تاریخی همین گزارش است.

# Envelope pyramid: snapshot index and measurement (2026-10-27)

This is **partial Phase 3.1**, not a replacement for SciChart and not a claim
that the <0.5 ms rendering target has been met. `EnvelopePyramid` is a Core
numerical index; no acquisition, window, chart or renderer uses it yet.

**2026-10-29 update:** CAP-D21..D30 maps declared file seams only for
DeepMeasure and guards raw exports, while the existing preview remains
sparse/display-only. This does not make the pyramid, SciChart, meters, Math,
or other consumers seam-aware. The snapshot probe passed 11,000 synthetic
ranges / 241,872 buckets after those changes; Windows/WPF, real latency and
memory acceptance remain open. See [the boundary report](LAZY_FILE_WINDOWS_SEAMS_2026-10-29.md).

## Contract and remaining work

* The caller supplies one retained `double[]`. `BuildSnapshot` copies it (the
  caller must keep it unchanged during the copy); `BuildBorrowed` avoids the
  copy but requires the caller to keep every element immutable throughout the
  build and lifetime. A live ring or writable DMA/acquisition buffer is **not**
  safe to borrow. Concurrent readers need their own output buffers.
* Build is batch **O(N)**; this is not the roadmap's incremental producer.
  The first summary has 16 samples per block; later levels combine pairs.
  Full aligned buckets use a stored summary; clipped/partial buckets scan at
  most two short raw edges and combine tree nodes. Small zoom buckets may scan
  source samples. It is not a no-raw-rescan implementation.
* `FillBuckets` covers precisely `[start,end)` with at most the requested number
  of adjacent buckets, using a preallocated output array. Extrema exclude NaN
  and infinities; `HasGap` flags any such sample, including mixed buckets.
  It does **not** locate a hole within a bucket, preserve extrema order, or
  encode capture/session seam metadata. A future renderer must handle these
  facts explicitly and must not bridge gaps or infer missing time.
* `SummaryPayloadBytes` excludes array/object headers and the source. For an
  owned snapshot the copied source is additional to the caller's input. Test
  the memory and latency budgets per channel on the target machine before use.
* Integration, live/incremental updates, explicit seam handling, cancellation
  under actual load, SIMD/fallback parity, Windows/WPF render timing and
  multi-channel memory/stress are still open. The phase and Phase 5 gate stay
  open.

## Reproducible numerical probe

With a .NET 10 SDK, from the repository root:

```text
dotnet run --project tools/EnvelopePyramidProbe -c Release
dotnet run --project tools/EnvelopePyramidProbe -c Release -- --exhaustive
dotnet run --project tools/EnvelopePyramidProbe -c Release -- --benchmark
```

The first command runs 11,000 seeded randomized viewports against an
independent direct-scan oracle (including non-finite samples and snapshot
ownership). `--exhaustive` additionally enumerates every half-open range for
source sizes 0–65 and every budget 1–16 against a direct scan; locally this
passed **801,856 ranges / 4,184,222 buckets**. The optional benchmark allocates
at least 506 MB, plus runtime/GC
and existing process memory; ensure enough RAM. It builds 5M and 50M arrays,
checks preservation of isolated impulses, warms the queries, then measures
2,000 near-full and 0.1%-zoom viewports per size, plus a span sweep at 5M.
`alloc_bytes` reports only allocations on the calling thread during the query
loop. There is no render, file I/O, GPU, concurrency or Windows measurement.

## One observed run, not an acceptance bound

Local environment: Linux x86-64, Intel Xeon 2.60 GHz, 2 visible CPUs,
.NET Core 3.1.23; linked production source compiled using local Roslyn. Oracle:
**11,000 ranges / 241,872 buckets passed**. This was not the .NET 10 command
above; that command is provided for reproducibility on a machine with its SDK.

| source | build | summary payload | near-full query p50 / p95 / p99 / max | 0.1% zoom p50 / p95 / p99 / max |
|---|---:|---:|---:|---:|
| 5M doubles (40 MB) | 58.707 ms | 10,625,153 B | 0.0089 / 0.0096 / 0.0236 / 0.0372 ms | 0.1302 / 0.1683 / 0.2197 / 0.2634 ms |
| 50M doubles (400 MB) | 591.426 ms | 106,250,119 B | 0.0109 / 0.0123 / 0.0269 / 0.0548 ms | 0.0117 / 0.0138 / 0.0356 / 0.0793 ms |

The 5M span sweep included 8,000-sample viewports with p99 **0.3612 ms** and
max **0.6856 ms**. All query loops reported zero calling-thread allocations;
this says nothing about rendering, other threads, or hard real-time bounds.
Timings varied in earlier runs and OS/scheduling outliers occurred. The user
requirement concerns end-to-end rendering on the target, which is untested.
