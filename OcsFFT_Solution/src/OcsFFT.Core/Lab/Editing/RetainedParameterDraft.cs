using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>One isolated optional editor draft, independent of any WPF control.</summary>
    public sealed class RetainedParameterDraft
    {
        private readonly AssemblyComponent _original;
        private readonly Dictionary<string, string> _text;
        private readonly Dictionary<string, RetainedParameterField> _fields;
        public IReadOnlyList<RetainedParameterField> Fields { get; }
        public string Reference { get; set; } = "";
        public string UncertaintyText { get; set; } = "";
        public bool IsDirty => Fields.Any(parameter => _text[parameter.Path] != parameter.ValueText);

        public RetainedParameterDraft(AssemblyComponent original)
        {
            if (original == null)
                throw new ArgumentNullException(nameof(original));
            _original = PhysicalAssemblyJson.ReadComponentConstruction(
                PhysicalAssemblyJson.WriteComponentConstruction(original));
            Fields = RetainedParameterEditor.Fields(_original);
            _fields = Fields.ToDictionary(field => field.Path, StringComparer.Ordinal);
            _text = Fields.ToDictionary(field => field.Path, field => field.ValueText, StringComparer.Ordinal);
        }

        public string Text(string path)
        {
            Require(path);
            return _text[path];
        }

        public void SetText(string path, string text)
        {
            Require(path);
            if (text == null || text.Length > 120)
                throw new ArgumentException("A bounded numeric field is required.");
            _text[path] = text;
        }

        public void Reset(string path)
        {
            var field = Require(path);
            _text[path] = field.ValueText;
        }

        public void ResetAll()
        {
            foreach (var field in Fields)
                Reset(field.Path);
            Reference = "";
            UncertaintyText = "";
        }

        public IReadOnlyList<RetainedParameterField> Search(string query, bool changedOnly = false)
        {
            if (query != null && query.Length > 400)
                throw new ArgumentException("Search is limited to 400 characters.");
            var words = (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return Array.AsReadOnly(Fields.Where(field =>
                (!changedOnly || _text[field.Path] != field.ValueText)
                && words.All(word => Contains(field.Group, word) || Contains(field.Key, word)
                    || Contains(field.Meaning, word) || Contains(field.Unit, word))).ToArray());
        }

        public IReadOnlyList<RetainedParameterChange> Changes()
        {
            var result = new List<RetainedParameterChange>();
            foreach (var field in Fields)
            {
                if (!RetainedEngineeringNumber.TryParse(_text[field.Path], field.Unit, out double value, out string error))
                    throw new ArgumentException(field.Group + " / " + field.Key + ": " + error);
                field.Require(value);
                if (value != field.Value)
                    result.Add(new RetainedParameterChange(field.Path, value));
            }
            return result.AsReadOnly();
        }

        public IReadOnlyList<RetainedParameterDifference> Differences()
        {
            return RetainedParameterEditor.Differences(_original, Changes());
        }

        public AssemblyComponent Commit()
        {
            double? uncertainty = null;
            if (!string.IsNullOrWhiteSpace(UncertaintyText))
            {
                if (UncertaintyText.Length > 120 || !double.TryParse(UncertaintyText, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                    || !double.IsFinite(parsed) || parsed < 0 || parsed > 100)
                    throw new ArgumentException("Enter uncertainty as a plain percentage between zero and 100, or leave it blank.");
                uncertainty = parsed;
            }
            return RetainedParameterEditor.Apply(_original, Changes(), Reference, uncertainty);
        }

        public string ValidationError(string path)
        {
            var field = Require(path);
            if (!RetainedEngineeringNumber.TryParse(_text[path], field.Unit, out double value, out string error))
                return error;
            try
            {
                field.Require(value);
                return "";
            }
            catch (ArgumentException ex)
            {
                return ex.Message;
            }
        }

        private RetainedParameterField Require(string path)
        {
            if (path == null || !_fields.TryGetValue(path, out var field))
                throw new ArgumentException("Choose an existing model field.");
            return field;
        }

        private static bool Contains(string haystack, string needle)
        {
            return haystack?.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    /// <summary>
    /// Deliberately small dimensional parser for this editor. An explicit suffix
    /// must match the original unit. It does not guess capacitance from a key or
    /// treat a typed voltage as a resistance. Blank means missing, never zero.
    /// </summary>
    public static class RetainedEngineeringNumber
    {
        public static bool TryParse(string text, string unit, out double value, out string error)
        {
            value = 0;
            error = "";
            if (text == null || text.Length > 120 || string.IsNullOrWhiteSpace(text))
                return Fail("Enter a finite number; empty does not mean zero.", out error);
            if (unit == null)
                return Fail("The original model unit is missing.", out error);
            string candidate = text.Trim();
            if (candidate.Contains(','))
                return Fail("Use a decimal point and no thousands separator, for example 4.7k.", out error);
            if (double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return Representable(value, candidate, out error);
            string suffix = unit == "ohm" && candidate.EndsWith("Ω", StringComparison.Ordinal)
                ? "Ω" : unit;
            bool explicitUnit = suffix.Length > 0 && suffix != "1"
                && candidate.EndsWith(suffix, StringComparison.Ordinal);
            if (explicitUnit)
                candidate = candidate.Substring(0, candidate.Length - suffix.Length).TrimEnd();
            if (candidate.Length == 0)
                return Fail("A unit alone is not a value.", out error);
            if (double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return Representable(value, candidate, out error);
            char prefix = candidate[candidate.Length - 1];
            if (!Multiplier(prefix, out double multiplier))
                return Fail("Expected a number in " + unit + "; optional SI prefix p, n, u, µ, m, k, M, or G.", out error);
            string number = candidate.Substring(0, candidate.Length - 1).TrimEnd();
            if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double scalar))
                return Fail("Use forms such as 4.7k or 100n, not an expression or an embedded unit.", out error);
            value = scalar * multiplier;
            return Representable(value, number, out error);
        }

        private static bool Representable(double value, string number, out string error)
        {
            if (!Finite(value, out error))
                return false;
            if (value != 0)
                return true;
            // Double.TryParse rounds tiny nonzero significands to zero. A
            // coefficient editor must not turn that into a deliberate zero.
            foreach (char digit in number)
            {
                if (digit == 'e' || digit == 'E')
                    break;
                if (digit >= '1' && digit <= '9')
                    return Fail("Nonzero input is below the representable numeric range; zero must be explicit.", out error);
            }
            return true;
        }

        private static bool Finite(double value, out string error)
        {
            error = double.IsFinite(value) ? "" : "The value must be finite and within numeric range.";
            return error.Length == 0;
        }

        private static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }

        private static bool Multiplier(char prefix, out double multiplier)
        {
            multiplier = prefix switch
            {
                'p' => 1e-12,
                'n' => 1e-9,
                'u' => 1e-6,
                'µ' => 1e-6,
                'μ' => 1e-6,
                'm' => 1e-3,
                'k' => 1e3,
                'M' => 1e6,
                'G' => 1e9,
                _ => double.NaN
            };
            return double.IsFinite(multiplier);
        }
    }
}
