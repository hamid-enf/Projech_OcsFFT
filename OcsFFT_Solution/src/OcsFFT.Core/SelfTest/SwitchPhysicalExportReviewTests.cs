using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPhysicalExportReviewTests
    {
        public static void Run()
        {
            Header();
            Preamble();
            Rows();
            Fields();
            Identities();
            Poles();
            Roles();
            Lengths();
            Diameters();
            Neighbors();
            Gaps();
            InvariantCsv();
            InvariantReport();
            BodyDisclosure();
            GapDisclosure();
            EvidenceDisclosure();
            MultiPoleRows();
            MultiThrowRows();
            ReadOnlyExport();
        }
        private static SwitchPhysicalInspection Example(int poles = 1, int positions = 2)
        {
            return new SwitchPhysicalInspection(SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, poles, positions));
        }
        private static string[][] FieldsOf(SwitchPhysicalInspection inspection)
        {
            return inspection.Csv().Split('\n').Select(s => s.TrimEnd('\r'))
                .Where(s => s.Length > 0 && !s.StartsWith("#", StringComparison.Ordinal))
                .Skip(1).Select(s => s.Split(',')).ToArray();
        }
        private static void Header()
        {
            string csv = Example().Csv();
            Check(csv.Contains("terminal,pole,role,exposed_length_m,diameter_m,nearest_terminal,endpoint_gap_m"), "physical export units explicitly metres");
            Check(!csv.Contains("ratings"), "physical export cannot publish inferred electrical ratings");
        }
        private static void Preamble()
        {
            string csv = Example().Csv();
            Check(csv.StartsWith("# Explicit endpoint geometry only", StringComparison.Ordinal), "physical export labels endpoint-only scope");
            Check(csv.Contains("not an insulation qualification"), "physical export refuses clearance certification implication");
        }
        private static void Rows()
        {
            var inspection = Example();
            Check(FieldsOf(inspection).Length == inspection.Terminals.Count, "one physical export row per retained inspection terminal");
            Check(FieldsOf(inspection).Length == 3, "default two-way body exports three terminals not two");
        }
        private static void Fields()
        {
            var rows = FieldsOf(Example());
            Check(rows.All(r => r.Length == 7), "all physical rows contain seven defined fields");
            Check(rows.SelectMany(r => r).All(s => !s.Contains("NaN") && !s.Contains("Infinity")), "physical export contains finite observations only");
        }
        private static void Identities()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            Check(rows.Select(r => r[0]).SequenceEqual(inspection.Terminals.Select(t => t.TerminalId)), "physical CSV uses exact terminal ids in retained order");
            Check(rows.Select(r => r[0]).Distinct().Count() == rows.Length, "physical CSV cannot duplicate terminal rows");
        }
        private static void Poles()
        {
            var inspection = Example(3);
            var rows = FieldsOf(inspection);
            Check(rows.Select(r => int.Parse(r[1], CultureInfo.InvariantCulture)).SequenceEqual(inspection.Terminals.Select(t => t.Pole)), "physical CSV pole attribution exact");
            Check(rows.Any(r => r[1] == "2"), "physical CSV retains last independent pole");
        }
        private static void Roles()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            Check(rows.Select(r => r[2]).SequenceEqual(inspection.Terminals.Select(t => t.ElectricalRole)), "physical CSV electrical role text exact");
            Check(rows.Count(r => r[2] == "common") == 1, "physical export cannot relabel all terminals as throws");
        }
        private static void Lengths()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            for (int i = 0; i < rows.Length; i++)
            {
                Check(double.Parse(rows[i][3], CultureInfo.InvariantCulture) == inspection.Terminals[i].ExposedLengthMetres, "physical CSV length roundtrips exact measured endpoint distance");
                Check(double.Parse(rows[i][3], CultureInfo.InvariantCulture) > 0, "exported exposed length positive");
            }
        }
        private static void Diameters()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            for (int i = 0; i < rows.Length; i++)
            {
                Check(double.Parse(rows[i][4], CultureInfo.InvariantCulture) == inspection.Terminals[i].DiameterMetres, "physical CSV diameter roundtrips exact retained value");
                Check(rows[i][4].Contains("."), "submetre diameter represented with invariant decimal point");
            }
        }
        private static void Neighbors()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            Check(rows.Select(r => r[5]).SequenceEqual(inspection.Terminals.Select(t => t.NearestTerminalId)), "physical CSV nearest-neighbor attribution exact");
            Check(rows.All(r => r[0] != r[5]), "physical CSV neighbor cannot point to same terminal");
        }
        private static void Gaps()
        {
            var inspection = Example();
            var rows = FieldsOf(inspection);
            for (int i = 0; i < rows.Length; i++)
            {
                Check(double.Parse(rows[i][6], CultureInfo.InvariantCulture) == inspection.Terminals[i].NearestEndpointGapMetres, "physical CSV gap roundtrips exact endpoint estimate");
                Check(double.Parse(rows[i][6], CultureInfo.InvariantCulture) > 0, "factory endpoint gaps positive in exported units");
            }
        }
        private static void InvariantCsv()
        {
            var inspection = Example();
            string expected = inspection.Csv();
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
                Check(inspection.Csv() == expected, "physical CSV independent of Swedish comma decimal culture");
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }
        private static void InvariantReport()
        {
            var inspection = Example();
            string expected = inspection.Report();
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
                Check(inspection.Report() == expected, "physical report numeric observations invariant under Persian culture");
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }
        private static void BodyDisclosure()
        {
            string text = Example().Report();
            Check(text.Contains("Body bounding-box volume"), "physical report names actual volume observable");
            Check(text.Contains("m^3"), "body volume unit explicit cubic metres");
            Check(text.Contains("not material volume, mass or displaced fluid"), "body volume has no inferred material or mass claim");
        }
        private static void GapDisclosure()
        {
            string text = Example().Report();
            Check(text.Contains("endpoint-sphere estimate"), "report explains actual nearest-gap approximation");
            Check(text.Contains("creepage, clearance or insulation rating"), "report explicitly excludes safety insulation interpretation");
        }
        private static void EvidenceDisclosure()
        {
            var inspection = Example();
            Check(inspection.Report().Contains(inspection.ProvenanceText), "report retains complete body provenance");
            Check(inspection.Report().Contains("illustrative"), "report cannot upgrade rendered internal contacts to measured geometry");
        }
        private static void MultiPoleRows()
        {
            var inspection = Example(8);
            var rows = FieldsOf(inspection);
            Check(rows.Length == 24, "eight two-way poles export twenty-four explicit terminals");
            Check(rows.Count(r => r[2] == "common") == 8, "eight poles export eight independent commons");
        }
        private static void MultiThrowRows()
        {
            var inspection = Example(1, 8);
            var rows = FieldsOf(inspection);
            Check(rows.Length == 9, "eight-way selector exports all throws and common");
            Check(rows.Any(r => r[2] == "throw 7"), "physical CSV retains final indexed throw");
        }
        private static void ReadOnlyExport()
        {
            var source = Document();
            string before = source.ToJson();
            var inspection = new SwitchPhysicalInspection(source.Assembly);
            inspection.Csv();
            inspection.Report();
            Check(source.ToJson() == before, "physical text and CSV exports cannot mutate portable authority");
        }
    }
}
