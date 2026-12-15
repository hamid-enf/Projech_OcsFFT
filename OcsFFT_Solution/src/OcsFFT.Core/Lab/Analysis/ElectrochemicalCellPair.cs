using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ElectrochemicalCellPairTopology { Series, ParallelFiniteBus }
    public static class ElectrochemicalCellPair
    {
        public static PhysicalAssemblyDocument Educational(ElectrochemicalCellPairTopology topology=ElectrochemicalCellPairTopology.Series)
        {
            if(!Enum.IsDefined(topology)) throw new ArgumentException("Exact named two-cell electrical topology required.");
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit two-cell shared-node circuit with unequal declared chemical inventories; no BMS, matching, balancing controller or pack safety qualification");
            var first=ElectrochemicalCellDesign.Educational();
            var secondModel=first.Model.With("initialFraction",.45,evidence).With("seriesOhms",.25,evidence);
            var second=new ElectrochemicalCellDesign(secondModel,first.Experiment,first.Inputs.Export());
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
            var parts=new List<AssemblyComponent>();
            var chamber=AssemblyDrive.Constant(first.V("ambientKelvin"));
            void Cell(string id,ElectrochemicalCellDesign design,string p,string n,double x)
            {
                parts.Add(new AssemblyComponent(id,null,null,.1,.04,.025,.01,null,null,AssemblyDrive.Constant(0),chamber,new AssemblyPose(x,0,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n),analog:ElectrochemicalCellRecipes.Construction(design)));
            }
            void Resistor(string id,string p,string n,double ohms,double x,double y)
            {
                parts.Add(new AssemblyComponent(id,AssemblyPrimitive.Resistor,ParameterSpec.Exact("value","ohm",ohms,evidence),.1,.015,.005,.005,null,null,AssemblyDrive.Constant(0),chamber,new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
            }
            double firstOcv=first.Model.OpenCircuitVolts(first.Model.V("initialFraction"));
            double secondOcv=secondModel.OpenCircuitVolts(secondModel.V("initialFraction"));
            if(topology==ElectrochemicalCellPairTopology.Series)
            {
                nodes.Add(new AssemblyNode("mid",secondOcv));
                nodes.Add(new AssemblyNode("pack",firstOcv+secondOcv));
                Cell("cell-upper",first,"pack","mid",-.05);
                Cell("cell-lower",second,"mid","0",.02);
                Resistor("pack-load","pack","0",20,.1,.04);
                Resistor("upper-passive-bleed","pack","mid",10000,-.05,.05);
                Resistor("lower-passive-bleed","mid","0",10000,.02,.05);
            }
            else
            {
                nodes.Add(new AssemblyNode("first-tab",firstOcv));
                nodes.Add(new AssemblyNode("second-tab",secondOcv));
                nodes.Add(new AssemblyNode("pack",(firstOcv+secondOcv)*.5));
                Cell("cell-first",first,"first-tab","0",-.05);
                Cell("cell-second",second,"second-tab","0",.02);
                Resistor("first-bus","first-tab","pack",.4,-.05,.05);
                Resistor("second-bus","second-tab","pack",.4,.02,.05);
                Resistor("pack-load","pack","0",20,.1,.04);
            }
            return new PhysicalAssemblyDocument("actual.two-cell."+topology,Math.Min(first.Step,second.Step),first.Duration,nodes,parts);
        }
        public static string Describe(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var cells=document.Components.Where(p=>p.Analog?.ElectrochemicalCell!=null).ToArray();
            if(cells.Length<2) throw new ArgumentException("At least two actual cell constructions required.");
            return "Actual multi-cell shared-node circuit\n"+string.Join("\n",cells.Select(p=>p.Id+": P="+p.Node("P")+", N="+p.Node("N")+"; independent model="+p.Analog.ElectrochemicalCell.Id))+"\nEach cell retains independent remaining charge, polarization and temperature; current is not replayed from a single-cell trace. Parallel equalization is limited by explicit finite bus and internal resistances. Series terminal common-mode voltage is not confused with per-cell voltage. Bleed resistors are passive loads, not a BMS. No weakest-cell capacity prediction, short-circuit safety, contactor, fuse, cell matching, thermal coupling or commercial pack qualification is implied.";
        }
    }
}
