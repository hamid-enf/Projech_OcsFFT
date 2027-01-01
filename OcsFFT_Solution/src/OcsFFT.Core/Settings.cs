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
    /// <summary>The selected ENF board data-plane transport. UDP remains the
    /// default and keeps its existing packet-for-packet wire behavior.</summary>
    public enum EnfDataTransport
    {
        Udp = 0,
        Tcp = 1
    }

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

    /// <summary>
    /// Presentation-only preferences for the virtual circuit workbench.
    /// These values are deliberately stored in application config, not in the
    /// circuit document: changing the desk or viewport must never modify a
    /// circuit, board definition, simulation parameter or saved netlist.
    /// </summary>
    public sealed class CircuitLabAppearanceSettings
    {
        public string StudioLightingId="precision";
        public double StudioExposure=1.0;
        public double StudioAccent=.45;
        public bool StudioMotion=true;
        public bool StudioDetails=true;
        public bool ElectricalVisualsEnabled=false;
        public bool ElectricalMotionEnabled=true;
        public bool ElectricalCurrentVisible=true;
        public bool ElectricalVoltageVisible=true;
        public double ElectricalVoltageReference=5;
        public double ElectricalCurrentReference=.02;
        public void RepairStudio()
        {
            if(StudioLightingId!="precision"&&StudioLightingId!="warm"&&StudioLightingId!="night"&&StudioLightingId!="gallery") StudioLightingId="precision";
            StudioExposure=FiniteStudio(StudioExposure,.65,1.45,1);
            StudioAccent=FiniteStudio(StudioAccent,0,1,.45);
            ElectricalVoltageReference=FiniteStudio(ElectricalVoltageReference,1e-9,1e9,5);
            ElectricalCurrentReference=FiniteStudio(ElectricalCurrentReference,1e-12,1e6,.02);
        }
        private static double FiniteStudio(double value,double min,double max,double fallback)
        { return double.IsNaN(value)||double.IsInfinity(value)?fallback:Math.Max(min,Math.Min(max,value)); }
        public string SurfacePresetId = "carbon-esd";
        public string BackgroundPresetId = "midnight-studio";
        public bool UseCustomSurfacePalette;
        public bool UseCustomBackground;
        public string CustomDeskTopHex = "";
        public string CustomDeskEdgeHex = "";
        public string CustomMatHex = "";
        public string CustomMatTrimHex = "";
        public string CustomBackgroundTopHex = "";
        public string CustomBackgroundBottomHex = "";

        public Dictionary<string, object> ToDict()
        {
            RepairStudio();
            return new Dictionary<string, object>
            {
                { "studio_lighting", StudioLightingId },
                { "studio_exposure", StudioExposure },
                { "studio_accent", StudioAccent },
                { "studio_motion", StudioMotion },
                { "studio_details", StudioDetails },
                { "electrical_visuals_enabled", ElectricalVisualsEnabled },
                { "electrical_motion_enabled", ElectricalMotionEnabled },
                { "electrical_current_visible", ElectricalCurrentVisible },
                { "electrical_voltage_visible", ElectricalVoltageVisible },
                { "electrical_voltage_reference", ElectricalVoltageReference },
                { "electrical_current_reference", ElectricalCurrentReference },
                { "surface_preset_id", SurfacePresetId ?? "carbon-esd" },
                { "background_preset_id", BackgroundPresetId ?? "midnight-studio" },
                { "use_custom_surface_palette", UseCustomSurfacePalette },
                { "use_custom_background", UseCustomBackground },
                { "custom_desk_top_hex", CustomDeskTopHex ?? "" },
                { "custom_desk_edge_hex", CustomDeskEdgeHex ?? "" },
                { "custom_mat_hex", CustomMatHex ?? "" },
                { "custom_mat_trim_hex", CustomMatTrimHex ?? "" },
                { "custom_background_top_hex", CustomBackgroundTopHex ?? "" },
                { "custom_background_bottom_hex", CustomBackgroundBottomHex ?? "" }
            };
        }

        public static CircuitLabAppearanceSettings FromDict(object raw)
        {
            var settings = new CircuitLabAppearanceSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return settings;

            settings.StudioLightingId=Dicts.AsString(dict,"studio_lighting","precision");
            settings.StudioExposure=Dicts.AsDouble(dict,"studio_exposure",1);
            settings.StudioAccent=Dicts.AsDouble(dict,"studio_accent",.45);
            settings.StudioMotion=Dicts.AsBool(dict,"studio_motion",true);
            settings.StudioDetails=Dicts.AsBool(dict,"studio_details",true);
            settings.ElectricalVisualsEnabled=Dicts.AsBool(dict,"electrical_visuals_enabled",false);
            settings.ElectricalMotionEnabled=Dicts.AsBool(dict,"electrical_motion_enabled",true);
            settings.ElectricalCurrentVisible=Dicts.AsBool(dict,"electrical_current_visible",true);
            settings.ElectricalVoltageVisible=Dicts.AsBool(dict,"electrical_voltage_visible",true);
            settings.ElectricalVoltageReference=Dicts.AsDouble(dict,"electrical_voltage_reference",5);
            settings.ElectricalCurrentReference=Dicts.AsDouble(dict,"electrical_current_reference",.02);
            settings.RepairStudio();
            settings.SurfacePresetId = Dicts.AsString(dict, "surface_preset_id", "carbon-esd");
            settings.BackgroundPresetId = Dicts.AsString(dict, "background_preset_id", "midnight-studio");
            settings.UseCustomSurfacePalette = Dicts.AsBool(dict, "use_custom_surface_palette", false);
            settings.UseCustomBackground = Dicts.AsBool(dict, "use_custom_background", false);
            settings.CustomDeskTopHex = Dicts.AsString(dict, "custom_desk_top_hex", "");
            settings.CustomDeskEdgeHex = Dicts.AsString(dict, "custom_desk_edge_hex", "");
            settings.CustomMatHex = Dicts.AsString(dict, "custom_mat_hex", "");
            settings.CustomMatTrimHex = Dicts.AsString(dict, "custom_mat_trim_hex", "");
            settings.CustomBackgroundTopHex = Dicts.AsString(dict, "custom_background_top_hex", "");
            settings.CustomBackgroundBottomHex = Dicts.AsString(dict, "custom_background_bottom_hex", "");
            return settings;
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

        /// <summary>Forces WPF software rendering (RenderMode.SoftwareOnly)
        /// instead of hardware composition for all native chart surfaces and
        /// WriteableBitmap trace rasters. Takes effect at startup.</summary>
        public bool SoftwareRender = false;

        /// <summary>Legacy configuration field preserved only so older
        /// config.json files load without error. Unused by the native
        /// WPF/WriteableBitmap chart engine (SciChart DirectX removed).</summary>
        public string RenderDirectX = "auto";

        /// <summary>Legacy configuration field preserved only so older
        /// config.json files load without error. Unused by the native chart engine.</summary>
        public bool RenderForceGpuWait = false;

        /// <summary>Maximum frame rate cap applied by NativeRenderPolicy
        /// (0 = unlimited, or 60 / 30 / 20 FPS). Capping the redraw rate
        /// reduces composition load on low-power GPUs during live runs.</summary>
        public double RenderMaxFps = 0;

        /// <summary>Legacy configuration field preserved only for config.json
        /// compatibility. Unused by the native raster/WPF chart engine.</summary>
        public bool RenderFullscreenAa = true;

        /// <summary>Legacy configuration field preserved only for config.json
        /// compatibility. Unused by the native raster/WPF chart engine.</summary>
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
    /// parameters — `Port`/`BaudRate` select the serial COMMAND plane
    /// (PC -> device); `DataTransport` selects the device-to-host ENF stream.
    /// `UdpListenPort` configures UDP ingress (also prepared during Open for
    /// old-path replies); `DestIp`/`DestPort` configure UDP only. TCP connects
    /// to the board's fixed listener. Config-first: the JSON file is the editor, and
    /// every value repairs instead of rejecting — the same law as every
    /// other section. Defaults = the proven bench wiring.</summary>
    /// <summary>Software log verbosity. Firmware (board-side) logging is
    /// independent of this setting and is not filtered.</summary>
    public sealed class LoggingSettings
    {
        /// <summary>basic | standard | deep. Standard is the default:
        /// run lifecycle, connections and one-shot events; deep adds the
        /// per-second census, DISPLAY_PROV and SCOPE_TRACE diagnostics.</summary>
        public string Level = "standard";

        /// <summary>PowerLab section (2027-01-01): full per-tick
        /// runtime trace (a SIMTRACE line for every simulation
        /// worker tick). Off = auto policy (at most 10/s plus
        /// every slow tick). Persisted in the config.json logging
        /// section and applied live via Log.SetPowerLabTraceFull —
        /// deliberately no environment variable / shell dependency.</summary>
        public bool PowerLabTraceFull;

        public LoggingSettings Clone()
        {
            return (LoggingSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "level", LogVerbosityExtensions.ConfigValue(
                    LogVerbosityExtensions.Coerce(Level, LogVerbosity.Standard)) },
                { "powerlab_trace_full", PowerLabTraceFull }
            };
        }

        public static LoggingSettings FromDict(object raw)
        {
            var l = new LoggingSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return l;

            // Repair-not-reject: unknown values fall back to standard.
            LogVerbosity parsed = LogVerbosityExtensions.Coerce(Dicts.AsString(dict, "level", "standard"), LogVerbosity.Standard);
            l.Level = LogVerbosityExtensions.ConfigValue(parsed);
            l.PowerLabTraceFull = Dicts.AsBool(dict, "powerlab_trace_full", false);
            return l;
        }
    }

    public sealed class EnfBoardSettings
    {
        public string Port = "COM5";
        public int BaudRate = 1000000;
        public int UdpListenPort = 50000;
        /// <summary>Device-to-host ENF stream protocol. UDP is the legacy
        /// default; TCP uses the board's length-prefixed TCP stream endpoint.</summary>
        public EnfDataTransport DataTransport = EnfDataTransport.Udp;
        /// <summary>The board's VREF+/VDDA rail (the volts law's scale).</summary>
        public double VrefVolts = 3.3;
        /// <summary>Where the board must AIM its UDP stream (SET_NET): this
        /// PC. Default = the firmware's compiled default, the bench wiring
        /// (the PC's Ethernet adapter holds a static 192.168.137.1, the
        /// device is 192.168.137.2).</summary>
        public string DestIp = "192.168.137.1";
        /// <summary>The UDP port the board sends TO.</summary>
        public int DestPort = 50000;
        /// <summary>Board IPv4 address. UDP uses it to pin the sender;
        /// TCP connects outbound to this address at the fixed stream port.
        /// The documented bench device is 192.168.137.2.</summary>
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
                { "data_transport", DataTransport == EnfDataTransport.Tcp ? "tcp" : "udp" },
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
            string dataTransport = Dicts.AsString(dict, "data_transport", "udp").Trim().ToLowerInvariant();
            e.DataTransport = dataTransport == "tcp"
                ? EnfDataTransport.Tcp : EnfDataTransport.Udp;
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
            // Board IPv4 address for sender pinning and the TCP connect
            // target; invalid values fall back to the bench default.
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
        public CircuitLabAppearanceSettings CircuitLabAppearance = new CircuitLabAppearanceSettings();
        public CommandSettings Commands = new CommandSettings();
        public PerformanceSettings Performance = new PerformanceSettings();
        public LicenseSettings License = new LicenseSettings();
        public EnfBoardSettings EnfBoard = new EnfBoardSettings();
        public LoggingSettings Logging = new LoggingSettings();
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
                { "circuit_lab_appearance", CircuitLabAppearance.ToDict() },
                { "commands", Commands.ToDict() },
                { "performance", Performance.ToDict() },
                { "license", License.ToDict() },
                { "enf_board", EnfBoard.ToDict() },
                { "logging", Logging.ToDict() },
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
            config.CircuitLabAppearance = CircuitLabAppearanceSettings.FromDict(
                Dicts.Get(dict, "circuit_lab_appearance"));
            config.Commands = CommandSettings.FromDict(Dicts.Get(dict, "commands"));
            config.Performance = PerformanceSettings.FromDict(Dicts.Get(dict, "performance"));
            config.License = LicenseSettings.FromDict(Dicts.Get(dict, "license"));
            config.EnfBoard = EnfBoardSettings.FromDict(Dicts.Get(dict, "enf_board"));
            config.Logging = LoggingSettings.FromDict(Dicts.Get(dict, "logging"));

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
