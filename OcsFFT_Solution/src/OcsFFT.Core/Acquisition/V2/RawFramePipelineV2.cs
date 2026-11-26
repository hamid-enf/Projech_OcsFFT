using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum RawPipelineStepV2 { Published, Backpressured, SourceEnded }

    /// <summary>
    /// Single-owner ordered source -> wire ledger -> bounded native segments.
    /// No compatibility bridge, double sample arrays or recording. A pinned
    /// segment keeps exactly one borrowed frame pending; no further source read
    /// happens until publication succeeds. This backpressure does not stop an
    /// external ADC or guarantee a lossless upstream. Source EOF is unverified.
    /// Source and store lifetimes are owned externally; do not read the source
    /// or dispose its buffer while a frame is pending. Faults are terminal.
    /// </summary>
    public sealed class RawFramePipelineV2
    {
        private readonly OrderedFrameIngressV2 _ingress;
        private readonly RawSegmentStoreV2 _store;
        private FrameV2 _pendingFrame;
        private FrameContinuityResult _pendingContinuity;
        private ReadOnlyMemory<byte> _pendingPayload;
        private bool _pending, _ended, _faulted;
        public bool HasPendingFrame { get { return _pending; } }
        public bool Faulted { get { return _faulted; } }
        public bool SourceEnded { get { return _ended; } }
        public RawFramePipelineV2(OrderedFrameIngressV2 ingress, RawSegmentStoreV2 store)
        {
            if (ingress == null) throw new ArgumentNullException("ingress");
            if (store == null) throw new ArgumentNullException("store");
            _ingress = ingress; _store = store;
        }
        public RawPipelineStepV2 Step()
        {
            if (_faulted) throw new InvalidOperationException("Raw V2 pipeline is faulted.");
            if (_ended) return RawPipelineStepV2.SourceEnded;
            try
            {
                if (!_pending)
                {
                    if (!_ingress.ReadNext(out _pendingFrame, out _pendingPayload, out _pendingContinuity))
                    { _ended = true; return RawPipelineStepV2.SourceEnded; }
                    _pending = true;
                }
                SegmentPublishResult result = _store.TryPublish(_pendingFrame, _pendingContinuity, _pendingPayload.Span);
                if ((result == SegmentPublishResult.Pinned || result == SegmentPublishResult.RetentionHeld)) return RawPipelineStepV2.Backpressured;
                if (result != SegmentPublishResult.Published)
                    throw new InvalidDataException("Raw V2 store refused frame: " + result + "; run is incomplete.");
                _pending = false;
                _pendingFrame = default(FrameV2);
                _pendingContinuity = default(FrameContinuityResult);
                _pendingPayload = default(ReadOnlyMemory<byte>);
                return RawPipelineStepV2.Published;
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }
    }
}
