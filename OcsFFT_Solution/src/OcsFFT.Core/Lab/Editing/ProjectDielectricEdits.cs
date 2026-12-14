using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectDielectricEdits
    {
        public static CoupledFamilyExperiment Require(LabProject project,ComponentInstanceId id)
            => project?.PhysicalParts.Require(id).Construction().Coupled??throw new ArgumentException("An existing retained relay/opto/thyristor/fuse construction is required; no package-based family conversion is performed.");
        private static LabProject Replace(LabProject project,ComponentInstanceId id,DielectricPackageNetwork network)
        {
            var original=project.PhysicalParts.Require(id);
            var component=original.Construction();
            var c=Require(project,id);
            var replacement=new CoupledFamilyExperiment(c.Id,c.Family,c.ModelInputs,c.FixtureInputs,c.Package,network,c.RelayContacts);
            var part=new AssemblyComponent(component.Id,null,null,component.SeriesOhms,component.Length,component.Width,component.Height,null,replacement,component.Drive,component.Environment,component.Pose,component.Terminals,component.BodyMaterial,component.LeadMaterial,component.BodyEvidence);
            return ProjectPhysicalEdits.Replace(project,id,original.WithConstruction(part));
        }
        public static LabProject AddExplicitEducationalPath(LabProject project,ComponentInstanceId id,string pathId,string positivePin,string negativePin)
        {
            var component=Require(project,id);
            var path=DielectricEducationalConstruction.Create(component.Package,pathId,positivePin,negativePin);
            var paths=component.Dielectrics?.Paths.ToList()??new List<DielectricRelaxationPath>();
            if(paths.Any(p=>p.Id==pathId)) throw new ArgumentException("A dielectric path already owns this stable identity; it is never silently overwritten.");
            paths.Add(path);
            return Replace(project,id,new DielectricPackageNetwork(component.Dielectrics?.Id??"explicit.package.dielectrics",paths));
        }
        public static LabProject RemovePath(LabProject project,ComponentInstanceId id,string pathId)
        {
            var network=Require(project,id).Dielectrics??throw new ArgumentException("No actual retained dielectric network.");
            if(!network.Paths.Any(p=>p.Id==pathId)) throw new ArgumentException("Existing stable dielectric path required.");
            var remaining=network.Paths.Where(p=>p.Id!=pathId).ToArray();
            return Replace(project,id,remaining.Length==0?null:new DielectricPackageNetwork(network.Id,remaining));
        }
        public static LabProject Coefficient(LabProject project,ComponentInstanceId id,string pathId,string key,double value,string attribution)
        {
            var network=Require(project,id).Dielectrics??throw new ArgumentException("No independently retained dielectric network.");
            var path=network.Paths.Single(p=>p.Id==pathId);
            return Replace(project,id,network.Replace(path.With(key,value,Evidence(attribution))));
        }
        public static LabProject Leakage(LabProject project,ComponentInstanceId id,string pathId,double? explicitOhms,string attribution)
        {
            var network=Require(project,id).Dielectrics??throw new ArgumentException("No independently retained dielectric network.");
            var path=network.Paths.Single(p=>p.Id==pathId);
            var evidence=Evidence(attribution);
            ParameterSpec resistor=explicitOhms.HasValue?ParameterSpec.Exact("leakageResistance","ohm",explicitOhms.Value,evidence):null;
            return Replace(project,id,network.Replace(path.WithLeakage(resistor)));
        }
        public static LabProject Record(LabProject project,ComponentInstanceId id,string strictNetworkRecord)
        {
            Require(project,id);
            return Replace(project,id,DielectricNetworkJson.Read(strictNetworkRecord));
        }
        public static LabProject Geometry(LabProject project,ComponentInstanceId id,string pathId,IsolatedPackagePoint positive,IsolatedPackagePoint negative,double width,double height,string material,string attribution)
        {
            var network=Require(project,id).Dielectrics??throw new ArgumentException("No independently retained dielectric network.");
            var path=network.Paths.Single(p=>p.Id==pathId);
            var geometry=new DielectricElectrodeGeometry(positive,negative,width,height,material,Evidence(attribution));
            return Replace(project,id,network.Replace(path.WithGeometry(geometry)));
        }
        private static Provenance Evidence(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>1500) throw new ArgumentException("Explicit bounded human evidence/assumption required; changed coefficients cannot keep an unrelated original manufacturer's attribution.");
            return new Provenance(SourceKind.UserDefined,text.Trim());
        }
        public static string Inventory(LabProject project,ComponentInstanceId id)
        {
            var c=Require(project,id);
            var text=new StringBuilder("Independent actual dielectric terminal network / "+id+" / "+c.Family+"\n");
            if(c.Dielectrics==null)
            {
                text.AppendLine("No added dielectric network is retained. This means the additional package capacitance, polarization memory, conductive leakage and dielectric heating are UNKNOWN/unmodeled, NOT verified absent or certified safe.");
                return text.ToString();
            }
            text.AppendLine(c.Dielectrics.Describe());
            foreach(var p in c.Dielectrics.Paths)
            {
                text.AppendLine("Path "+p.Id+": "+p.PositivePin+" → "+p.NegativePin);
                foreach(var coefficient in p.Inputs.Export()) text.AppendLine("  "+coefficient.Name+" = "+coefficient.Typ.ToString("G17",CultureInfo.InvariantCulture)+" "+coefficient.Unit+" | "+coefficient.Provenance);
                text.AppendLine("  Conductive leakage = "+(p.HasRetainedConductiveLeakage?p.LeakageResistance.Typ.ToString("G17",CultureInfo.InvariantCulture)+" ohm | "+p.LeakageResistance.Provenance:"Unknown / omitted, not infinite-resistance certification"));
                text.AppendLine("  Independent geometry: "+p.Geometry.Material+" | "+p.Geometry.Evidence);
                text.AppendLine("  Retained electrode separation = "+p.Geometry.Separation.ToString("G17",CultureInfo.InvariantCulture)+" m; geometry does NOT define electrical C/R/thermal capacity.");
            }
            return text.ToString();
        }
    }
}
