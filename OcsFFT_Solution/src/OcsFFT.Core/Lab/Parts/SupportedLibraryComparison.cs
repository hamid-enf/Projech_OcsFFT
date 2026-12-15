using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Independent field comparison, never an interchangeability decision.
    /// Missing values stay missing and incompatible units are not subtracted.
    /// </summary>
    public sealed class SupportedLibraryComparison
    {
        public SupportedLibraryRecord Left { get; }
        public SupportedLibraryRecord Right { get; }
        public IReadOnlyList<LibraryComparisonRow> Rows { get; }
        public int DifferenceCount => Rows.Count(row => row.Relation != "Equal declaration");
        public string Boundary => "Equal declarations do not establish electrical, mechanical or manufacturer equivalence. No values are copied.";

        public SupportedLibraryComparison(SupportedLibraryRecord left, SupportedLibraryRecord right)
        {
            Left = left ?? throw new ArgumentNullException(nameof(left));
            Right = right ?? throw new ArgumentNullException(nameof(right));
            var rows = new List<LibraryComparisonRow>();
            Text(rows, "identity", "Name", left.Name, right.Name);
            Text(rows, "definition", "Supported base", left.Definition, right.Definition);
            Text(rows, "evidence", "Evidence", left.Evidence, right.Evidence);
            Text(rows, "manufacturer", "Manufacturer", left.Manufacturer, right.Manufacturer);
            Text(rows, "number", "Part number", left.PartNumber, right.PartNumber);
            Text(rows, "revision", "Revision", left.Revision, right.Revision);
            Text(rows, "digest", "Definition digest", left.Digest, right.Digest);
            Text(rows, "package", "Package", left.Package, right.Package);
            Text(rows, "style", "Renderer style", left.Footprint.Style.ToString(), right.Footprint.Style.ToString());
            Text(rows, "route", "Placement route", left.PlacementRoute, right.PlacementRoute);
            Geometry(rows, left, right);
            Parameters(rows, left, right);
            Terminals(rows, left, right);
            Evidence(rows, left, right);
            Rows = rows.AsReadOnly();
        }

        private static void Geometry(List<LibraryComparisonRow> rows, SupportedLibraryRecord left, SupportedLibraryRecord right)
        {
            foreach (string key in Union(left.Dimensions.Select(row => row.Key), right.Dimensions.Select(row => row.Key)))
            {
                var a = left.Dimensions.FirstOrDefault(row => row.Key == key);
                var b = right.Dimensions.FirstOrDefault(row => row.Key == key);
                if (a == null || b == null)
                {
                    Missing(rows, "geometry." + key, a?.Name ?? b.Name, a?.Metres.ToString("R", CultureInfo.InvariantCulture),
                        b?.Metres.ToString("R", CultureInfo.InvariantCulture), "m");
                    continue;
                }
                Number(rows, "geometry." + key, a.Name, a.Metres, b.Metres, "m");
            }
        }

        private static void Parameters(List<LibraryComparisonRow> rows, SupportedLibraryRecord left, SupportedLibraryRecord right)
        {
            foreach (string key in Union(left.Quantities.Select(row => row.Key), right.Quantities.Select(row => row.Key)))
            {
                var a = left.Quantities.FirstOrDefault(row => row.Key == key);
                var b = right.Quantities.FirstOrDefault(row => row.Key == key);
                if (a == null || b == null)
                {
                    Missing(rows, "parameter." + key, a?.Name ?? b.Name, a?.Bounds, b?.Bounds, a?.Unit ?? b.Unit);
                    continue;
                }
                if (a.Unit != b.Unit)
                {
                    rows.Add(new LibraryComparisonRow("parameter." + key, a.Name,
                        a.Bounds + " " + a.Unit, b.Bounds + " " + b.Unit, "", "Incompatible declared units", ""));
                    continue;
                }
                Number(rows, "parameter." + key + ".min", a.Name + " minimum", a.Minimum, b.Minimum, a.Unit);
                Number(rows, "parameter." + key + ".typ", a.Name + " nominal", a.Nominal, b.Nominal, a.Unit);
                Number(rows, "parameter." + key + ".max", a.Name + " maximum", a.Maximum, b.Maximum, a.Unit);
                Text(rows, "parameter." + key + ".valueValidity", a.Name + " value validity", a.ValueValidity, b.ValueValidity);
                Text(rows, "parameter." + key + ".frequencyValidity", a.Name + " frequency validity", a.FrequencyValidity, b.FrequencyValidity);
                Text(rows, "parameter." + key + ".origin", a.Name + " provenance kind", a.Origin, b.Origin);
                Text(rows, "parameter." + key + ".reference", a.Name + " reference", a.Reference, b.Reference);
                Text(rows, "parameter." + key + ".locator", a.Name + " locator", a.Locator, b.Locator);
            }
        }

        private static void Terminals(List<LibraryComparisonRow> rows, SupportedLibraryRecord left, SupportedLibraryRecord right)
        {
            foreach (string name in Union(left.Pins.Select(row => row.Name), right.Pins.Select(row => row.Name)))
            {
                var a = left.Pins.FirstOrDefault(row => row.Name == name);
                var b = right.Pins.FirstOrDefault(row => row.Name == name);
                if (a == null || b == null)
                {
                    Missing(rows, "pin." + name, "Named terminal " + name, a?.Type, b?.Type, "");
                    continue;
                }
                Text(rows, "pin." + name + ".type", "Terminal " + name + " type", a.Type, b.Type);
                Number(rows, "pin." + name + ".order", "Terminal " + name + " display order", a.DisplayOrder, b.DisplayOrder, "ordinal");
            }
        }

        private static void Evidence(List<LibraryComparisonRow> rows, SupportedLibraryRecord left, SupportedLibraryRecord right)
        {
            foreach (string subject in Union(left.Sources.Select(row => row.Subject), right.Sources.Select(row => row.Subject)))
            {
                var a = left.Sources.FirstOrDefault(row => row.Subject == subject);
                var b = right.Sources.FirstOrDefault(row => row.Subject == subject);
                if (a == null || b == null)
                    Missing(rows, "source." + subject, subject, a?.Value, b?.Value, "");
                else
                    Text(rows, "source." + subject, subject, a.Value, b.Value);
            }
        }

        private static IEnumerable<string> Union(IEnumerable<string> left, IEnumerable<string> right)
        {
            return left.Concat(right).Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal);
        }

        private static void Text(List<LibraryComparisonRow> rows, string key, string name, string left, string right)
        {
            bool equal = string.Equals(left, right, StringComparison.Ordinal);
            rows.Add(new LibraryComparisonRow(key, name, left ?? "", right ?? "", "",
                equal ? "Equal declaration" : "Different declaration", ""));
        }

        private static void Number(List<LibraryComparisonRow> rows, string key, string name, double left, double right, string unit)
        {
            string delta = "not finite";
            double difference = right - left;
            if (double.IsFinite(difference)) delta = N(difference);
            rows.Add(new LibraryComparisonRow(key, name, N(left), N(right), unit,
                left.Equals(right) ? "Equal declaration" : "Different declaration", delta));
        }

        private static void Missing(List<LibraryComparisonRow> rows, string key, string name, string left, string right, string unit)
        {
            rows.Add(new LibraryComparisonRow(key, name, left ?? "[not declared]", right ?? "[not declared]", unit,
                left == null ? "Missing on left" : "Missing on right", "not comparable"));
        }

        private static string N(double number)
        {
            return number.ToString("R", CultureInfo.InvariantCulture);
        }
    }

    public sealed class LibraryComparisonRow
    {
        public string Key { get; }
        public string Name { get; }
        public string Left { get; }
        public string Right { get; }
        public string Unit { get; }
        public string Relation { get; }
        public string RightMinusLeft { get; }

        internal LibraryComparisonRow(string key, string name, string left, string right,
            string unit, string relation, string delta)
        {
            Key = key;
            Name = name;
            Left = left;
            Right = right;
            Unit = unit;
            Relation = relation;
            RightMinusLeft = delta;
        }
    }
}
