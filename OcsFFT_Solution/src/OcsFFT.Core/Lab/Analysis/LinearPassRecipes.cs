using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class LinearPassRecipes
    {
        public static AssemblyAnalogConstruction Construction(LinearPassPolarity polarity,bool adjustable)
        {
            var model=LinearPassIcModel.Educational(polarity,adjustable);
            var evidence=new Provenance(SourceKind.UserDefined,"Independent explanatory linear regulator macro package. NOT LM317/LM337/78xx manufacturer pinout or geometry; RETURN is an explicit additional macro terminal.");
            var package=AssemblyAnalogEnvelope.Inline("linear-pass.macro.geometry",.012,.007,.004,model.Pins,evidence);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.LinearPassRegulator,package,linearPass:model);
        }
        public static PhysicalAssemblyDocument Wired(LinearPassPolarity polarity,bool adjustable)
        {
            var construction=Construction(polarity,adjustable);
            double sign=construction.LinearPass.Sign;
            var b=new AssemblyRecipeBuilder("linear-pass."+polarity.ToString().ToLowerInvariant()+"."+(adjustable?"adjustable":"fixed"));
            b.Node("supply",0).Node("input",0).Node("output",0).Node("cap",0);
            b.Source("supply-driver","supply",0,-.10,.02,1,AssemblyRecipeBuilder.Pulse(0,sign*12,.0001,.03,.00005));
            b.Primitive("input-wire",AssemblyPrimitive.Resistor,"supply","input",.2,-.06,.02);
            b.Primitive("output-esr",AssemblyPrimitive.Resistor,"output","cap",.2,.05,.035);
            b.Primitive("output-cap",AssemblyPrimitive.Capacitor,"cap","0",10e-6,.08,.035);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",100,.08,-.02);
            if(adjustable)
            {
                b.Node("feedback",0);
                b.Primitive("divider-top",AssemblyPrimitive.Resistor,"output","feedback",240,.04,-.04);
                b.Primitive("divider-bottom",AssemblyPrimitive.Resistor,"feedback","0",720,.08,-.05);
                b.Analog("regulator",construction,0,0,AssemblyRecipeBuilder.Links("IN","input","OUT","output","ADJ","feedback","RETURN","0"));
            }
            else b.Analog("regulator",construction,0,0,AssemblyRecipeBuilder.Links("IN","input","OUT","output","RETURN","0"));
            return b.Build(2e-6,.02);
        }
    }
}
