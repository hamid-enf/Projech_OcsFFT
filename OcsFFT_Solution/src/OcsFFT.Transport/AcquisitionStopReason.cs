// =====================================================================
// ENF OcsFFT — Transport / AcquisitionStopReason.cs
// Why an acquisition run ended (Task 5, B3 host side).
// =====================================================================
using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>
    /// Why an acquisition run ended. Used for the UI message and the RUN_END
    /// log line. Unknown means the host could not classify it; that is a
    /// diagnostic gap, not a safe default.
    /// </summary>
    public enum AcquisitionStopReason
    {
        Unknown = 0,
        UserRequested = 1,
        DeviceCapacityStop = 2,
        DeviceFreezeFault = 3,
        DeviceTxRefused = 4,
        HostWatchdog = 5,
        TransportLost = 6,
        DeviceHardwareFault = 7
    }
}
