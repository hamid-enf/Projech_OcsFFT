// =====================================================================
// ENF OcsFFT — App / Services / BoardSession.cs
// ---------------------------------------------------------------------------
// R152 (his verdict: «چرا باید به روشن بودن اسکوپ ربط داشته باشه؟!»):
// the board connection belongs to the APP, not to a scope run.
//
// Until R151 the scope owned the only EnfDevice: it was created at
// run start, published through ScopeTapHub.LiveBoard, and DISPOSED at
// run teardown. The Digital Output rack (R148, patterns R151) rode
// that handle as a guest — so driving a pin silently required the
// oscilloscope to be acquiring, and stopping the scope killed the
// outputs' control path. Backwards: outputs are their own instrument.
//
// The physics has not changed: the command plane is ONE serial port
// and ONE UDP listener — two devices cannot exist. What changes is
// the OWNER. BoardSession holds the single EnfDevice for the app's
// whole life:
//
//   * EnsureOpen(link) — open (or reopen) the session from the usual
//     config-first EnfBoardSettings; idempotent while open; an
//     endpoint change rebuilds the device ONLY while it is not
//     streaming (a live scope run is never yanked). Opening is
//     blocking wire I/O — call it from run-start paths (which already
//     block on Open) or a worker thread, never a render tick.
//   * Device — the open session's handle (null until the first
//     EnsureOpen succeeds). Read it, send ctl commands, NEVER
//     Dispose/Close it — the session owns the lifecycle.
//   * The scope BORROWS the device for a run (Configure/Start/Stop);
//     its teardown stops the STREAM and returns the device — it does
//     not close the session. Outputs keep working with the scope
//     stopped, closed, or never opened.
//   * Shutdown() — App.OnExit: the one close (the device blind-STOPs
//     the board on the way out, the R8-2 law).
//   * Error — the device's Error event, re-raised from one stable
//     subscription (a borrowed device gets no per-run handlers).
//
// ScopeTapHub.LiveBoard now mirrors THIS session (set on open,
// cleared on shutdown): for the FFT parity panel and the wire
// console "live board" means what it always meant — a board the app
// can talk to right now — it simply no longer dies with a run.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.App.Services
{
    public static class BoardSession
    {
        private static readonly object Gate = new object();
        private static Enf.OcsFFT.Transport.EnfDevice _device;
        private static volatile Enf.OcsFFT.Transport.EnfDevice _published;
        private static string _endpointKey;

        /// <summary>The session device's faults (one stable wiring —
        /// subscribe once per window, unsubscribe on close).</summary>
        public static event EventHandler<DeviceErrorEventArgs> Error;

        /// <summary>The open session's device, or null when no session
        /// is open. Lock-free read (volatile snapshot): after a device
        /// self-fault the handle may still be here — its commands then
        /// throw honestly, exactly as the old LiveBoard behaved
        /// mid-fault. Never Close/Dispose the returned device.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice Device
        {
            get { return _published; }
        }

        /// <summary>True when a session is open (the device may be
        /// idle, armed, or streaming — outputs only need the ctl
        /// plane, which works in every non-Disconnected state).</summary>
        public static bool IsOpen
        {
            get
            {
                Enf.OcsFFT.Transport.EnfDevice d = _published;
                return d != null && d.State != DeviceState.Disconnected;
            }
        }

        /// <summary>Open the app session if needed and return the
        /// device. Throws the link's own error when the board cannot
        /// be reached (the scope's firewall offer keys off it).
        /// Blocking: serial handshake + UDP bind + PING/GET_INFO.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice EnsureOpen(EnfBoardSettings link)
        {
            if (link == null) throw new ArgumentNullException("link");
            if (string.IsNullOrWhiteSpace(link.Port))
            {
                throw new InvalidOperationException(
                    "ENF board: no COM port configured (settings: enf_board.port).");
            }
            string key = KeyOf(link);
            lock (Gate)
            {
                if (_device != null)
                {
                    DeviceState state = _device.State;
                    if (state != DeviceState.Disconnected)
                    {
                        // Open already: same endpoint, hand it back. A
                        // changed endpoint mid-stream is NOT honoured
                        // here — the run owns the wire until it stops;
                        // the next idle EnsureOpen rebuilds.
                        if (key == _endpointKey || state == DeviceState.Streaming)
                        {
                            return _device;
                        }
                        RetireLocked();
                    }
                    else if (key == _endpointKey)
                    {
                        try
                        {
                            _device.Open();
                        }
                        catch
                        {
                            RetireLocked();
                            throw;
                        }
                        PublishLocked(_device);
                        return _device;
                    }
                    else
                    {
                        RetireLocked();
                    }
                }

                Enf.OcsFFT.Transport.EnfDevice fresh =
                    Enf.OcsFFT.Transport.EnfDevice.CreateSerialUdp(
                        link.Port, link.BaudRate, link.UdpListenPort,
                        link.VrefVolts, link.DestIp, link.DestPort,
                        link.SourceIp);   // R86 (S17d-01): the stream pin
                fresh.Error += ForwardError;
                try
                {
                    fresh.Open();
                }
                catch
                {
                    try { fresh.Dispose(); } catch (Exception) { }
                    throw;
                }
                _device = fresh;
                _endpointKey = key;
                PublishLocked(fresh);
                return _device;
            }
        }

        /// <summary>Close the session (App.OnExit, after the scope
        /// teardown drain). The device's own closing law blind-STOPs
        /// the board — a leftover session never outlives the app.</summary>
        public static void Shutdown()
        {
            lock (Gate)
            {
                RetireLocked();
            }
        }

        private static void PublishLocked(Enf.OcsFFT.Transport.EnfDevice device)
        {
            _published = device;
            ScopeTapHub.SetLiveBoard(device);
        }

        private static void RetireLocked()
        {
            if (_device != null)
            {
                try { _device.Dispose(); } catch (Exception) { }
                _device = null;
            }
            _endpointKey = null;
            _published = null;
            ScopeTapHub.SetLiveBoard(null);
        }

        private static void ForwardError(object sender, DeviceErrorEventArgs e)
        {
            EventHandler<DeviceErrorEventArgs> handler = Error;
            if (handler != null) handler(sender, e);
        }

        private static string KeyOf(EnfBoardSettings link)
        {
            return (link.Port ?? "") + "|"
                + link.BaudRate.ToString(CultureInfo.InvariantCulture) + "|"
                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture) + "|"
                + link.VrefVolts.ToString("R", CultureInfo.InvariantCulture) + "|"
                + (link.DestIp ?? "") + "|"
                + link.DestPort.ToString(CultureInfo.InvariantCulture) + "|"
                + (link.SourceIp ?? "");
        }
    }
}
