// =====================================================================
// AmbientConditions — the PROJECT-WIDE temperature and humidity.
//
// Why this type exists: the lab's contract is that simulation follows
// REAL physics with real datasheet parameters, and every datasheet
// states the conditions its numbers assume (typical: 25 °C). One
// ambient per document — never per part — so a sheet can never disagree
// with itself: every placed component lives AT these conditions, the
// netlist echoes them (.temp + an honest comment), and the simulation
// engine must consume them. Humidity has no standard SPICE directive;
// it is recorded in the deck as a comment until the engine grows a
// model for it (leakage, insulation), and it is NEVER silently dropped.
//
// Defaults: temperature 25 °C — the datasheet standard reference
// point; humidity 50 %RH — the standard reference atmosphere average
// (ISO/ISA standard atmosphere: 25 °C, 50 %RH).
// =====================================================================

using System.Collections.Generic;

namespace Enf.OcsFFT.Core.PowerLab
{
    public sealed class AmbientConditions
    {
        /// <summary>The datasheet standard reference temperature (°C).</summary>
        public const double StandardTemperatureC = 25.0;
        /// <summary>The standard reference atmosphere average (%RH).</summary>
        public const double StandardHumidityPercent = 50.0;

        /// <summary>Coldest temperature the component models still claim.</summary>
        public const double MinTemperatureC = -55.0;
        /// <summary>Hottest temperature the component models still claim.</summary>
        public const double MaxTemperatureC = 150.0;
        /// <summary>Driest air (%RH).</summary>
        public const double MinHumidityPercent = 0.0;
        /// <summary>Saturated air (%RH).</summary>
        public const double MaxHumidityPercent = 100.0;

        public double TemperatureC { get; set; }
        public double HumidityPercent { get; set; }

        public AmbientConditions()
        {
            TemperatureC = StandardTemperatureC;
            HumidityPercent = StandardHumidityPercent;
        }

        public static AmbientConditions CreateStandard()
        {
            return new AmbientConditions();
        }

        public static bool IsValidTemperature(double c)
        {
            // NaN fails both comparisons on its own — no special case.
            return c >= MinTemperatureC && c <= MaxTemperatureC;
        }

        public static bool IsValidHumidity(double percent)
        {
            return percent >= MinHumidityPercent && percent <= MaxHumidityPercent;
        }

        /// <summary>Human-readable problems; empty = usable. The netlist
        /// builder refuses to echo an ambient that fails this — a warning
        /// instead of a plausible-looking lie.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (!IsValidTemperature(TemperatureC))
            {
                errors.Add("temperature "
                    + PowerLabGeometry.FormatSpice(TemperatureC)
                    + " C is outside the model-supported range "
                    + PowerLabGeometry.FormatSpice(MinTemperatureC) + ".."
                    + PowerLabGeometry.FormatSpice(MaxTemperatureC) + " C");
            }
            if (!IsValidHumidity(HumidityPercent))
            {
                errors.Add("humidity "
                    + PowerLabGeometry.FormatSpice(HumidityPercent)
                    + " %RH is outside "
                    + PowerLabGeometry.FormatSpice(MinHumidityPercent) + ".."
                    + PowerLabGeometry.FormatSpice(MaxHumidityPercent) + " %RH");
            }
            return errors;
        }
    }
}
