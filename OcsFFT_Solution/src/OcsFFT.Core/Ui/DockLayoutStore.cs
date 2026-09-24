// =====================================================================
// ENF OcsFFT — Core / Ui / DockLayoutStore.cs
// ---------------------------------------------------------------------------
// R180 (the micro-closures): cross-session dock-layout persistence —
// the R176 scan's honest gap. A DetachableHost carries a stable HostId;
// on every float/dock/move/resize the App writes the layout here, and on
// startup it restores: a host that was floating re-floats at its saved
// bounds. The store is DELIBERATELY LENIENT: a missing, corrupt,
// wrong-schema or partially malformed layout file yields empty defaults
// or drops the malformed entries — a broken layout must NEVER block the
// app from starting (the config.json survival doctrine, one tier down:
// no quarantine, no backup — the layout is regenerable state).
//
// The file (layout.json, schema 1):
//   { "schema_version": 1,
//     "hosts": { "<hostId>": { "floating": true, "left": 100.0,
//               "top": 80.0, "width": 900.0, "height": 600.0 }, ... } }
//
// HostId rules: 1..64 characters, non-empty — an id outside the rules is
// dropped on load AND refused on save. Sizes/positions are finite
// doubles (the App clamps to the actual screens at restore time; the
// store never invents bounds).
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>One host's persisted layout: the floating flag and the
    /// floating window's bounds (screen coordinates, WPF doubles).</summary>
    public sealed class DockLayoutEntry
    {
        public bool Floating;
        public double Left;
        public double Top;
        public double Width = 560;
        public double Height = 400;
    }

    public static class DockLayoutStore
    {
        public const int SchemaVersion = 1;

        /// <summary>Load the layout. LENIENT BY DESIGN: a missing file, an
        /// unreadable/corrupt file, a wrong schema or a non-object root
        /// yields EMPTY defaults; a malformed host entry is dropped while
        /// the healthy ones survive. Never throws for content.</summary>
        public static Dictionary<string, DockLayoutEntry> Load(string path)
        {
            var result = new Dictionary<string, DockLayoutEntry>();
            if (string.IsNullOrEmpty(path)) return result;
            try
            {
                if (!File.Exists(path)) return result;
                string json = File.ReadAllText(path);
                object parsed = Json.Read(json);
                var root = parsed as Dictionary<string, object>;
                if (root == null) return result;
                if (Dicts.AsInt(root, "schema_version", 0) != SchemaVersion)
                {
                    return result;
                }
                object hostsRaw;
                if (!root.TryGetValue("hosts", out hostsRaw) || hostsRaw == null)
                {
                    return result;
                }
                var hosts = hostsRaw as Dictionary<string, object>;
                if (hosts == null) return result;
                foreach (KeyValuePair<string, object> pair in hosts)
                {
                    string id = pair.Key;
                    if (!IsValidHostId(id)) continue;
                    var entry = pair.Value as Dictionary<string, object>;
                    if (entry == null) continue;
                    DockLayoutEntry parsed2 = ParseEntry(entry);
                    if (parsed2 != null)
                    {
                        result[id] = parsed2;
                    }
                }
            }
            catch
            {
                // corrupt content -> empty defaults, never a startup blocker
            }
            return result;
        }

        /// <summary>Save the layout atomically (".tmp" then move). Throws
        /// only for unusable ids (programmer errors) and IO problems —
        /// content the store refuses to write is a bug worth hearing.</summary>
        public static void Save(string path, Dictionary<string, DockLayoutEntry> entries)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (entries == null) throw new ArgumentNullException("entries");
            var hosts = new Dictionary<string, object>();
            foreach (KeyValuePair<string, DockLayoutEntry> pair in entries)
            {
                if (!IsValidHostId(pair.Key))
                {
                    throw new ArgumentException("A layout host id must be 1..64 "
                        + "characters (got '" + pair.Key + "').");
                }
                if (pair.Value == null)
                {
                    throw new ArgumentException("Layout entry '" + pair.Key
                        + "' is null.");
                }
                if (!IsFinite(pair.Value.Left) || !IsFinite(pair.Value.Top)
                    || !IsFinite(pair.Value.Width) || !IsFinite(pair.Value.Height))
                {
                    throw new ArgumentException("Layout entry '" + pair.Key
                        + "' has non-finite bounds.");
                }
                hosts[pair.Key] = new Dictionary<string, object>
                {
                    { "floating", pair.Value.Floating },
                    { "left", pair.Value.Left },
                    { "top", pair.Value.Top },
                    { "width", pair.Value.Width },
                    { "height", pair.Value.Height }
                };
            }
            var root = new Dictionary<string, object>
            {
                { "schema_version", SchemaVersion },
                { "hosts", hosts }
            };
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Json.Write(root));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private static DockLayoutEntry ParseEntry(Dictionary<string, object> entry)
        {
            double left, top, width, height;
            if (!TryFinite(entry, "left", out left) || !TryFinite(entry, "top", out top)
                || !TryFinite(entry, "width", out width)
                || !TryFinite(entry, "height", out height))
            {
                return null;
            }
            return new DockLayoutEntry
            {
                Floating = Dicts.AsBool(entry, "floating", false),
                Left = left,
                Top = top,
                Width = width,
                Height = height
            };
        }

        private static bool TryFinite(Dictionary<string, object> dict, string key,
            out double value)
        {
            value = 0;
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null) return false;
            if (raw is double) value = (double)raw;
            else if (raw is long) value = (long)raw;
            else if (raw is int) value = (int)raw;
            else return false;
            return IsFinite(value);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsValidHostId(string id)
        {
            return id != null && id.Length >= 1 && id.Length <= 64;
        }
    }
}
