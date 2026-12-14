using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class MagneticCircuitCompiler
    {
        internal static void Add(CircuitGraph graph,ValueMap values,ComponentInstance part,List<LabElement> elements,BuildReport report)
        {
            if(!values.TryGet(part.Id,out var value))
            { value=PartLibrary.Find(part.Definition)?.NewValue(); report.Defaulted.Add(part.Id); }
            try
            {
                var model=value?.Magnetic;
                if(model==null) throw new ArgumentException("No explicit shared magnetic model; independent-inductor fallback refused.");
                ValidatePins(part,model);
                var result=new List<LabElement>();
                for(int i=0;i<model.WindingCount;i++)
                {
                    var a=graph.NetOf(PinId.Of(part.Id,Pin(i,true)));
                    var b=graph.NetOf(PinId.Of(part.Id,Pin(i,false)));
                    if(a.IsEmpty||b.IsEmpty) throw new ArgumentException("Every winding end needs an explicit terminal net, including an unloaded winding. No ground or load is invented.");
                    var self=ParameterSpec.Exact("L","H",model.Inductance(value.Primary.Typ,i,i),value.Primary.Provenance);
                    if(value.Primary.Validity!=null&&!value.Primary.Validity.Contains(value.Primary.Typ)) throw new ArgumentException("Primary inductance is outside its declared value validity.");
                    if(value.Primary.FrequencyValidity!=null) self.ValidWithinFrequency(value.Primary.FrequencyValidity.Min??0,value.Primary.FrequencyValidity.Max??double.MaxValue);
                    result.Add(new LabElement(MagneticWinding.Id(part.Id,i),ElementKind.Inductor,a,b,self,
                        magnetic:new MagneticWinding(part.Id,model,value.Primary,i)));
                }
                if(model.Transformer!=null)
                {
                    var dots=new NetId[model.WindingCount];
                    var ends=new NetId[model.WindingCount];
                    for(int i=0;i<model.WindingCount;i++)
                    {
                        dots[i]=graph.NetOf(PinId.Of(part.Id,Pin(i,true)));
                        ends[i]=graph.NetOf(PinId.Of(part.Id,Pin(i,false)));
                    }
                    result.AddRange(TransformerTerminalNetwork.Create(part.Id,model.Transformer,dots,ends));
                }
                MagneticWinding.Inventory(result,false);
                elements.AddRange(result);
            }
            catch(ArgumentException ex) { report.Skipped.Add(part.Id+" magnetic assembly refused atomically: "+ex.Message); }
        }
        public static string Pin(int index,bool dot)
        {
            if(index<0||index>2) throw new ArgumentOutOfRangeException(nameof(index));
            return "w"+(index+1)+(dot?".dot":".end");
        }
        internal static void ValidatePins(ComponentInstance part,MagneticAssemblyModel model)
        {
            int expected=MagneticAssemblyModel.DefinitionWindings(part.Definition.Value);
            if(!MagneticAssemblyModel.IsDefinition(part.Definition.Value)||expected!=model.WindingCount||part.Pins.Count!=expected*2)
                throw new ArgumentException("Magnetic winding count differs from physical definition.");
            if(TransformerPresets.Supports(part.Definition.Value)!=(model.Transformer!=null)) throw new ArgumentException("Transformer definition requires its complete retained construction; coupled-inductor fallback refused.");
            if(model.Transformer!=null) TransformerGeometry.RequirePackageEnvelope(model.Transformer,PartLibrary.Find(part.Definition)?.Footprint);
            for(int i=0;i<part.Pins.Count;i++)
                if(part.Pins[i].Name!=Pin(i/2,i%2==0)) throw new ArgumentException("Magnetic ordered dot/end pin contract changed.");
        }
    }
}
