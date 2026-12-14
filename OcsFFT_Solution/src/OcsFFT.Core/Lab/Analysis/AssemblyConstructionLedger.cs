using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class AssemblyConstructionLedger
    {
        public static string Csv(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var text=new StringBuilder("# Assumed exact model inputs are not manufacturer minimum/typical/maximum limits. Geometry does not qualify electrical behavior.\n");
            text.AppendLine("component,family,inventory,key,unit,exact_assumption_or_coordinate,description,source_kind,source_reference,page_or_figure,revision,uncertainty_percent,node");
            void Row(AssemblyComponent part,string inventory,string key,string unit,double? value,string meaning,Provenance source,string node="")
            {
                var row=new[] {part.Id,part.FamilyName,inventory,key,unit,value.HasValue?N(value.Value):"",meaning,source?.Source.ToString()??"",source?.Reference??"",source?.PageOrFigure??"",source?.Revision??"",source?.UncertaintyPct.HasValue==true?N(source.UncertaintyPct.Value):"",node};
                text.AppendLine(string.Join(",",row.Select(Quote)));
            }
            foreach(var part in document.Components)
            {
                if(part.Analog!=null)
                {
                    foreach(var item in AssemblyAnalogEvidence.Rows(part)) Row(part,item.Inventory,item.Key,item.Unit,item.Value,item.Meaning,item.Source);
                    continue;
                }
                Provenance physical=part.Instrumented?.Package.Evidence??part.Coupled?.Package.Provenance??part.BodyEvidence;
                string body=part.Instrumented?.Package.BodyMaterial??part.BodyMaterial;
                string lead=part.Instrumented?.Package.LeadMaterial??part.LeadMaterial;
                Row(part,"physical","body-material","",null,part.Coupled==null?body:"Representative coupled-family body; material is not manufacturer-qualified",physical);
                Row(part,"physical","lead-material","",null,lead,physical);
                double length=part.Instrumented?.Package.Length??part.Coupled?.Package.Length??part.Length;
                double width=part.Instrumented?.Package.Width??part.Coupled?.Package.Width??part.Width;
                double height=part.Instrumented?.Package.Height??part.Coupled?.Package.Height??part.Height;
                Row(part,"physical","length","m",length,"Independent body dimension",physical);
                Row(part,"physical","width","m",width,"Independent body dimension",physical);
                Row(part,"physical","height","m",height,"Independent body dimension",physical);
                foreach(string pin in part.PinIds)
                {
                    var point=part.LocalEnd(pin,part.Instrumented?.Connector==null?0:part.Drive.Before);
                    Row(part,"terminal",pin+".x","m",point.X,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                    Row(part,"terminal",pin+".y","m",point.Y,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                    Row(part,"terminal",pin+".z","m",point.Z,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                }
                if(part.Value!=null)
                {
                    Row(part,"electrical",part.Value.Name,part.Value.Unit,part.Value.Typ,"Declared exact primitive coefficient; not a substituted manufacturer limit",part.Value.Provenance);
                    if(part.Primitive==AssemblyPrimitive.Inductor||part.Primitive==AssemblyPrimitive.VoltageDriver)
                        Row(part,"electrical","series-ohms","ohm",part.SeriesOhms,"Explicit assembly series resistance, not package-derived",new Provenance(SourceKind.UserDefined,"Explicit source/winding resistance entered in assembly document"));
                }
                if(part.Instrumented!=null)
                {
                    var values=part.Instrumented.Model.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
                    foreach(var rule in part.Instrumented.Model.Rules)
                    {
                        var value=values[rule.Key];
                        bool ignoredFixtureGain=part.Instrumented.Amplifier!=null&&part.Instrumented.Family==InstrumentedFamily.InstrumentationAmplifier&&rule.Key=="gainResistor";
                        Row(part,ignoredFixtureGain?"standalone-fixture-only":"electrical",value.Name,value.Unit,value.Typ,ignoredFixtureGain?"NOT stamped: actual external RG network controls this assembly":rule.Meaning,value.Provenance);
                    }
                }
                if(part.Coupled!=null)
                    foreach(var value in part.Coupled.ModelInputs) Row(part,"electrical",value.Name,value.Unit,value.Typ,"Retained coupled-family educational coefficient",value.Provenance);
                Row(part,"boundary","drive-before","model-specific SI",part.Drive.Before,"Primitive EMF, optical W, signed field T, or prescribed connector depth m, as declared by family",part.Drive.Evidence);
                Row(part,"boundary","drive-during","model-specific SI",part.Drive.During,"Only declared family drive is used; no former fixture circuit is inserted",part.Drive.Evidence);
                Row(part,"boundary","environment-before","K",part.Environment.Before,"Explicit external ambient where the stamp declares thermal exchange",part.Environment.Evidence);
                Row(part,"boundary","environment-during","K",part.Environment.During,"Fuse ambient remains its separately attributed material-law coefficient",part.Environment.Evidence);
            }
            return text.ToString();
        }
        public static string Limits()
        {
            return "This ledger preserves independent law/package/boundary evidence and explicit pin-to-node mappings. It is not a BOM of purchasable manufacturer part numbers, CAD certification, min/typ/max extraction report, tolerance analysis, thermal qualification or safe-operating-area certificate. The old standalone fixture coefficients remain in embedded records for lossless interchange but only declared model and assembly boundaries are stamped.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Quote(string text) => "\""+text.Replace("\"","\"\"")+"\"";
    }
}
