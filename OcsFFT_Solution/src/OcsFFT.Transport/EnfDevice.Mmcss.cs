// =====================================================================
// ENF OcsFFT — Transport / EnfDevice.Mmcss.cs
// ---------------------------------------------------------------------------
// R282-priority: the Windows Multimedia Class Scheduler registration for
// the UDP receive/dispatch threads. "Pro Audio" is the documented class
// for time-critical capture pipelines; it gives the calling thread
// priority over ordinary applications at the same base priority band,
// without elevated rights and without touching other processes. Failure
// is silent by design — scheduling must never break the transport.
// =====================================================================
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.Transport
{
    public sealed partial class EnfDevice
    {
        [DllImport("avrt.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

        /// <summary>Best-effort MMCSS registration; call at thread start.
        /// Returns true when the thread was registered as Pro Audio.</summary>
        internal static bool TryRegisterProAudioThread()
        {
            try
            {
                uint taskIndex = 0;
                uint handle = AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
                return handle != 0;
            }
            catch
            {
                return false;   // avrt.dll unavailable or registration refused — never fatal
            }
        }
    }
}
