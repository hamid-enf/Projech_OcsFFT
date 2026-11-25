// =====================================================================
// ENF OcsFFT — Core / Enums.cs
// ---------------------------------------------------------------------------
// Enumerations describing serial and terminal configuration.
//
// These types are deliberately free of any dependency on System.IO.Ports or
// WPF so the model layer can be compiled and unit tested in isolation. The
// mapping onto SerialPort constants lives in OcsFFT.Transport.
//
// Ported from the Python reference implementation
// (github.com/hamid-enf/Serial_App, serial_console/models/enums.py).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    /// <summary>Terminator appended to every transmitted command.</summary>
    public enum LineEnding
    {
        None,
        Lf,
        Cr,
        CrLf
    }

    public static class LineEndingExtensions
    {
        public static string ConfigValue(this LineEnding value)
        {
            switch (value)
            {
                case LineEnding.Lf: return "lf";
                case LineEnding.Cr: return "cr";
                case LineEnding.CrLf: return "crlf";
                default: return "none";
            }
        }

        public static string Label(this LineEnding value)
        {
            switch (value)
            {
                case LineEnding.Lf: return "LF (\\n)";
                case LineEnding.Cr: return "CR (\\r)";
                case LineEnding.CrLf: return "CRLF (\\r\\n)";
                default: return "None";
            }
        }

        public static byte[] SuffixBytes(this LineEnding value)
        {
            switch (value)
            {
                case LineEnding.Lf: return new byte[] { 0x0A };
                case LineEnding.Cr: return new byte[] { 0x0D };
                case LineEnding.CrLf: return new byte[] { 0x0D, 0x0A };
                default: return new byte[0];
            }
        }

        public static LineEnding Coerce(object raw, LineEnding fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }

        public static IEnumerable<string> Labels()
        {
            return new[]
            {
                LineEnding.None.Label(), LineEnding.Lf.Label(),
                LineEnding.Cr.Label(), LineEnding.CrLf.Label()
            };
        }
    }

    /// <summary>Serial parity modes. Mirrors System.IO.Ports.Parity.</summary>
    public enum ParityMode
    {
        None,
        Even,
        Odd,
        Mark,
        Space
    }

    public static class ParityModeExtensions
    {
        public static string ConfigValue(this ParityMode value)
        {
            switch (value)
            {
                case ParityMode.Even: return "even";
                case ParityMode.Odd: return "odd";
                case ParityMode.Mark: return "mark";
                case ParityMode.Space: return "space";
                default: return "none";
            }
        }

        public static string Label(this ParityMode value)
        {
            switch (value)
            {
                case ParityMode.Even: return "Even";
                case ParityMode.Odd: return "Odd";
                case ParityMode.Mark: return "Mark";
                case ParityMode.Space: return "Space";
                default: return "None";
            }
        }

        public static ParityMode Coerce(object raw, ParityMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>Serial stop bits. Mirrors System.IO.Ports.StopBits (1.5 included).</summary>
    public enum StopBitsMode
    {
        One,
        OnePointFive,
        Two
    }

    public static class StopBitsModeExtensions
    {
        public static string ConfigValue(this StopBitsMode value)
        {
            switch (value)
            {
                case StopBitsMode.OnePointFive: return "1.5";
                case StopBitsMode.Two: return "2";
                default: return "1";
            }
        }

        public static string Label(this StopBitsMode value)
        {
            return value.ConfigValue();
        }

        public static double Numeric(this StopBitsMode value)
        {
            switch (value)
            {
                case StopBitsMode.OnePointFive: return 1.5;
                case StopBitsMode.Two: return 2.0;
                default: return 1.0;
            }
        }

        public static StopBitsMode Coerce(object raw, StopBitsMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>Serial data bits (character size).</summary>
    public enum DataBitsMode
    {
        Five,
        Six,
        Seven,
        Eight
    }

    public static class DataBitsModeExtensions
    {
        public static string ConfigValue(this DataBitsMode value)
        {
            switch (value)
            {
                case DataBitsMode.Five: return "5";
                case DataBitsMode.Six: return "6";
                case DataBitsMode.Seven: return "7";
                default: return "8";
            }
        }

        public static string Label(this DataBitsMode value)
        {
            return value.ConfigValue();
        }

        public static int Numeric(this DataBitsMode value)
        {
            switch (value)
            {
                case DataBitsMode.Five: return 5;
                case DataBitsMode.Six: return 6;
                case DataBitsMode.Seven: return 7;
                default: return 8;
            }
        }

        public static DataBitsMode Coerce(object raw, DataBitsMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>
    /// Serial flow control. DSR/DTR hardware flow control was available in
    /// pyserial but has no direct equivalent exposed by the Win32 API used by
    /// System.IO.Ports, so it is intentionally omitted.
    /// </summary>
    public enum FlowControlMode
    {
        None,
        RtsCts,
        XonXoff
    }

    public static class FlowControlModeExtensions
    {
        public static string ConfigValue(this FlowControlMode value)
        {
            switch (value)
            {
                case FlowControlMode.RtsCts: return "rtscts";
                case FlowControlMode.XonXoff: return "xonxoff";
                default: return "none";
            }
        }

        public static string Label(this FlowControlMode value)
        {
            switch (value)
            {
                case FlowControlMode.RtsCts: return "RTS/CTS (hardware)";
                case FlowControlMode.XonXoff: return "XON/XOFF (software)";
                default: return "None";
            }
        }

        public static FlowControlMode Coerce(object raw, FlowControlMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>How received bytes are rendered in the terminal.</summary>
    public enum DisplayMode
    {
        Ascii,
        Hex,
        Both
    }

    public static class DisplayModeExtensions
    {
        public static string ConfigValue(this DisplayMode value)
        {
            switch (value)
            {
                case DisplayMode.Hex: return "hex";
                case DisplayMode.Both: return "both";
                default: return "ascii";
            }
        }

        public static string Label(this DisplayMode value)
        {
            switch (value)
            {
                case DisplayMode.Hex: return "Hex";
                case DisplayMode.Both: return "Hex + ASCII";
                default: return "ASCII / Text";
            }
        }

        public static DisplayMode Coerce(object raw, DisplayMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>Origin of a terminal chunk.</summary>
    public enum Direction
    {
        Rx,
        Tx,
        Info,
        Error,
        /// <summary>R281 (his order): the ENF scope's OWN wire traffic —
        /// the UDP link the oscilloscope rides, printed in the serial
        /// console in its own color. The console's serial link and the
        /// scope's wire stay TWO units, distinguishable at a glance.</summary>
        Wire
    }

    public static class DirectionExtensions
    {
        public static string ConfigValue(this Direction value)
        {
            switch (value)
            {
                case Direction.Tx: return "tx";
                case Direction.Info: return "info";
                case Direction.Error: return "error";
                case Direction.Wire: return "wire";
                default: return "rx";
            }
        }

        public static string Label(this Direction value)
        {
            switch (value)
            {
                case Direction.Tx: return "TX";
                case Direction.Info: return "INFO";
                case Direction.Error: return "ERROR";
                case Direction.Wire: return "WIRE";
                default: return "RX";
            }
        }

        public static Direction Coerce(object raw, Direction fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>UI theme selection.</summary>
    public enum ThemeMode
    {
        Dark,
        Light
    }

    public static class ThemeModeExtensions
    {
        public static string ConfigValue(this ThemeMode value)
        {
            return value == ThemeMode.Light ? "light" : "dark";
        }

        public static string Label(this ThemeMode value)
        {
            return value == ThemeMode.Light ? "Light" : "Dark";
        }

        public static ThemeMode Coerce(object raw, ThemeMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>Performance profile selection (budgets live in Performance.cs).</summary>
    public enum PerformanceTier
    {
        /// <summary>Pick from the detected hardware (recommended).</summary>
        Auto,
        /// <summary>Low-power / old machines: relaxed timers, small budgets.</summary>
        Low,
        /// <summary>Typical desktop.</summary>
        Balanced,
        /// <summary>Strong multi-core machines.</summary>
        High,
        /// <summary>Workstations — manual selection only.</summary>
        Maximum
    }

    public static class PerformanceTierExtensions
    {
        public static string ConfigValue(this PerformanceTier value)
        {
            switch (value)
            {
                case PerformanceTier.Low: return "low";
                case PerformanceTier.Balanced: return "balanced";
                case PerformanceTier.High: return "high";
                case PerformanceTier.Maximum: return "maximum";
                default: return "auto";
            }
        }

        public static string Label(this PerformanceTier value)
        {
            switch (value)
            {
                case PerformanceTier.Low: return "Low";
                case PerformanceTier.Balanced: return "Balanced";
                case PerformanceTier.High: return "High";
                case PerformanceTier.Maximum: return "Maximum";
                default: return "Auto";
            }
        }

        public static PerformanceTier Coerce(object raw, PerformanceTier fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>
    /// Shared tolerant-enum parsing. Accepts the config value or the human
    /// readable label, case-insensitively, so hand-edited configuration files
    /// keep working; anything unrecognised falls back to the default instead
    /// of corrupting the session.
    /// </summary>
    public static class EnumCoercion
    {
        public static T Coerce<T>(object raw, T fallback, Func<T, string> configValue, Func<T, string> label)
            where T : struct
        {
            if (raw is T) return (T)raw;
            if (raw == null) return fallback;

            // Numeric raw values: first try the enum's UNDERLYING value
            // (older schemas stored e.g. 3 for the fourth member). If that
            // is not a defined member, fall through to the text match below
            // so CONFIG-VALUE numerics coerce too (DataBits 7 must mean
            // Seven, whose config value is "7" -- its underlying value is 2).
            if (raw is int || raw is long || raw is short || raw is byte)
            {
                T parsed;
                if (Enum.TryParse(Convert.ToInt32(raw).ToString(), out parsed) &&
                    Enum.IsDefined(typeof(T), parsed))
                {
                    return parsed;
                }
            }

            string text = Convert.ToString(raw).Trim().ToLowerInvariant();
            if (text.Length == 0) return fallback;

            foreach (T member in Enum.GetValues(typeof(T)))
            {
                if (string.Equals(text, configValue(member), StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(text, label(member), StringComparison.OrdinalIgnoreCase))
                {
                    return member;
                }
            }
            return fallback;
        }
    }

    /// <summary>Baud rates offered in the UI. The combo is editable, so any
    /// other value supported by the driver can be typed by hand.</summary>
    public static class BaudRates
    {
        public static readonly int[] Common = new int[]
        {
            300, 1200, 2400, 4800, 9600, 14400, 19200, 38400, 57600,
            115200, 128000, 230400, 256000, 460800, 500000, 576000,
            921600, 1000000, 1152000, 1500000, 2000000, 2500000, 3000000
        };

        /// <summary>
        /// The baud this project's own board is configured for:
        /// firmware/cube/projeh_ocs_fft.ioc sets USART1.BaudRate=1000000.
        ///
        /// R695 (LA audit M-2). The UI used to default to 115200 while the
        /// board ran at 1 Mbaud, and the mismatch is not only a failed
        /// connection -- it silently caps the logic analyzer. A
        /// LOGIC_STREAM_READ frame is 12 bytes, so one poll round trip
        /// costs 120 bits: 1.04 ms at 115200 baud against 120 us at
        /// 1 Mbaud. Since a read returns at most 8192 samples, the serial
        /// time alone holds the poll leg to about 7.9 MS/s at 115200 --
        /// below the 10 and 20 MS/s presets the UI offers -- and to about
        /// 68 MS/s at the rate the board actually uses.
        ///
        /// Keep this equal to the .ioc. tools/device_defaults_check.py
        /// fails the build if the two drift apart again.
        /// </summary>
        public const int DeviceDefault = 1000000;

        public const int Minimum = 50;
        public const int Maximum = 16000000;

        public static int Clamp(int baud)
        {
            if (baud < Minimum) return Minimum;
            if (baud > Maximum) return Maximum;
            return baud;
        }
    }

    /// <summary>Terminal scrollback budgets offered in the settings dialog.</summary>
    public static class BufferPresets
    {
        public static readonly string[] Labels = new[] { "1 MB", "5 MB", "10 MB", "50 MB" };
        public static readonly long[] Bytes = new long[]
        {
            1L * 1024 * 1024,
            5L * 1024 * 1024,
            10L * 1024 * 1024,
            50L * 1024 * 1024
        };
    }
}
