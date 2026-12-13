using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteParameterDifference
    {
        public string Path { get; }
        public string DeclaredUnit { get; }
        public string CurrentUnit { get; }
        public double? DeclaredMinimum { get; }
        public double? DeclaredNominal { get; }
        public double? DeclaredMaximum { get; }
        public double? CurrentMinimum { get; }
        public double? CurrentNominal { get; }
        public double? CurrentMaximum { get; }
        public bool Matches { get; }
        public double? NominalDifference { get; }
        public double? RelativeDifference { get; }
        internal DiscreteParameterDifference(string path,ParameterSpec declared,ParameterSpec current)
        {
            Path=path;
            DeclaredUnit=declared?.Unit;
            CurrentUnit=current?.Unit;
            DeclaredMinimum=declared?.Min;
            DeclaredNominal=declared?.Typ;
            DeclaredMaximum=declared?.Max;
            CurrentMinimum=current?.Min;
            CurrentNominal=current?.Typ;
            CurrentMaximum=current?.Max;
            Matches=DeclaredUnit==CurrentUnit&&DeclaredMinimum==CurrentMinimum
                &&DeclaredNominal==CurrentNominal&&DeclaredMaximum==CurrentMaximum;
            if(declared==null||current==null||declared.Unit!=current.Unit) return;
            double delta=current.Typ-declared.Typ;
            if(double.IsFinite(delta)) NominalDifference=delta;
            if(declared.Typ==0||!NominalDifference.HasValue) return;
            double relative=delta/Math.Abs(declared.Typ);
            if(double.IsFinite(relative)) RelativeDifference=relative;
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append(Path).Append(Matches?": unchanged":": MODIFIED");
            text.Append("; declared [").Append(N(DeclaredMinimum)).Append(", ").Append(N(DeclaredNominal)).Append(", ").Append(N(DeclaredMaximum)).Append("] ").Append(DeclaredUnit??"absent");
            text.Append("; current [").Append(N(CurrentMinimum)).Append(", ").Append(N(CurrentNominal)).Append(", ").Append(N(CurrentMaximum)).Append("] ").Append(CurrentUnit??"absent");
            if(NominalDifference.HasValue) text.Append("; nominal delta ").Append(N(NominalDifference));
            if(RelativeDifference.HasValue) text.Append("; relative delta ").Append(N(RelativeDifference));
            return text.ToString();
        }
        private static string N(double? number)
        {
            return number.HasValue?number.Value.ToString("G17",CultureInfo.InvariantCulture):"absent";
        }
    }

    /// <summary>Numeric/law comparison only. Provenance labels never upgrade a
    /// changed coefficient to a manufacturer value, even if it is in tolerance.</summary>
    public sealed class DiscreteSourceComparison
    {
        public string Identity { get; }
        public IReadOnlyList<DiscreteParameterDifference> Parameters { get; }
        public IReadOnlyList<string> LawDifferences { get; }
        public bool Matches { get; }
        public int ChangedParameterCount { get; }
        public bool CurrentNominalWithinDeclaredPrimaryBounds { get; }
        private DiscreteSourceComparison(DiscreteSourceDefinition definition,PartValue current)
        {
            if(definition==null||current==null) throw new ArgumentNullException();
            Identity=definition.Identity;
            var declared=definition.CreateValue();
            var parameters=new List<DiscreteParameterDifference>();
            var laws=new List<string>();
            parameters.Add(new DiscreteParameterDifference("primary",declared.Primary,current.Primary));
            parameters.Add(new DiscreteParameterDifference("junction/emission",declared.Source,current.Source));
            parameters.Add(new DiscreteParameterDifference("junction/seriesResistance",declared.SeriesResistance,current.SeriesResistance));
            if(declared.Passive!=null||current.Passive!=null)
            {
                foreach(string key in PassiveModel.Keys)
                    parameters.Add(new DiscreteParameterDifference("passive/"+key,declared.Passive?[key],current.Passive?[key]));
                Compare(laws,"passive model presence",declared.Passive!=null,current.Passive!=null);
                if(declared.Passive!=null&&current.Passive!=null)
                {
                    if(declared.Passive.Kind!=current.Passive.Kind) laws.Add("Passive element kind changed");
                    Compare(laws,"explicit ideal equivalent",declared.Passive.Ideal,current.Passive.Ideal);
                    Compare(laws,"leakage across primary",declared.Passive.LeakageAcrossPrimary,current.Passive.LeakageAcrossPrimary);
                    Compare(laws,"self-heating law",declared.Passive.Thermal!=null,current.Passive.Thermal!=null);
                    Compare(laws,"ambient temperature law",declared.Passive.Temperature!=null,current.Passive.Temperature!=null);
                    Compare(laws,"nonlinear storage law",declared.Passive.NonlinearStorage!=null,current.Passive.NonlinearStorage!=null);
                }
            }
            if(definition.Network!=null)
            {
                foreach(var parameter in definition.Network.Parameters(definition.NetworkProvenance()))
                    parameters.Add(new DiscreteParameterDifference("native/"+parameter.Name,parameter,parameter));
                if(!definition.HasOriginalElectricalValues(current)) laws.Add("Literal native topology refuses modified nominal label/legacy law; no source-network scaling is inferred");
            }
            int changed=0;
            foreach(var parameter in parameters) if(!parameter.Matches) changed++;
            ChangedParameterCount=changed;
            Matches=changed==0&&laws.Count==0;
            CurrentNominalWithinDeclaredPrimaryBounds=current.Primary!=null&&current.Primary.Unit==declared.Primary.Unit
                &&current.Primary.Typ>=declared.Primary.Min&&current.Primary.Typ<=declared.Primary.Max;
            Parameters=new ReadOnlyCollection<DiscreteParameterDifference>(parameters);
            LawDifferences=laws.AsReadOnly();
        }
        private static void Compare(List<string> differences,string label,bool declared,bool current)
        {
            if(declared!=current) differences.Add(label+": declared "+declared+", current "+current);
        }
        public static DiscreteSourceComparison Inspect(PartValue current)
        {
            if(current?.SourceDefinition==null) throw new ArgumentException("A source-bound current value is required for comparison.");
            return new DiscreteSourceComparison(current.SourceDefinition,current);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("CURRENT MODEL VERSUS DECLARED SOURCE EXTRACTION");
            text.AppendLine(Identity);
            text.AppendLine(Matches?"Numeric coefficients and supported law selection match the declared extraction.":"MODIFIED: current numeric coefficients or law selection differ from the declared extraction.");
            text.Append("Changed parameter records: ").AppendLine(ChangedParameterCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine(CurrentNominalWithinDeclaredPrimaryBounds?"Current nominal lies within the declared primary numeric bounds. This alone does NOT establish model equivalence or device validity.":"Current nominal is absent, has another unit, or lies outside the declared primary bounds.");
            foreach(var parameter in Parameters) text.AppendLine(parameter.Describe());
            foreach(string difference in LawDifferences) text.Append("LAW CHANGE: ").AppendLine(difference);
            text.AppendLine("Bounds are supplied extraction data, not automatically operating limits. Deltas are arithmetic, not error estimates, calibration results or tolerance propagation.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("path,declared_unit,current_unit,declared_min,declared_typ,declared_max,current_min,current_typ,current_max,matches,nominal_delta,relative_delta\r\n");
            foreach(var row in Parameters)
            {
                Text(text,row.Path);
                text.Append(',');
                Text(text,row.DeclaredUnit);
                text.Append(',');
                Text(text,row.CurrentUnit);
                Number(text,row.DeclaredMinimum);
                Number(text,row.DeclaredNominal);
                Number(text,row.DeclaredMaximum);
                Number(text,row.CurrentMinimum);
                Number(text,row.CurrentNominal);
                Number(text,row.CurrentMaximum);
                text.Append(',').Append(row.Matches?"true":"false");
                Number(text,row.NominalDifference);
                Number(text,row.RelativeDifference);
                text.Append("\r\n");
            }
            return text.ToString();
        }
        private static void Number(StringBuilder text,double? number)
        {
            text.Append(',');
            if(number.HasValue) text.Append(number.Value.ToString("G17",CultureInfo.InvariantCulture));
        }
        private static void Text(StringBuilder text,string value)
        {
            value=value??"";
            if(value.Length>0&&"=+-@\t\r".IndexOf(value[0])>=0) value="'"+value;
            text.Append('"').Append(value.Replace("\"","\"\"")).Append('"');
        }
    }
}
