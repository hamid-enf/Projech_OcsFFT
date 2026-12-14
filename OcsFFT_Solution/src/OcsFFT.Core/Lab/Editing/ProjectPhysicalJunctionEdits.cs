using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class PhysicalJunctionEditableInput
    {
        public string Path { get; }
        public ParameterSpec Parameter { get; }
        internal PhysicalJunctionEditableInput(string path,ParameterSpec parameter)
        {
            Path=path;
            Parameter=parameter??throw new ArgumentNullException(nameof(parameter));
        }
        public override string ToString() => Path+" = "+Parameter.Typ.ToString("G9",System.Globalization.CultureInfo.InvariantCulture)+" "+Parameter.Unit;
    }
    public static class ProjectPhysicalJunctionEdits
    {
        public static IReadOnlyList<PhysicalJunctionEditableInput> Inputs(LabProject project,ComponentInstanceId id)
        {
            var value=RequireValue(project,id);
            var result=new List<PhysicalJunctionEditableInput> {
                new PhysicalJunctionEditableInput("conduction/Is",value.Primary),
                new PhysicalJunctionEditableInput("conduction/n",value.Source),
                new PhysicalJunctionEditableInput("conduction/Rs",value.SeriesResistance)
            };
            void Add(string prefix,IEnumerable<ParameterSpec> parameters)
            {
                foreach(var p in parameters) result.Add(new PhysicalJunctionEditableInput(prefix+"/"+p.Name,p));
            }
            var extension=value.Junction;
            if(extension!=null)
            {
                // The derived Iphoto scalar belongs to the original optical
                // geometry, not to an unrelated independent current editor.
                Add("extension",extension.ConductionParameters.Where(p=>p.Name!="Iphoto"||extension.Illumination==null));
                if(extension.Depletion!=null) Add("depletion",extension.Depletion.Parameters);
                if(extension.Diffusion!=null) Add("diffusion",extension.Diffusion.Parameters);
                if(extension.Pin!=null) Add("pin",extension.Pin.Parameters);
                if(extension.Rgb!=null) Add("rgb",extension.Rgb.Parameters);
                if(extension.Illumination!=null)
                {
                    Add("optics",extension.Illumination.GeometryParameters);
                    for(int index=0;index<extension.Illumination.Lines.Count;index++) Add("spectrum/"+index,extension.Illumination.Lines[index].Parameters);
                }
            }
            if(result.Select(p=>p.Path).Distinct(StringComparer.Ordinal).Count()!=result.Count) throw new ArgumentException("Ambiguous independent original junction input paths.");
            return result.AsReadOnly();
        }
        private static PartValue RequireValue(LabProject project,ComponentInstanceId id)
        {
            if(project==null||project.Graph.Component(id)==null||project.PhysicalParts.TryGet(id,out _)||!project.Values.TryGet(id,out var value)||value.Primary==null||value.Source==null||value.SeriesResistance==null)
                throw new ArgumentException("Existing actual legacy junction with separate Is/n/Rs authority required; no analog multi-terminal model is reinterpreted.");
            var template=PartLibrary.Resolve(project.Graph.Component(id),project.Values);
            if(template?.IsDiode!=true&&value.Junction==null) throw new ArgumentException("Selected actual component is not an independent junction.");
            return value;
        }
        public static LabProject Coefficient(LabProject source,ComponentInstanceId id,string path,double scalar,string evidence)
        {
            if(!double.IsFinite(scalar)||string.IsNullOrWhiteSpace(evidence)||evidence.Length>2000) throw new ArgumentException("Finite explicit scalar and human evidence/assumption required.");
            var old=RequireValue(source,id);
            var input=Inputs(source,id).SingleOrDefault(p=>p.Path==path)??throw new ArgumentException("Exact independent junction coefficient path required.");
            var provenance=new Provenance(SourceKind.UserDefined,evidence);
            var replacement=ParameterSpec.Exact(input.Parameter.Name,input.Parameter.Unit,scalar,provenance);
            ParameterSpec Pick(string prefix,ParameterSpec original) => path==prefix+"/"+original.Name?replacement:original;
            var extension=old.Junction;
            JunctionExtension rebuilt=null;
            if(extension!=null)
            {
                JunctionDepletionModel depletion=extension.Depletion;
                JunctionDiffusionModel diffusion=extension.Diffusion;
                PinCarrierModel pin=extension.Pin;
                RgbLedModel rgb=extension.Rgb;
                PhotodiodeIlluminationModel optics=extension.Illumination;
                if(depletion!=null)
                    depletion=new JunctionDepletionModel(Pick("depletion",depletion.ZeroBiasCapacitance),Pick("depletion",depletion.JunctionPotential),Pick("depletion",depletion.Grading),Pick("depletion",depletion.MinimumVoltage),Pick("depletion",depletion.MaximumFrequency));
                if(diffusion!=null)
                    diffusion=new JunctionDiffusionModel(Pick("diffusion",diffusion.TransitTime),Pick("diffusion",diffusion.BaseCapacitance),Pick("diffusion",diffusion.MinimumVoltage),Pick("diffusion",diffusion.MaximumVoltage),Pick("diffusion",diffusion.MaximumFrequency));
                if(pin!=null) pin=PinCarrierModel.FromParameters(pin.Parameters.Select(p=>Pick("pin",p)));
                if(rgb!=null)
                    rgb=new RgbLedModel(rgb.CommonAnode,Pick("rgb",rgb.GreenSaturation),Pick("rgb",rgb.GreenEmission),Pick("rgb",rgb.GreenResistance),Pick("rgb",rgb.BlueSaturation),Pick("rgb",rgb.BlueEmission),Pick("rgb",rgb.BlueResistance));
                if(optics!=null)
                {
                    var lines=new List<PhotodiodeSpectralLine>();
                    for(int index=0;index<optics.Lines.Count;index++)
                    {
                        string prefix="spectrum/"+index;
                        var line=optics.Lines[index];
                        lines.Add(new PhotodiodeSpectralLine(Pick(prefix,line.Wavelength),Pick(prefix,line.Irradiance),Pick(prefix,line.QuantumEfficiency),Pick(prefix,line.Transmission)));
                    }
                    optics=new PhotodiodeIlluminationModel(Pick("optics",optics.ActiveArea),Pick("optics",optics.IncidenceAngle),Pick("optics",optics.AzimuthAngle),Pick("optics",optics.MaximumPhotocurrent),Pick("optics",optics.MaximumFrequency),lines);
                }
                rebuilt=new JunctionExtension(Pick("extension",extension.BreakdownVoltage),Pick("extension",extension.BreakdownCurrent),Pick("extension",extension.BreakdownSlope),Pick("extension",extension.BreakdownTemperatureCoefficient),
                    optics?.Photocurrent()??Pick("extension",extension.Photocurrent),Pick("extension",extension.MinimumVoltage),Pick("extension",extension.MaximumVoltage),extension.Basis,extension.SymmetricBreakdown,depletion,rgb,diffusion,pin,optics);
            }
            var value=new PartValue(Pick("conduction",old.Primary),Pick("conduction",old.Source),Pick("conduction",old.SeriesResistance),junction:rebuilt);
            var next=ProjectPhysicalEdits.Copy(source);
            next.Values.Set(id,value);
            var component=next.Graph.Component(id);
            var template=PartLibrary.Resolve(component,next.Values)??throw new ArgumentException("Edited junction no longer resolves its independent body.");
            rebuilt?.Illumination?.ValidatePackage(component.Definition.Value,template.Footprint);
            if(rebuilt?.Rgb!=null) rebuilt.Rgb.ValidateAt(value,next.AmbientCelsius+273.15);
            else InfrastructureJunctionLaw.From(value,next.AmbientCelsius);
            next.State=null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            var restored=ProjectPhysicalEdits.Copy(next);
            if(restored.Graph.Component(id).Definition!=component.Definition) throw new ArgumentException("Junction edit cannot replace physical definition identity.");
            return restored;
        }
    }
}
