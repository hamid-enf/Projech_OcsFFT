using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum RawSessionStateV2 { Created, Running, SourceEnded, Stopped, Faulted }
    /// <summary>Composition of one ordered frame pump and bounded independent
    /// consumers. Owns its worker threads but not the pump, store or consumers.
    /// The pump and ledger have exactly one owner: the ingest thread. Only add
    /// consumers before Start. EOF is explicitly unverified, not a STOP witness.
    /// Stop must be called off UI/ingest threads and before disposing the store.
    /// Backpressure on a pinned slot cannot prevent an unpausable source from
    /// losing upstream samples; that requires a producer-side ledger.</summary>
    public sealed class RawSessionRunnerV2 : IDisposable
    {
        private readonly Func<RawPipelineStepV2> _step;
        private readonly Action _interrupt, _published;
        private readonly List<RawDetachedConsumerV2> _consumers=new List<RawDetachedConsumerV2>();
        private readonly Thread _thread;
        private int _state, _stop;
        private Exception _failure;
        public RawSessionStateV2 State { get { return (RawSessionStateV2)Volatile.Read(ref _state); } }
        public Exception Failure { get { return Volatile.Read(ref _failure); } }
        public RawSessionRunnerV2(Func<RawPipelineStepV2> step, Action interrupt=null, Action published=null)
        {
            if(step==null) throw new ArgumentNullException("step");
            _step=step; _interrupt=interrupt; _published=published; _state=(int)RawSessionStateV2.Created;
            _thread=new Thread(Run) { IsBackground=true, Name="ENF2 ingest" };
        }
        public void AddConsumer(RawDetachedConsumerV2 consumer)
        {
            if(consumer==null) throw new ArgumentNullException("consumer");
            if(State!=RawSessionStateV2.Created) throw new InvalidOperationException("Consumers must be added before start.");
            if(_consumers.Contains(consumer)) throw new ArgumentException("Duplicate consumer.","consumer");
            _consumers.Add(consumer);
        }
        public void Start()
        {
            if(Interlocked.CompareExchange(ref _state,(int)RawSessionStateV2.Running,(int)RawSessionStateV2.Created)!=(int)RawSessionStateV2.Created)
                throw new InvalidOperationException("Session cannot be restarted.");
            try { _thread.Start(); }
            catch(Exception ex) { Volatile.Write(ref _failure,ex); Volatile.Write(ref _state,(int)RawSessionStateV2.Faulted); throw; }
        }
        private void Run()
        {
            try
            {
                while(Volatile.Read(ref _stop)==0)
                {
                    var result=_step();
                    if(result==RawPipelineStepV2.Published)
                    { if(_published!=null)_published(); foreach(var worker in _consumers) worker.NotifyPublished(); }
                    else if(result==RawPipelineStepV2.Backpressured) Thread.Sleep(1);
                    else if(result==RawPipelineStepV2.SourceEnded)
                    { Volatile.Write(ref _state,Volatile.Read(ref _stop)!=0 ? (int)RawSessionStateV2.Stopped : (int)RawSessionStateV2.SourceEnded); return; }
                    else throw new InvalidOperationException("Unknown pump result.");
                }
                Volatile.Write(ref _state,(int)RawSessionStateV2.Stopped);
            }
            catch(Exception ex)
            {
                // A stop can race a genuine I/O fault. Keep the exception
                // visible even if closing the source normally interrupted it.
                Volatile.Write(ref _failure,ex);
                if(Volatile.Read(ref _stop)!=0) Volatile.Write(ref _state,(int)RawSessionStateV2.Stopped);
                else Volatile.Write(ref _state,(int)RawSessionStateV2.Faulted);
            }
        }
        /// <summary>Stops the producer and waits for it. It does not stop or
        /// drain consumers; the owner must do that before disposing the store.
        /// Returns false if the source/interrupt does not finish in time. On an
        /// unverified EOF State remains SourceEnded; never call that complete.</summary>
        public bool Stop(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1) throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(Thread.CurrentThread==_thread) throw new InvalidOperationException("Cannot join ingest thread from itself.");
            var state=State;
            if(state==RawSessionStateV2.Created)
            { if(Interlocked.CompareExchange(ref _state,(int)RawSessionStateV2.Stopped,(int)RawSessionStateV2.Created)==(int)RawSessionStateV2.Created) return true; }
            Volatile.Write(ref _stop,1);
            if(state==RawSessionStateV2.Running && _interrupt!=null) _interrupt();
            // A failed Thread.Start leaves no joinable thread.
            if((_thread.ThreadState & ThreadState.Unstarted)!=0) return true;
            return _thread.Join(timeoutMilliseconds);
        }
        public void Dispose() { Stop(-1); }
    }
}
