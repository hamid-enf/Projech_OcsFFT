// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabDocument.cs
// ---------------------------------------------------------------------
// The Power Lab's saved document (`.pslab`): sheet + analysis profiles
// + a schema version, serialised with System.Text.Json like the rest
// of the studio's explicit contracts.
//
// The load rules are the LabProject rules, restated for this instrument
// (handbook D3/§21/§24):
//   * a document NEWER than this build is REFUSED whole, never partially
//     loaded and silently re-saved without its fields;
//   * foreign JSON (not ours) is refused as NotADocument;
//   * anything that parses but is inconsistent is InvalidContent — the
//     refusal carries a reason string a human can act on.
// The file extension is `.pslab`; the JSON always names its product so
// a renamed file cannot masquerade.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.PowerLab
{
    public enum PowerLabLoadOutcome
    {
        Ok = 0,
        NotADocument = 1,
        NewerThanCode = 2,
        InvalidContent = 3
    }

    public sealed class PowerLabLoadResult
    {
        public PowerLabLoadOutcome Outcome { get; set; }
        public string Detail { get; set; }
        public PowerLabDocument Document { get; set; }
        public bool Ok { get { return Outcome == PowerLabLoadOutcome.Ok && Document != null; } }
    }

    /// <summary>One Power Lab document. Phase 1: a single sheet.</summary>
    public sealed class PowerLabDocument
    {
        // v3 adds Sheet.Markups (graphics). v2 files load with empty
        // graphics; v3 files refuse on older code via NewerThanCode
        // instead of silently dropping the drawings on save.
        public const int CurrentSchemaVersion = 3;
        public const string ProductId = "power-lab";
        public const string FileExtension = "pslab";

        public int SchemaVersion { get; set; }
        public string Product { get; set; }
        public string Title { get; set; }
        public SchematicSheet Sheet { get; set; }
        public List<AnalysisProfile> Profiles { get; set; }
        /// <summary>Project-wide ambient conditions (temperature +
        /// humidity) — ONE instance for the whole document. Every placed
        /// part lives AT these conditions and the simulation engine must
        /// run at them; there is deliberately no per-part temperature to
        /// disagree. Missing in legacy (schema-1) files → the standard
        /// datasheet point, applied on load.</summary>
        public AmbientConditions Ambient { get; set; }

        public PowerLabDocument()
        {
            SchemaVersion = CurrentSchemaVersion;
            Product = ProductId;
            Title = "Untitled";
            Sheet = new SchematicSheet();
            Profiles = new List<AnalysisProfile>();
            Ambient = AmbientConditions.CreateStandard();
        }

        /// <summary>The document's active analysis profile (created with
        /// documented defaults when the document has none yet). Computed —
        /// never written into the file (the Profiles list is the storage).</summary>
        [JsonIgnore]
        public AnalysisProfile ActiveProfile
        {
            get
            {
                if (Profiles == null) Profiles = new List<AnalysisProfile>();
                if (Profiles.Count == 0) Profiles.Add(AnalysisProfile.CreateDefault());
                return Profiles[0];
            }
        }

        public static PowerLabDocument CreateNew(string title)
        {
            var doc = new PowerLabDocument
            {
                Title = string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim()
            };
            doc.ActiveProfile.Name = "Default";
            return doc;
        }

        public string ToJson()
        {
            SchemaVersion = CurrentSchemaVersion;
            Product = ProductId;
            if (Sheet == null) Sheet = new SchematicSheet();
            if (Profiles == null) Profiles = new List<AnalysisProfile>();
            var options = new JsonSerializerOptions { WriteIndented = true };
            return JsonSerializer.Serialize(this, options);
        }

        public static PowerLabLoadResult LoadFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new PowerLabLoadResult
                {
                    Outcome = PowerLabLoadOutcome.NotADocument,
                    Detail = "the file is empty"
                };

            JsonDocument header;
            try
            {
                header = JsonDocument.Parse(json);
            }
            catch (JsonException ex)
            {
                return new PowerLabLoadResult
                {
                    Outcome = PowerLabLoadOutcome.NotADocument,
                    Detail = "not JSON: " + ex.Message
                };
            }

            using (header)
            {
                JsonElement root = header.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return new PowerLabLoadResult
                    {
                        Outcome = PowerLabLoadOutcome.NotADocument,
                        Detail = "the JSON root is not an object"
                    };

                JsonElement product;
                if (!root.TryGetProperty("Product", out product)
                    || product.ValueKind != JsonValueKind.String
                    || product.GetString() != ProductId)
                    return new PowerLabLoadResult
                    {
                        Outcome = PowerLabLoadOutcome.NotADocument,
                        Detail = "not a Power Lab document (missing product marker)"
                    };

                JsonElement version;
                int found = -1;
                if (root.TryGetProperty("SchemaVersion", out version))
                {
                    if (version.ValueKind == JsonValueKind.Number)
                        version.TryGetInt32(out found);
                    if (found > CurrentSchemaVersion)
                        return new PowerLabLoadResult
                        {
                            Outcome = PowerLabLoadOutcome.NewerThanCode,
                            Detail = "document schema " + found.ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                                + " is newer than this build ("
                                + CurrentSchemaVersion.ToString(
                                    System.Globalization.CultureInfo.InvariantCulture)
                                + ") — refusing the whole file, never loading half of it"
                        };
                    if (found < 1)
                        return new PowerLabLoadResult
                        {
                            Outcome = PowerLabLoadOutcome.InvalidContent,
                            Detail = "schemaVersion is missing or invalid"
                        };
                }
                else
                {
                    return new PowerLabLoadResult
                    {
                        Outcome = PowerLabLoadOutcome.InvalidContent,
                        Detail = "schemaVersion is missing"
                    };
                }
            }

            PowerLabDocument doc;
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                doc = JsonSerializer.Deserialize<PowerLabDocument>(json, options);
            }
            catch (JsonException ex)
            {
                return new PowerLabLoadResult
                {
                    Outcome = PowerLabLoadOutcome.InvalidContent,
                    Detail = "cannot read the document: " + ex.Message
                };
            }

            if (doc == null || doc.Sheet == null)
                return new PowerLabLoadResult
                {
                    Outcome = PowerLabLoadOutcome.InvalidContent,
                    Detail = "the document has no sheet"
                };
            if (doc.Sheet.Components == null) doc.Sheet.Components = new List<SchematicComponent>();
            if (doc.Sheet.Wires == null) doc.Sheet.Wires = new List<SchematicWire>();
            if (doc.Sheet.Labels == null) doc.Sheet.Labels = new List<NetLabel>();
            // Legacy documents predate wire style: standard defaults.
            if (doc.Sheet.WireDefaults == null)
                doc.Sheet.WireDefaults = WireStyleDefaults.CreateStandard();
            if (doc.Profiles == null) doc.Profiles = new List<AnalysisProfile>();
            // Legacy documents predate the ambient: they load at the
            // standard datasheet point instead of failing or silently
            // running at "whatever the engine felt like".
            if (doc.Ambient == null) doc.Ambient = AmbientConditions.CreateStandard();

            // Structural sanity: every wire end that claims attachment must
            // name a component that EXISTS in this document — otherwise the
            // first drag would rebind against nothing and the file would
            // look fine while its wires point into the void.
            for (int i = 0; i < doc.Sheet.Wires.Count; i++)
            {
                SchematicWire wire = doc.Sheet.Wires[i];
                if (wire == null)
                    return Invalid("wire " + (i + 1).ToString(
                        System.Globalization.CultureInfo.InvariantCulture) + " is null");
                WireEndpoint[] ends = new WireEndpoint[] { wire.Start, wire.End };
                for (int e = 0; e < ends.Length; e++)
                {
                    WireEndpoint end = ends[e];
                    if (end != null && end.Attached
                        && doc.Sheet.FindComponent(end.ComponentId) == null)
                        return Invalid("a wire references component '" + end.ComponentId
                            + "' which is not in the document");
                }
                if (wire.Points == null || wire.Points.Count < 2)
                    return Invalid("a wire has fewer than two points");
                // A literal JSON null in Corners must not poison the
                // rebind path (RebuildWire would NRE on the next move).
                if (wire.Corners == null) wire.Corners = new List<GridPoint>();
            }

            // Same law for graphics: a literal JSON null never poisons
            // the editor (old files simply have no drawings).
            if (doc.Sheet.Markups == null)
                doc.Sheet.Markups = new List<SheetMarkup>();

            return new PowerLabLoadResult
            {
                Outcome = PowerLabLoadOutcome.Ok,
                Document = doc
            };
        }

        private static PowerLabLoadResult Invalid(string detail)
        {
            return new PowerLabLoadResult
            {
                Outcome = PowerLabLoadOutcome.InvalidContent,
                Detail = detail
            };
        }
    }
}
