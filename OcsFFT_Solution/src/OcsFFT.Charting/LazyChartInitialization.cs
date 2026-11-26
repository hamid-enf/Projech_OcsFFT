using System;

namespace Enf.OcsFFT.Charting
{
    /// <summary>Runs a registered bootstrap once, immediately before the first
    /// chart that needs it. Register during application startup. Thread safe;
    /// errors propagate and may be retried. Reentrant initialization is an
    /// error rather than allowing an unlicensed chart to be constructed.</summary>
    public sealed class LazyChartInitialization
    {
        private readonly object _gate=new object();
        private Action _bootstrap;
        private bool _done, _running;
        public bool IsInitialized { get { lock(_gate) return _done; } }
        public void Configure(Action bootstrap)
        {
            if(bootstrap==null) throw new ArgumentNullException("bootstrap");
            lock(_gate) {
                if(_done || _bootstrap!=null || _running) throw new InvalidOperationException("Chart bootstrap is already configured.");
                _bootstrap=bootstrap;
            }
        }
        public void EnsureInitialized()
        {
            lock(_gate) {
                if(_done || _bootstrap==null) return;
                if(_running) throw new InvalidOperationException("Recursive chart bootstrap.");
                _running=true;
                try { _bootstrap(); _done=true; _bootstrap=null; }
                finally { _running=false; }
            }
        }
    }
}
