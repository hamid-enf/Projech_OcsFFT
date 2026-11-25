// =====================================================================
// ENF OcsFFT — Core / CommandButton.cs
// ---------------------------------------------------------------------------
// The user-defined command button model and its auto-repeat specification.
// Ported from serial_console/models/command.py.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// Guard rail for auto-repeat. Anything faster floods both the UART and
    /// the UI event loop without being useful.
    /// </summary>
    public static class AutoSendLimits
    {
        public const int MinIntervalMs = 20;
        public const int MaxIntervalMs = 24 * 60 * 60 * 1000; // one day
    }

    /// <summary>Auto-repeat configuration for a single command button.</summary>
    public sealed class AutoSendSpec
    {
        public bool Enabled;
        public int IntervalMs = 1000;

        public void Validate()
        {
            if (IntervalMs < AutoSendLimits.MinIntervalMs)
            {
                throw new ValidationError(
                    "Auto-send interval must be at least " + AutoSendLimits.MinIntervalMs + " ms.");
            }
            if (IntervalMs > AutoSendLimits.MaxIntervalMs)
            {
                throw new ValidationError("Auto-send interval must be 24 hours or less.");
            }
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "enabled", Enabled },
                { "interval_ms", IntervalMs }
            };
        }

        /// <summary>Build from untrusted data, repairing bad fields rather
        /// than rejecting them — a hand-edited file must not stop the app.</summary>
        public static AutoSendSpec FromDict(object raw)
        {
            var spec = new AutoSendSpec();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return spec;

            spec.Enabled = Dicts.AsBool(dict, "enabled", false);
            spec.IntervalMs = Dicts.AsInt(dict, "interval_ms", 1000);
            if (spec.IntervalMs < AutoSendLimits.MinIntervalMs) spec.IntervalMs = AutoSendLimits.MinIntervalMs;
            if (spec.IntervalMs > AutoSendLimits.MaxIntervalMs) spec.IntervalMs = AutoSendLimits.MaxIntervalMs;
            return spec;
        }

        public AutoSendSpec Clone()
        {
            return new AutoSendSpec { Enabled = Enabled, IntervalMs = IntervalMs };
        }
    }

    /// <summary>
    /// A single user-defined command button.
    ///
    /// Ordering is positional: the index inside Profile.Buttons is the single
    /// source of truth for layout order. Storing an explicit position field as
    /// well would create two representations of the same fact that can drift
    /// apart after a reordering.
    /// </summary>
    public sealed class CommandButton
    {
        public const int MaxNameLength = 64;
        public const int MaxCommandLength = 4096;
        public const int MaxDescriptionLength = 512;

        public string Id = NewId();
        public string Name = "Command";
        public string Command = "";
        /// <summary>Per-button override; null means "use the global line ending".</summary>
        public LineEnding? LineEndingOverride;
        /// <summary>When true, Command is parsed as hex bytes instead of text.</summary>
        public bool HexMode;
        public bool Enabled = true;
        public string Description = "";
        /// <summary>Optional accent colour (hex string like "#3F8CFF"), or null.</summary>
        public string Color;
        public AutoSendSpec AutoSend = new AutoSendSpec();

        public static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        // ------------------------------------------------------------------
        // Validation
        // ------------------------------------------------------------------
        public void Validate()
        {
            string name = (Name ?? "").Trim();
            if (name.Length == 0)
            {
                throw new ValidationError("Button name cannot be empty.");
            }
            if (name.Length > MaxNameLength)
            {
                throw new ValidationError("Button name is too long (maximum " + MaxNameLength + " characters).");
            }
            if ((Command ?? "").Length > MaxCommandLength)
            {
                throw new ValidationError("Command is too long (maximum " + MaxCommandLength + " characters).");
            }
            if ((Description ?? "").Length > MaxDescriptionLength)
            {
                throw new ValidationError("Description is too long (maximum " + MaxDescriptionLength + " characters).");
            }
            if (HexMode)
            {
                Codec.ParseHex(Command ?? ""); // throws ValidationError with a clear message
            }
            AutoSend.Validate();
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        public LineEnding ResolvedLineEnding(LineEnding fallback)
        {
            return LineEndingOverride ?? fallback;
        }

        public CommandButton Duplicate(string nameSuffix = " copy")
        {
            string name = (Name ?? "") + nameSuffix;
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            return new CommandButton
            {
                Id = NewId(),
                Name = name,
                Command = Command,
                LineEndingOverride = LineEndingOverride,
                HexMode = HexMode,
                Enabled = Enabled,
                Description = Description,
                Color = Color,
                AutoSend = AutoSend.Clone()
            };
        }

        public bool IsBlank()
        {
            return string.IsNullOrEmpty((Command ?? "").Trim());
        }

        // ------------------------------------------------------------------
        // Serialisation
        // ------------------------------------------------------------------
        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "name", Name },
                { "command", Command ?? "" },
                { "line_ending", LineEndingOverride.HasValue ? (object)LineEndingOverride.Value.ConfigValue() : null },
                { "hex_mode", HexMode },
                { "enabled", Enabled },
                { "description", Description ?? "" },
                { "color", Color },
                { "auto_send", AutoSend.ToDict() }
            };
        }

        /// <summary>Build from untrusted JSON data, repairing bad fields.</summary>
        public static CommandButton FromDict(object raw)
        {
            var dict = raw as IDictionary<string, object>;
            if (dict == null)
            {
                throw new ValidationError("Command button entry is not an object.");
            }

            LineEnding? ending = null;
            object rawEnding = Dicts.Get(dict, "line_ending");
            string endingText = rawEnding == null ? null : Convert.ToString(rawEnding).Trim().ToLowerInvariant();
            if (endingText == null || endingText.Length == 0 || endingText == "inherit" || endingText == "default")
            {
                ending = null;
            }
            else
            {
                ending = LineEndingExtensions.Coerce(endingText, LineEnding.None);
            }

            string name = Dicts.AsString(dict, "name", "Command").Trim();
            if (name.Length == 0) name = "Command";
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);

            string id = Dicts.AsString(dict, "id", "");
            if (id.Length == 0) id = NewId();

            string color = Dicts.Get(dict, "color") as string;

            string command = Dicts.AsString(dict, "command", "");
            if (command.Length > MaxCommandLength) command = command.Substring(0, MaxCommandLength);

            string description = Dicts.AsString(dict, "description", "");
            if (description.Length > MaxDescriptionLength) description = description.Substring(0, MaxDescriptionLength);

            return new CommandButton
            {
                Id = id,
                Name = name,
                Command = command,
                LineEndingOverride = ending,
                HexMode = Dicts.AsBool(dict, "hex_mode", false),
                Enabled = Dicts.AsBool(dict, "enabled", true),
                Description = description,
                Color = color,
                AutoSend = AutoSendSpec.FromDict(Dicts.Get(dict, "auto_send"))
            };
        }
    }

    /// <summary>Helpers for reading from loosely-typed JSON dictionaries.</summary>
    public static class Dicts
    {
        public static object Get(IDictionary<string, object> dict, string key)
        {
            object value;
            return dict.TryGetValue(key, out value) ? value : null;
        }

        public static string AsString(IDictionary<string, object> dict, string key, string fallback)
        {
            object value = Get(dict, key);
            if (value == null) return fallback;
            if (value is string) return (string)value;
            if (value is bool || value is int || value is long || value is double)
            {
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            return fallback;
        }

        public static bool AsBool(IDictionary<string, object> dict, string key, bool fallback)
        {
            object value = Get(dict, key);
            if (value is bool) return (bool)value;
            if (value is string)
            {
                string text = ((string)value).Trim().ToLowerInvariant();
                if (text == "1" || text == "true" || text == "yes" || text == "on") return true;
                if (text == "0" || text == "false" || text == "no" || text == "off") return false;
            }
            if (value is int) return (int)value != 0;
            if (value is long) return (long)value != 0;
            if (value is double) return Math.Abs((double)value) > 0.000001;
            return fallback;
        }

        public static int AsInt(IDictionary<string, object> dict, string key, int fallback)
        {
            object value = Get(dict, key);
            if (value is int) return (int)value;
            if (value is long) return (int)Math.Min(Math.Max((long)value, int.MinValue), int.MaxValue);
            if (value is double) return (int)Math.Round((double)value);
            if (value is string)
            {
                int parsed;
                if (int.TryParse(((string)value).Trim(), out parsed)) return parsed;
            }
            return fallback;
        }

        public static long AsLong(IDictionary<string, object> dict, string key, long fallback)
        {
            object value = Get(dict, key);
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            if (value is double) return (long)Math.Round((double)value);
            if (value is string)
            {
                long parsed;
                if (long.TryParse(((string)value).Trim(), out parsed)) return parsed;
            }
            return fallback;
        }

        public static double AsDouble(IDictionary<string, object> dict, string key, double fallback)
        {
            object value = Get(dict, key);
            if (value is double) return (double)value;
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            if (value is decimal) return (double)(decimal)value; // defense-in-depth (Json.Read already normalizes)
            if (value is string)
            {
                double parsed;
                if (double.TryParse(((string)value).Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }
    }
}
