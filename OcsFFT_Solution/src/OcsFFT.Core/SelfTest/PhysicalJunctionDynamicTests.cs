using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalJunctionDynamicTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Explicit independent physical-junction contract fixture, not manufacturer calibration");
        private static ParameterSpec P(string name,string unit,double value) => ParameterSpec.Exact(name,unit,value,Evidence);
        private static RetainedPhysicalScalar S(string name,string unit,double value) => RetainedPhysicalScalar.Exact(P(name,unit,value));
        public static void Run()
        {
            Depletion();
            Diffusion();
            Population();
            Optical();
            MutualField();
        }
        private static JunctionExtension Extension(double minimum,double maximum,JunctionDepletionModel depletion=null,JunctionDiffusionModel diffusion=null,PinCarrierModel pin=null,PhotodiodeIlluminationModel optics=null)
        {
            return new JunctionExtension(P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),P("BVtemp","V/K",0),optics?.Photocurrent()??P("Iphoto","A",0),P("Vmin","V",minimum),P("Vmax","V",maximum),"Explicit original independent law fixture",depletion:depletion,diffusion:diffusion,pin:pin,illumination:optics);
        }
        private static InfrastructureJunctionLaw Law(JunctionExtension extension)
        {
            return InfrastructureJunctionLaw.From(new PartValue(P("Is","A",1e-12),P("n","",1.5),P("Rs","ohm",0),junction:extension),25);
        }
        private static void Depletion()
        {
            var model=JunctionDepletionModel.Educational(1e-9,.7,.4,-5,1e6,"independent contract fixture");
            var law=Law(Extension(-5,0,depletion:model));
            SelfTestHost.Check(law.Dynamics.Kind==InfrastructureJunctionDynamicsKind.ReverseDepletion,"original reverse charge remains a distinct retained charge law");
            Reject(()=>law.Current(.01,out _,true));
            var branch=Junction(law);
            var document=Document(Network(branch),-1);
            var run=PhysicalAssemblyRun.Solve(document);
            var point=new PhysicalJunctionDynamicState(run.Document.Components.Single(p=>p.Id=="load"),branch,run.Samples[run.Samples.Count-2],run.Samples.Last());
            Close(point.TotalAmps,point.ConductionAmps+point.ChargeAmps,1e-15,"accepted terminal current retains actual charge-difference current");
            Close(point.WorkResidual,0,1e-10,"reverse depletion interval work uses exact integral field energy");
            SelfTestHost.Check(point.StoredJoules>=0&&point.DifferentialFarads>0,"accepted reverse field energy and differential capacitance remain physical");
            var receipt=new PhysicalBranchReceipt(run.Document.Components.Single(p=>p.Id=="load"),branch,run.Samples[run.Samples.Count-2],run.Samples.Last());
            Close(receipt.IdentityResidual,point.WorkResidual,1e-20,"unified physical receipt and independent dynamic reconstruction agree");
            string json=AssemblyInfrastructureJson.Write(Network(branch));
            SelfTestHost.Check(json.Contains("\"version\": 3")&&AssemblyInfrastructureJson.Write(AssemblyInfrastructureJson.Read(json))==json,"dynamic original coefficient evidence roundtrips through nested format three");
            Reject(()=>AssemblyInfrastructureJson.Read(json.Replace("\"version\": 3","\"version\": 2")));
            Reject(()=>law.Dynamics.CheckFrequency(2e6));
        }
        private static void Diffusion()
        {
            var model=JunctionDiffusionModel.Educational(1e-6,1e-10,"independent dynamic contract");
            var law=Law(Extension(model.MinimumVoltage.Typ,model.MaximumVoltage.Typ,diffusion:model));
            double voltage=Math.Min(.2,law.DiffusionLaw.AcceptedForwardCeiling*.5);
            double nominal=law.Dynamics.Diffusion.BaseCapacitance.Typ;
            SelfTestHost.Check(law.DiffusionLaw.Differential(nominal,voltage)>nominal,"declared mobile diffusion charge contributes its own voltage derivative");
            Reject(()=>law.Current(law.DiffusionLaw.AcceptedForwardCeiling+.001,out _,true));
            var section=PhysicalJunctionCharacterization.Sample(Junction(law),0,voltage,16);
            SelfTestHost.Check(section.Points.Last().StoredEnergy>0&&section.Points.Last().Charge>0,"actual dynamic section exposes signed charge and integral energy without integrating a fake circuit");
            var run=PhysicalAssemblyRun.Solve(Document(Network(Junction(law)),voltage));
            var history=new PhysicalJunctionDynamicHistory(run,"load","junction");
            Close(history.Closure,0,1e-9,"quasistatic diffusion conduction/storage/method-work history closes");
        }
        private static void Population()
        {
            var model=PinCarrierModel.Educational();
            var law=Law(Extension(model.MinimumVoltage.Typ,model.MaximumVoltage.Typ,pin:model));
            Reject(()=>law.Current(.1,out _,true));
            Reject(()=>PhysicalJunctionCharacterization.Sample(Junction(law),0,.1,16));
            var section=PhysicalJunctionCharacterization.Sample(Junction(law),0,.1,16,population:1e-10);
            SelfTestHost.Check(section.FixedPopulation==1e-10&&section.Points.All(p=>p.Population==1e-10),"PIN characteristic requires one explicitly prescribed population rather than deriving memory from terminal voltage");
            var run=PhysicalAssemblyRun.Solve(Document(Network(Junction(law)),.05));
            var branch=run.Document.Components.Single(p=>p.Id=="load").Infrastructure.Branches.Single();
            var point=new PhysicalJunctionDynamicState(run.Document.Components.Single(p=>p.Id=="load"),branch,run.Samples[run.Samples.Count-2],run.Samples.Last());
            SelfTestHost.Check(point.Charge>=0&&point.Charge<=model.MaximumCharge.Typ,"actual accepted independent PIN population obeys original domain");
            Close(point.WorkResidual,0,1e-9,"PIN contact/bulk/recombination/leakage and population energy close actual work");
            Reject(()=>law.PinLaw.ValidateSmallSignalBias(0,0));
            var json=AssemblyInfrastructureJson.Write(Network(Junction(law)));
            SelfTestHost.Check(AssemblyInfrastructureJson.Read(json).Branches.Single().JunctionLaw.PinLaw!=null,"PIN constructor binding survives strict retained law serialization");
        }
        private static void Optical()
        {
            var dark=PhotodiodeIlluminationModel.Educational();
            var optical=dark.AtIrradianceScale(1,Evidence);
            var law=Law(Extension(-5,.5,optics:optical));
            SelfTestHost.Check(law.Optics.Model.TotalPhotocurrent()==0,"dark zero spectral irradiance remains an explicit optical construction, not an absent model");
            var json=AssemblyInfrastructureJson.Write(Network(Junction(law)));
            var restored=AssemblyInfrastructureJson.Read(json).Branches.Single().JunctionLaw;
            Close(restored.Optics.Model.ActiveArea.Typ,optical.ActiveArea.Typ,0,"optical area and original spectral settings roundtrip independently from electrical coefficients");
            SelfTestHost.Check(restored.Optics.Lines.Count==optical.Lines.Count,"all stationary spectrum lines survive instead of collapsing to an unowned Iphoto scalar");
            var run=PhysicalAssemblyRun.Solve(Document(Network(Junction(law)),-.1));
            Close(new PhysicalJunctionDynamicHistory(run,"load","junction").Closure,0,1e-9,"stationary optical-source electrical export remains a separate work account");
        }
        private static void MutualField()
        {
            var field=new InfrastructureMutualField("field",new[] {"w1","w2"},new[] {1.0,2.0},new[] {1,-1},S("L","H",.001),S("k","1",.9),"Explicit independent shared-field contract",S("turnsRatio","1",2));
            Close(field.Inductance(0,1),field.Inductance(1,0),0,"original shared winding matrix is reciprocal");
            SelfTestHost.Check(field.Energy(new[] {1.0,1.0})>0&&field.Inductance(0,1)<0,"signed opposite dots alter mutual coupling, not positive complete field energy");
            var parts=field.PartitionedEnergy(new[] {1.0,1.0});
            Close(parts.Sum(),field.Energy(new[] {1.0,1.0}),1e-18,"signed individual winding energy partitions sum to the common field");
            var nodes=new[] {new InfrastructureNode("p1","p1","P1",0),new InfrastructureNode("n1","n1","N1",0),new InfrastructureNode("p2","p2","P2",0),new InfrastructureNode("n2","n2","N2",0),new InfrastructureNode("i1","i1",null,0),new InfrastructureNode("i2","i2",null,0)};
            InfrastructureBranch R(string id,string p,string n) => new InfrastructureBranch(id,id,InfrastructureBranchKind.Resistance,p,n,1,"Explicit original copper",SourceKind.UserDefined);
            InfrastructureBranch L(string id,string p,string n,int row) => new InfrastructureBranch(id,id,InfrastructureBranchKind.Inductance,p,n,field.Inductance(row,row),"Original independent diagonal",SourceKind.UserDefined);
            var network=new AssemblyInfrastructure(nodes,new[] {R("r1","p1","i1"),R("r2","p2","i2"),L("w1","i1","n1",0),L("w2","i2","n2",1)},"Explicit two isolated windings",mutualFields:new[] {field});
            string json=AssemblyInfrastructureJson.Write(network);
            SelfTestHost.Check(json.Contains("\"version\": 4")&&AssemblyInfrastructureJson.Write(AssemblyInfrastructureJson.Read(json))==json,"all original common-field signs, ratio evidence and independent branch references roundtrip through format four");
            Reject(()=>AssemblyInfrastructureJson.Read(json.Replace("\"version\": 4","\"version\": 3")));
            var component=new AssemblyComponent("magnetic",null,null,.1,.02,.01,.01,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P1","a"),new KeyValuePair<string,string>("N1","0"),new KeyValuePair<string,string>("P2","b"),new KeyValuePair<string,string>("N2","c")},infrastructure:network);
            AssemblyComponent Primitive(string id,AssemblyPrimitive kind,string positive,string negative,double value,double drive=0)
            {
                string unit=kind==AssemblyPrimitive.VoltageDriver?"V":"ohm";
                return new AssemblyComponent(id,kind,P("coefficient",unit,value),10,.01,.005,.005,null,null,AssemblyDrive.Constant(drive),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P",positive),new KeyValuePair<string,string>("N",negative)});
            }
            var document=new PhysicalAssemblyDocument("actual-reciprocal-field",1e-7,1e-5,new[] {new AssemblyNode("0",0),new AssemblyNode("a",0),new AssemblyNode("b",0),new AssemblyNode("c",0)},new[] {
                component,Primitive("source",AssemblyPrimitive.VoltageDriver,"a","0",10,1),Primitive("load",AssemblyPrimitive.Resistor,"b","c",1000),Primitive("reference",AssemblyPrimitive.Resistor,"c","0",1e8)
            });
            var run=PhysicalAssemblyRun.Solve(document);
            var receipt=new PhysicalMutualFieldReceipt(run,"magnetic","field",run.Samples.Count-1);
            Close(receipt.Residual,0,1e-10,"actual editable-node shared winding transient retains reciprocal common-field energy and BE defect");
            var last=run.Samples.Last();
            var prior=run.Samples[run.Samples.Count-2];
            var branchReceipts=component.Infrastructure.Branches.Where(b=>b.Kind==InfrastructureBranchKind.Inductance).Select(b=>new PhysicalBranchReceipt(component,b,prior,last)).ToArray();
            Close(branchReceipts.Sum(r=>r.MutualExchangeWork.GetValueOrDefault()),0,1e-15,"signed individual winding field exchange cancels only across the full shared field");
            SelfTestHost.Check(branchReceipts.All(r=>Math.Abs(r.IdentityResidual)<1e-10),"individual winding work closure exposes mutual exchange instead of calling it heat, numerical loss or an external source");
            var operating=new PhysicalFamilyOperatingSnapshot(run,"magnetic",run.Samples.Count-1);
            SelfTestHost.Check(operating.States.Count==4&&operating.Terminals.Count==4,"unified physical family inspection retains two electrical winding-current states and two private copper-node potentials without fabricating a single equivalent branch");
            var matrix=new PhysicalMutualFieldCharacterization(component,"field",1000);
            var voltage=matrix.VoltagesForCurrents(new[] {Complex.One,Complex.Zero});
            Close(voltage[1].Real,0,1e-18,"open receiving winding has no invented copper current or resistive coupling");
            var loaded=matrix.Loaded(0,50,new double?[] {null,1000});
            Close(loaded.PowerResidual,0,1e-12,"full isolated winding phasor response closes source/copper/load power");
            Reject(()=>matrix.Loaded(0,50,new double?[] {100,1000}));
            Reject(()=>new InfrastructureMutualField("bad",new[] {"w1","w2"},new[] {1.0,2.0},new[] {1,0},S("L","H",.001),S("k","1",.9),"bad dot"));
        }
        private static InfrastructureBranch Junction(InfrastructureJunctionLaw law) => new InfrastructureBranch("junction","actual-junction",InfrastructureBranchKind.Junction,"p","n",0,"Independent exact law fixture",SourceKind.UserDefined,junctionLaw:law);
        private static AssemblyInfrastructure Network(InfrastructureBranch branch) => new AssemblyInfrastructure(new[] {new InfrastructureNode("p","actual-p","P",0),new InfrastructureNode("n","actual-n","N",0)},new[] {branch},"Independent dynamic junction contract fixture");
        private static PhysicalAssemblyDocument Document(AssemblyInfrastructure network,double drive)
        {
            var source=new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,P("support","V",10),10,.01,.005,.005,null,null,AssemblyDrive.Constant(drive),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")});
            var load=new AssemblyComponent("load",null,null,.1,.01,.005,.005,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(.02,0,0,0),new[] {new KeyValuePair<string,string>("P","input"),new KeyValuePair<string,string>("N","0")},infrastructure:network);
            return new PhysicalAssemblyDocument("actual-dynamic-contract",1e-7,1e-5,new[] {new AssemblyNode("0",0),new AssemblyNode("input",0)},new[] {source,load});
        }
        private static void Close(double a,double b,double tolerance,string message) => SelfTestHost.Check(Math.Abs(a-b)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            catch(InvalidOperationException) {rejected=true;}
            SelfTestHost.Check(rejected,"contradictory or unsupported dynamic junction/mutual-field claim is refused");
        }
    }
}
