using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Host-side V2 acquisition composition. Builds a native raw store,
    /// one producer and independent bounded consumers; accepts a negotiated TCP
    /// peer or an explicit ordered source such as the synthetic device. It does
    /// not alter Scope UI, choose recording paths, assert a source witness, or
    /// claim losslessness. All control methods have a single non-UI owner.</summary>
    public sealed class RawAcquisitionSessionV2 : IDisposable
    {
        private readonly RawSessionRunnerV2 _runner;
        private readonly TcpFrameSessionV2 _tcp;
        private readonly Func<bool> _hasPending;
        private readonly List<RawDetachedConsumerV2> _workers=new List<RawDetachedConsumerV2>();
        private readonly List<RawRecorderV2> _recorders=new List<RawRecorderV2>();
        private readonly List<RawDetachedConsumerV2> _protectedRecorders=new List<RawDetachedConsumerV2>();
        private readonly List<RawRecorderV2> _protectedSinks=new List<RawRecorderV2>();
        private bool _started,_closed,_aborting;
        public FrameSessionDescriptorV2 Descriptor { get; private set; }
        public RawSegmentStoreV2 Store { get; private set; }
        /// <summary>Read only when the ingest thread has stopped; this ledger
        /// has single-thread ownership during acquisition.</summary>
        public FrameContinuityV2 Ledger { get; private set; }
        public RawLiveLedgerV2 LiveLedger { get; private set; }
        public RawSessionStateV2 State { get { return _runner.State; } }
        public Exception Failure { get { return _runner.Failure; } }
        private RawAcquisitionSessionV2(RawSegmentStoreV2 store, FrameSessionDescriptorV2 descriptor,
            FrameContinuityV2 ledger, Func<RawPipelineStepV2> step, Action interrupt, TcpFrameSessionV2 tcp, Func<bool> hasPending)
        {
            Store=store;Descriptor=descriptor;Ledger=ledger;_tcp=tcp;_hasPending=hasPending;
            LiveLedger=new RawLiveLedgerV2(descriptor.FirstSample);
            _runner=new RawSessionRunnerV2(step,interrupt,delegate {LiveLedger.Publish(ledger,store);});
        }
        private static void Validate(FrameSessionDescriptorV2 descriptor, int segmentCount, int segmentBytes)
        {
            byte[] response=new byte[FrameNegotiationV2.ResponseSize];
            if(segmentCount<2 || segmentBytes<=0 || (ulong)descriptor.Request.MaxFrameBytes>(ulong)segmentBytes+FrameV2.HeaderSize ||
                !FrameNegotiationV2.TryWriteResponse(response,descriptor.Request,descriptor.StreamId,descriptor.FirstSequence,descriptor.FirstSample,descriptor.RateEpoch))
                throw new ArgumentException("Invalid negotiated session or segment capacity.");
        }
        public static RawAcquisitionSessionV2 FromSource(IFrameSourceV2 source, FrameSessionDescriptorV2 descriptor,
            int segmentCount, int segmentBytes, Action interrupt=null)
        {
            if(source==null) throw new ArgumentNullException("source");
            Validate(descriptor,segmentCount,segmentBytes);
            var store=new RawSegmentStoreV2(segmentCount,segmentBytes);
            try {
                var ledger=descriptor.CreateLedger();
                var pipeline=new RawFramePipelineV2(new OrderedFrameIngressV2(source,ledger,(int)descriptor.Request.MaxFrameBytes),store);
                return new RawAcquisitionSessionV2(store,descriptor,ledger,pipeline.Step,interrupt,null,delegate {return pipeline.HasPendingFrame;});
            } catch {store.Dispose();throw;}
        }
        public static RawAcquisitionSessionV2 ConnectTcp(IPAddress address, int port, FrameRequestV2 request,
            int segmentCount, int segmentBytes, int timeoutMilliseconds)
        {
            var store=new RawSegmentStoreV2(segmentCount,segmentBytes);TcpFrameSessionV2 tcp=null;
            try {
                tcp=TcpFrameSessionV2.Connect(address,port,request,store,timeoutMilliseconds);
                Validate(tcp.Descriptor,segmentCount,segmentBytes);
                TcpFrameSessionV2 owned=tcp;
                return new RawAcquisitionSessionV2(store,tcp.Descriptor,tcp.Ledger,delegate {FrameContinuityResult c;return owned.Step(out c);},owned.Dispose,owned,delegate {return owned.HasPendingHeader;});
            } catch { if(tcp!=null)tcp.Dispose();store.Dispose();throw; }
        }
        public RawDetachedConsumerV2 AddConsumer(IRawDetachedConsumerV2 consumer, RawConsumerModeV2 mode=RawConsumerModeV2.Latest)
        {
            if(_started || _closed) throw new InvalidOperationException("Add consumers before starting the session.");
            var d=Descriptor;
            var worker=new RawDetachedConsumerV2(Store,d.StreamId,d.Request.ChannelMask,d.Request.BytesPerSample,d.FirstSequence,d.FirstSample,consumer,mode);
            try { _runner.AddConsumer(worker);_workers.Add(worker);return worker; } catch {worker.Dispose();throw;}
        }
        /// <summary>Opt-in only: caller supplies an already-open output stream.
        /// It remains caller-owned. A bounded recorder queue reports its own
        /// drops; no volume is written unless this method is called. Protected
        /// mode waits for queue space and prevents host raw-slot eviction until
        /// this recorder has accepted the frame. Disk stalls propagate to the
        /// source and cannot prevent loss in a non-pausable board or network.</summary>
        public RawRecorderV2 AddRecorder(Stream output, int queueSlots, bool protectHostRetention=false)
        {
            if(_started || _closed) throw new InvalidOperationException("Add recorders before starting the session.");
            var recorder=new RawRecorderV2(output,Descriptor,queueSlots,Store.SegmentCapacityBytes,protectHostRetention);
            try {
                if(protectHostRetention && _protectedRecorders.Count==0) Store.SetRetentionGuard(CanEvictForRecorders);
                var worker=AddConsumer(recorder,RawConsumerModeV2.Sequential);
                if(protectHostRetention) {_protectedRecorders.Add(worker);_protectedSinks.Add(recorder);}
                _recorders.Add(recorder);return recorder;
            }
            catch {recorder.Dispose();throw;}
        }
        private bool CanEvictForRecorders(ulong sequence)
        {
            foreach(var sink in _protectedSinks) if(sink.Failure!=null)return false;
            foreach(var worker in _protectedRecorders)
            {
                ulong delivered;
                if(worker.Failure!=null || !worker.TryGetLastDeliveredSequence(out delivered) || delivered<sequence)return false;
            }
            return true;
        }
        public void Start()
        {
            if(_started || _closed) throw new InvalidOperationException("Session cannot restart.");
            _runner.Start();_started=true;
        }
        private static int Remaining(Stopwatch timer,int timeout)
        { if(timeout<0)return -1; long left=timeout-timer.ElapsedMilliseconds;return left<=0?0:(int)left; }
        /// <summary>Stop producer, wait until consumers reach the final retained
        /// sequence, then stop workers. False means a callback/source stalled or
        /// faulted; keep all objects alive and retry or diagnose, do not claim a
        /// complete recording. This is not a verified ADC terminal. After true,
        /// FinishRecorders must be called separately on a non-UI thread.</summary>
        public bool StopAndDrain(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1) throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(_aborting) return false;
            if(_closed) return true;
            var timer=Stopwatch.StartNew();
            if(!_runner.Stop(Remaining(timer,timeoutMilliseconds))) return false;
            // Never finalize if the pump faulted or stopped with a frame/header
            // in flight. Its ledger may already have advanced past the store.
            if(_runner.Failure!=null || _hasPending()) return false;
            ulong latest; bool has=Store.TryGetLatestSequence(out latest);
            if(has) foreach(var w in _workers)
            {
                while(true) {
                    if(w.Failure!=null) return false;
                    ulong delivered;
                    if(w.TryGetLastDeliveredSequence(out delivered) && delivered>=latest) break;
                    if(w.IsFinished || Remaining(timer,timeoutMilliseconds)==0) return false;
                    w.NotifyPublished();Thread.Sleep(1);
                }
            }
            foreach(var w in _workers) if(!w.Stop(Remaining(timer,timeoutMilliseconds))) return false;
            _closed=true;return true;
        }
        /// <summary>Flushes explicitly enabled recorders after StopAndDrain.
        /// File footer is still not a source terminal witness. May block on I/O.</summary>
        public void FinishRecorders()
        {
            if(!_closed || _aborting) throw new InvalidOperationException("Stop and drain before finalizing recorders.");
            foreach(var recorder in _recorders) recorder.Finish();
        }
        /// <summary>Stop without claiming a drain. Abort every recorder so its
        /// file lacks a valid footer. False leaves the session alive because a
        /// producer/consumer callback has not finished; retry after unblocking.</summary>
        public bool Abort(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1) throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(_closed) return true;
            var timer=Stopwatch.StartNew();
            _aborting=true;
            // Wake a protected consumer waiting for queue space *before* joining it.
            // A blocked external stream cannot be cancelled here: the caller owns it.
            foreach(var recorder in _recorders) recorder.Abort(new IOException("Acquisition was aborted before a verified drain."));
            if(!_runner.Stop(Remaining(timer,timeoutMilliseconds))) return false;
            foreach(var worker in _workers) if(!worker.Stop(Remaining(timer,timeoutMilliseconds))) return false;
            foreach(var recorder in _recorders) if(!recorder.WaitForWriter(Remaining(timer,timeoutMilliseconds))) return false;
            _closed=true;return true;
        }
        public void Dispose()
        {
            if(!_closed && !StopAndDrain(-1) && !Abort(-1)) throw new InvalidOperationException("Acquisition did not stop safely.");
            Exception first=null;
            try {
                foreach(var recorder in _recorders) try { recorder.Dispose(); } catch(Exception ex) {if(first==null)first=ex;}
            }
            finally {
                foreach(var worker in _workers) worker.Dispose();
                _runner.Dispose();if(_tcp!=null)_tcp.Dispose();Store.Dispose();
            }
            if(first!=null) throw new IOException("Recorder failed or was aborted; output is incomplete.",first);
        }
    }
}
