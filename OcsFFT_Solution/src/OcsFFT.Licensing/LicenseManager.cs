// =====================================================================
// ENF OcsFFT — Licensing / LicenseManager.cs
// ---------------------------------------------------------------------------
// The single decision point for "is this feature available?".
//
// Deliberate design choices (see docs/ARCHITECTURE.md § Licensing):
//
//   1. ONE API: IsFeatureEnabled(FeatureId). No UI code ever compares
//      editions directly, so the commercial model can evolve freely.
//   2. The provider is swappable (ILicenseProvider). Today: a development
//      provider plus a "free default". Tomorrow: signed offline licence
//      files, an online activation server, or a hybrid (online activate →
//      offline cached lease) — all without touching feature call sites.
//   3. A development master-switch (DevUnlockAll) keeps everyday work and
//      user acceptance testing unblocked while the real licensing backend
//      is undecided. It defaults ON during Phase 1-2 development and MUST
//      be flipped to false for public releases (release checklist item).
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.Licensing
{
    /// <summary>An immutable snapshot of the current licence state.</summary>
    public sealed class LicenseInfo
    {
        public Edition Edition = Edition.Free;
        /// <summary>Null = perpetual. Expired licences degrade to Free.</summary>
        public DateTime? ExpiresUtc;
        public string Customer = "";
        public string LicenseKey = "";
        /// <summary>Where this licence came from: "dev", "file", "server", "default".</summary>
        public string Source = "default";
        public DateTime IssuedUtc = DateTime.UtcNow;

        public bool IsExpired
        {
            get { return ExpiresUtc.HasValue && DateTime.UtcNow >= ExpiresUtc.Value; }
        }

        /// <summary>The effective edition, after expiry handling.</summary>
        public Edition EffectiveEdition
        {
            get { return IsExpired ? Edition.Free : Edition; }
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "edition", (int)Edition },
                { "expires_utc", ExpiresUtc.HasValue ? (object)ExpiresUtc.Value.ToString("o") : null },
                { "customer", Customer ?? "" },
                { "license_key", LicenseKey ?? "" },
                { "source", Source ?? "" },
                { "issued_utc", IssuedUtc.ToString("o") }
            };
        }

        public static LicenseInfo FromDict(object raw)
        {
            var info = new LicenseInfo();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return info;

            info.Edition = (Edition)Dicts.AsInt(dict, "edition", (int)Edition.Free);
            if (!Enum.IsDefined(typeof(Edition), info.Edition)) info.Edition = Edition.Free;

            string expires = Dicts.AsString(dict, "expires_utc", "");
            DateTime parsed;
            if (!string.IsNullOrEmpty(expires) &&
                DateTime.TryParse(expires, null, System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
            {
                info.ExpiresUtc = parsed;
            }
            info.Customer = Dicts.AsString(dict, "customer", "");
            info.LicenseKey = Dicts.AsString(dict, "license_key", "");
            info.Source = Dicts.AsString(dict, "source", "file");
            string issued = Dicts.AsString(dict, "issued_utc", "");
            if (!string.IsNullOrEmpty(issued) &&
                DateTime.TryParse(issued, null, System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
            {
                info.IssuedUtc = parsed;
            }
            return info;
        }
    }

    /// <summary>
    /// Source of licence truth. Implementations must be cheap and
    /// side-effect free on Load — activation UX (dialogs, servers) lives at
    /// the application layer, not inside providers.
    /// </summary>
    public interface ILicenseProvider
    {
        /// <summary>Provider name for diagnostics ("dev", "file", "server").</summary>
        string Name { get; }

        /// <summary>Return the licence to use, or null to fall back to Free.</summary>
        LicenseInfo Load();
    }

    /// <summary>
    /// Development provider: everything unlocked, never expires. Used while
    /// the activation backend is undecided.
    /// </summary>
    public sealed class DevLicenseProvider : ILicenseProvider
    {
        public string Name
        {
            get { return "dev"; }
        }

        public LicenseInfo Load()
        {
            return new LicenseInfo
            {
                Edition = Edition.Pro,
                Source = "dev",
                Customer = "Development Build",
                IssuedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            };
        }
    }

    /// <summary>
    /// Default provider: Free edition, no licence present.
    /// </summary>
    public sealed class FreeDefaultProvider : ILicenseProvider
    {
        public string Name
        {
            get { return "default"; }
        }

        public LicenseInfo Load()
        {
            return new LicenseInfo { Edition = Edition.Free, Source = "default" };
        }
    }

    /// <summary>
    /// Static façade the whole application talks to. Thread-safe for reads;
    /// re-initialisation happens once at startup.
    /// </summary>
    public static class LicenseManager
    {
        private static readonly object Gate = new object();
        private static LicenseInfo _current;
        private static ILicenseProvider _provider;
        private static bool _devUnlockAll;
        private static bool _initialised;

        /// <summary>Raised once at startup after the licence state is known.</summary>
        public static event EventHandler<LicenseInfo> LicenseChanged;

        /// <summary>
        /// Initialise with the configured provider. Called once from App
        /// startup, before any window is shown.
        /// </summary>
        public static void Initialize(ILicenseProvider provider, bool devUnlockAll)
        {
            lock (Gate)
            {
                if (_initialised) return;   // R282at-B23 (his no-dead-code law, the CS0414 verdict): the once-contract the doc comment always promised — the write-only field GUARDS now; the runtime swap paths (ApplyProvider/SetDevUnlockAll) own every later change
                _provider = provider ?? new FreeDefaultProvider();
                _devUnlockAll = devUnlockAll;
                _current = SafeLoad(_provider);
                _initialised = true;
            }
            RaiseChanged();
        }

        /// <summary>
        /// Swap the licence at runtime (activation dialog, refresh). Safe to
        /// call more than once.
        /// </summary>
        public static void ApplyProvider(ILicenseProvider provider)
        {
            lock (Gate)
            {
                _provider = provider ?? new FreeDefaultProvider();
                _current = SafeLoad(_provider);
            }
            RaiseChanged();
        }

        /// <summary>Toggle the development master-switch at runtime.</summary>
        public static void SetDevUnlockAll(bool enabled)
        {
            lock (Gate)
            {
                _devUnlockAll = enabled;
                _current = SafeLoad(_provider);
            }
            RaiseChanged();
        }

        public static bool DevUnlockAll
        {
            get { lock (Gate) { return _devUnlockAll; } }
        }

        /// <summary>Current licence snapshot (never null after Initialize).</summary>
        public static LicenseInfo Current
        {
            get
            {
                lock (Gate)
                {
                    return _current ?? (_current = new LicenseInfo());
                }
            }
        }

        /// <summary>Effective edition including the dev master-switch.</summary>
        public static Edition CurrentEdition
        {
            get
            {
                lock (Gate)
                {
                    if (_devUnlockAll) return Edition.Pro;
                    LicenseInfo info = _current ?? new LicenseInfo();
                    return info.EffectiveEdition;
                }
            }
        }

        /// <summary>
        /// THE question the product asks. Never compare editions elsewhere.
        /// </summary>
        public static bool IsFeatureEnabled(FeatureId feature)
        {
            lock (Gate)
            {
                if (_devUnlockAll) return true;
                LicenseInfo info = _current ?? new LicenseInfo();
                if (info.IsExpired) return false;
                return EditionFeatures.Contains(info.EffectiveEdition, feature);
            }
        }

        /// <summary>Diagnostic summary for the About dialog and logs.</summary>
        public static string Describe()
        {
            LicenseInfo info = Current;
            string edition = EditionFeatures.DisplayName(CurrentEdition);
            string suffix = DevUnlockAll ? " (dev-unlocked)" : "";
            string expiry = info.ExpiresUtc.HasValue && !info.IsExpired
                ? " · expires " + info.ExpiresUtc.Value.ToLocalTime().ToString("yyyy-MM-dd")
                : "";
            return "Edition: " + edition + suffix + " · source: " + (info.Source ?? "?") + expiry;
        }

        private static LicenseInfo SafeLoad(ILicenseProvider provider)
        {
            try
            {
                return provider.Load() ?? new LicenseInfo();
            }
            catch (Exception)
            {
                return new LicenseInfo();
            }
        }

        private static void RaiseChanged()
        {
            EventHandler<LicenseInfo> handler = LicenseChanged;
            if (handler != null)
            {
                try
                {
                    handler(null, Current);
                }
                catch (Exception)
                {
                    // A broken listener must not break licensing.
                }
            }
        }
    }
}
