using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Retains specialized model descriptions without flattening them into a generic R/C/L label.</summary>
    public static class LibraryModelNarrative
    {
        public static string Describe(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            var value = record.Source == null ? record.Template.NewValue() : record.Source.CreateValue();
            text.AppendLine("RETAINED MODEL NARRATIVE — NO SOLVER EXECUTION");
            text.AppendLine(record.Name);
            text.AppendLine(record.ModelBoundary);
            text.AppendLine();
            if (record.Source != null)
            {
                text.AppendLine(record.Source.Describe(value));
            }
            else if (value.Potentiometer != null)
            {
                text.AppendLine(value.Potentiometer.Describe());
            }
            else if (value.Magnetic != null)
            {
                text.AppendLine(value.Magnetic.Describe());
            }
            else if (!record.Template.IsSource)
            {
                text.AppendLine(DiscretePartSelection.Describe(record.Template));
            }
            else
            {
                text.AppendLine("Existing independent source template. The source configuration controls remain the authority for the retained waveform and limits.");
            }
            if (value.Junction != null)
            {
                text.AppendLine();
                text.AppendLine("DECLARED JUNCTION EXTENSION");
                text.AppendLine(value.Junction.Describe());
            }
            text.AppendLine();
            text.AppendLine("PARAMETER VALUE AND FREQUENCY VALIDITY DECLARATIONS");
            Parameter(text, "primary", value.Primary);
            Parameter(text, "source / junction emission", value.Source);
            Parameter(text, "series resistance", value.SeriesResistance);
            if (value.Passive != null)
            {
                foreach (string key in PassiveModel.Keys)
                    Parameter(text, "passive." + key, value.Passive[key]);
            }
            text.AppendLine("A missing validity declaration is not an unlimited frequency, temperature, voltage or power rating.");
            text.AppendLine("Model narrative, geometry and evidence remain separate; none of them alone qualifies a manufacturer ordering code.");
            return text.ToString();
        }

        private static void Parameter(StringBuilder text, string key, ParameterSpec spec)
        {
            if (spec == null) return;
            text.AppendLine();
            text.Append(key).Append(" / ").Append(spec.Name).Append(" [").Append(spec.Unit).AppendLine("]");
            text.Append("Value validity: ").AppendLine(Range(spec.Validity));
            text.Append("Frequency validity: ").AppendLine(Range(spec.FrequencyValidity));
            text.Append("Provenance: ").AppendLine(spec.Provenance.ToString());
        }

        public static string Range(ValidityRange range)
        {
            if (range == null) return "not declared";
            return range.Quantity + " [" + (range.Min.HasValue ? N(range.Min.Value) : "no declared lower bound")
                + ", " + (range.Max.HasValue ? N(range.Max.Value) : "no declared upper bound") + "] " + range.Unit;
        }

        private static string N(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
