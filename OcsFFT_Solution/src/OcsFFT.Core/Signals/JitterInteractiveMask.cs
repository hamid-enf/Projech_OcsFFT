// R183.MASK.INT — Interactive mask drawn by user, not fixed OIF
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class InteractiveMask
    {
        public List<double> TimeUi = new List<double>();
        public List<double> Volt = new List<double>();
        public string Name = "UserMask";

        public void AddPoint(double timeUi, double volt)
        {
            // keep sorted by time
            int idx = TimeUi.Count;
            for (int i = 0; i < TimeUi.Count; i++) if (timeUi < TimeUi[i]) { idx = i; break; }
            TimeUi.Insert(idx, Math.Max(0, Math.Min(1, timeUi)));
            Volt.Insert(idx, volt);
        }

        public void Clear() { TimeUi.Clear(); Volt.Clear(); }

        public MaskPolygon ToPolygon()
        {
            return new MaskPolygon { Name = Name, TimeUi = TimeUi.ToArray(), Volt = Volt.ToArray() };
        }

        public double HitRate(EyeResult eye, double vMin, double vMax, double ui)
        {
            var poly = ToPolygon();
            // if user drew polygon, use generic hit test
            return JitterMaskRenderer.HitRate(eye, poly, vMin, vMax, ui);
        }

        public string ToJson()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"name\":\"" + Name + "\",\"points\":[");
            for (int i = 0; i < TimeUi.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{\"t\":" + TimeUi[i].ToString("G17") + ",\"v\":" + Volt[i].ToString("G17") + "}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static InteractiveMask FromJson(string json)
        {
            var m = new InteractiveMask();
            // minimal parse: extract t and v numbers
            int idx = 0;
            while ((idx = json.IndexOf("\"t\":", idx)) >= 0)
            {
                int s = idx + 4; int e = json.IndexOf(',', s); if (e < 0) break;
                double t = double.Parse(json.Substring(s, e - s), System.Globalization.CultureInfo.InvariantCulture);
                int vs = json.IndexOf("\"v\":", e) + 4; int ve = json.IndexOf('}', vs); if (ve < 0) break;
                double v = double.Parse(json.Substring(vs, ve - vs), System.Globalization.CultureInfo.InvariantCulture);
                m.TimeUi.Add(t); m.Volt.Add(v); idx = ve;
            }
            return m;
        }
    }
}
