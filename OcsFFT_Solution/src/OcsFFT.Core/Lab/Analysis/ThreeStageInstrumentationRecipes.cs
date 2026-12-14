using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ThreeStageInstrumentationRecipes
    {
        public static PhysicalAssemblyDocument Wired(double externalGainOhms=5000,double loadOhms=10000)
        {
            InstrumentedInputs.Range(externalGainOhms,10,1e9,"Explicit external instrumentation gain resistor");
            InstrumentedInputs.Range(loadOhms,100,1e9,"Explicit instrumentation output load");
            var builder=new AssemblyRecipeBuilder("assembly.independent-three-stage-instrumentation");
            builder.Node("positive",7.5).Node("negative",-7.5);
            builder.Node("signal-plus",.001).Node("signal-minus",-.001);
            builder.Node("gain-plus",0).Node("gain-minus",0).Node("output",0);
            builder.Source("positive-supply","positive",7.5,-.10,.055,.1);
            builder.Source("negative-supply","negative",-7.5,-.10,-.055,.1);
            builder.Source("positive-input","signal-plus",.001,-.07,.025,50);
            builder.Source("negative-input","signal-minus",-.001,-.07,-.025,50);
            builder.Analog("instrumentation",AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier),0,0,
                AssemblyRecipeBuilder.Links("IN+","signal-plus","IN-","signal-minus","RG1","gain-plus","RG2","gain-minus","REF","0","OUT","output","V+","positive","V-","negative"));
            builder.Primitive("actual-gain-resistor",AssemblyPrimitive.Resistor,"gain-plus","gain-minus",externalGainOhms,0,-.04);
            builder.Primitive("actual-output-load",AssemblyPrimitive.Resistor,"output","0",loadOhms,.06,.025);
            return builder.Build(2e-7,.0005);
        }
    }
}
