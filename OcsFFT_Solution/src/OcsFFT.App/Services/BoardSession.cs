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
// and the data plane is ONE ENF stream session (with UDP and TCP
// receive paths prepared together) — two devices cannot exist. What
// changes is the OWNER. BoardSession holds the single EnfDevice for the app's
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
using System.IO;
using System.IO.Ports;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.App.Services
{
    public static class BoardSession
    {
        private static readonly object Gate = new object();
        private static Enf.OcsFFT.Transport.EnfDevice _device;
        private static volatile Enf.OcsFFT.Transport.EnfDevice _published;
        private static volatile CalTable _activeCal = CalTable.CreateNominal();
        // A fresh identity on every publication also detects A -> B -> A.
        // Read and replace only under Gate; it is not a physical sample epoch.
        private static object _calibrationToken = new object();
        private static string _endpointKey;
        private static readonly object AutoGate = new object();
        private static bool _autoOpenPending;
        private static long _nextAutoAttemptTick; // Stopwatch's monotonic time, not wall-clock time
        private static int _settingsRevision;
        private static volatile bool _shuttingDown;

        /// <summary>The session device's faults (one stable wiring —
        /// subscribe once per window, unsubscribe on close).</summary>
        public static event EventHandler<DeviceErrorEventArgs> Error;

        /// <summary>R184: raised whenever the active hardware calibration table changes.</summary>
        public static event EventHandler CalibrationChanged;

        /// <summary>R184: returns an immutable snapshot of the active hardware calibration table.</summary>
        public static CalTable ActiveCalibration
        {
            get
            {
                CalTable cal = _activeCal;
                return cal != null ? cal.Clone() : CalTable.CreateNominal();
            }
        }

        /// <summary>R184: applies a new hardware calibration table (or resets to nominal when null) across the session.</summary>
        public static void ApplyCalibration(CalTable table)
        {
            CalTable next = table != null ? table.Clone() : CalTable.CreateNominal();
            next.EnsureDefaultChannels();
            next.Validate();
            bool published = false;
            try
            {
                lock (Gate)
                {
                    _activeCal = next;
                    _calibrationToken = new object();
                    published = true;
                    if (_device != null) _device.ApplyCalibration(next);
                }
            }
            finally
            {
                // Publication preceded the device call; a throw cannot make
                // observers assume that the prior session table survived.
                if (published) RaiseCalibrationChanged();
            }
        }

        /// <summary>Capture the table and an opaque publication identity in
        /// one critical section. The caller owns the clone; the token is only
        /// a concurrency guard, not a source or sample freshness certificate.</summary>
        public static CalTable SnapshotCalibration(out object token)
        {
            lock (Gate)
            {
                token = _calibrationToken;
                return _activeCal != null ? _activeCal.Clone() : CalTable.CreateNominal();
            }
        }

        /// <summary>Publish a tentative calibration only if no publication and
        /// no shared-device replacement occurred since the snapshot. False
        /// publishes nothing. Once publication starts, a device failure may
        /// leave the session table changed and is propagated to the caller.</summary>
        public static bool TryApplyCalibrationIfCurrent(CalTable table, object token, IAcquisitionDevice expectedDevice)
        {
            CalTable next = table != null ? table.Clone() : CalTable.CreateNominal();
            next.EnsureDefaultChannels();
            next.Validate();
            bool published = false;
            try
            {
                lock (Gate)
                {
                    if (token == null || !object.ReferenceEquals(token, _calibrationToken)
                        || expectedDevice == null || !object.ReferenceEquals(expectedDevice, _device)
                        || _device.State != DeviceState.Streaming) return false;
                    _activeCal = next;
                    _calibrationToken = new object();
                    published = true;
                    _device.ApplyCalibration(next);
                }
            }
            finally
            {
                // A device exception may occur after publication. Observers
                // must not keep believing the old table is still current.
                if (published) RaiseCalibrationChanged();
            }
            return true;
        }

        /// <summary>R184: initializes session calibration from persisted EnfBoardSettings (.enfcal certificate if configured).</summary>
        public static void InitializeFromSettings(EnfBoardSettings link)
        {
            if (link == null) return;
            if (!string.IsNullOrWhiteSpace(link.CalibrationFilePath) && File.Exists(link.CalibrationFilePath))
            {
                try
                {
                    ApplyCalibration(EnfCalFile.Load(link.CalibrationFilePath));
                    return;
                }
                catch (Exception ex)
                {
                    Log.Warn("Calibration file load skipped (" + link.CalibrationFilePath + "): " + ex.Message);
                }
            }
            ApplyCalibration(CalTable.CreateNominal(link.VrefVolts));
        }

        /// <summary>R184: queries STM32H743 silicon VREFINT (ADC3_INP19 / 0x1FF1E860) on demand and returns measured VDDA in Volts.</summary>
        public static double ProbeSiliconVref(EnfBoardSettings link)
        {
            Enf.OcsFFT.Transport.EnfDevice dev = _published ?? EnsureOpen(link);
            return dev.RefreshSiliconVref();
        }

        /// <summary>R185: re-encodes and re-pushes any active DAC waveforms on PA4/PA5 immediately after calibration change.</summary>
        public static int ReapplyActiveDacTrims()
        {
            Enf.OcsFFT.Transport.EnfDevice dev = _published;
            if (dev == null || dev.State == DeviceState.Disconnected) return 0;
            return dev.ReapplyActiveDacCalibration();
        }

        /// <summary>R185: updates ADC pacing architecture (false = synchronous Shared TIM6_TRGO; true = Expert Independent TIM6/TIM8/TIM3).</summary>
        public static void SetIndependentAdcTimers(bool enable)
        {
            lock (Gate)
            {
                if (_device != null) _device.IndependentAdcTimers = enable;
            }
        }

        private static void RaiseCalibrationChanged()
        {
            EventHandler h = CalibrationChanged;
            if (h != null)
            {
                try { h(null, EventArgs.Empty); }
                catch (Exception) { }
            }
        }

        /// <summary>The open session's device, or null when no session
        /// is open. Lock-free read (volatile snapshot): after a device
        /// self-fault the handle may still be here — its commands then
        /// throw honestly, exactly as the old LiveBoard behaved
        /// mid-fault. Never Close/Dispose the returned device.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice Device
        {
            get { return _published; }
        }

        /// <summary>A usable published handle, or null after a fault/close.
        /// Non-null is not proof the physical link has remained alive; the
        /// next command can still reveal an unplugged or unresponsive board.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice UsableDevice
        {
            get
            {
                Enf.OcsFFT.Transport.EnfDevice d = _published;
                if (d == null) return null;
                DeviceState state = d.State;
                return (state == DeviceState.Idle || state == DeviceState.Armed
                    || state == DeviceState.Streaming) && d.IsCommandPortOpen ? d : null;
            }
        }

        /// <summary>True for an idle, armed, or streaming session whose
        /// command port is still open. A Faulted or closed handle is not
        /// an open control plane.</summary>
        public static bool IsOpen { get { return UsableDevice != null; } }

        /// <summary>True when the shared board session currently owns the named
        /// serial port (so the raw Serial Terminal does not steal it).</summary>
        public static bool IsPortInUseByBoard(string port)
        {
            if (string.IsNullOrWhiteSpace(port)) return false;
            lock (Gate)
            {
                if (_device == null) return false;
                DeviceState state = _device.State;
                if (state == DeviceState.Disconnected || state == DeviceState.Faulted
                    || !_device.IsCommandPortOpen)
                    return false;
                if (string.IsNullOrEmpty(_endpointKey)) return false;
                int sep = _endpointKey.IndexOf('|');
                string activePort = sep >= 0 ? _endpointKey.Substring(0, sep) : _endpointKey;
                return string.Equals(activePort.Trim(), port.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>Change the configured board COM port without blocking the
        /// UI or replacing an active shared session. This is separate from
        /// the terminal's serial-port selector. The next open uses the new
        /// port; an output is never applied by this operation.</summary>
        public static bool TryConfigurePort(EnfBoardSettings link, string text, out string reason)
        {
            reason = null;
            if (link == null) { reason = "Board settings are unavailable."; return false; }
            string port = (text ?? "").Trim().ToUpperInvariant();
            int number;
            if (!port.StartsWith("COM", StringComparison.Ordinal)
                || !int.TryParse(port.Substring(3), NumberStyles.None,
                    CultureInfo.InvariantCulture, out number) || number < 1 || number > 65535)
            {
                reason = "Enter a Windows COM port such as COM5.";
                return false;
            }
            port = "COM" + number.ToString(CultureInfo.InvariantCulture);
            if (!Monitor.TryEnter(Gate))
            {
                reason = "A board connection is being opened; wait and try again.";
                return false;
            }
            try
            {
                if (_shuttingDown) { reason = "The application is closing."; return false; }
                if (string.Equals(link.Port, port, StringComparison.OrdinalIgnoreCase)) return true;
                if (UsableDevice != null)
                {
                    reason = "The shared board session is active; changing ports would interrupt it. Close the app first.";
                    return false;
                }
                link.Port = port;
                _settingsRevision++;
                lock (AutoGate) { _nextAutoAttemptTick = 0; }
                return true;
            }
            finally { Monitor.Exit(Gate); }
        }

        /// <summary>When a window needs the board, retry a cold/disconnected
        /// session only on the configured COM port, at most once per ten
        /// seconds across the app. Enumeration and opening run on a worker.
        /// A Faulted session requires an explicit retry, so an active fault
        /// is not silently torn down. Opening uses the existing blind-STOP
        /// handshake; it never applies PWM, starts Live, or captures data.</summary>
        public static void RequestAutomaticConnection(EnfBoardSettings link)
        {
            if (link == null || string.IsNullOrWhiteSpace(link.Port) || _shuttingDown) return;
            // R286: a simulated session is not a cold real board. Without this
            // guard the periodic reconnect would open the configured COM port
            // underneath a running simulated run and silently replace it — the
            // one failure mode where "the simulator stopped working" would have
            // nothing to do with the simulator.
            if (_simulated) return;
            Enf.OcsFFT.Transport.EnfDevice current = _published;
            if (current != null && current.State != DeviceState.Disconnected) return;
            int revision;
            EnfBoardSettings snapshot;
            lock (AutoGate)
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_autoOpenPending || now < _nextAutoAttemptTick) return;
                _autoOpenPending = true;
                _nextAutoAttemptTick = now + 10L * System.Diagnostics.Stopwatch.Frequency;
                revision = _settingsRevision;
                snapshot = link.Clone();
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool present = false;
                    foreach (string candidate in SerialPort.GetPortNames())
                    {
                        if (string.Equals(candidate, snapshot.Port, StringComparison.OrdinalIgnoreCase))
                        {
                            present = true;
                            break;
                        }
                    }
                    if (!present) return;
                    lock (Gate)
                    {
                        // A user-selected port or a different open wins the
                        // race against an already-queued automatic attempt.
                        if (_shuttingDown || revision != _settingsRevision
                            || (_device != null && _device.State != DeviceState.Disconnected)) return;
                        EnsureOpen(snapshot);
                    }
                }
                catch (Exception)
                {
                    // This is a retry, not acceptance: the explicit Connect
                    // path shows the detailed error and remains available.
                }
                finally { lock (AutoGate) { _autoOpenPending = false; } }
            });
        }

        /// <summary>Open a worker's settings snapshot only while its COM
        /// port is still the user's configured port. Port changes and opens
        /// are serialized so a queued click cannot open an obsolete port.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice EnsureOpenForConfiguredPort(
            EnfBoardSettings snapshot, EnfBoardSettings configured)
        {
            if (snapshot == null || configured == null) throw new ArgumentNullException("snapshot");
            lock (Gate)
            {
                if (_shuttingDown) throw new InvalidOperationException("The application is closing.");
                if (!string.Equals(snapshot.Port, configured.Port, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The board COM port changed; retry the connection.");
                Enf.OcsFFT.Transport.EnfDevice usable = UsableDevice;
                if (usable != null)
                {
                    // Another window may have opened the shared session while
                    // this worker was queued. Never replace a usable session
                    // (and stop active PWM) merely because network settings
                    // changed in its snapshot.
                    if (_endpointKey == null || !_endpointKey.StartsWith(snapshot.Port + "|", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("A different board COM port already owns the shared session.");
                    return usable;
                }
                return EnsureOpen(snapshot);
            }
        }

        /// <summary>Open the app session if needed and return the
        /// device. Throws the link's own error when the board cannot
        /// be reached (the scope's firewall offer keys off it).
        /// Blocking: start UDP/TCP ingress, serial handshake, PING/GET_INFO,
        /// then apply the selected stream path.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice EnsureOpen(EnfBoardSettings link)
        {
            if (link == null) throw new ArgumentNullException("link");
            // R286: the simulated board is already the session. Re-opening the
            // configured COM port over it would replace a working instrument
            // with a board that may not even be plugged in.
            lock (Gate)
            {
                if (_simulated && _device != null) return _device;
            }
            if (string.IsNullOrWhiteSpace(link.Port))
            {
                throw new InvalidOperationException(
                    "ENF board: no COM port configured (settings: enf_board.port).");
            }
            string key = KeyOf(link);
            bool notifyCal = false;
            Enf.OcsFFT.Transport.EnfDevice resultDev;
            lock (Gate)
            {
                if (_shuttingDown) throw new InvalidOperationException("The application is closing.");
                if (_device != null)
                {
                    DeviceState state = _device.State;
                    if (state == DeviceState.Faulted)
                    {
                        // An explicit retry must retire the faulted handle;
                        // Open cannot be called again while it is Faulted.
                        RetireLocked();
                    }
                    else if (state != DeviceState.Disconnected && !_device.IsCommandPortOpen)
                    {
                        // A closed/unplugged command port (e.g., COM stolen or
                        // USB unplugged) cannot serve commands; retire it now.
                        RetireLocked();
                    }
                    else if (state != DeviceState.Disconnected)
                    {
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
                        SyncCalibrationOnOpenLocked(_device, link, out notifyCal);
                        PublishLocked(_device);
                        resultDev = _device;
                        goto DoneOpen;
                    }
                    else
                    {
                        RetireLocked();
                    }
                }

                Enf.OcsFFT.Transport.EnfDevice fresh =
                    Enf.OcsFFT.Transport.EnfDevice.CreateSerialSwitchable(
                        link.Port, link.BaudRate, link.UdpListenPort,
                        link.VrefVolts, link.DestIp, link.DestPort,
                        link.SourceIp, link.DataTransport);   // board address + selected data path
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
                SyncCalibrationOnOpenLocked(fresh, link, out notifyCal);
                PublishLocked(fresh);
                resultDev = _device;
            }
        DoneOpen:
            if (notifyCal) RaiseCalibrationChanged();
            return resultDev;
        }

        private static void SyncCalibrationOnOpenLocked(Enf.OcsFFT.Transport.EnfDevice dev, EnfBoardSettings link, out bool changed)
        {
            changed = false;
            CalTable current = _activeCal;
            if (!string.IsNullOrWhiteSpace(link.CalibrationFilePath) && File.Exists(link.CalibrationFilePath)
                && (current == null || current.SourceKind != CalibrationSourceKind.LoadedCertificate))
            {
                try
                {
                    current = EnfCalFile.Load(link.CalibrationFilePath);
                    _activeCal = current;
                    _calibrationToken = new object();
                    changed = true;
                }
                catch (Exception ex)
                {
                    Log.Warn("Calibration certificate load failed: " + ex.Message);
                }
            }
            else if ((current == null || !current.IsCalibrated)
                && link.UseSiliconVrefInt
                && dev.Capabilities != null && dev.Capabilities.HasMeasuredVref)
            {
                current = CalTable.CreateFromSiliconVref(dev.Capabilities.MeasuredVrefVolts, dev.Capabilities.Model, dev.Capabilities.Firmware);
                _activeCal = current;
                _calibrationToken = new object();
                changed = true;
            }
            if (current != null) dev.ApplyCalibration(current);
            dev.IndependentAdcTimers = link.IndependentAdcTimers;
        }

        // =================================================================
        // R286: THE SIMULATED BOARD IS A SESSION, NOT A SPECIAL CASE
        // -----------------------------------------------------------------
        // His idea, and the reason it is implemented here rather than as a fake
        // source inside the scope: above 10 MS/s there is no hardware, so the
        // thing that has to be exercised is THE SAME SESSION the board gets.
        // Publishing a simulated ENF board through this class means every
        // instrument, the chart, the planar store, the console, the trace
        // probes and the STOP accounting all take their real branches — the
        // only substitution is who answers the Ethernet.
        //
        // SIMULATED is a real session and is labelled as one in the four places
        // that actually exist: IsSimulated itself, the "SIM session:" line at
        // Open, the "SIM ingress (...)" line at STOP (which also carries the
        // link claim), and the state text in SimulatorWindow. It is NOT labelled
        // on the scope's own title bar or in the instrument rail -- an earlier
        // draft of the R286 document claimed both, and neither was built. Said
        // plainly here because a comment that promises a label nobody can see is
        // the same failure as a log that cannot tell the two apart.
        // =================================================================

        private static volatile bool _simulated;
        private static Enf.OcsFFT.Transport.SimulatedEnfBoard _simBoard;

        /// <summary>R286: true when the currently published device is the
        /// simulated board. Read by the title bar, the rail and the log.</summary>
        public static bool IsSimulated { get { return _simulated; } }

        /// <summary>R286: the simulated board behind the session, or null.
        /// Exposed so a bench can read the simulator's OWN sample and window
        /// counts and compare them with what the pipeline reports.</summary>
        public static Enf.OcsFFT.Transport.SimulatedEnfBoard SimulatedBoard
        {
            get { lock (Gate) return _simBoard; }
        }

        /// <summary>
        /// R290: the simulator panel's CURRENT digital settings, for the logic
        /// analyzer. The panel is the owner -- it writes here every time a field
        /// changes -- so the analyzer reads what the panel shows rather than
        /// keeping a second copy that could drift.
        ///
        /// Returns false when the panel has never published anything, and the
        /// caller must then say so out loud instead of inventing a pattern.
        /// </summary>
        public static bool TryGetSimulatedDigital(
            out Enf.OcsFFT.Transport.SimulatedDigitalOptions options)
        {
            lock (Gate)
            {
                options = _simDigital != null ? _simDigital.Clone() : null;
                return options != null;
            }
        }

        /// <summary>R290: publish the panel's digital settings. Called by the
        /// simulator window; the analyzer only ever reads.</summary>
        public static void PublishSimulatedDigital(
            Enf.OcsFFT.Transport.SimulatedDigitalOptions options)
        {
            lock (Gate) _simDigital = options != null ? options.Clone() : null;
        }

        private static Enf.OcsFFT.Transport.SimulatedDigitalOptions _simDigital;

        /// <summary>
        /// R291: the LANE PLAN the simulator panel draws.
        ///
        /// The analyzer captures with this, not with a pattern of its own, so what
        /// it decodes is what that panel shows. Null means the panel has no valid
        /// plan (an overlap, or a role running off the end), and the analyzer must
        /// then say so rather than fall back to a guess.
        /// </summary>
        public static void PublishSimulatedLanePlan(
            Enf.OcsFFT.Transport.SimulatedLanePlan plan)
        {
            lock (Gate) _simLanePlan = plan;
        }

        // NOT named SimulatedLanePlan: a property with the same name as its own
        // type shadows the type at every use site inside a class that has one,
        // and the R162a check rightly treats `BoardSession.SimulatedLanePlan(...)`
        // as a property being invoked. The distinction between "the plan" and
        // "the transport type" is worth a word in the name.
        public static Enf.OcsFFT.Transport.SimulatedLanePlan CurrentLanePlan
        {
            get { lock (Gate) return _simLanePlan; }
        }

        private static Enf.OcsFFT.Transport.SimulatedLanePlan _simLanePlan;

        /// <summary>R286: publish a simulated ENF board as the session device.
        /// Retires any real session first — one session at a time, exactly like
        /// the single-owner serial port law.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice OpenSimulated(
            Enf.OcsFFT.Transport.SimulatedEnfSignalOptions signalOptions, int bits)
        {
            if (signalOptions == null) throw new ArgumentNullException("signalOptions");
            // R286t: the ordered range has a stated top, and going past it is
            // refused BY NAME rather than clamped. His order was "as far as the
            // system is physically capable"; a silent clamp here would produce
            // exactly the defect the 24 MS/s echo produced -- a log that says
            // one rate and a device that runs another.
            double ordered = signalOptions.EffectiveOrderedRateHz;
            if (ordered > Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.OrderedRateHzCap)
            {
                throw new ArgumentOutOfRangeException("signalOptions",
                    "The simulated ordered rate is "
                    + ordered.ToString("0.###", CultureInfo.InvariantCulture)
                    + " S/s, above the infrastructure's stated top of "
                    + (Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.OrderedRateHzCap / 1e9)
                        .ToString("0.###", CultureInfo.InvariantCulture)
                    + " GS/s. Nothing was clamped and nothing was opened: pick a rate "
                    + "inside the range, or raise OrderedRateHzCap deliberately.");
            }
            var board = new Enf.OcsFFT.Transport.SimulatedEnfBoard(signalOptions, bits);
            Enf.OcsFFT.Transport.EnfDevice device;
            lock (Gate)
            {
                if (_shuttingDown) throw new InvalidOperationException("The application is closing.");
                RetireLocked();
                // The simulator answers on the UDP stream shape, which is the
                // one the bench runs day to day. It is NOT a socket, and the
                // ApplyStreamTransport=false is what keeps the device from
                // asking a non-networked transport to reconfigure itself.
                var options = new Enf.OcsFFT.Transport.EnfDeviceOptions
                {
                    // EnfDataTransport lives in Enf.OcsFFT.Core (the settings
                    // enum), not in .Transport next to EnfDeviceOptions -- the
                    // two are in the same object initialiser, which is exactly
                    // why the wrong namespace looked right.
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                };
                device = new Enf.OcsFFT.Transport.EnfDevice(board, board, options);
                device.Error += ForwardError;
                _device = device;
                _simBoard = board;
                _simulated = true;
                double shown = signalOptions.EffectiveOrderedRateHz;
                _endpointKey = "sim://" + (shown >= 1e9
                        ? (shown / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + "GS/s"
                        : (shown / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + "MS/s")
                    + "/" + signalOptions.ChannelCount + "ch/" + bits + "bit"
                    + (signalOptions.WireDecimation > 1
                        ? "/K" + signalOptions.WireDecimation.ToString("0", CultureInfo.InvariantCulture)
                        : "");
                Enf.OcsFFT.Core.Log.Info("SIM session: " + _endpointKey
                    + " — the ENF board and its Ethernet link are simulated in-process;"
                    + " every decode, store and accounting path below is the real one");
            }
            device.Open();
            lock (Gate) PublishLocked(device);
            return device;
        }

        /// <summary>R286: leave the simulated session. Safe when no simulated
        /// session is open.</summary>
        public static void CloseSimulated()
        {
            lock (Gate)
            {
                if (!_simulated) return;
                RetireLocked();
                Enf.OcsFFT.Core.Log.Info("SIM session closed — the next Open binds to the real board again");
            }
        }

        /// <summary>Close the session (App.OnExit, after the scope
        /// teardown drain). The device's own closing law blind-STOPs
        /// the board — a leftover session never outlives the app.</summary>
        public static void Shutdown()
        {
            _shuttingDown = true;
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
            _simBoard = null;
            _simulated = false;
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
                + ((int)link.DataTransport).ToString(CultureInfo.InvariantCulture) + "|"
                + link.VrefVolts.ToString("R", CultureInfo.InvariantCulture) + "|"
                + (link.DestIp ?? "") + "|"
                + link.DestPort.ToString(CultureInfo.InvariantCulture) + "|"
                + (link.SourceIp ?? "");
        }
    }
}
