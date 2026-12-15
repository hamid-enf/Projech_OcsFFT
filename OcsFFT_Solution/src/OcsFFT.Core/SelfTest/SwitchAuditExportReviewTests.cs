using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchAuditExportReviewTests
    {
        public static void Run()
        {
            ContactHeader();
            PoleHeader();
            ContactRowCount();
            PoleRowCount();
            ContactFields();
            PoleFields();
            RouteIdentity();
            ContactDuration();
            ContactBoolean();
            PoleFlags();
            PoleRouteList();
            InvariantContactNumbers();
            InvariantPoleNumbers();
            ReportDisclaimer();
            ReportDuty();
            ReportObservations();
            RepeatableExports();
            EmptyExports();
            PortableExports();
        }
        private static Enf.OcsFFT.Core.Lab.Analysis.SwitchPlanAudit Example()
        {
            return Audit(Plan(null, Select("go", .02, 1), Select("home", .08, 0)));
        }
        private static string[] Data(string text)
        {
            return text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).Skip(1).ToArray();
        }
        private static void ContactHeader()
        {
            string csv = Example().ContactsCsv();
            Check(csv.Contains("route,start_s,end_s,duration_s,closed"), "contact CSV publishes units and explicit closed column");
            Check(csv.StartsWith("# Exact event intervals", StringComparison.Ordinal), "contact CSV has event-sidedness preamble");
            Check(csv.Contains("boundary samples themselves are left-sided"), "contact CSV cannot confuse dwell state with accepted boundary sample");
        }
        private static void PoleHeader()
        {
            string csv = Example().PolesCsv();
            Check(csv.Contains("pole,start_s,end_s,all_open,bridged,closed_routes"), "pole CSV publishes actual simultaneous closure fields");
            Check(csv.Contains("not an isolation or safety rating"), "pole CSV includes qualification limitation");
        }
        private static void ContactRowCount()
        {
            var audit = Example();
            Check(Data(audit.ContactsCsv()).Length == audit.ContactDwells.Count, "contact CSV exactly one data row per retained dwell");
            Check(Data(audit.ContactsCsv()).Length == 6, "quiet complete cycle exports six actual contact intervals");
        }
        private static void PoleRowCount()
        {
            var audit = Example();
            Check(Data(audit.PolesCsv()).Length == audit.PoleDwells.Count, "pole CSV exactly one data row per retained pole dwell");
            Check(Data(audit.PolesCsv()).Length == 5, "quiet BBM cycle exports rest gap selected gap rest intervals");
        }
        private static void ContactFields()
        {
            var rows = Data(Example().ContactsCsv());
            Check(rows.All(r => r.Split(',').Length == 5), "contact CSV field count stable for every row");
            Check(rows.All(r => !r.Contains("NaN") && !r.Contains("Infinity")), "contact CSV cannot publish nonfinite clocks");
        }
        private static void PoleFields()
        {
            var rows = Data(Example().PolesCsv());
            Check(rows.All(r => r.Split(',').Length == 6), "pole CSV field count stable including empty route lists");
            Check(rows.All(r => !r.Contains("NaN") && !r.Contains("Infinity")), "pole CSV clocks remain finite");
        }
        private static void RouteIdentity()
        {
            var audit = Example();
            string[] ids = Data(audit.ContactsCsv()).Select(r => r.Split(',')[0]).ToArray();
            Check(ids.SequenceEqual(audit.ContactDwells.Select(d => d.RouteId)), "contact export preserves actual route identity and declaration grouping");
        }
        private static void ContactDuration()
        {
            var audit = Example();
            string[] rows = Data(audit.ContactsCsv());
            for (int i = 0; i < rows.Length; i++)
            {
                var fields = rows[i].Split(',');
                Check(double.Parse(fields[1], CultureInfo.InvariantCulture) == audit.ContactDwells[i].StartSeconds, "contact CSV roundtrips exact start clock");
                Check(double.Parse(fields[2], CultureInfo.InvariantCulture) == audit.ContactDwells[i].EndSeconds, "contact CSV roundtrips exact end clock");
                Check(double.Parse(fields[3], CultureInfo.InvariantCulture) == audit.ContactDwells[i].DurationSeconds, "contact CSV roundtrips exact interval duration");
            }
        }
        private static void ContactBoolean()
        {
            var audit = Example();
            string[] values = Data(audit.ContactsCsv()).Select(r => r.Split(',')[4]).ToArray();
            Check(values.SequenceEqual(audit.ContactDwells.Select(d => d.Closed ? "true" : "false")), "contact export boolean reflects retained post-start interval law");
        }
        private static void PoleFlags()
        {
            var audit = Example();
            var rows = Data(audit.PolesCsv());
            for (int i = 0; i < rows.Length; i++)
            {
                var fields = rows[i].Split(',');
                Check(fields[3] == (audit.PoleDwells[i].AllOpen ? "true" : "false"), "pole export all-open flag matches closure inventory");
                Check(fields[4] == (audit.PoleDwells[i].Bridged ? "true" : "false"), "pole export bridged flag matches closure inventory");
            }
        }
        private static void PoleRouteList()
        {
            var audit = Example();
            var rows = Data(audit.PolesCsv());
            for (int i = 0; i < rows.Length; i++)
            {
                Check(rows[i].Split(',')[5] == string.Join(";", audit.PoleDwells[i].ClosedRoutes), "pole export uses exact route identities not contact counts");
            }
        }
        private static void InvariantContactNumbers()
        {
            var audit = Example();
            string expected = audit.ContactsCsv();
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
                Check(audit.ContactsCsv() == expected, "Swedish decimal comma cannot corrupt contact CSV columns");
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }
        private static void InvariantPoleNumbers()
        {
            var audit = Example();
            string expected = audit.PolesCsv();
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
                Check(audit.PolesCsv() == expected, "Persian culture cannot alter pole clock representation");
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }
        private static void ReportDisclaimer()
        {
            Check(Example().Report().StartsWith("EXACT CONTACT PLAN DWELL AUDIT (not solved circuit evidence)", StringComparison.Ordinal), "text report labels symbolic schedule evidence honestly");
        }
        private static void ReportDuty()
        {
            string text = Example().Report();
            Check(text.Contains("closing/opening/bounce edges"), "text report discloses event-category counts");
            Check(text.Contains("shortest dwell"), "text report discloses shortest actual planned interval");
            Check(text.Contains("; duty "), "text report labels closed time fraction");
        }
        private static void ReportObservations()
        {
            var audit = Example();
            Check(audit.Observations.All(o => audit.Report().Contains(o)), "text report retains every derived limitation and timing observation");
        }
        private static void RepeatableExports()
        {
            var audit = Example();
            Check(audit.ContactsCsv() == audit.ContactsCsv(), "contact export cannot consume dwell inventory");
            Check(audit.PolesCsv() == audit.PolesCsv(), "pole export cannot consume closure inventory");
            Check(audit.Report() == audit.Report(), "report generation read-only and repeatable");
        }
        private static void EmptyExports()
        {
            var audit = Audit(Plan());
            Check(Data(audit.ContactsCsv()).Length == 2, "empty plan exports two full-horizon rest route dwells");
            Check(Data(audit.PolesCsv()).Length == 1, "empty plan exports one full-horizon pole dwell");
        }
        private static void PortableExports()
        {
            var source = Document();
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            var a = Audit(source.Plan);
            var b = Audit(loaded.Plan);
            Check(a.ContactsCsv() == b.ContactsCsv(), "portable reconstruction preserves exact contact export");
            Check(a.PolesCsv() == b.PolesCsv(), "portable reconstruction preserves exact pole export");
            Check(a.Report() == b.Report(), "portable reconstruction preserves schedule observations");
        }
    }
}
