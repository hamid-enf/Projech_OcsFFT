using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Read-only metadata for an existing model's editable input.</summary>
    public sealed class RetainedParameterField
    {
        public string Path { get; }
        public string Group { get; }
        public string Key { get; }
        public string Unit { get; }
        public string Meaning { get; }
        public double Value { get; }
        public double? Minimum { get; }
        public double? Maximum { get; }
        public string Evidence { get; }
        public bool HasRestrictedValidity { get; }
        public string LimitsText { get; }
        public string ValueText => Value.ToString("G17", CultureInfo.InvariantCulture);

        internal RetainedParameterField(
            string group,
            ParameterSpec parameter,
            double? minimum,
            double? maximum,
            string meaning)
        {
            if (string.IsNullOrWhiteSpace(group) || parameter == null)
                throw new ArgumentException("A named parameter group and original parameter are required.");
            Group = group;
            Key = parameter.Name;
            Path = group + "/" + Key;
            Unit = parameter.Unit;
            Meaning = meaning;
            Value = parameter.Typ;
            HasRestrictedValidity = parameter.Validity != null || parameter.FrequencyValidity != null;
            Minimum = parameter.Validity?.Min is double lo ? Math.Max(minimum ?? lo, lo) : minimum;
            Maximum = parameter.Validity?.Max is double hi ? Math.Min(maximum ?? hi, hi) : maximum;
            Evidence = parameter.Provenance.Source + " · " + parameter.Provenance.Reference;
            LimitsText = (Minimum?.ToString("G6", CultureInfo.InvariantCulture) ?? "model validated")
                + " .. " + (Maximum?.ToString("G6", CultureInfo.InvariantCulture) ?? "model validated");
        }

        internal void Require(double value)
        {
            if (HasRestrictedValidity && value != Value)
                throw new ArgumentException(Key + " carries a retained validity restriction. Use the advanced record to preserve and explicitly review that restriction; the simple editor will not discard it.");
            if (!double.IsFinite(value))
                throw new ArgumentException("Enter a finite value for " + Key + ".");
            if (Minimum.HasValue && value < Minimum.Value)
                throw new ArgumentException(Key + " is below the existing model minimum: " + LimitsText + " " + Unit);
            if (Maximum.HasValue && value > Maximum.Value)
                throw new ArgumentException(Key + " is above the existing model maximum: " + LimitsText + " " + Unit);
        }
    }

    public sealed class RetainedParameterChange
    {
        public string Path { get; }
        public double Value { get; }

        public RetainedParameterChange(string path, double value)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length > 200 || !double.IsFinite(value))
                throw new ArgumentException("A named original parameter and finite replacement are required.");
            Path = path;
            Value = value;
        }
    }

    public sealed class RetainedParameterDifference
    {
        public string Path { get; }
        public string Unit { get; }
        public double Before { get; }
        public double After { get; }

        internal RetainedParameterDifference(RetainedParameterField before, double after)
        {
            Path = before.Path;
            Unit = before.Unit;
            Before = before.Value;
            After = after;
        }

        public override string ToString()
        {
            return Path + ": " + Before.ToString("G9", CultureInfo.InvariantCulture)
                + " → " + After.ToString("G9", CultureInfo.InvariantCulture) + " " + Unit;
        }
    }
}
