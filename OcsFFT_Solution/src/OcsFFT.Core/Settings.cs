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
        /// <summary>R102 (Epoch 1.7): UI language — "en" (default) or "fa-IR".
        /// The MECHANISM (dictionary swap + RTL) ships now; the full fa-IR
        /// translation follows (decision D2).</summary>
        public string Language = "en";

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
                { "language", Language ?? "en" }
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
            a.Language = Dicts.AsString(dict, "language", "en");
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

        public PerformanceSettings Clone()
        {
            return (PerformanceSettings)MemberwiseClone();
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "tier", Tier.ConfigValue() }
            };
        }

        public static PerformanceSettings FromDict(object raw)
        {
            var p = new PerformanceSettings();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return p;
            p.Tier = PerformanceTierExtensions.Coerce(Dicts.Get(dict, "tier"), PerformanceTier.Auto);
            return p;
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
