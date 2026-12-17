using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalConstitutiveTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Explicit educational constitutive contract fixture, not manufacturer data");
        private static ParameterSpec P(string name,string unit,double value) => ParameterSpec.Exact(name,unit,value,Evidence);
        private static RetainedPhysicalScalar S(string name,string unit,double value) => RetainedPhysicalScalar.Exact(P(name,unit,value));
        public static void Run()
        {
            ExactEvidence();
            NonlinearStorage();
            ThermalSolve();
            JunctionConstruction();
        }
        private static void ExactEvidence()
        {
            Reject(()=>RetainedPhysicalScalar.Exact(new ParameterSpec("C","F",1e-6,2e-6,3e-6,Evidence)));
            var exact=P("C","F",1e-6);
            exact.ValidWithinFrequency(10,10000);
            Reject(()=>RetainedPhysicalScalar.Exact(exact));
            var estimated=P("R","ohm",100);
            var copied=RetainedPhysicalScalar.Exact(estimated).RequireExact("ohm");
            SelfTestHost.Check(copied.IsExact&&copied.Provenance.Reference==Evidence.Reference,"constitutive freezing retains independent exact evidence");
            Reject(()=>new InfrastructureBranch("invalid","invalid",InfrastructureBranchKind.Resistance,"p","n",100,"Estimate without original uncertainty",SourceKind.Estimated));
        }
        private static void NonlinearStorage()
        {
            var law=new InfrastructureStorageLaw(ElementKind.Capacitor,S("knee","V",1),S("residualFraction","1",.2),S("maximumAbsoluteState","V",5));
            double q=law.Storage(1e-6,2);
            double d=law.Differential(1e-6,2);
            SelfTestHost.Check(Math.Abs(q-2*d)>1e-8,"nonlinear charge is not differential capacitance times voltage");
            Close(law.Energy(1e-6,2),law.Energy(1e-6,-2),1e-18,"reversible field energy is symmetric");
            SelfTestHost.Check(law.StepDefect(1e-6,0,1)>0,"monotone charge law retains positive backward-Euler defect");
            Reject(()=>law.Validate(5.1));
            var branch=new InfrastructureBranch("c","actual.capacitor",InfrastructureBranchKind.Capacitance,"p","n",1e-6,"Exact charge curve",SourceKind.UserDefined,storageLaw:law);
            var network=Network(branch);
            string json=AssemblyInfrastructureJson.Write(network);
            SelfTestHost.Check(AssemblyInfrastructureJson.Write(AssemblyInfrastructureJson.Read(json))==json,"nonlinear branch law and exact coefficient provenance roundtrip under nested format two");
            Reject(()=>AssemblyInfrastructureJson.Read(json.Replace("\"version\": 2","\"version\": 1")));
            var run=PhysicalAssemblyRun.Solve(Document(network));
            var part=run.Document.Components.Single(c=>c.Infrastructure!=null);
            var after=run.Samples.Last();
            var before=run.Samples[run.Samples.Count-2];
            var receipt=new PhysicalBranchReceipt(part,part.Infrastructure.Branches.Single(),before,after);
            Close(receipt.IdentityResidual,0,1e-12,"accepted nonlinear capacitor energy uses Q difference and integral field energy");
            var curve=PhysicalConstitutiveSweep.Storage(branch,-2,2,32);
            SelfTestHost.Check(curve.Points.Count==33&&curve.Points.All(p=>p.Differential>0),"actual sampled curve remains bounded and monotone in charge");
            var bad=new PhysicalAssemblyDocument("bad-initial",1e-5,.001,new[] {new AssemblyNode("0",0),new AssemblyNode("input",6)},run.Document.Components);
            Reject(()=>new AssemblyUnknownLayout(bad));
        }
        private static void ThermalSolve()
        {
            var thermal=new InfrastructureThermalLaw(S("R","ohm",100),S("tcr","1/K",.004),S("Rtheta","K/W",100),S("Ctheta","J/K",.01),S("TmodelMax","degC",150),25);
            var branch=new InfrastructureBranch("r","actual.resistor",InfrastructureBranchKind.Resistance,"p","n",100,"Exact thermal resistor",SourceKind.UserDefined,thermalLaw:thermal);
            var run=PhysicalAssemblyRun.Solve(Document(Network(branch)));
            var part=run.Document.Components.Single(c=>c.Infrastructure!=null);
            var after=run.Samples.Last();
            var before=run.Samples[run.Samples.Count-2];
            var receipt=new PhysicalPassiveThermalInterval(part,part.Infrastructure.Branches.Single(),before,after);
            SelfTestHost.Check(receipt.Kelvin>298.15&&receipt.Resistance>100,"Joule heating changes the same shared-network resistor temperature and TCR resistance");
            Close(receipt.Residual,0,1e-9,"thermal accepted work equals storage change plus ambient exchange");
            var curve=PhysicalConstitutiveSweep.Thermal(branch,298.15,400,16);
            SelfTestHost.Check(curve.Points.Last().Storage>curve.Points.First().Storage,"retained TCR section evaluates actual R(T)");
            string json=AssemblyInfrastructureJson.Write(part.Infrastructure);
            SelfTestHost.Check(AssemblyInfrastructureJson.Read(json).Branches.Single().ThermalLaw.InitialKelvin==298.15,"computed thermal properties do not compete with serialized retained coefficients");
        }
        private static void JunctionConstruction()
        {
            var voltageWindow=new JunctionExtension(P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),
                P("BVtemp","V/K",0),P("Iphoto","A",0),P("Vmin","V",-.1),P("Vmax","V",.6),
                "Explicit retained reverse/forward voltage window for strict physical input");
            var value=new PartValue(P("Is","A",1e-12),P("n","",1.5),P("Rs","ohm",5),junction:voltageWindow);
            var law=InfrastructureJunctionLaw.From(value,25);
            double current=law.Current(.4,out double conductance,true);
            SelfTestHost.Check(current>0&&conductance>0,"dimensionless original emission survives independent junction freezing");
            var branch=new InfrastructureBranch("d","actual.junction",InfrastructureBranchKind.Junction,"p","n",0,"Independent exact Is/n/Rs",SourceKind.UserDefined,junctionLaw:law);
            string json=AssemblyInfrastructureJson.Write(Network(branch));
            var restored=AssemblyInfrastructureJson.Read(json).Branches.Single().JunctionLaw;
            Close(restored.Current(.4,out _,true),current,0,"independent exact junction terminal law roundtrips without package-derived coefficients");
            Reject(()=>law.Current(-1,out _,true));
            var characteristic=PhysicalJunctionCharacterization.Sample(branch,0,.4,16);
            SelfTestHost.Check(characteristic.Points.Count==17&&characteristic.Points.Last().Current>characteristic.Points.First().Current,"actual terminal characteristic uses retained series-resistance solve");
        }
        private static AssemblyInfrastructure Network(InfrastructureBranch branch)
        {
            return new AssemblyInfrastructure(new[] {new InfrastructureNode("p","actual.input","P",0),new InfrastructureNode("n","actual.return","N",0)},new[] {branch},"Independent shared constitutive contract fixture");
        }
        private static PhysicalAssemblyDocument Document(AssemblyInfrastructure network)
        {
            var source=new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,P("support","V",10),10,.01,.005,.005,null,null,AssemblyDrive.Constant(1),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")});
            var load=new AssemblyComponent("load",null,null,.1,.01,.005,.005,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(.02,0,0,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")},infrastructure:network);
            return new PhysicalAssemblyDocument("constitutive-fixture",1e-5,.001,new[] {new AssemblyNode("0",0),new AssemblyNode("input",0)},new[] {source,load});
        }
        private static void Close(double a,double b,double tolerance,string message) => SelfTestHost.Check(Math.Abs(a-b)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            catch(InvalidOperationException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported/contradictory physical constitutive input is refused");
        }
    }
}
