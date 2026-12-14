using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class RelayContactRecipes
    {
        public static PhysicalAssemblyDocument Wired()
        {
            var original=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Relay);
            var complete=new CoupledFamilyExperiment(original.Id,original.Family,original.ModelInputs,original.FixtureInputs,original.Package,relayContacts:RelayContactPhysics.Educational(original.Package));
            var builder=new AssemblyRecipeBuilder("assembly.compliant-electrothermal-relay");
            builder.Node("coil-supply",0).Node("coil",0).Node("contact-supply",5).Node("normally-open",0).Node("normally-closed",5);
            builder.Source("coil-driver","coil-supply",0,-.08,.035,10,AssemblyRecipeBuilder.Pulse(0,12,.0002,.008,.00002));
            builder.Primitive("coil-ballast",AssemblyPrimitive.Resistor,"coil-supply","coil",10,-.04,.035);
            builder.Source("contact-driver","contact-supply",5,-.08,-.035,1);
            builder.Coupled("relay",complete,0,0,AssemblyRecipeBuilder.Links("coil+","coil","coil-","0","COM","contact-supply","NO","normally-open","NC","normally-closed"));
            builder.Primitive("NO-load",AssemblyPrimitive.Resistor,"normally-open","0",100,.055,.035);
            builder.Primitive("NC-load",AssemblyPrimitive.Resistor,"normally-closed","0",150,.055,-.035);
            return builder.Build(2e-6,.012);
        }
    }
}
