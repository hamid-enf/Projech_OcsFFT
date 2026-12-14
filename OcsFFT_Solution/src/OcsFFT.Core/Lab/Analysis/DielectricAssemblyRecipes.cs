using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DielectricAssemblyRecipes
    {
        public static PhysicalAssemblyDocument OptocouplerCommonMode()
        {
            var model=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.PhototransistorOptocoupler);
            var path=DielectricEducationalConstruction.Create(model.Package,"barrier","A","C");
            var network=new DielectricPackageNetwork("explicit.educational.barrier",new[] {path});
            var construction=new CoupledFamilyExperiment(model.Id,model.Family,model.ModelInputs,model.FixtureInputs,model.Package,network);
            var builder=new AssemblyRecipeBuilder("assembly.explicit-opto-dielectric-common-mode");
            builder.Node("input-return",0).Node("input-supply",3.3).Node("anode",1.2);
            builder.Node("secondary-supply",5).Node("collector",5);
            builder.Source("common-mode-driver","input-return",0,-.10,-.03,50,AssemblyRecipeBuilder.Pulse(0,20,.00002,.00006,.000002));
            builder.Primitive("led-differential-driver",AssemblyPrimitive.VoltageDriver,"input-supply","input-return",1000,-.10,.025,AssemblyDrive.Constant(3.3),10);
            builder.Primitive("led-limiter",AssemblyPrimitive.Resistor,"input-supply","anode",470,-.055,.025);
            builder.Source("secondary-driver","secondary-supply",5,.045,.055,10);
            builder.Primitive("pull-up",AssemblyPrimitive.Resistor,"secondary-supply","collector",4700,.055,.025);
            builder.Primitive("actual-secondary-load",AssemblyPrimitive.Resistor,"collector","0",1e6,.095,0);
            builder.Primitive("actual-secondary-cap",AssemblyPrimitive.Capacitor,"collector","0",1e-8,.095,-.035);
            builder.Coupled("opto",construction,0,0,AssemblyRecipeBuilder.Links("A","anode","K","input-return","C","collector","E","0"));
            return builder.Build(1e-7,.0001);
        }
    }
}
