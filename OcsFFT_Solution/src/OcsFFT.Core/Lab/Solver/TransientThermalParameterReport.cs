using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientThermalParameterEvidence
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public string Role { get; }
        public string Name { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Typical { get; }
        public double Maximum { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public string PageOrFigure { get; }
        public string Revision { get; }
        public double? DeclaredUncertaintyPercent { get; }
        internal TransientThermalParameterEvidence(TransientThermalState state,string role,ParameterSpec parameter)
        {
            Owner=state.Owner;
            Primitive=state.Primitive;
            Role=role;
            Name=parameter.Name;
            Unit=parameter.Unit;
            Minimum=parameter.Min;
            Typical=parameter.Typ;
            Maximum=parameter.Max;
            Source=parameter.Provenance.Source;
            Reference=parameter.Provenance.Reference;
            PageOrFigure=parameter.Provenance.PageOrFigure;
            Revision=parameter.Provenance.Revision;
            DeclaredUncertaintyPercent=parameter.Provenance.UncertaintyPct;
        }
    }

    public static class TransientThermalParameterReport
    {
        public const string Interpretation="Per-parameter declared provenance, not a coupled uncertainty calculation, certification or independent validation of mounting/material values. Min/typ/max and stated uncertainty are source attributes; this solver update uses typical values and does not propagate a statistical confidence interval or all-corners temperature envelope. Ambient is an explicit binding setting; its own metrology uncertainty is not inferred. A temperature ceiling is a model validity limit, not a calibrated damage threshold.";

        public static IReadOnlyList<TransientThermalParameterEvidence> Rows(IReadOnlyList<TransientThermalState> states)
        {
            if(states==null) throw new ArgumentNullException(nameof(states));
            var rows=new List<TransientThermalParameterEvidence>(states.Count*5);
            foreach(var state in states)
            {
                if(state==null) throw new ArgumentException("Thermal parameter inventory cannot contain null mass states.");
                rows.Add(new TransientThermalParameterEvidence(state,"nominal_electrical_resistance",state.NominalResistance));
                rows.Add(new TransientThermalParameterEvidence(state,"linear_temperature_coefficient",state.Tcr));
                rows.Add(new TransientThermalParameterEvidence(state,"mass_to_ambient_thermal_resistance",state.ThermalResistance));
                rows.Add(new TransientThermalParameterEvidence(state,"lumped_thermal_capacity",state.ThermalCapacity));
                rows.Add(new TransientThermalParameterEvidence(state,"model_temperature_ceiling",state.ModelTemperatureCeiling));
            }
            return rows.AsReadOnly();
        }

        public static string ToCsv(IReadOnlyList<TransientThermalState> states)
        {
            var csv=new StringBuilder("owner,primitive,parameter_role,name,unit,min,typ,max,source_kind,reference,page_or_figure,revision,declared_uncertainty_percent\n");
            foreach(var row in Rows(states))
            {
                csv.Append(Cell(row.Owner.Value)).Append(',').Append(Cell(row.Primitive.Value)).Append(',').Append(Cell(row.Role)).Append(',')
                    .Append(Cell(row.Name)).Append(',').Append(Cell(row.Unit)).Append(',').Append(N(row.Minimum)).Append(',')
                    .Append(N(row.Typical)).Append(',').Append(N(row.Maximum)).Append(',').Append(row.Source).Append(',')
                    .Append(Cell(row.Reference)).Append(',').Append(Cell(row.PageOrFigure)).Append(',').Append(Cell(row.Revision)).Append(',')
                    .AppendLine(row.DeclaredUncertaintyPercent.HasValue?N(row.DeclaredUncertaintyPercent.Value):"");
            }
            return csv.ToString();
        }

        public static string DescribeSources(IReadOnlyList<TransientThermalState> states)
        {
            var counts=new Dictionary<SourceKind,int>();
            foreach(var row in Rows(states))
            {
                counts.TryGetValue(row.Source,out int before);
                counts[row.Source]=before+1;
            }
            var text=new StringBuilder("Declared thermal/electrical parameter source counts: ");
            foreach(SourceKind source in Enum.GetValues(typeof(SourceKind)))
                if(counts.TryGetValue(source,out int count)) text.Append(source).Append('=').Append(count).Append(' ');
            text.AppendLine();
            text.AppendLine(Interpretation);
            return text.ToString();
        }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }
        private static string N(double value) { return value.ToString("R",CultureInfo.InvariantCulture); }
    }
}
