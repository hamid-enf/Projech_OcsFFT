// =====================================================================
// ENF OcsFFT — Core / Devices / IAcquisitionDevice.cs
// ---------------------------------------------------------------------------
// The public border of Epoch 2. Consumers (instruments, recorders, the
// workbench) talk to this interface ONLY. Lifecycle:
//
//     Open() -> Idle -> Configure(request) -> Armed -> Start() -> Streaming
//               Stop() -> Idle              Close()/Dispose() -> Disconnected
//
// Contract:
//   * invalid transitions throw InvalidOperationException (honest, loud);
//   * Stop() when not streaming is a documented NO-OP (safe shutdown races);
//   * DataAvailable fires on a worker thread, frames ordered by
//     FirstSampleIndex, analog values already in engineering units;
//   * a backend failure sets State = Faulted and raises Error (once);
//   * Completed fires when a finite acquisition finishes (file replay);
//     endless sources (simulation, live hardware) never raise it;
//   * Dispose stops any acquisition and closes — always safe.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>Optional per-channel sampling-clock provenance. A single
    /// transport/device object can drive independent ADC timers; equal
    /// integer sample numbers on those timers do not share time zero.
    /// Return a stable reference for channels on one verified clock; use
    /// distinct references (or null when unknown) otherwise.</summary>
    public interface IDeviceChannelClockDomains
    {
        object ClockIdentityForChannel(string channelId);
    }

    public interface IAcquisitionDevice : IDisposable
    {
        /// <summary>What this device offers (valid after Open; stable while open).</summary>
        DeviceCapabilities Capabilities { get; }

        DeviceState State { get; }

        /// <summary>Connect + capability query. Throws when unreachable.</summary>
        void Open();

        /// <summary>Stop any acquisition and disconnect.</summary>
        void Close();

        /// <summary>Validate + arm the request (state Idle -> Armed).</summary>
        void Configure(AcquisitionRequest request);

        /// <summary>Begin streaming (Armed -> Streaming).</summary>
        void Start();

        /// <summary>Stop streaming (Streaming -> Idle; no-op otherwise).</summary>
        void Stop();

        event EventHandler<DeviceDataEventArgs> DataAvailable;
        event EventHandler<DeviceErrorEventArgs> Error;
        /// <summary>A finite acquisition delivered its last frame (file replay).</summary>
        event EventHandler Completed;
    }
}
