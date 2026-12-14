using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectRelayContactEdits
    {
        public static CoupledFamilyExperiment Require(LabProject project,ComponentInstanceId id)
        {
            var construction=project?.PhysicalParts.Require(id).Construction().Coupled;
            if(construction?.Relay==null) throw new ArgumentException("An actual retained electromechanical relay is required; package appearance is not an electrical family conversion.");
            return construction;
        }
        private static LabProject Replace(LabProject project,ComponentInstanceId id,RelayContactPhysics model)
        {
            var original=project.PhysicalParts.Require(id);
            var p=original.Construction();
            var c=Require(project,id);
            var construction=new CoupledFamilyExperiment(c.Id,c.Family,c.ModelInputs,c.FixtureInputs,c.Package,c.Dielectrics,model);
            var replacement=new AssemblyComponent(p.Id,null,null,p.SeriesOhms,p.Length,p.Width,p.Height,null,construction,p.Drive,p.Environment,p.Pose,p.Terminals,p.BodyMaterial,p.LeadMaterial,p.BodyEvidence);
            return ProjectPhysicalEdits.Replace(project,id,original.WithConstruction(replacement));
        }
        public static LabProject EnableEducational(LabProject project,ComponentInstanceId id)
        {
            var c=Require(project,id);
            if(c.RelayContacts!=null) throw new ArgumentException("Compliant relay physics is already retained; edit its independent inputs instead of overwriting evidence.");
            return Replace(project,id,RelayContactPhysics.Educational(c.Package));
        }
        public static LabProject DisableExplicitly(LabProject project,ComponentInstanceId id)
        {
            if(Require(project,id).RelayContacts==null) throw new ArgumentException("No retained pressure-contact model to remove.");
            return Replace(project,id,null);
        }
        public static LabProject Coefficient(LabProject project,ComponentInstanceId id,string key,double value,string attribution)
        {
            var model=Require(project,id).RelayContacts??throw new ArgumentException("Explicitly enable a retained pressure-contact model first.");
            if(string.IsNullOrWhiteSpace(attribution)||attribution.Length>1500) throw new ArgumentException("Explicit bounded human attribution for changed relay physics required.");
            return Replace(project,id,model.With(key,value,new Provenance(SourceKind.UserDefined,attribution.Trim())));
        }
        public static LabProject Record(LabProject project,ComponentInstanceId id,string record)
        {
            Require(project,id);
            return Replace(project,id,RelayContactPhysicsJson.Read(record));
        }
        public static string Describe(LabProject project,ComponentInstanceId id)
        {
            var c=Require(project,id);
            var text=new StringBuilder("Actual relay pressure-contact construction / "+id+"\n");
            if(c.RelayContacts==null)
            {
                text.AppendLine("No compliant/contact-thermal extension retained. Original logical transfer and imposed coil temperature remain the original model; no bounce/thermal qualification is inferred.");
                return text.ToString();
            }
            text.AppendLine(c.RelayContacts.Describe());
            text.AppendLine(RelayContactEvidence.InitialStateDescription(project.PhysicalParts.Require(id).Construction()));
            foreach(var p in c.RelayContacts.Inputs.Export()) text.AppendLine(p.Name+" = "+p.Typ.ToString("G17",CultureInfo.InvariantCulture)+" "+p.Unit+" | "+p.Provenance);
            text.AppendLine("Original retained coil Rref/TCR, turns, air gap, core geometry, mass, preload and return spring remain independent original coefficients.");
            text.AppendLine("Original closedOhms and pickup/release fractions are retained for lossless interchange but do NOT switch the pressure-contact law. Original openOhms remains its actual finite parallel leakage. Original coilCelsius is ignored in favor of the solved coil/frame thermal state.");
            text.AppendLine("Separate contact geometry: "+c.RelayContacts.Geometry.Material+" | "+c.RelayContacts.Geometry.Evidence);
            return text.ToString();
        }
    }
}
