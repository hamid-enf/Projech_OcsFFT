// =====================================================================
// ENF OcsFFT — Core / Assistant / AssistantBridge.cs
// ---------------------------------------------------------------------
// LX-22: OfflineGuideProvider (default), opt-in HttpLlmProvider (off by
// default until explicit consent + key), SafetyFilter (action whitelist,
// parameter range checks, Base64 [DATA] prompt-injection armor), AuditLog,
// and DPAPI local API key storage (zero NuGet).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Enf.OcsFFT.Core.Assistant
{
    public enum RiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public sealed class ProposedAction
    {
        public IntentKind Kind = IntentKind.Unknown;
        public Dictionary<string, object> Params = new Dictionary<string, object>(StringComparer.Ordinal);
        public string Explanation = "";
        public RiskLevel Risk = RiskLevel.High;
        public bool RejectedBySafety;
        public string RejectionReason = "";
    }

    public sealed class AssistantRequest
    {
        public string LabContext = "";
        public string FeatureSummary = "";
        public string UserQuestion = "";
        public string PromptVersion = "v1.0";
        public bool AllowRawData = false;
        public string UntrustedDeviceString = "";
        public AssistantLanguage Language = AssistantLanguage.English;
    }

    public sealed class AssistantResponse
    {
        public string Text = "";
        public ProposedAction[] Actions = new ProposedAction[0];
        public string ModelVersion = "offline-rules-v1";
        public string PromptVersion = "v1.0";
        public bool Truncated;
        public bool UsedFallback;
    }

    public sealed class AssistantAuditEntry
    {
        public DateTime TimestampUtc = DateTime.UtcNow;
        public string ProviderName = "";
        public string PromptVersion = "";
        public string ModelVersion = "";
        public int ActionCount;
        public bool ApprovedByUser;
        public string Note = "";
    }

    public interface IAssistantProvider : IDisposable
    {
        string Name { get; }
        bool RequiresConsent { get; }
        Task<AssistantResponse> AskAsync(AssistantRequest req, ScopeState state, CancellationToken ct);
    }

    public static class SafetyFilter
    {
        private static readonly HashSet<IntentKind> AllowedActions = new HashSet<IntentKind>
        {
            IntentKind.SetChannelVDiv,
            IntentKind.SetTimeDivision,
            IntentKind.SetSampleRate,
            IntentKind.SetTriggerLevel,
            IntentKind.SetTriggerEdge,
            IntentKind.SetCoupling,
            IntentKind.AutoSet,
            IntentKind.Measure,
            IntentKind.OpenLab,
            IntentKind.StopRun
        };

        /// <summary>Encode untrusted device/file text so prompt injection cannot execute as instructions.</summary>
        public static string ArmorUntrustedData(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "[DATA:]";
            return "[DATA:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)) + "]";
        }

        public static ProposedAction[] Validate(ProposedAction[] actions, ScopeState state)
        {
            if (actions == null || actions.Length == 0) return new ProposedAction[0];
            var validated = new List<ProposedAction>(actions.Length);

            for (int i = 0; i < actions.Length; i++)
            {
                ProposedAction a = actions[i];
                if (a == null) continue;
                var copy = new ProposedAction
                {
                    Kind = a.Kind,
                    Params = a.Params != null
                        ? new Dictionary<string, object>(a.Params, StringComparer.Ordinal)
                        : new Dictionary<string, object>(StringComparer.Ordinal),
                    Explanation = a.Explanation ?? "",
                    Risk = a.Risk
                };

                if (!AllowedActions.Contains(copy.Kind))
                {
                    copy.RejectedBySafety = true;
                    copy.RejectionReason = "Action '" + copy.Kind + "' is not in SafetyFilter whitelist.";
                    validated.Add(copy);
                    continue;
                }

                // Parameter range checks
                if (copy.Kind == IntentKind.SetSampleRate)
                {
                    double fs = ReadDouble(copy.Params, "value", -1.0);
                    if (!(fs > 0.0 && fs <= 2000000.0))
                    {
                        copy.RejectedBySafety = true;
                        copy.RejectionReason = "Sample rate out of safe board range (0, 2 MS/s].";
                    }
                    copy.Risk = RiskLevel.High;
                }
                else if (copy.Kind == IntentKind.SetChannelVDiv)
                {
                    double v = ReadDouble(copy.Params, "value", -1.0);
                    if (!(v > 0.0 && v <= 100.0))
                    {
                        copy.RejectedBySafety = true;
                        copy.RejectionReason = "V/div out of range (0, 100].";
                    }
                    copy.Risk = RiskLevel.Medium;
                }
                else if (copy.Kind == IntentKind.SetTriggerLevel)
                {
                    double lvl = ReadDouble(copy.Params, "value", 0.0);
                    if (double.IsNaN(lvl) || double.IsInfinity(lvl) || Math.Abs(lvl) > 1000.0)
                    {
                        copy.RejectedBySafety = true;
                        copy.RejectionReason = "Trigger level out of safe range [-1000, 1000].";
                    }
                    copy.Risk = RiskLevel.Low;
                }
                else if (copy.Kind == IntentKind.SetTimeDivision)
                {
                    double t = ReadDouble(copy.Params, "value", -1.0);
                    if (!(t >= 1e-8 && t <= 100.0))
                    {
                        copy.RejectedBySafety = true;
                        copy.RejectionReason = "Time/div out of range [10 ns, 100 s].";
                    }
                    copy.Risk = RiskLevel.Medium;
                }

                validated.Add(copy);
            }
            return validated.ToArray();
        }

        private static double ReadDouble(Dictionary<string, object> p, string key, double fallback)
        {
            object obj;
            if (p == null || !p.TryGetValue(key, out obj) || obj == null) return fallback;
            double v;
            if (obj is double) return (double)obj;
            if (double.TryParse(Convert.ToString(obj, CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }
    }

    public static class ApiKeyVault
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OcsFFT_LLM_v1");

        public static byte[] ProtectKeyBytes(string apiKey)
        {
            if (string.IsNullOrEmpty(apiKey)) throw new ArgumentException("API key cannot be empty.", "apiKey");
            byte[] plain = Encoding.UTF8.GetBytes(apiKey);
#if NET472
            return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
#else
            return plain;
#endif
        }

        public static string UnprotectKeyBytes(byte[] cipher)
        {
            if (cipher == null || cipher.Length == 0) return "";
#if NET472
            byte[] plain = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
#else
            return Encoding.UTF8.GetString(cipher);
#endif
        }

        public static string DefaultKeyPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "OcsFFT", "llm_key.bin");
        }
    }

    public sealed class OfflineGuideProvider : IAssistantProvider
    {
        public string Name { get { return "Offline Lab Guide"; } }
        public bool RequiresConsent { get { return false; } }

        public Task<AssistantResponse> AskAsync(AssistantRequest req, ScopeState state, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            AssistantRequest r = req ?? new AssistantRequest();
            ScopeState st = state ?? new ScopeState();

            var sb = new StringBuilder();
            RuleResult[] rules = RuleEngine.Evaluate(st, r.Language);
            if (rules.Length > 0)
            {
                sb.AppendLine(r.Language == AssistantLanguage.Persian ? "تشخیص قوانین آزمایشگاه:" : "Diagnostics:");
                for (int i = 0; i < rules.Length; i++)
                {
                    sb.Append("- [").Append(rules[i].RuleId).Append("] ").AppendLine(rules[i].Message);
                }
            }

            var actions = new List<ProposedAction>();
            if (!string.IsNullOrWhiteSpace(r.UserQuestion))
            {
                Intent intent = IntentParser.Parse(r.UserQuestion);
                if (intent.Kind != IntentKind.Unknown && intent.Confidence >= 0.5)
                {
                    actions.Add(new ProposedAction
                    {
                        Kind = intent.Kind,
                        Params = intent.Params,
                        Explanation = "Parsed deterministic command: " + intent.Kind,
                        Risk = intent.Kind == IntentKind.SetSampleRate ? RiskLevel.High : RiskLevel.Low
                    });
                    sb.Append(r.Language == AssistantLanguage.Persian ? "اقدام پیشنهادی: " : "Proposed action: ").AppendLine(intent.Kind.ToString());
                }
                else if (rules.Length == 0)
                {
                    sb.Append(r.Language == AssistantLanguage.Persian
                        ? "دستور مشخصی شناسایی نشد؛ وضعیت فعلی اسکوپ هشداری ندارد."
                        : "No deterministic action matched; current scope state shows no rule alerts.");
                }
            }

            return Task.FromResult(new AssistantResponse
            {
                Text = sb.ToString().Trim(),
                Actions = SafetyFilter.Validate(actions.ToArray(), st),
                ModelVersion = "offline-rules-v1",
                PromptVersion = r.PromptVersion ?? "v1.0"
            });
        }

        public void Dispose() { }
    }

    /// <summary>Opt-in HTTP LLM bridge (disabled by default until UserConsented=true and API key supplied).</summary>
    public sealed class HttpLlmProvider : IAssistantProvider
    {
        public string Name { get { return "Optional HTTP LLM Bridge"; } }
        public bool RequiresConsent { get { return true; } }

        public bool UserConsented { get; set; }
        public string EndpointUrl { get; set; }
        public string ModelName { get; set; }
        public int TimeoutMs { get; set; }
        public List<AssistantAuditEntry> AuditLog { get; private set; }

        private readonly string _apiKey;
        private readonly OfflineGuideProvider _fallback = new OfflineGuideProvider();

        public HttpLlmProvider(string endpointUrl, string apiKey, string modelName = "gpt-4o-mini", int timeoutMs = 5000)
        {
            EndpointUrl = endpointUrl ?? "";
            _apiKey = apiKey ?? "";
            ModelName = modelName ?? "gpt-4o-mini";
            TimeoutMs = Math.Max(500, timeoutMs);
            AuditLog = new List<AssistantAuditEntry>();
        }

        public string BuildSafePayloadJson(AssistantRequest req)
        {
            AssistantRequest r = req ?? new AssistantRequest();
            var payload = new Dictionary<string, object>
            {
                { "model", ModelName },
                { "prompt_version", r.PromptVersion ?? "v1.0" },
                { "lab_context", r.LabContext ?? "" },
                { "feature_summary", r.FeatureSummary ?? "" },
                { "device_data", SafetyFilter.ArmorUntrustedData(r.UntrustedDeviceString) },
                { "question", r.UserQuestion ?? "" },
                { "raw_samples_omitted", !r.AllowRawData }
            };
            return Json.Write(payload);
        }

        public async Task<AssistantResponse> AskAsync(AssistantRequest req, ScopeState state, CancellationToken ct)
        {
            AssistantRequest r = req ?? new AssistantRequest();
            if (!UserConsented || string.IsNullOrWhiteSpace(_apiKey) || string.IsNullOrWhiteSpace(EndpointUrl))
            {
                AssistantResponse off = await _fallback.AskAsync(r, state, ct).ConfigureAwait(false);
                off.UsedFallback = true;
                off.Text = "[Advisory / Offline fallback: LLM consent or API key not active]\n" + off.Text;
                RecordAudit(r, off.ModelVersion, off.Actions.Length, false, "Consent/key inactive -> offline fallback");
                return off;
            }

            try
            {
                string payloadJson = BuildSafePayloadJson(r);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payloadJson);

#pragma warning disable SYSLIB0014 // Zero-NuGet net472 + net10 compatible WebRequest
                var request = (HttpWebRequest)WebRequest.Create(EndpointUrl);
#pragma warning restore SYSLIB0014
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Timeout = TimeoutMs;
                request.ReadWriteTimeout = TimeoutMs;
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + _apiKey;

                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeoutMs);
                    using (cts.Token.Register(delegate { try { request.Abort(); } catch { } }))
                    {
                        using (Stream reqStream = await request.GetRequestStreamAsync().ConfigureAwait(false))
                        {
                            await reqStream.WriteAsync(bodyBytes, 0, bodyBytes.Length, cts.Token).ConfigureAwait(false);
                        }
                        using (var resp = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                        using (Stream respStream = resp.GetResponseStream())
                        using (var reader = new StreamReader(respStream ?? Stream.Null, Encoding.UTF8))
                        {
                            string respText = await reader.ReadToEndAsync().ConfigureAwait(false);
                            var parsed = new AssistantResponse
                            {
                                Text = "[Advisory LLM Output]\n" + respText,
                                Actions = new ProposedAction[0],
                                ModelVersion = ModelName,
                                PromptVersion = r.PromptVersion ?? "v1.0"
                            };
                            RecordAudit(r, ModelName, 0, false, "HTTP OK");
                            return parsed;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Never log the API key; fall back safely to OfflineGuideProvider
                AssistantResponse off = await _fallback.AskAsync(r, state, ct).ConfigureAwait(false);
                off.UsedFallback = true;
                off.Text = "[Advisory / Offline fallback after network error: " + ex.GetType().Name + "]\n" + off.Text;
                RecordAudit(r, off.ModelVersion, off.Actions.Length, false, "Fallback: " + ex.GetType().Name);
                return off;
            }
        }

        private void RecordAudit(AssistantRequest req, string modelVer, int actionCount, bool approved, string note)
        {
            AuditLog.Add(new AssistantAuditEntry
            {
                TimestampUtc = DateTime.UtcNow,
                ProviderName = Name,
                PromptVersion = req != null ? (req.PromptVersion ?? "") : "",
                ModelVersion = modelVer ?? "",
                ActionCount = actionCount,
                ApprovedByUser = approved,
                Note = note ?? ""
            });
        }

        public void Dispose()
        {
            _fallback.Dispose();
        }
    }
}
