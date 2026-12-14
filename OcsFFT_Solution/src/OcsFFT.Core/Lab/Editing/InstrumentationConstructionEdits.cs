using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class InstrumentationConstructionEdits
    {
        public static ThreeStageInstrumentationModel Require(LabProject project,ComponentInstanceId id)
        {
            return project?.PhysicalParts.Require(id).Construction().Analog?.Instrumentation
                ??throw new ArgumentException("An actual retained three-stage instrumentation construction is required; fixed-gain and high-speed IC laws cannot be silently converted.");
        }
        public static IReadOnlyDictionary<string,double> ParseBatch(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>16384) throw new ArgumentException("Bounded nonempty coefficient assignments required.");
            var values=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(string row in text.Replace("\r","").Split('\n'))
            {
                if(string.IsNullOrWhiteSpace(row)) continue;
                var fields=row.Split('=');
                if(fields.Length!=2) throw new ArgumentException("Each electrical coefficient assignment must be existingKey = finiteNumber in its original SI unit.");
                string key=fields[0].Trim();
                if(!ThreeStageInstrumentationModel.Rules.Any(r=>r.Key==key)) throw new ArgumentException("Unknown independent stage coefficient: "+key);
                if(!double.TryParse(fields[1].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture coefficient required: "+key);
                if(!values.TryAdd(key,value)) throw new ArgumentException("Duplicate coefficient assignment is refused: "+key);
            }
            if(values.Count==0) throw new ArgumentException("At least one independent coefficient assignment required.");
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(values);
        }
        public static LabProject Batch(LabProject project,ComponentInstanceId id,IReadOnlyDictionary<string,double> changes,string attribution)
        {
            var model=Require(project,id);
            if(changes==null||changes.Count==0||changes.Count>ThreeStageInstrumentationModel.Rules.Count) throw new ArgumentException("Bounded explicit actual instrumentation coefficient batch required.");
            if(string.IsNullOrWhiteSpace(attribution)||attribution.Length>1500) throw new ArgumentException("Explicit human attribution/assumption required for changed instrumentation coefficients.");
            foreach(var change in changes)
            {
                var rule=ThreeStageInstrumentationModel.Rules.SingleOrDefault(r=>r.Key==change.Key)??throw new ArgumentException("Unknown instrumentation coefficient: "+change.Key);
                InstrumentedInputs.Range(change.Value,rule.Minimum,rule.Maximum,rule.Key);
            }
            var evidence=new Provenance(SourceKind.UserDefined,attribution.Trim());
            var inputs=model.Inputs.Export().Select(p=>changes.TryGetValue(p.Name,out double value)&&value!=p.Typ?ParameterSpec.Exact(p.Name,p.Unit,value,evidence):p).ToArray();
            var replacement=new ThreeStageInstrumentationModel(model.Id,inputs);
            var original=project.PhysicalParts.Require(id);
            var component=original.Construction();
            var analog=new AssemblyAnalogConstruction(component.Analog.Family,component.Analog.Package,instrumentation:replacement);
            var complete=Copy(component,analog);
            return ProjectPhysicalEdits.Replace(project,id,original.WithConstruction(complete));
        }
        public static LabProject ReplaceElectricalRecord(LabProject project,ComponentInstanceId id,string strictRecord)
        {
            Require(project,id);
            var model=ThreeStageInstrumentationJson.Read(strictRecord);
            var original=project.PhysicalParts.Require(id);
            var component=original.Construction();
            var analog=new AssemblyAnalogConstruction(component.Analog.Family,component.Analog.Package,instrumentation:model);
            return ProjectPhysicalEdits.Replace(project,id,original.WithConstruction(Copy(component,analog)));
        }
        private static AssemblyComponent Copy(AssemblyComponent component,AssemblyAnalogConstruction analog)
        {
            return new AssemblyComponent(component.Id,null,null,component.SeriesOhms,component.Length,component.Width,component.Height,null,null,component.Drive,component.Environment,component.Pose,component.Terminals,component.BodyMaterial,component.LeadMaterial,component.BodyEvidence,analog);
        }
        public static string Assignments(LabProject project,ComponentInstanceId id)
        {
            var text=new StringBuilder();
            foreach(var parameter in Require(project,id).Inputs.Export())
                text.Append(parameter.Name).Append(" = ").AppendLine(parameter.Typ.ToString("G17",CultureInfo.InvariantCulture));
            return text.ToString();
        }
        public static string Inventory(LabProject project,ComponentInstanceId id)
        {
            var model=Require(project,id);
            var part=project.PhysicalParts.Require(id);
            var component=part.Construction();
            var text=new StringBuilder("Independent actual main instrumentation construction / "+id+"\n");
            text.AppendLine("Model "+model.Id+"; law "+ThreeStageInstrumentationModel.Law);
            text.AppendLine(model.Describe());
            foreach(var p in model.Inputs.Export())
            {
                var rule=ThreeStageInstrumentationModel.Rules.Single(r=>r.Key==p.Name);
                text.AppendLine(p.Name+" = "+p.Typ.ToString("G17",CultureInfo.InvariantCulture)+" "+p.Unit);
                text.AppendLine("  "+rule.Meaning+"; numerical model support ["+rule.Minimum.ToString("G10",CultureInfo.InvariantCulture)+", "+rule.Maximum.ToString("G10",CultureInfo.InvariantCulture)+"]");
                text.AppendLine("  Original independent evidence: "+p.Provenance);
            }
            text.AppendLine("Separate physical package: "+component.Analog.Package.Id);
            text.AppendLine("  "+component.Analog.Package.BodyMaterial+"; "+component.Analog.Package.LeadMaterial);
            text.AppendLine("  "+component.Analog.Package.Evidence);
            foreach(string pin in AssemblyAnalogGeometry.DescribePins(component.Analog)) text.AppendLine(pin);
            text.AppendLine("Package geometry changes never set electrical feedback resistance, gain, pole, slew or current limits. Actual gain terminals must be wired in the main graph; no external gain-resistor value is a hidden model coefficient.");
            return text.ToString();
        }
    }
}
