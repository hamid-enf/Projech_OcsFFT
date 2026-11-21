// ENF Instrument Studio — one bounded, cancellable capture-pyramid cache slot.
// This manages admission/ownership, not the total process working set.
using System;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core.Capture
{
    public enum CapturePyramidSlotState { Waiting, Building, Ready, Unavailable }

    /// <summary>
    /// One optional, full-file preview index. Public product slots share one
    /// reservation within this AppDomain: only one slot/build/retired lease
    /// may hold its 48 MiB additional-element-payload reservation at once. This is not a limit on the process, source arrays,
    /// array headers, chart buffers, garbage awaiting collection or peak RAM.
    /// The capture's samples and typed ledger must stay immutable for the
    /// whole cache lifetime, not merely while the snapshot is being copied.
    /// Retire before changing the owner or mutating it. As a defensive
    /// measure, replacement of the Samples array reference also retires the
    /// old job/view. In-place edits and change-then-restore races are not
    /// detectable by identity and remain outside this contract. A slot does
    /// not verify a payload, authenticate a header, or prove continuity.
    /// </summary>
    public sealed class CapturePyramidSlot : IDisposable
    {
        public const long MaxAdditionalPayloadBytes = 48L * 1024 * 1024;
        public const int MaxSamples = 4000000;
        private static readonly ReservationPool SharedPool = new ReservationPool();
        private readonly ReservationPool _pool;
        private readonly object _gate = new object();
        private readonly Func<CaptureData, long, CancellationToken, CapturePyramidView> _build;
        private CaptureData _owner;
        private double[] _ownerSamples;
        private BuildJob _job;
        private Holder _ready;
        private string _failure;
        private Action _changed;
        private bool _disposed;

        public CapturePyramidSlot() : this(CapturePyramidView.BuildOwned, SharedPool) { }
        internal CapturePyramidSlot(Func<CaptureData, long, CancellationToken, CapturePyramidView> build)
            : this(build, SharedPool) { }
        // Self-tests use a private pool so an active user preview does not
        // cause a false failure or have its reservation disturbed. The public
        // product constructor always uses SharedPool.
        internal CapturePyramidSlot(Func<CaptureData, long, CancellationToken, CapturePyramidView> build,
            ReservationPool pool)
        {
            if (build == null) throw new ArgumentNullException("build");
            if (pool == null) throw new ArgumentNullException("pool");
            _build = build; _pool = pool;
        }

        internal sealed class ReservationPool
        {
            private int _held;
            internal Claim TryTake()
            {
                if (Interlocked.CompareExchange(ref _held, 1, 0) != 0) return null;
                try { return new Claim(this); }
                catch { Interlocked.Exchange(ref _held, 0); throw; }
            }
            internal void Return() { Interlocked.Exchange(ref _held, 0); }
        }
        // A worker and its published holder each keep a reference to the
        // same reservation. Retiring a holder cannot let a new build overlap
        // an active query lease or a worker that has not returned yet.
        internal sealed class Claim
        {
            private readonly ReservationPool _pool;
            private int _references = 1;
            internal Claim(ReservationPool pool) { _pool = pool; }
            internal void Retain() { Interlocked.Increment(ref _references); }
            internal void Release()
            {
                if (Interlocked.Decrement(ref _references) == 0) _pool.Return();
            }
        }
        private sealed class BuildJob
        {
            internal CaptureData Owner;
            internal double[] Samples;
            internal CancellationTokenSource Source;
            internal Claim Claim;
        }
        internal sealed class Holder
        {
            private readonly object _holderGate = new object();
            private CapturePyramidView _view;
            private CancellationTokenSource _source;
            private Claim _claim;
            private int _leases;
            private bool _retired;
            internal Holder(CapturePyramidView view, CancellationTokenSource source, Claim claim)
            { _view = view; _source = source; _claim = claim; }
            internal Lease Acquire()
            {
                lock (_holderGate)
                {
                    if (_retired) return null;
                    // Construct first: an allocation/token failure must not
                    // leave a phantom lease holding the global reservation.
                    var lease = new Lease(this, _view, _source.Token);
                    _leases++;
                    return lease;
                }
            }
            internal void Retire()
            {
                lock (_holderGate)
                {
                    if (_retired) return;
                    _retired = true;
                    _source.Cancel();
                    if (_leases == 0) Finish();
                }
            }
            internal void ReleaseLease()
            {
                lock (_holderGate)
                {
                    _leases--;
                    if (_retired && _leases == 0) Finish();
                }
            }
            // Called inside _holderGate. Cancel and Dispose are never concurrent.
            private void Finish()
            {
                _view = null;
                _source.Dispose(); _source = null;
                _claim.Release(); _claim = null;
            }
        }

        /// <summary>An independent query lease. A lease must be disposed; do
        /// not concurrently dispose it while FillTrace is executing. Retiring
        /// the slot cancels its token. If a query fails or is cancelled, its
        /// buffers are not publishable. The consumer must still gate delivery
        /// against its current UI owner after any asynchronous work.</summary>
        public sealed class Lease : IDisposable
        {
            private Holder _holder;
            private CapturePyramidView _view;
            private CancellationToken _token;
            internal Lease(Holder holder, CapturePyramidView view, CancellationToken token)
            { _holder = holder; _view = view; _token = token; }
            public bool IsRetired { get { return _holder == null || _token.IsCancellationRequested; } }
            public bool Interrupted
            {
                get { if (_holder == null) throw new ObjectDisposedException("Lease"); return _view.Interrupted; }
            }
            /// <summary>Compare a full-ledger-validated current window's
            /// relative seams before publishing this snapshot. This does not
            /// validate the ledger, samples or caller's owner identity.</summary>
            public bool MatchesWindowSeams(int startIndex, int length, int[] relativeSeams)
            {
                if (_holder == null) throw new ObjectDisposedException("Lease");
                _token.ThrowIfCancellationRequested();
                bool same = _view.MatchesWindowSeams(startIndex, length, relativeSeams, _token);
                _token.ThrowIfCancellationRequested();
                return same;
            }
            public int FillTrace(int startIndex, int endExclusive, int maxBuckets, double sampleRateHz,
                double t0Seconds, double offset, double scale, EnvelopeBucket[] bucketBuffer, double[] x, double[] y,
                out int hiddenBuckets, out int edgeBreakBuckets)
            {
                if (_holder == null) throw new ObjectDisposedException("Lease");
                return _view.FillTrace(startIndex, endExclusive, maxBuckets, sampleRateHz, t0Seconds, offset, scale,
                    bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, _token);
            }
            // Test-only callbacks deterministically inject cancellation after
            // an actual bucket or projected bucket. Product callers use the
            // public overload, with the same query engine and no callbacks.
            internal int FillTraceControlled(int startIndex, int endExclusive, int maxBuckets, double sampleRateHz,
                double t0Seconds, double offset, double scale, EnvelopeBucket[] bucketBuffer, double[] x, double[] y,
                out int hiddenBuckets, out int edgeBreakBuckets, Action<int> bucketFilled, Action<int> projected)
            {
                if (_holder == null) throw new ObjectDisposedException("Lease");
                return _view.FillTraceControlled(startIndex, endExclusive, maxBuckets, sampleRateHz, t0Seconds, offset,
                    scale, bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, _token, bucketFilled, projected);
            }

            public void Dispose()
            {
                Holder old = Interlocked.Exchange(ref _holder, null);
                if (old == null) return;
                _view = null;
                old.ReleaseLease();
            }
        }

        /// <summary>Request a preview for this exact owner reference. A
        /// different owner or sample-array reference retires the old
        /// view/build first. In-place mutation is not detected. At most one
        /// global reservation can run or remain leased. Waiting never queues
        /// additional workers; retry after the completion callback or another
        /// UI interaction. changed is a best-effort worker-thread notification;
        /// it must marshal to the UI and recheck the current owner. Failures
        /// are cached until Retire or a different owner.</summary>
        public CapturePyramidSlotState Request(CaptureData owner, Action changed, out string detail)
        {
            detail = null;
            if (owner == null) throw new ArgumentNullException("owner");
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException("CapturePyramidSlot");
                double[] samples = owner.Samples;
                if (!object.ReferenceEquals(_owner, owner) || !object.ReferenceEquals(_ownerSamples, samples))
                {
                    RetireCurrent();
                    _owner = owner;
                    _ownerSamples = samples;
                }
                _changed = changed;
                if (_ready != null) return CapturePyramidSlotState.Ready;
                if (_failure != null) { detail = _failure; return CapturePyramidSlotState.Unavailable; }
                if (_job != null)
                {
                    if (object.ReferenceEquals(_job.Owner, owner) && !_job.Source.IsCancellationRequested)
                        return CapturePyramidSlotState.Building;
                    detail = "The previous index build is still retiring.";
                    return CapturePyramidSlotState.Waiting;
                }
                if (samples == null || samples.Length < 2 || samples.Length > MaxSamples)
                {
                    _failure = "A retained full capture of 2 to 4,000,000 samples is required.";
                    detail = _failure; return CapturePyramidSlotState.Unavailable;
                }
                Claim claim = _pool.TryTake();
                if (claim == null)
                {
                    detail = "The shared preview budget is in use; retry after another preview is released.";
                    return CapturePyramidSlotState.Waiting;
                }
                CancellationTokenSource source = null;
                try
                {
                    source = new CancellationTokenSource();
                    var job = new BuildJob { Owner = owner, Samples = samples, Source = source, Claim = claim };
                    _job = job;
                    Task.Run(delegate { Build(job); });
                }
                catch
                {
                    _job = null;
                    if (source != null) source.Dispose();
                    claim.Release();
                    throw;
                }
                return CapturePyramidSlotState.Building;
            }
        }

        /// <summary>Acquire a ready index only for the identical current
        /// owner and sample-array reference. If the reference changed, old
        /// leases are retired. A lease protects the reservation until it is disposed.</summary>
        public bool TryAcquire(CaptureData owner, out Lease lease)
        {
            lease = null;
            lock (_gate)
            {
                if (_disposed || owner == null || !object.ReferenceEquals(_owner, owner)) return false;
                if (!object.ReferenceEquals(_ownerSamples, owner.Samples))
                {
                    RetireCurrent();
                    return false;
                }
                if (_ready == null) return false;
                lease = _ready.Acquire();
                return lease != null;
            }
        }

        private void Build(BuildJob job)
        {
            CapturePyramidView result = null;
            Exception failure = null;
            try
            {
                job.Source.Token.ThrowIfCancellationRequested();
                if (!object.ReferenceEquals(job.Owner.Samples, job.Samples))
                    throw new OperationCanceledException("The capture's sample array changed before the build.");
                result = _build(job.Owner, MaxAdditionalPayloadBytes, job.Source.Token);
                if (result == null) throw new InvalidOperationException("The index builder returned no view.");
                job.Source.Token.ThrowIfCancellationRequested();
            }
            catch (Exception ex) { failure = ex; }
            Action changed;
            lock (_gate)
            {
                if (object.ReferenceEquals(_job, job)) _job = null;
                bool sameIdentity = object.ReferenceEquals(_owner, job.Owner)
                    && object.ReferenceEquals(_ownerSamples, job.Samples);
                bool sourceChanged = !object.ReferenceEquals(job.Owner.Samples, job.Samples);
                bool current = !_disposed && sameIdentity && !sourceChanged && !job.Source.IsCancellationRequested;
                if (current && failure == null)
                {
                    try
                    {
                        var holder = new Holder(result, job.Source, job.Claim);
                        job.Claim.Retain();
                        _ready = holder;
                    }
                    catch (Exception ex) { failure = ex; }
                }
                if (_ready == null || !current)
                {
                    if (current && failure != null)
                        _failure = string.IsNullOrWhiteSpace(failure.Message) ? failure.GetType().Name : failure.Message;
                    job.Source.Dispose();
                }
                result = null;
                // A reference replaced without a subsequent Request must not
                // leave the old array rooted after its discarded job ends.
                // Preserve one completion notification so the UI can retry.
                changed = _changed;
                if (sameIdentity && sourceChanged)
                {
                    _owner = null; _ownerSamples = null; _failure = null; _changed = null;
                }
            }
            job.Claim.Release();
            // Completion notification owns no view. The UI must reacquire a
            // current lease rather than drawing this worker's result directly.
            if (changed != null)
            {
                try { changed(); }
                catch (Exception) { /* notification is best-effort; polling remains available */ }
            }
        }

        // Caller holds _gate. A job owns its CTS until it finishes; a holder
        // owns its CTS until the final lease ends. Never dispose during Cancel.
        private void RetireCurrent()
        {
            _owner = null; _ownerSamples = null; _failure = null; _changed = null;
            if (_job != null && !_job.Source.IsCancellationRequested) _job.Source.Cancel();
            if (_ready != null) { _ready.Retire(); _ready = null; }
        }
        public void Retire() { lock (_gate) { if (!_disposed) RetireCurrent(); } }
        public void Dispose()
        {
            lock (_gate) { if (!_disposed) { _disposed = true; RetireCurrent(); } }
        }
    }
}
