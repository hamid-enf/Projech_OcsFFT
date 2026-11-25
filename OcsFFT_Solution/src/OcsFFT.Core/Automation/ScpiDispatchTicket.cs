using System.Threading;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>One TCP command waiting for its owner-thread dispatch.
    /// A timed-out command may be cancelled only BEFORE it begins; an
    /// already-running command cannot be rolled back or safely interrupted.
    /// Independent tickets prevent a later command from reviving an old one.</summary>
    public sealed class ScpiDispatchTicket
    {
        // 0 pending, 1 running, 2 cancelled. All transitions are atomic.
        private int _state;

        /// <summary>Call on the owner thread BEFORE creating/binding an
        /// instrument or executing the engine. False means timeout won.</summary>
        public bool TryBegin()
        {
            return Interlocked.CompareExchange(ref _state, 1, 0) == 0;
        }

        /// <summary>Call on the waiting thread at timeout or dispatch
        /// failure. True means the callback cannot run any command later;
        /// false means it has already begun and may still be running.</summary>
        public bool CancelPending()
        {
            return Interlocked.CompareExchange(ref _state, 2, 0) == 0;
        }
    }
}
