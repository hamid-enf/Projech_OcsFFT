// =====================================================================
// ENF OcsFFT — Core / Settings.cs
// ---------------------------------------------------------------------------
// The full application configuration tree and its (repairing) JSON
// de/serialisation. Ported from serial_console/models/settings.py.
//
// Every FromDict path repairs malformed values instead of rejecting them:
// a hand-edited or half-written config must never stop the app from starting.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    public sealed class SerialSettings
    {
        public string Port = "";
        public int BaudRate = 115200;
        public DataBitsMode DataBits = DataBitsMode.Eight;
        public ParityMode Parity = ParityMode.None;
        public StopBitsMode StopBits = StopBitsMode.One;
        public FlowControlMode FlowControl = FlowControlMode.None;
        public int ReadTimeoutMs = 50;
        public int WriteTimeoutMs = 2000;
        public bool Dtr = true;
        public bool Rts = true;

        /// <summary>Classic "8-N-1"-style summary for the status bar.</summary>
        public string Summary()
        {
            string parity = Parity.ConfigValue();
            if (parity.Length == 0) parity = "N";
            return DataBits.Numeric() + "-" + char.ToUpperInvariant(parity[0]) + "-" +
                   (StopBits == StopBitsMode.OnePointFive ? "1.5" : StopBits.ConfigValue());
        }

        public SerialSettings Clone()
        {
            return (SerialSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "port", Port ?? "" },
                { "baud_rate", BaudRate },
                { "data_bits", DataBits.ConfigValue() },
                { "parity", Parity.ConfigValue() },
                { "stop_bits", StopBits.ConfigValue() },
                { "flow_control", FlowControl.ConfigValue() },
                { "read_timeout_ms", ReadTimeoutMs },
                { "write_timeout_ms", WriteTimeoutMs },
                { "dtr", Dtr },
                { "rts", Rts }
            };
        }

        public static SerialSettings FromDict(object raw)
        {
            var s = new SerialSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return s;

            s.Port = Dicts.AsString(dict, "port", "");
            s.BaudRate = BaudRates.Clamp(Dicts.AsInt(dict, "baud_rate", 115200));
            s.DataBits = DataBitsModeExtensions.Coerce(Dicts.Get(dict, "data_bits"), DataBitsMode.Eight);
            s.Parity = ParityModeExtensions.Coerce(Dicts.Get(dict, "parity"), ParityMode.None);
            s.StopBits = StopBitsModeExtensions.Coerce(Dicts.Get(dict, "stop_bits"), StopBitsMode.One);
            s.FlowControl = FlowControlModeExtensions.Coerce(Dicts.Get(dict, "flow_control"), FlowControlMode.None);
            s.ReadTimeoutMs = SettingsClamp.Clamp(Dicts.AsInt(dict, "read_timeout_ms", 50), 10, 60000);
            s.WriteTimeoutMs = SettingsClamp.Clamp(Dicts.AsInt(dict, "write_timeout_ms", 2000), 10, 60000);
            s.Dtr = Dicts.AsBool(dict, "dtr", true);
            s.Rts = Dicts.AsBool(dict, "rts", true);
            return s;
        }
    }

    public sealed class TerminalSettings
    {
        public bool ShowTimestamp = true;
        public bool AutoScroll = true;
        public long MaxBufferBytes = 5L * 1024 * 1024;
        public DisplayMode DisplayMode = DisplayMode.Ascii;
        public LineEnding LineEnding = LineEnding.Lf;
        public bool EchoTx = true;
        public int HexBytesPerLine = 16;
        public string Encoding = "utf-8";

        public TerminalSettings Clone()
        {
            return (TerminalSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "show_timestamp", ShowTimestamp },
                { "auto_scroll", AutoScroll },
                { "max_buffer_bytes", MaxBufferBytes },
                { "display_mode", DisplayMode.ConfigValue() },
                { "line_ending", LineEnding.ConfigValue() },
                { "echo_tx", EchoTx },
                { "hex_bytes_per_line", HexBytesPerLine },
                { "encoding", Encoding ?? "utf-8" }
            };
        }

        public static TerminalSettings FromDict(object raw)
        {
            var t = new TerminalSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return t;

            t.ShowTimestamp = Dicts.AsBool(dict, "show_timestamp", true);
            t.AutoScroll = Dicts.AsBool(dict, "auto_scroll", true);
            long buffer = Dicts.AsLong(dict, "max_buffer_bytes", 5L * 1024 * 1024);
            if (buffer < 64 * 1024) buffer = 64 * 1024;
            if (buffer > 512L * 1024 * 1024) buffer = 512L * 1024 * 1024;
            t.MaxBufferBytes = buffer;
            t.DisplayMode = DisplayModeExtensions.Coerce(Dicts.Get(dict, "display_mode"), DisplayMode.Ascii);
            t.LineEnding = LineEndingExtensions.Coerce(Dicts.Get(dict, "line_ending"), LineEnding.Lf);
            t.EchoTx = Dicts.AsBool(dict, "echo_tx", true);
            t.HexBytesPerLine = SettingsClamp.Clamp(Dicts.AsInt(dict, "hex_bytes_per_line", 16), 1, 64);
            t.Encoding = Dicts.AsString(dict, "encoding", "utf-8");
            return t;
        }
    }

    public sealed class AppearanceSettings
    {
        public ThemeMode Theme = ThemeMode.Dark;
        public string FontFamily = "";      // empty = default UI font
        public string TerminalFontFamily = "Consolas";
        public double FontSize = 12;
        public double TerminalFontSize = 12;
        public int LineSpacingPercent = 118;
        public int CommandButtonColumns = 2;
        public double WindowLeft = double.NaN;
        public double WindowTop = double.NaN;
        public double WindowWidth = 1180;
        public double WindowHeight = 760;
        public bool WindowMaximized;
        /// <summary>R84 (stage 7.6): touch mode — larger hit targets app-wide.</summary>
        public bool TouchMode;

        public AppearanceSettings Clone()
        {
            return (AppearanceSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "theme", Theme.ConfigValue() },
                { "font_family", FontFamily ?? "" },
                { "terminal_font_family", TerminalFontFamily ?? "" },
                { "font_size", FontSize },
                { "terminal_font_size", TerminalFontSize },
                { "line_spacing_percent", LineSpacingPercent },
                { "command_button_columns", CommandButtonColumns },
                { "window_left", WindowLeft },
                { "window_top", WindowTop },
                { "window_width", WindowWidth },
                { "window_height", WindowHeight },
                { "window_maximized", WindowMaximized },
                { "touch_mode", TouchMode },
            };
        }

        public static AppearanceSettings FromDict(object raw)
        {
            var a = new AppearanceSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return a;

            a.Theme = ThemeModeExtensions.Coerce(Dicts.Get(dict, "theme"), ThemeMode.Dark);
            a.FontFamily = Dicts.AsString(dict, "font_family", "");
            a.TerminalFontFamily = Dicts.AsString(dict, "terminal_font_family", "Consolas");
            a.FontSize = SettingsClamp.Clamp(Dicts.AsDouble(dict, "font_size", 12), 8, 40);
            a.TerminalFontSize = SettingsClamp.Clamp(Dicts.AsDouble(dict, "terminal_font_size", 12), 8, 40);
            a.LineSpacingPercent = SettingsClamp.Clamp(Dicts.AsInt(dict, "line_spacing_percent", 118), 80, 300);
            a.CommandButtonColumns = SettingsClamp.Clamp(Dicts.AsInt(dict, "command_button_columns", 2), 1, 8);
            a.WindowLeft = Dicts.AsDouble(dict, "window_left", double.NaN);
            a.WindowTop = Dicts.AsDouble(dict, "window_top", double.NaN);
            a.WindowWidth = SettingsClamp.Clamp(Dicts.AsDouble(dict, "window_width", 1180), 400, 16384);
            a.WindowHeight = SettingsClamp.Clamp(Dicts.AsDouble(dict, "window_height", 760), 300, 16384);
            a.WindowMaximized = Dicts.AsBool(dict, "window_maximized", false);
            a.TouchMode = Dicts.AsBool(dict, "touch_mode", false);
            return a;
        }
    }

    public sealed class CommandSettings
    {
        public int HistoryLimit = 200;
        public bool ConfirmDelete = true;
        public bool FlashOnSend = true;

        public CommandSettings Clone()
        {
            return (CommandSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "history_limit", HistoryLimit },
                { "confirm_delete", ConfirmDelete },
                { "flash_on_send", FlashOnSend }
            };
        }

        public static CommandSettings FromDict(object raw)
        {
            var c = new CommandSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return c;

            c.HistoryLimit = SettingsClamp.Clamp(Dicts.AsInt(dict, "history_limit", 200), 0, 10000);
            c.ConfirmDelete = Dicts.AsBool(dict, "confirm_delete", true);
            c.FlashOnSend = Dicts.AsBool(dict, "flash_on_send", true);
            return c;
        }
    }

    public sealed class LicenseSettings
    {
        /// <summary>
        /// Development switch: unlock every feature locally without a license.
        /// true while the product is under development so testing is never
        /// blocked by the licensing layer; MUST default to false for releases.
        /// See docs/ARCHITECTURE.md § Licensing.
        /// </summary>
        public bool DevUnlockAll = true;

        public LicenseSettings Clone()
        {
            return (LicenseSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "dev_unlock_all", DevUnlockAll }
            };
        }

        public static LicenseSettings FromDict(object raw)
        {
            var l = new LicenseSettings { DevUnlockAll = false }; // persisted value wins below
            var dict = raw as IDictionary<string, object>;
            if (dict == null)
            {
                // First run / missing section: keep the development default so
                // dev builds stay unlocked. Release builds override this via
                // a build flag (see LicenseManager).
                l.DevUnlockAll = true;
                return l;
            }
            l.DevUnlockAll = Dicts.AsBool(dict, "dev_unlock_all", false);
            return l;
        }
    }

    public sealed class PerformanceSettings
    {
        /// <summary>
        /// Which performance profile to use. Auto resolves from the detected
        /// hardware at startup (never above High; Maximum is manual-only).
        /// </summary>
        public PerformanceTier Tier = PerformanceTier.Auto;

        /// <summary>R251g: render the charts with the SOFTWARE renderer
        /// (SciChart's HighQuality) instead of the GPU/VisualXccelerator
        /// engine — the one-run A/B for a marginal GPU (the board
        /// machine's iGPU has 128 MB of VRAM; SciChart itself warns it is
        /// constrained). The census's fmax instrument decides: if the FPS
        /// dips vanish with the software renderer, the frame time lives in
        /// the GPU/driver, not in the data path. Takes effect at STARTUP
        /// (the engine initializes before the first chart surface).</summary>
        public bool SoftwareRender = false;

        /// <summary>R251k: which DirectX backend the GPU renderer uses —
        /// "auto" (the engine's own detection; the board machine lands on
        /// D3D11), "d3d9" or "d3d11". The R251-j census PROVED the stall
        /// is the chart draw itself (dmax 443-506 ms on a 9.4k-point
        /// series — absurd for SciChart; the frame gap IS the draw), on an
        /// Intel HD 530 with 128 MB VRAM whose D3D11 driver path is the
        /// prime suspect. The engine restarts at startup with the chosen
        /// mode (the official API, verified against the repo's own
        /// SciChart DLLs). "auto" leaves the engine untouched.</summary>
        public string RenderDirectX = "auto";

        /// <summary>R251k: the engine's force-wait-for-GPU switch — the
        /// documented lever for drivers that report GPU idle wrongly (a
        /// classic Intel iGPU stutter class). Slower per frame in
        /// exchange for determinism; the dmax census decides whether it
        /// is needed on this machine.</summary>
        public bool RenderForceGpuWait = false;

        /// <summary>R251l: the chart's frame cap (SciChart's official
        /// MaxFrameRate on the surface; 0 = unlimited). The R251-k A/B
        /// proved the ~500 ms draw stalls are backend-independent (D3D9
        /// AND D3D11 both spike) while the NORMAL draw of a 9.4k-point
        /// series is nearly free (6-13 ms on D3D11) — so the damage is
        /// the occasional stall, not the load. Capping the redraw rate
        /// (e.g. 30 FPS — a normal DSO refresh) halves the stall
        /// opportunities and the GPU load per second. Per-machine
        /// setting; 0 (unlimited) stays the default.</summary>
        public double RenderMaxFps = 0;

        /// <summary>R251n (the sharpness tax): the engine-level FULLSCREEN
        /// anti-aliasing (MSAA) — the GPU multi-samples every pixel of the
        /// whole render target. On a discrete GPU this is nearly free; on
        /// the board machine's HD 530 (128 MB VRAM) it multiplies the
        /// fragment/bandwidth load of EVERY frame the chart draws. The
        /// R251-m census proved the steady-state cost is real: chart
        /// visible = fps 19-37 with dmax only 8-12 ms (the frame budget
        /// is spent in the GPU/composition, not in our code); chart
        /// hidden = fps 49-63 on the SAME run. false = the engine
        /// restarts at startup with fullscreen AA OFF (the DSO look —
        /// crisp thin traces, exactly what a real scope paints). Default
        /// true = SciChart's own default, untouched.</summary>
        public bool RenderFullscreenAa = true;

        /// <summary>R251n: the per-SERIES anti-aliasing (line smoothing on
        /// the renderable series). Same trade as the fullscreen switch at
        /// the series level; both can be A/B'd independently so the census
        /// can name which tax the iGPU actually pays. Default true.</summary>
        public bool RenderSeriesAa = true;

        public PerformanceSettings Clone()
        {
            return (PerformanceSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "tier", Tier.ConfigValue() },
                { "software_render", SoftwareRender },
                { "render_directx", RenderDirectX ?? "auto" },
                { "render_force_gpu_wait", RenderForceGpuWait },
                { "render_max_fps", RenderMaxFps },
                { "render_fullscreen_aa", RenderFullscreenAa },
                { "render_series_aa", RenderSeriesAa }
            };
        }

        public static PerformanceSettings FromDict(object raw)
        {
            var p = new PerformanceSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return p;
            p.Tier = PerformanceTierExtensions.Coerce(Dicts.Get(dict, "tier"), PerformanceTier.Auto);
            p.SoftwareRender = Dicts.AsBool(dict, "software_render", false);
            string dx = (Dicts.AsString(dict, "render_directx", "auto") ?? "auto").Trim().ToLowerInvariant();
            if (dx != "d3d9" && dx != "d3d11") dx = "auto";   // repairs, never rejects
            p.RenderDirectX = dx;
            p.RenderForceGpuWait = Dicts.AsBool(dict, "render_force_gpu_wait", false);
            double cap = Dicts.AsDouble(dict, "render_max_fps", 0.0);
            // snap to the honest ladder (0 / 20 / 30 / 60), repairs never reject
            if (cap <= 0 || cap >= 90) p.RenderMaxFps = 0;
            else if (cap < 25) p.RenderMaxFps = 20;
            else if (cap < 45) p.RenderMaxFps = 30;
            else p.RenderMaxFps = 60;
            p.RenderFullscreenAa = Dicts.AsBool(dict, "render_fullscreen_aa", true);
            p.RenderSeriesAa = Dicts.AsBool(dict, "render_series_aa", true);
            return p;
        }
    }

    /// <summary>R248 (phase 3): the ENF acquisition board's link
    /// parameters — the two planes of HW_PROTOCOLS: `Port`/`BaudRate` =
    /// the serial COMMAND plane (PC -> device), `UdpListenPort` = the UDP
    /// STREAM plane (device -> PC, everything back). Config-first: the
    /// JSON file is the editor (a picker dialog can grow later), and
    /// every value repairs instead of rejecting — the same law as every
    /// other section. Defaults = the proven bench wiring.</summary>
    public sealed class EnfBoardSettings
    {
        public string Port = "COM5";
        public int BaudRate = 1000000;
        public int UdpListenPort = 50000;
        /// <summary>The board's VREF+/VDDA rail (the volts law's scale).</summary>
        public double VrefVolts = 3.3;
        /// <summary>Where the board must AIM its UDP stream (SET_NET): this
        /// PC. Default = the firmware's compiled default, the bench wiring
        /// (the PC's Ethernet adapter holds a static 192.168.137.1, the
        /// device is 192.168.137.2).</summary>
        public string DestIp = "192.168.137.1";
        /// <summary>The UDP port the board sends TO.</summary>
        public int DestPort = 50000;
        /// <summary>R86 (S17d-01): the board's own ADDRESS — the stream
        /// pin (who is allowed to send TO US). The documented bench
        /// wiring: the device is 192.168.137.2.</summary>
        public string SourceIp = "192.168.137.2";
        /// <summary>R184: optional path to a persisted .enfcal hardware calibration certificate.</summary>
        public string CalibrationFilePath = "";
        /// <summary>R184: when true and no .enfcal overrides it, automatically adopt STM32H743 silicon VREFINT VDDA readout.</summary>
        public bool UseSiliconVrefInt = true;
        /// <summary>R185: expert override for independent per-ADC timers (TIM6/TIM8/TIM3); false = synchronous Shared TIM6_TRGO across ADC1..ADC3.</summary>
        public bool IndependentAdcTimers = false;

        public EnfBoardSettings Clone()
        {
            return (EnfBoardSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "port", Port ?? "" },
                { "baud_rate", BaudRate },
                { "udp_listen_port", UdpListenPort },
                { "vref_volts", VrefVolts },
                { "dest_ip", DestIp ?? "" },
                { "dest_port", DestPort },
                { "source_ip", SourceIp ?? "" },
                { "calibration_file_path", CalibrationFilePath ?? "" },
                { "use_silicon_vrefint", UseSiliconVrefInt },
                { "independent_adc_timers", IndependentAdcTimers }
            };
        }

        public static EnfBoardSettings FromDict(object raw)
        {
            var e = new EnfBoardSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return e;
            string port = Dicts.AsString(dict, "port", e.Port).Trim();
            if (port.Length > 0) e.Port = port;   // an empty port is a typo — keep the default
            e.BaudRate = SettingsClamp.Clamp(
                Dicts.AsInt(dict, "baud_rate", e.BaudRate), 9600, 4000000);
            e.UdpListenPort = SettingsClamp.Clamp(
                Dicts.AsInt(dict, "udp_listen_port", e.UdpListenPort), 1, 65535);
            double vref = Dicts.AsDouble(dict, "vref_volts", e.VrefVolts);
            if (!(vref > 0.5) || vref > 6.0) vref = e.VrefVolts;   // outside the plausible rail band
            e.VrefVolts = vref;
            // the SET_NET destination must be a real IPv4 dotted address —
            // anything else falls back to the bench default
            string destIp = Dicts.AsString(dict, "dest_ip", e.DestIp).Trim();
            System.Net.IPAddress parsed;
            if (destIp.Length > 0
                && System.Net.IPAddress.TryParse(destIp, out parsed)
                && parsed.AddressFamily ==
                    System.Net.Sockets.AddressFamily.InterNetwork)
            {
                e.DestIp = destIp;
            }
            e.DestPort = SettingsClamp.Clamp(
                Dicts.AsInt(dict, "dest_port", e.DestPort), 1, 65535);
            // R86 (S17d-01): the stream pin — the same IPv4 law as the
            // destination (anything else falls back to the bench default)
            string sourceIp = Dicts.AsString(dict, "source_ip", e.SourceIp).Trim();
            System.Net.IPAddress parsedPin;
            if (sourceIp.Length > 0
                && System.Net.IPAddress.TryParse(sourceIp, out parsedPin)
                && parsedPin.AddressFamily ==
                    System.Net.Sockets.AddressFamily.InterNetwork)
            {
                e.SourceIp = sourceIp;
            }
            e.CalibrationFilePath = Dicts.AsString(dict, "calibration_file_path", "").Trim();
            e.UseSiliconVrefInt = Dicts.AsBool(dict, "use_silicon_vrefint", true);
            e.IndependentAdcTimers = Dicts.AsBool(dict, "independent_adc_timers", false);
            return e;
        }
    }

    /// <summary>The whole persisted application state.</summary>
    public sealed class AppConfig
    {
        public const int SchemaVersion = 1;

        public SerialSettings Serial = new SerialSettings();
        public TerminalSettings Terminal = new TerminalSettings();
        public AppearanceSettings Appearance = new AppearanceSettings();
        public CommandSettings Commands = new CommandSettings();
        public PerformanceSettings Performance = new PerformanceSettings();
        public LicenseSettings License = new LicenseSettings();
        public EnfBoardSettings EnfBoard = new EnfBoardSettings();
        public List<Profile> Profiles = new List<Profile>();
        public string ActiveProfileId = "";

        public static AppConfig Defaults()
        {
            var config = new AppConfig();
            Profile starter = Profile.CreateStarter();
            config.Profiles.Add(starter);
            config.ActiveProfileId = starter.Id;
            return config;
        }

        public Dictionary<string, object> ToDict()
        {
            var profiles = new List<object>();
            foreach (Profile p in Profiles) profiles.Add(p.ToDict());
            return new Dictionary<string, object>
            {
                { "schema_version", SchemaVersion },
                { "serial", Serial.ToDict() },
                { "terminal", Terminal.ToDict() },
                { "appearance", Appearance.ToDict() },
                { "commands", Commands.ToDict() },
                { "performance", Performance.ToDict() },
                { "license", License.ToDict() },
                { "enf_board", EnfBoard.ToDict() },
                { "profiles", profiles },
                { "active_profile_id", ActiveProfileId ?? "" }
            };
        }

        public static AppConfig FromDict(object raw)
        {
            var config = new AppConfig();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return Defaults();

            config.Serial = SerialSettings.FromDict(Dicts.Get(dict, "serial"));
            config.Terminal = TerminalSettings.FromDict(Dicts.Get(dict, "terminal"));
            config.Appearance = AppearanceSettings.FromDict(Dicts.Get(dict, "appearance"));
            config.Commands = CommandSettings.FromDict(Dicts.Get(dict, "commands"));
            config.Performance = PerformanceSettings.FromDict(Dicts.Get(dict, "performance"));
            config.License = LicenseSettings.FromDict(Dicts.Get(dict, "license"));
            config.EnfBoard = EnfBoardSettings.FromDict(Dicts.Get(dict, "enf_board"));

            var profiles = new List<Profile>();
            object rawProfiles = Dicts.Get(dict, "profiles");
            var profileList = rawProfiles as System.Collections.IEnumerable;
            if (profileList != null && !(rawProfiles is string))
            {
                foreach (object entry in profileList)
                {
                    try
                    {
                        profiles.Add(Profile.FromDict(entry));
                    }
                    catch (ValidationError)
                    {
                        continue;
                    }
                }
            }
            if (profiles.Count == 0)
            {
                Profile starter = Profile.CreateStarter();
                profiles.Add(starter);
            }
            config.Profiles = profiles;
            config.ActiveProfileId = Dicts.AsString(dict, "active_profile_id", "");
            if (config.ActiveProfileId.Length == 0) config.ActiveProfileId = profiles[0].Id;
            return config;
        }

    }

    public static class SettingsClamp
    {
        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
