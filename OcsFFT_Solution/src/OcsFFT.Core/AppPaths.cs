// =====================================================================
// ENF OcsFFT — Core / AppPaths.cs
// ---------------------------------------------------------------------------
// Configuration and data locations. Ported from
// serial_console/config/paths.py.
//
//   Roaming:    %APPDATA%\ENF\OcsFFT\        (config.json, logs\)
//   Portable:   <exe>\portable.marker present → <exe>\data\
//
// The portable root lets a technician carry the app on a USB stick with its
// settings, which is a common request on factory floors.
// =====================================================================

using System;
using System.IO;

namespace Enf.OcsFFT.Core
{
    public static class AppPaths
    {
        public const string PortableMarkerFileName = "portable.marker";

        private static string _portableRoot;

        /// <summary>Root of all writable application data.</summary>
        public static string AppDataDir()
        {
            string portable = PortableRoot();
            if (portable != null) return portable;

            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(baseDir))
            {
                baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            return Path.Combine(baseDir, "ENF", "OcsFFT");
        }

        public static string ConfigFile()
        {
            return Path.Combine(AppDataDir(), "config.json");
        }


        /// <summary>R159: the rack the Digital Output window last held — written
        /// on close, read on open, so a tuned setup is not lost by accident
        /// (the explicit Save rack… file is the one he keeps).</summary>
        public static string LastRackFile()
        {
            return Path.Combine(AppDataDir(), "rack-last.rack");
        }

        /// <summary>R159: the Logic Analyzer's last capture + decoder setup
        /// (the same document the Save session dialog writes).</summary>
        public static string LastLaSessionFile()
        {
            return Path.Combine(AppDataDir(), "la-last.enfla");
        }

        /// <summary>R180: the cross-session dock layout (hostId -> the
        /// floating state + window bounds).</summary>
        public static string LayoutFile()
        {
            return Path.Combine(AppDataDir(), "layout.json");
        }

        /// <summary>Local persistent electronic-parts vault (SKUs, stock &amp; movement ledger).</summary>
        public static string PartsVaultFile()
        {
            return Path.Combine(AppDataDir(), "parts-vault.json");
        }

        public static string LogDir()
        {
            return Path.Combine(AppDataDir(), "logs");
        }

        /// <summary>R186: the mask-fail auto-saves (the on-fail "Save
        /// capture" action writes here, never a dialog in the render
        /// path).</summary>
        public static string MaskFailDir()
        {
            return Path.Combine(AppDataDir(), "mask-fails");
        }

        /// <summary>Directory for quarantined corrupt configs (beside the config).</summary>
        public static string QuarantineDir()
        {
            return Path.Combine(AppDataDir(), "quarantine");
        }

        public static string DefaultProfileExportDir()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        public static void EnsureDirs()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir());
                Directory.CreateDirectory(LogDir());
                Directory.CreateDirectory(MaskFailDir());
                Directory.CreateDirectory(QuarantineDir());
            }
            catch (Exception)
            {
                // Read-only media or policy lock-down: the app still runs,
                // it just cannot persist settings or logs.
            }
        }

        /// <summary>
        /// The portable root, or null. Memoised because the marker check hits
        /// the file system.
        /// </summary>
        public static string PortableRoot()
        {
            if (_portableRoot != null) return _portableRoot.Length == 0 ? null : _portableRoot;

            try
            {
                string exeDir = BaseDirectory();
                if (exeDir != null && File.Exists(Path.Combine(exeDir, PortableMarkerFileName)))
                {
                    string dataDir = Path.Combine(exeDir, "data");
                    _portableRoot = dataDir;
                    return dataDir;
                }
            }
            catch (Exception)
            {
                // fall through to roaming
            }
            _portableRoot = string.Empty;
            return null;
        }


        public static string BaseDirectory()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                return string.IsNullOrEmpty(dir) ? null : dir;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
