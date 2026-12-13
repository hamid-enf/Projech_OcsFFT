using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FilmRollSensitivityRow
    {
        public string Parameter { get; internal set; }
        public string Unit { get; internal set; }
        public double Setting { get; internal set; }
        public double ProposedHalfStep { get; internal set; }
        public double? CapacitanceDerivativePerSiUnit { get; internal set; }
        public double? ResistanceDerivativePerSiUnit { get; internal set; }
        public double? CapacitanceElasticity { get; internal set; }
        public double? ResistanceElasticity { get; internal set; }
        public string Interpretation { get; internal set; }
    }
    /// <summary>Local separate-design changes at fixed remaining settings.
    /// A legal finite difference is not a tolerance or a material uncertainty.</summary>
    public sealed class FilmRollSensitivity
    {
        public IReadOnlyList<FilmRollSensitivityRow> Rows { get; }
        private FilmRollSensitivity(FilmRollModel model,PartFootprint footprint)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint);
            var rows=new List<FilmRollSensitivityRow>();
            var provenance=new Provenance(SourceKind.UserDefined,"Conditional local foil/film design perturbation; original circuit unchanged and no statistical tolerance inferred");
            foreach(string key in FilmRollModel.Keys)
            {
                if(key=="turns") continue;
                double value=model[key].Typ;
                double step=Math.Max(Math.Abs(value)*1e-5,key=="terminationResistance"?1e-8:1e-15);
                var row=new FilmRollSensitivityRow
                {
                    Parameter=key,
                    Unit=FilmRollModel.Unit(key),
                    Setting=value,
                    ProposedHalfStep=step
                };
                try
                {
                    var minus=model.With(key,value-step,provenance);
                    var plus=model.With(key,value+step,provenance);
                    minus.ValidatePackage(footprint);
                    plus.ValidatePackage(footprint);
                    double dc=(plus.CapacitanceFarads()-minus.CapacitanceFarads())/(2*step);
                    double dr=(plus.ResistanceOhms()-minus.ResistanceOhms())/(2*step);
                    if(!double.IsFinite(dc)||!double.IsFinite(dr)) throw new InvalidOperationException("Nonfinite finite-difference output.");
                    row.CapacitanceDerivativePerSiUnit=dc;
                    row.ResistanceDerivativePerSiUnit=dr;
                    row.CapacitanceElasticity=dc*value/model.CapacitanceFarads();
                    row.ResistanceElasticity=dr*value/model.ResistanceOhms();
                    row.Interpretation=key=="maximumFrequency"
                        ?"Use-interval setting, not an independent C/R material coefficient; zero local C/R derivative does not remove its validity boundary"
                        :"Centered numerical design difference at fixed remaining settings, with package/local-field/RC/frequency guards; not a manufactured-part tolerance";
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    row.Interpretation="No legal centered local design difference: "+ex.Message;
                }
                rows.Add(row);
            }
            Rows=rows.AsReadOnly();
        }
        public static FilmRollSensitivity Inspect(FilmRollModel model,PartFootprint footprint)
        {
            return new FilmRollSensitivity(model,footprint);
        }
        public string Csv()
        {
            var text=new StringBuilder("# independent local design differences; not a tolerance distribution\nparameter,unit,setting,half_step,dC_per_SI,dR_per_SI,C_elasticity,R_elasticity,interpretation\n");
            foreach(var row in Rows)
                text.Append(row.Parameter).Append(',').Append(row.Unit).Append(',').Append(N(row.Setting)).Append(',').Append(N(row.ProposedHalfStep)).Append(',')
                    .Append(Optional(row.CapacitanceDerivativePerSiUnit)).Append(',').Append(Optional(row.ResistanceDerivativePerSiUnit)).Append(',')
                    .Append(Optional(row.CapacitanceElasticity)).Append(',').Append(Optional(row.ResistanceElasticity)).Append(',').Append('"').Append(row.Interpretation.Replace("\"","\"\"")).AppendLine("\"");
            return text.ToString();
        }
        private static string Optional(double? value) => value.HasValue?N(value.Value):"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
