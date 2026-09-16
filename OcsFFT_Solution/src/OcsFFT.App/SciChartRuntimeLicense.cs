// =====================================================================
// ENF OcsFFT — App / SciChartRuntimeLicense.cs
// ---------------------------------------------------------------------------
// The SciChart SDK v8 RUNTIME licence key (SC-BUNDLE-SDK-PRO, WPF 2D + 3D,
// support expiry 2030-12-12, customer: hamid jafari).
//
// PROVENANCE — run round 16 forensics (supersedes the round-15 note):
//  * The authentic key is libs/SciChart/RuntimeLicense.txt exactly as it
//    entered the repo in the first commit (d86589e): a FILE from the
//    SciChart SDK package, never hand-transcribed.
//  * Independent witness: License.json -> KeyCode (708 chars, generated
//    by the SciChart Licensing Wizard — machine-made, never typed) shares
//    the licence-core ciphertext with the runtime key and agrees with the
//    file everywhere the two overlap, including positions 188 ('u') and
//    311 ('v').
//  * ENF's chat pastes of the key carry the same two slips ('u'->'v' @188,
//    'v'->'d' @311) in both sessions, and the round-1 constant was a
//    650-char hand-typing with four slips — so every earlier run-round
//    tested a corrupted string. Round 15 trusted the paste and edited the
//    authentic file to match: backwards. Round 16 restored the file and
//    embeds it byte-exact. The static suite (tools/static_checks.py)
//    keeps this constant equal to the file and cross-checks the KeyCode
//    witness prefix.
//
// RESOLUTION at startup (swap the key without rebuilding):
//  1. SciChartRuntimeLicense.txt next to the application exe;
//  2. libs/SciChart/RuntimeLicense.txt found by walking up from the exe
//     (the development checkout);
//  3. this embedded constant (what a deployed build ships).
// A key file must be one bare token — wrapped or partial files are
// rejected with a log warning, never silently applied.
//
// NEVER ship a public build with a key that is not yours. Never retype a
// key by hand — always copy it byte-exact from a file.
// =====================================================================

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// Owns the SciChart runtime licence key: the embedded authentic
    /// constant plus an optional file override, so a fresh key file can be
    /// applied by restarting the application (no rebuild, no retyping).
    /// </summary>
    internal static class SciChartRuntimeLicense
    {
        /// <summary>
        /// Authentic runtime key — byte-exact copy of
        /// libs/SciChart/RuntimeLicense.txt (see the file header for the
        /// forensic provenance).
        /// </summary>
        internal const string Key =
            "ypxdyRU1Gn2w9weHVPAgQqdej3cxRqbtAZXfVppE2DghV+ixW3w1pKw5rXpR5OfEaQcOMfZJ0Vp3oj6KRmBo298Wtc/7LZqQhsZ9ACctNUAi26mjVSS4h7diVmxh98GMs0rZLVgt9koeaLGHAS/BTt1C/L090dACfY3E5A+AhZQKGl4Byp9JvScqazayuX+bLv/5NmORqd2mIaLvJeUMuDY2yzL/8hPIKL7k2HbO0f1cKa64y3vrIXqiwvgNimZj9RPPyoaMe3YlyOSji44rhL2Cy7H6+aj6EpuF5WkqE0lu/EbhENctu33vQCVjw8qxzUG95wXT2J6SwYKXoHZ0bhhT8+svgc4+q/kr0v2SYI0R3qWNnumzWlSi/J45J6j2osrXud4WJaTosJAYFvPhqywKE4Q6/h+xekgJ57qqLGW1LLfx/gmsLXvw+c4zVOE1E+kEgnUEzRjdOP6AVs/GRrcipWK0d/0JNhTo/AqJocjMjlwy7plJxXgm9iCgvYmIkRqftz3IvawharqvawYAhDYFm1F4ymPac1DcEa/TWgM0xiY8SWJ/bWntdhfLV76egzA8wPNqgxgWsMqVoocMJgbCiiLWsI5doToZgUY2dxwLM8i0sLD15PxAgymnEgS52foYQW1LxZXU";

        /// <summary>Key resolved for this session (override file or embedded).</summary>
        internal static string ResolvedKey { get; private set; }

        /// <summary>Provenance of the resolved key (logs and diagnostics).</summary>
        internal static string ResolvedSource { get; private set; }

        /// <summary>
        /// Resolve the runtime key. Call once at application startup,
        /// before the first SciChartSurface is created.
        /// </summary>
        internal static string Resolve()
        {
            if (ResolvedKey != null)
            {
                return ResolvedKey;
            }

            // 1. Override file next to the exe.
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string key;
            if (TryReadKeyFile(Path.Combine(exeDir, "SciChartRuntimeLicense.txt"), out key))
            {
                return Adopt(key, "file: " + Path.Combine(exeDir, "SciChartRuntimeLicense.txt"));
            }

            // 2. Development checkout: walk up from the exe towards the
            //    repository root, looking for libs/SciChart/RuntimeLicense.txt.
            DirectoryInfo dir = new DirectoryInfo(exeDir);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "libs", "SciChart", "RuntimeLicense.txt");
                if (TryReadKeyFile(candidate, out key))
                {
                    return Adopt(key, "file: " + candidate);
                }
                dir = dir.Parent;
            }

            // 3. Embedded constant (deployed builds).
            return Adopt(Key, "embedded constant (SciChartRuntimeLicense.cs)");
        }

        private static string Adopt(string key, string source)
        {
            ResolvedKey = key;
            ResolvedSource = source;
            return key;
        }

        private static bool TryReadKeyFile(string path, out string key)
        {
            key = null;
            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                string text = File.ReadAllText(path).Trim();
                if (text.Length == 0)
                {
                    Log.Warn("Licence key file ignored (empty): " + path);
                    return false;
                }

                foreach (char c in text)
                {
                    if (!IsKeyChar(c))
                    {
                        Log.Warn("Licence key file ignored (invalid character or line wrap — the key must be one bare token): " + path);
                        return false;
                    }
                }

                key = text;
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Licence key file could not be read (" + ex.Message + "): " + path);
                return false;
            }
        }

        private static bool IsKeyChar(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=';
        }

        /// <summary>SHA-256 of the key text, lowercase hex.</summary>
        internal static string Sha256Hex(string key)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.ASCII.GetBytes(key));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        /// <summary>Provenance summary for the startup log and diagnostics.</summary>
        internal static string Describe()
        {
            string key = ResolvedKey ?? Key;
            string source = ResolvedSource ?? "embedded constant (not yet resolved)";
            return "source: " + source
                + " | length: " + key.Length
                + " | sha256: " + Sha256Hex(key).Substring(0, 16);
        }
    }
}
