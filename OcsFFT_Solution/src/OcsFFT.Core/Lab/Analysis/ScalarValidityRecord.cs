using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Lossless optional extension to the legacy paired scalar support fields.</summary>
    public sealed class ScalarValidityRecord
    {
        public required string Quantity { get; set; }
        public required string Unit { get; set; }
        public required double? Minimum { get; set; }
        public required double? Maximum { get; set; }
    }

    internal static class ScalarValidityJson
    {
        internal static ScalarValidityRecord Capture(ParameterSpec value)
        {
            if(value==null) throw new ArgumentNullException(nameof(value));
            if(value.FrequencyValidity!=null)
                throw new ArgumentException("Scalar construction records cannot encode a frequency-dependent parameter.");
            var range=value.Validity;
            if(range==null) return null;
            if(range.Quantity.Length>100 || range.Unit.Length>40)
                throw new ArgumentException("Scalar support labels exceed the portable record budget.");
            return new ScalarValidityRecord
            {
                Quantity=range.Quantity,
                Unit=range.Unit,
                Minimum=range.Min,
                Maximum=range.Max
            };
        }

        internal static void Restore(ParameterSpec value,double? legacyMinimum,double? legacyMaximum,ScalarValidityRecord support)
        {
            if(value==null) throw new ArgumentNullException(nameof(value));
            if(support==null)
            {
                if(legacyMinimum.HasValue!=legacyMaximum.HasValue)
                    throw new ArgumentException("Legacy scalar validity requires a complete pair; open support needs explicit metadata.");
                if(legacyMinimum.HasValue)
                    value.ValidWithin(legacyMinimum,legacyMaximum);
                else
                    value.Validity=null;
                return;
            }
            if(support.Quantity==null || support.Unit==null || support.Quantity.Length>100 || support.Unit.Length>40)
                throw new ArgumentException("Explicit bounded validity quantity and unit required.");
            if(legacyMinimum!=support.Minimum || legacyMaximum!=support.Maximum)
                throw new ArgumentException("Conflicting legacy and explicit scalar support boundaries.");
            value.Validity=new ValidityRange(support.Quantity,support.Unit,support.Minimum,support.Maximum);
        }
    }
}
