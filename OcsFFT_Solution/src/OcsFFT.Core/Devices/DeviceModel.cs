// =====================================================================
// ENF OcsFFT — Core / Devices / DeviceModel.cs
// ---------------------------------------------------------------------------
// Epoch 2.1 (R112): the DEVICE ABSTRACTION BORDER. Everything above this
// line (instruments, analysis, UI) is device-blind; everything below it is
// a backend: simulated signals (SimulationBackend), file replay
// (FileBackend — the free-SKU on-ramp, A5), and later the STM32H7 wire
// (2.6, over FrameCodec + ITransport).
//
// The sensor/units model (roadmap 2.7, R108 scan D1) is designed IN from
// the first draft: every analog channel carries a SensorProfile and the
// DEVICE applies it — consumers only ever see engineering values (V, A,
// ...). "V" is the default profile, not the identity of the model.
//
// Events fire on WORKER THREADS — never the UI thread. Backends must keep
// raising DataAvailable in monotonically increasing FirstSampleIndex order.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>Lifecycle of an IAcquisitionDevice.</summary>
    public enum DeviceState
    {
        /// <summary>Not opened (or closed/disposed).</summary>
        Disconnected,
        /// <summary>Open, idle — ready to Configure.</summary>
        Idle,
        /// <summary>Configured, ready to Start.</summary>
        Armed,
        /// <summary>Acquiring — DataAvailable frames are flowing.</summary>
        Streaming,
        /// <summary>A backend failure occurred (see the Error event).</summary>
        Faulted
    }

    /// <summary>
    /// The sensor model of an analog channel (the 2.7 seed): a linear
    /// engineering conversion. <c>engineering = Slope * raw + Offset</c>.
    /// Slope is the full transducer constant (shunt A/V, probe scale
    /// included, thermocouple mV/&#176;C after linearization, ...). The
    /// full catalog (thermocouple curves, RTD tables, TEDS) grows on this
    /// bone in 2.7 — the FILE and the interface never change shape.
    /// </summary>
    public sealed class SensorProfile
    {
        /// <summary>Descriptive type ("voltage", "current-shunt", ...).</summary>
        public string SensorType = "voltage";
        /// <summary>Engineering unit label ("V", "A", ...).</summary>
        public string Unit = "V";
        /// <summary>Engineering units per raw volt (never 0).</summary>
        public double Slope = 1.0;
        /// <summary>Zero-calibration offset in engineering units.</summary>
        public double Offset;

        public static SensorProfile Volts()
        {
            return new SensorProfile();
        }

        /// <summary>A current shunt (amplifier) profile: raw volts to amperes.</summary>
        public static SensorProfile CurrentShunt(double ampsPerVolt, double offsetAmps)
        {
            return new SensorProfile { SensorType = "current-shunt", Unit = "A", Slope = ampsPerVolt, Offset = offsetAmps };
        }

        public double ToEngineering(double raw)
        {
            return Slope * raw + Offset;
        }

        /// <summary>First problem, or null when the profile is sound.</summary>
        public string Validate()
        {
            if (double.IsNaN(Slope) || double.IsInfinity(Slope) || Slope == 0)
            {
                return "Sensor profile slope must be a non-zero finite number (got "
                    + Slope.ToString("R", CultureInfo.InvariantCulture) + ").";
            }
            if (double.IsNaN(Offset) || double.IsInfinity(Offset))
            {
                return "Sensor profile offset must be finite.";
            }
            if (string.IsNullOrWhiteSpace(Unit))
            {
                return "Sensor profile needs a unit label.";
            }
            return null;
        }
    }

    /// <summary>One acquisition channel a device offers (analog or a digital lane group).</summary>
    public sealed class DeviceChannel
    {
        /// <summary>Stable channel id ("CH1", "SPI").</summary>
        public string Id;
        public string Name;
        /// <summary>True = a digital lane group (Digital words), not an analog channel.</summary>
        public bool Digital;
        /// <summary>Lane count of a digital group (0 for analog).</summary>
        public int LaneCount;
        /// <summary>Rate bounds (both inclusive; equal for fixed-rate sources).</summary>
        public double MinRateHz = 1.0;
        public double MaxRateHz = 1.0;
        /// <summary>The analog sensor model (null for digital groups).</summary>
        public SensorProfile Profile;
    }

    /// <summary>One hardware PWM output as the board DESCRIBES it (R148
    /// descriptor v2, GET_INFO tag 0x42 — four bytes per output:
    /// [timer instance][compare channel 1..4][pin code][flags]). The
    /// Digital Output rack is BUILT from this list — the host never
    /// assumes a board's pins. An absent tag (an older flash) leaves the
    /// list empty and the rack locked, exactly like a board with no
    /// PWM capability bit.</summary>
    public sealed class PwmOutputInfo
    {
        public int Timer;        // e.g. 1, 5, 12, 16, 17
        public int Channel;      // 1..4 (the compare channel)
        public int PinCode;      // (port A=0..H=7) << 4 | pin
        public int Flags;        // the raw ENF_PWM_F_* byte

        public string PinName
        {
            get
            {
                int port = (PinCode >> 4) & 0x0F;
                int pin = PinCode & 0x0F;
                return "P" + (char)('A' + port)
                    + pin.ToString(CultureInfo.InvariantCulture);
            }
        }
        /// <summary>The timer has complementary outputs + a BDTR stage.</summary>
        public bool Complementary { get { return (Flags & 0x01) != 0; } }
        /// <summary>This pin is the channel's N output (TIMx_CHyN).</summary>
        public bool IsNegative { get { return (Flags & 0x02) != 0; } }
        /// <summary>The timer's counter/ARR is 32-bit (TIM2/TIM5 class).</summary>
        public bool Wide32 { get { return (Flags & 0x04) != 0; } }
        /// <summary>Advanced-control timer (TIM1/TIM16/TIM17 class).</summary>
        public bool Advanced { get { return (Flags & 0x08) != 0; } }
        /// <summary>The pin can carry a DMA pattern later (the PATCH
        /// candidacy law — a capability, not a promise this build
        /// uses it).</summary>
        public bool PatternCapable { get { return (Flags & 0x10) != 0; } }
        /// <summary>"TIM1_CH2N · PB14" — the rack row's identity.</summary>
        public override string ToString()
        {
            return "TIM" + Timer.ToString(CultureInfo.InvariantCulture)
                + "_CH" + Channel.ToString(CultureInfo.InvariantCulture)
                + (IsNegative ? "N" : "") + " · " + PinName;
        }
    }

    /// <summary>What a device can do — the capability query (2.2 wires Editions on top).</summary>
    public sealed class DeviceCapabilities
    {
        public string DeviceId = "";
        public string Model = "";
        public string Firmware = "";
        /// <summary>R148: the board's RAW hardware capability bitmask
        /// (GET_INFO tag 0x04 — the firmware's ENF_HW_CAP_*). 0 = the
        /// device answers no capabilities (replay/simulation backends,
        /// or a flash too old to say). Panels READ bits, never assume.</summary>
        public uint HwCaps;
        /// <summary>R148: the timer kernel clock the PWM solver plans
        /// against. The wire carries no clock tag (yet); the board's
        /// clock tree is a board fact the device layer knows (the ENF
        /// board: 240 MHz = SYSCLK, the R147 APB×2 plane).</summary>
        public double TimerClockHz = 240000000.0;
        /// <summary>R148: the PWM outputs the board described (tag
        /// 0x42); empty = no PWM rack (locked honestly).</summary>
        public List<PwmOutputInfo> PwmOutputs = new List<PwmOutputInfo>();
        /// <summary>R180: hardware DAC output channel count reported by the
        /// board in GET_INFO (tag 0x43, or inferred from HwCaps bit 2 on
        /// older firmware; 2 in offline/software studio mode).</summary>
        public int DacChannelCount = 2;
        /// <summary>R180: NUL-separated DAC output pin labels reported by the
        /// board in GET_INFO (tag 0x44, e.g. PA4, PA5).</summary>
        public List<string> DacPinNames = new List<string>();
        /// <summary>R183: hardware Logic Analyzer digital input lane count
        /// reported by the board in GET_INFO (tag 0x45: 7 on STM32H743 single-port
        /// Port H; 16+ on future FPGA boards).</summary>
        public int LaChannelCount = 7;
        /// <summary>R183: NUL-separated Logic Analyzer input pin labels reported
        /// by the board in GET_INFO (tag 0x46, e.g. PH8, PH9, PH11..PH15).</summary>
        public List<string> LaPinNames = new List<string>();
        /// <summary>R183: bitmask of hardware digital capture groups supported by
        /// the connected board (tag 0x47: 0x01 = Port H only on STM32H743).</summary>
        public int LaSupportedGroups = 0x01;
        /// <summary>True when firmware GET_INFO TLV 0x63 advertises hardware
        /// per-lane GPIO PUPDR pull-up/pull-down support.</summary>
        public bool SupportsLaPullConfig;
        /// <summary>R184: factory-trimmed silicon VREFINT (0x1FF1E860 / ADC3_INP19)
        /// measured VDDA rail in Volts advertised by GET_INFO tag 0x48 (0 = not reported).</summary>
        public double MeasuredVrefVolts;
        public bool HasMeasuredVref { get { return MeasuredVrefVolts >= 1.6 && MeasuredVrefVolts <= 3.8; } }
        /// <summary>Reported transport link budget in bytes/sec advertised by GET_INFO tag 0x49
        /// (10,000,000 B/s for 100 Mbps Ethernet today; scales automatically to 480 Mbps USB
        /// or external ADC/DAC boards without host hardcodes).</summary>
        public long LinkBudgetBytesPerSecond = 10000000L;
        /// <summary>R285: the two lwIP knobs that set the TCP ceiling, from GET_INFO
        /// tag 0x6A ([u32 TCP_SND_BUF][u32 TCP_WND]). 0 = the board did not say.
        ///
        /// This is the number that decides whether a 3-channel RAW-8 stream at a
        /// given dial can be carried at all: throughput is roughly window/RTT, so
        /// 8192 B fits about 49 Mbps and 3.00 MS/s x 3 channels RAW-8 needs about
        /// 74 Mbps of payload. Until R285 the firmware published these but no
        /// host parser existed, so a bench could not read back its own ceiling.
        /// </summary>
        public long TcpSendBufferBytes;
        /// <summary>R285: see <see cref="TcpSendBufferBytes"/>. 0 = unknown (UDP-only or older firmware).</summary>
        public long TcpWindowBytes;
        /// <summary>True when GET_INFO actually carried tag 0x6A and both values are
        /// plausible. False means "the board did not say", never "zero window".</summary>
        public bool HasTcpWindow;
        /// <summary>R285: the largest TCP payload rate these two numbers can sustain,
        /// in bytes/second, for the given round-trip time. The classic window/RTT
        /// bound; it is a CEILING, not a promise (a lossy or busy link does worse).
        /// Returns 0 when the board said nothing.</summary>
        public double TcpCeilingBytesPerSecond(double roundTripMs)
        {
            if (!HasTcpWindow || TcpWindowBytes <= 0 || roundTripMs <= 0.0) return 0.0;
            long limiter = TcpWindowBytes < TcpSendBufferBytes && TcpWindowBytes > 0
                ? TcpWindowBytes : TcpSendBufferBytes;
            if (limiter <= 0) return 0.0;
            return limiter / (roundTripMs / 1000.0);
        }
        /// <summary>True = a stored-data replay device (FileBackend). Replay
        /// is the free-SKU on-ramp (A5) — the licensing acquisition policy
        /// never gates it. Live sources (simulation now, hardware in 2.6)
        /// leave this false.</summary>
        public bool IsReplayOnly;
        public double MaxSampleRateHz;
        public long MemorySamples;
        /// <summary>False = trigger requests are refused honestly (both 2.1 backends).</summary>
        public bool SupportsTrigger;
        public List<DeviceChannel> Channels = new List<DeviceChannel>();

        public DeviceChannel FindChannel(string id)
        {
            foreach (DeviceChannel channel in Channels)
            {
                if (channel.Id == id) return channel;
            }
            return null;
        }
    }

    /// <summary>Requests one channel of an acquisition.</summary>
    public sealed class ChannelRequest
    {
        public string ChannelId;
    }

    /// <summary>Trigger request. Mode "none" (or null object) = free run; the
    /// 2.1 backends do not support triggering and refuse anything else
    /// honestly (protocol triggering arrives with 2.5).</summary>
    public sealed class TriggerRequest
    {
        public string Mode = "none";
        public string ChannelId;
        public double Level;
        /// <summary>+1 rising, -1 falling.</summary>
        public int Slope = 1;
    }

    /// <summary>One configured acquisition. ONE rate per acquisition (the
    /// 2.1 rule): a mixed-rate capture replays its rate groups as separate
    /// acquisitions — per-channel rates arrive with the 2.6 wire protocol,
    /// and until then a request never lies about a channel's real rate.</summary>
    public sealed class AcquisitionRequest
    {
        public List<ChannelRequest> Channels = new List<ChannelRequest>();
        public double SampleRateHz;
        /// <summary>R264 (ENF's ask: «این ADC که چند بیت باشه رو کامل
        /// پیاده‌سازی بکن … از محاسبات نرم‌افزاری تا محاسبات سخت‌افزاری»):
        /// the ADC resolution in BITS. 0 = the device's own default (the
        /// ENF board's 16). The ENF board accepts the H7's native set
        /// 8/10/12/14/16 — the SET_ACQ_CONFIG payload's TagResolution (the
        /// wire field existed from day one; the engine now honors it on the
        /// real register). The backends validate; the frequency math itself
        /// is resolution-independent (stated, never faked).</summary>
        public int ResolutionBits;
        /// <summary>R278 (his sample-time order): the ADC sampling time in
        /// TENTHS of an ADC-clock cycle, one of the H7 ladder's eight rungs
        /// (AdcSampleTimeTable.CyclesX10). 0 = the device default (the ENF
        /// board's 8.5 cycles = 85 — the value the engine hardcoded since
        /// P1, so an old flash and a fresh one agree bit-for-bit at the
        /// default). Rides the SET payload's TagSampleTime (0x23); an old
        /// flash SKIPS the unknown tag (the config law) and simply keeps
        /// sampling at 8.5 — the device flags that honestly.</summary>
        public int SampleTimeCyclesX10;
        /// <summary>null = free run.</summary>
        public TriggerRequest Trigger;

        /// <summary>First problem against these capabilities, or null.</summary>
        public string Validate(DeviceCapabilities caps)
        {
            if (caps == null) return "Capabilities are required to validate a request.";
            if (Channels == null || Channels.Count == 0)
            {
                return "An acquisition needs at least one channel.";
            }
            var seen = new HashSet<string>();
            foreach (ChannelRequest request in Channels)
            {
                if (request == null || string.IsNullOrWhiteSpace(request.ChannelId))
                {
                    return "Every channel request needs a channel id.";
                }
                if (!seen.Add(request.ChannelId))
                {
                    return "Channel '" + request.ChannelId + "' is requested twice.";
                }
                DeviceChannel channel = caps.FindChannel(request.ChannelId);
                if (channel == null)
                {
                    return "Unknown channel '" + request.ChannelId + "'.";
                }
                // R19/V2 S2-04: the negated form rejects NaN with the same
                // message — NaN < min and NaN > max are both false, so the
                // old comparisons let a NaN rate pass VALIDATION straight
                // to (uint)Math.Round(NaN).
                if (!(SampleRateHz >= channel.MinRateHz && SampleRateHz <= channel.MaxRateHz))
                {
                    return "Channel '" + request.ChannelId + "' runs "
                        + channel.MinRateHz.ToString("0.###", CultureInfo.InvariantCulture) + ".."
                        + channel.MaxRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                        + " Hz — requested " + SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz.";
                }
            }
            if (Trigger != null && Trigger.Mode != null && Trigger.Mode != "none")
            {
                if (!caps.SupportsTrigger)
                {
                    return "This device does not support triggering (mode '" + Trigger.Mode + "').";
                }
                if (string.IsNullOrWhiteSpace(Trigger.ChannelId) || caps.FindChannel(Trigger.ChannelId) == null)
                {
                    return "Trigger channel '" + (Trigger.ChannelId ?? "") + "' is unknown.";
                }
            }
            return null;
        }
    }

    /// <summary>One channel's data inside a frame. Analog values are ALREADY
    /// in engineering units (the device applied the SensorProfile).</summary>
    public sealed class DeviceChannelData
    {
        public string ChannelId;
        public string Unit;
        /// <summary>Lane count of a digital group (0 = analog).</summary>
        public int LaneCount;
        /// <summary>Engineering-unit samples (analog channels).</summary>
        public double[] Analog;
        /// <summary>Packed lane words, bit 0 = lane 0 (digital groups).</summary>
        public uint[] Digital;
    }

    /// <summary>One chunk of acquisition data (lockstep across channels).</summary>
    public sealed class DeviceFrame
    {
        /// <summary>Global sample index of the first sample in this frame.</summary>
        public long FirstSampleIndex;
        /// <summary>Index is a continuity estimate, not an exact recovered
        /// position (for example, a dseq-only hole or ambiguous ordering).
        /// False does not prove physical continuity or an accurate timestamp.</summary>
        public bool SampleIndexEstimated;
        public double SampleRateHz;
        public List<DeviceChannelData> Channels = new List<DeviceChannelData>();
    }

    public sealed class DeviceDataEventArgs : EventArgs
    {
        public readonly DeviceFrame Frame;
        public DeviceDataEventArgs(DeviceFrame frame) { Frame = frame; }
    }

    public sealed class DeviceErrorEventArgs : EventArgs
    {
        public readonly string Message;
        public readonly Exception Exception;
        public DeviceErrorEventArgs(string message, Exception exception)
        {
            Message = message;
            Exception = exception;
        }
    }
}
