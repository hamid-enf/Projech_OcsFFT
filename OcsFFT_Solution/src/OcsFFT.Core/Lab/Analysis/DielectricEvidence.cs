using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DielectricEvidence
    {
        public static IReadOnlyList<AssemblyAnalogEvidenceRow> Rows(AssemblyComponent component)
        {
            var network=component?.Coupled?.Dielectrics??throw new ArgumentException("Actual independently retained dielectric network required.");
            var rows=new List<AssemblyAnalogEvidenceRow>();
            void Add(string inventory,string key,string unit,double? value,string meaning,Provenance evidence)
                => rows.Add(new AssemblyAnalogEvidenceRow(component.Id,inventory,key,unit,value,meaning,evidence));
            foreach(var path in network.Paths)
            {
                string prefix="dielectric."+path.Id+".";
                foreach(var parameter in path.Inputs.Export())
                {
                    var rule=DielectricRelaxationPath.Rules.Single(r=>r.Key==parameter.Name);
                    Add("dielectric-electrical-thermal",prefix+parameter.Name,parameter.Unit,parameter.Typ,rule.Meaning,parameter.Provenance);
                }
                if(path.HasRetainedConductiveLeakage)
                {
                    var resistance=path.LeakageResistance;
                    Add("dielectric-conductive-leakage",prefix+resistance.Name,"ohm",resistance.Typ,"Independently retained optional DC leakage path; not inferred from package dimensions",resistance.Provenance);
                }
                else Add("dielectric-unmodeled",prefix+"conductive-leakage","ohm",null,"UNKNOWN / not retained; this is not verified infinite insulation",new Provenance(SourceKind.UserDefined,"Retained model inventory explicitly contains no conductive leakage resistor; absence is not a measured physical value"));
                var geometry=path.Geometry;
                Add("dielectric-physical",prefix+"electrode-width","m",geometry.Width,"Independent retained electrode extent; does not set C",geometry.Evidence);
                Add("dielectric-physical",prefix+"electrode-height","m",geometry.Height,"Independent retained electrode extent; does not set thermal mass",geometry.Evidence);
                Add("dielectric-physical",prefix+"electrode-separation","m",geometry.Separation,"Independent representative spacing, not creepage/clearance or withstand qualification",geometry.Evidence);
                Add("dielectric-physical",prefix+"material","",null,geometry.Material,geometry.Evidence);
                void Point(string name,IsolatedPackagePoint p)
                {
                    Add("dielectric-physical",prefix+name+".x","m",p.X,"Independent actual retained local geometry coordinate",geometry.Evidence);
                    Add("dielectric-physical",prefix+name+".y","m",p.Y,"Independent actual retained local geometry coordinate",geometry.Evidence);
                    Add("dielectric-physical",prefix+name+".z","m",p.Z,"Independent actual retained local geometry coordinate",geometry.Evidence);
                }
                Point("positive-centre",geometry.PositiveCentre);
                Point("negative-centre",geometry.NegativeCentre);
                foreach(bool positive in new[] {true,false})
                {
                    var corners=geometry.Corners(positive);
                    for(int index=0;index<corners.Count;index++) Point((positive?"positive":"negative")+"-corner-"+index,corners[index]);
                }
                Add("dielectric-topology",prefix+"positive-pin","",null,path.PositivePin+" on actual node "+component.Node(path.PositivePin),geometry.Evidence);
                Add("dielectric-topology",prefix+"negative-pin","",null,path.NegativePin+" on actual node "+component.Node(path.NegativePin),geometry.Evidence);
            }
            return rows.AsReadOnly();
        }
        public static string Describe(AssemblyComponent component)
        {
            var text=new StringBuilder(component.Coupled.Dielectrics.Describe()+"\n");
            foreach(var row in Rows(component)) text.AppendLine(row.Inventory+" | "+row.Key+" | "+(row.Value.HasValue?row.Value.Value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture):"Unknown / not a scalar")+" "+row.Unit+" | "+row.Meaning+" | "+row.Source);
            return text.ToString();
        }
    }
}
