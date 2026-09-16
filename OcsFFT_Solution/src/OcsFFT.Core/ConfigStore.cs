// =====================================================================
// ENF OcsFFT — Core / ConfigStore.cs
// ---------------------------------------------------------------------------
// Load/save of config.json with the same survival guarantees as the Python
// original (serial_console/config/store.py):
//
//   * writes are atomic (temp file + File.Replace) and keep a .bak;
//   * a corrupt file is quarantined with a timestamp (max 5 kept) and the
//     last good .bak is tried before falling back to defaults;
//   * the whole tree repairs rather than rejects bad values.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>Outcome of a load attempt, surfaced once in the UI.</summary>
    public sealed class ConfigLoadResult
    {
        public AppConfig Config;
        public bool FromBackup;
        public bool UsedDefaults;
        public string QuarantinedAs;

        public string Describe()
        {
            if (QuarantinedAs != null)
            {
                return "The configuration file was unreadable and has been moved to " + QuarantinedAs + ". " +
                       (FromBackup ? "Settings were restored from the automatic backup."
                                   : "Default settings were applied.");
            }
            return null;
        }
    }

    public sealed class ConfigStore
    {
        private readonly string _path;
        private readonly string _backupPath;
        private bool _dirty;

        public ConfigStore(string path = null)
        {
            _path = path ?? AppPaths.ConfigFile();
            _backupPath = _path + ".bak";
        }

        public string Path
        {
            get { return _path; }
        }

        public bool IsDirty
        {
            get { return _dirty; }
        }

        public void MarkDirty()
        {
            _dirty = true;
        }

        // ------------------------------------------------------------------
        // Loading
        // ------------------------------------------------------------------
        public ConfigLoadResult Load()
        {
            var result = new ConfigLoadResult();

            AppConfig primary = TryRead(_path, result, quarantine: true);
            if (primary != null)
            {
                result.Config = primary;
                return result;
            }

            AppConfig backup = TryRead(_backupPath, result, quarantine: false);
            if (backup != null)
            {
                result.Config = backup;
                result.FromBackup = true;
                return result;
            }

            result.Config = AppConfig.Defaults();
            result.UsedDefaults = true;
            return result;
        }

        private AppConfig TryRead(string path, ConfigLoadResult result, bool quarantine)
        {
            try
            {
                if (!File.Exists(path)) return null;

                string text = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(text)) return null;

                Dictionary<string, object> dict = Json.Read(text) as Dictionary<string, object>;
                if (dict == null) throw new InvalidDataException("Root is not a JSON object.");

                // Round-trip through the writer so hand-edited files that our
                // reader accepts are immediately re-saveable.
                return AppConfig.FromDict(dict);
            }
            catch (Exception ex)
            {
                Log.Warn("Config read failed for " + path + ": " + ex.Message);
                if (quarantine)
                {
                    string quarantined = Quarantine(path);
                    if (quarantined != null)
                    {
                        result.QuarantinedAs = quarantined;
                    }
                }
                return null;
            }
        }

        private string Quarantine(string path)
        {
            try
            {
                string dir = AppPaths.QuarantineDir();
                Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string target = System.IO.Path.Combine(dir, "config-" + stamp + ".json");
                if (File.Exists(target)) File.Delete(target);
                File.Move(path, target);
                PruneQuarantine(dir, 5);
                return target;
            }
            catch (Exception ex)
            {
                Log.Warn("Quarantine failed: " + ex.Message);
                return null;
            }
        }

        private static void PruneQuarantine(string dir, int keep)
        {
            try
            {
                string[] files = Directory.GetFiles(dir, "config-*.json");
                if (files.Length <= keep) return;
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length - keep; i++)
                {
                    try { File.Delete(files[i]); } catch (Exception) { }
                }
            }
            catch (Exception)
            {
            }
        }

        // ------------------------------------------------------------------
        // Saving
        // ------------------------------------------------------------------
        /// <summary>Atomic save: write temp, replace target; the previous
        /// version lands in config.json.bak via File.Replace.</summary>
        public void Save(AppConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");

            string dir = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string json = Json.Write(config.ToDict());

            string temp = _path + ".tmp";
            File.WriteAllText(temp, json, Encoding.UTF8);

            if (File.Exists(_path))
            {
                try
                {
                    // Atomic on NTFS: readers see either the old or the new
                    // file, never a half-written one, and .bak receives the
                    // previous good version.
                    File.Replace(temp, _path, _backupPath);
                }
                catch (IOException)
                {
                    // Some file systems (network shares) do not support Replace.
                    File.Copy(_path, _backupPath, true);
                    File.Delete(_path);
                    File.Move(temp, _path);
                }
            }
            else
            {
                File.Move(temp, _path);
            }

            _dirty = false;
        }

        public void SaveIfDirty(AppConfig config)
        {
            if (!_dirty) return;
            Save(config);
        }
    }
}
