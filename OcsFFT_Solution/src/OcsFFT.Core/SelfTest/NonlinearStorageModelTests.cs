using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NonlinearStorageModelTests
    {
        internal static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Analytic reversible nonlinear storage fixture; not manufacturer calibration")); }
        internal static NonlinearStorageModel Law(ElementKind kind,double knee=1,double floor=.2,double max=10)
        { string unit=kind==ElementKind.Capacitor?"V":"A"; return new NonlinearStorageModel(kind,P("knee",unit,knee),P("floor","1",floor),P("maximum",unit,max)); }
        internal static PassiveModel Model(ElementKind kind,NonlinearStorageModel law,PassiveTemperatureModel temperature=null)
        {
            var p=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            { string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F"; p.Add(key,P(key,unit,0)); }
            return new PassiveModel(kind,"Explicit test reversible storage",false,p,null,temperature,law);
        }
        public static void Run()
        {
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor})
            {
                var law=Law(kind); const double nominal=.001,x=2,epsilon=1e-5;
                double derivative=(law.Storage(nominal,x+epsilon)-law.Storage(nominal,x-epsilon))/(2*epsilon);
                double energyDerivative=(law.Energy(nominal,x+epsilon)-law.Energy(nominal,x-epsilon))/(2*epsilon);
                SelfTestHost.Check(Math.Abs(derivative-law.Differential(nominal,x))<1e-12&&Math.Abs(energyDerivative-x*derivative)<1e-11,
                    "nonlinear "+kind+": charge/flux derivative matches differential value, energy derivative is x*dStorage/dx");
                SelfTestHost.Check(law.Storage(nominal,-x)== -law.Storage(nominal,x)&&law.Energy(nominal,-x)==law.Energy(nominal,x)
                    &&law.Differential(nominal,0)==nominal&&law.Differential(nominal,10)>nominal*.2,
                    "nonlinear "+kind+": reversible odd storage, even positive energy and positive saturation floor");
                double tiny=1e-8;
                SelfTestHost.Check(Math.Abs(law.Energy(nominal,tiny)/(.5*nominal*tiny*tiny)-1)<1e-12,
                    "nonlinear "+kind+": cancellation-safe small-state energy approaches the linear limit");
            }
            bool refused=false; try { Law(ElementKind.Capacitor,floor:0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"nonlinear storage: zero differential floor cannot introduce singular/unbounded saturation");
            refused=false; try { Law(ElementKind.Capacitor,max:1000); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"nonlinear storage: unbounded curve span is outside supported numerical window");
            var model=Model(ElementKind.Capacitor,Law(ElementKind.Capacitor)); var primary=P("C","F",1e-6); var value=new PartValue(primary,null,null,model);
            SelfTestHost.Check(value.All().Contains(model.NonlinearStorage.Knee),"nonlinear storage: curve coefficients participate in parameter quality attribution");
            var project=new LabProject(); var id=new ComponentInstanceId("nonlinearC"); project.Values.Set(id,value);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            bool found=loaded.Ok&&loaded.Project.Values.TryGet(id,out restored);
            SelfTestHost.Check(found&&restored.Passive.NonlinearStorage.ResidualFraction.Typ==.2&&loaded.Project.ToJson()==json,
                "nonlinear storage: curve and provenance round-trip in schema 24",loaded.Detail);
            var legacy=new LabProject(); legacy.Values.Set(id,new PartValue(primary,null,null,Model(ElementKind.Capacitor,null)));
            var old=LabProject.FromJson(legacy.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 23"));
            PartValue oldValue=null; bool has=old.Ok&&old.Project.Values.TryGet(id,out oldValue);
            SelfTestHost.Check(has&&oldValue.Passive.NonlinearStorage==null,"nonlinear storage: legacy project never gains invented dielectric/core physics",old.Detail);
        }
    }
}
