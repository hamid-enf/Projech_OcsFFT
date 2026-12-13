using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class RgbCircuitCompiler
    {
        internal static void Add(CircuitGraph graph,ValueMap values,ComponentInstance part,BuildReport report,double kelvin)
        {
            if(part.Pins.Count!=4||!part.HasPin("common")||!part.HasPin("red")||!part.HasPin("green")||!part.HasPin("blue"))
            {
                report.Skipped.Add(part.Id+" RGB requires exactly red/common/green/blue physical terminals."); return;
            }
            if(!values.TryGet(part.Id,out var value))
            {
                value=PartLibrary.Find(part.Definition)?.NewValue(); report.Defaulted.Add(part.Id);
            }
            if(value?.Junction?.Rgb==null)
            {
                report.Skipped.Add(part.Id+" lacks explicit RGB junction parameters; no single-junction substitution."); return;
            }
            var model=value.Junction.Rgb;
            bool expected=part.Definition.Value=="led.rgb.common-anode.educational";
            if(model.CommonAnode!=expected)
            {
                report.Skipped.Add(part.Id+" RGB common-terminal topology differs from the selected definition."); return;
            }
            var common=graph.NetOf(PinId.Of(part.Id,"common"));
            if(common.IsEmpty)
            {
                report.Skipped.Add(part.Id+" RGB common pin is not connected."); return;
            }
            IReadOnlyList<DiodeElement> branches;
            try
            {
                var binding=RgbTerminalBinding.Create(graph,part,value);
                branches=binding.Compile(kelvin);
            }
            catch(ArgumentException ex)
            {
                report.Skipped.Add(part.Id+" RGB model refused atomically: "+ex.Message); return;
            }
            catch(InvalidOperationException ex)
            {
                report.Skipped.Add(part.Id+" RGB law unsupported: "+ex.Message); return;
            }
            if(branches.Count==0) report.Skipped.Add(part.Id+" RGB has no connected color terminal.");
            else report.Diodes.AddRange(branches);
        }
    }
}
