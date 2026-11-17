// =====================================================================
// ENF OcsFFT — Core / Health / BaselineJson.cs
// ---------------------------------------------------------------------
// LX-03: Dependency-free JSON round-trip persistence for golden
// baselines using the repo's own Core.Json serializer.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Health
{
    public static class BaselineJson
    {
        public static string Serialize(Baseline baseline)
        {
            if (baseline == null) throw new ArgumentNullException("baseline");

            var statsMap = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, FeatureStat> kv in baseline.Stats)
            {
                FeatureStat st = kv.Value;
                if (st == null) continue;
                statsMap[kv.Key] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = st.Name ?? kv.Key,
                    ["unit"] = st.Unit ?? "",
                    ["median"] = st.Median,
                    ["robust_scale"] = st.RobustScale,
                    ["mean"] = st.Mean,
                    ["std"] = st.Std,
                    ["count"] = st.Count
                };
            }

            var tagMap = new Dictionary<string, object>(StringComparer.Ordinal);
            if (baseline.Conditions != null && baseline.Conditions.Tags != null)
            {
                foreach (KeyValuePair<string, string> kv in baseline.Conditions.Tags)
                {
                    tagMap[kv.Key] = kv.Value;
                }
            }

            var condMap = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["sample_rate_hz"] = baseline.Conditions != null ? baseline.Conditions.SampleRateHz : 0.0,
                ["channel_unit"] = baseline.Conditions != null ? (baseline.Conditions.ChannelUnit ?? "V") : "V",
                ["notes"] = baseline.Conditions != null ? (baseline.Conditions.Notes ?? "") : "",
                ["tags"] = tagMap
            };

            var vecList = new List<object>();
            if (baseline.GoldenVectors != null)
            {
                for (int i = 0; i < baseline.GoldenVectors.Count; i++)
                {
                    var gv = baseline.GoldenVectors[i];
                    if (gv == null) continue;
                    var row = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (KeyValuePair<string, double> kv in gv) row[kv.Key] = kv.Value;
                    vecList.Add(row);
                }
            }

            var root = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["schema_version"] = baseline.SchemaVersion,
                ["id"] = baseline.Id ?? "",
                ["device_name"] = baseline.DeviceName ?? "",
                ["lab"] = baseline.Lab ?? "",
                ["created_utc"] = baseline.CreatedUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                ["golden_run_count"] = baseline.GoldenRunCount,
                ["conditions"] = condMap,
                ["stats"] = statsMap,
                ["golden_vectors"] = vecList
            };

            return Json.Write(root);
        }

        public static Baseline Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("Baseline JSON cannot be empty.");

            var root = Json.Read(json) as Dictionary<string, object>;
            if (root == null)
                throw new ArgumentException("Baseline JSON must be an object.");

            var baseline = new Baseline
            {
                SchemaVersion = ReadInt(root, "schema_version", 1),
                Id = ReadString(root, "id", ""),
                DeviceName = ReadString(root, "device_name", ""),
                Lab = ReadString(root, "lab", ""),
                GoldenRunCount = ReadInt(root, "golden_run_count", 0)
            };
            if (baseline.SchemaVersion != 1)
                throw new FormatException("Unsupported baseline schema_version: " + baseline.SchemaVersion);

            string created = ReadString(root, "created_utc", "");
            DateTime dt;
            if (!string.IsNullOrEmpty(created) && DateTime.TryParse(
                created, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dt))
            {
                baseline.CreatedUtc = dt.ToUniversalTime();
            }

            var condObj = root.ContainsKey("conditions") ? root["conditions"] as Dictionary<string, object> : null;
            if (condObj != null)
            {
                baseline.Conditions = new BaselineConditions
                {
                    SampleRateHz = ReadDouble(condObj, "sample_rate_hz", 0.0),
                    ChannelUnit = ReadString(condObj, "channel_unit", "V"),
                    Notes = ReadString(condObj, "notes", "")
                };
                var tagsObj = condObj.ContainsKey("tags") ? condObj["tags"] as Dictionary<string, object> : null;
                if (tagsObj != null)
                {
                    foreach (KeyValuePair<string, object> kv in tagsObj)
                    {
                        baseline.Conditions.Tags[kv.Key] = kv.Value != null ? kv.Value.ToString() : "";
                    }
                }
            }

            var statsObj = root.ContainsKey("stats") ? root["stats"] as Dictionary<string, object> : null;
            if (statsObj != null)
            {
                foreach (KeyValuePair<string, object> kv in statsObj)
                {
                    var row = kv.Value as Dictionary<string, object>;
                    if (row == null) continue;
                    var stat = new FeatureStat
                    {
                        Name = ReadString(row, "name", kv.Key),
                        Unit = ReadString(row, "unit", ""),
                        Median = ReadDouble(row, "median", 0.0),
                        RobustScale = ReadDouble(row, "robust_scale", 0.0),
                        Mean = ReadDouble(row, "mean", 0.0),
                        Std = ReadDouble(row, "std", 0.0),
                        Count = ReadInt(row, "count", 0)
                    };
                    if (double.IsNaN(stat.Median) || double.IsInfinity(stat.Median)
                        || double.IsNaN(stat.RobustScale) || double.IsInfinity(stat.RobustScale)
                        || stat.RobustScale < 0.0
                        || double.IsNaN(stat.Mean) || double.IsInfinity(stat.Mean)
                        || double.IsNaN(stat.Std) || double.IsInfinity(stat.Std)
                        || stat.Std < 0.0)
                    {
                        throw new FormatException("Baseline feature '" + kv.Key + "' contains non-finite or negative scale statistics.");
                    }
                    baseline.Stats[kv.Key] = stat;
                }
            }

            object vecsObj;
            if (root.TryGetValue("golden_vectors", out vecsObj) && vecsObj != null)
            {
                var arr = vecsObj as object[];
                var list = vecsObj as List<object>;
                int count = arr != null ? arr.Length : (list != null ? list.Count : 0);
                for (int i = 0; i < count; i++)
                {
                    var row = (arr != null ? arr[i] : list[i]) as Dictionary<string, object>;
                    if (row == null) continue;
                    var gv = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (KeyValuePair<string, object> kv in row)
                    {
                        double v;
                        if (double.TryParse(Convert.ToString(kv.Value, CultureInfo.InvariantCulture),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v))
                        {
                            gv[kv.Key] = v;
                        }
                    }
                    baseline.GoldenVectors.Add(gv);
                }
            }

            return baseline;
        }

        private static string ReadString(Dictionary<string, object> map, string key, string fallback)
        {
            object v;
            return map.TryGetValue(key, out v) && v != null ? v.ToString() : fallback;
        }

        private static int ReadInt(Dictionary<string, object> map, string key, int fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v) || v == null) return fallback;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            int parsed;
            return int.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)
                ? parsed : fallback;
        }

        private static double ReadDouble(Dictionary<string, object> map, string key, double fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (double)v;
            if (v is float) return (float)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            double parsed;
            return double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                ? parsed : fallback;
        }
    }
}
