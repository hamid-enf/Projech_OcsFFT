using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperConductorSnapshotBoundaryTests
    {
        public static void Run()
        {
            InventoryOrder();
            ParameterInventoryIsolation();
            MaterialPreserved();
            LengthPreserved();
            DiameterPreserved();
            ResistivityPreserved();
            AlphaPreserved();
            InductancePreserved();
            CopperEstimatePreserved();
            AluminiumEstimatePreserved();
            ExplicitEvidencePreserved();
            ColdLawPreserved();
            HotLawPreserved();
            UncertaintyPreserved();
            ZeroAdditionalResistance();
            AdditionalResistanceUncertainty();
            LengthScaling();
            DiameterScaling();
            InductanceDoesNotChangeDcResistance();
            AllInputsSupportIsolated();
            AllInputsFrequencyIsolated();
            CopyOfCopyIsolated();
            WireCopyRetainsModel();
            WorkspaceCopyRetainsModel();
            HistoryCopyRetainsModel();
            DraftBuildRetainsModel();
            ReversedWireRetainsModel();
            InvalidAmbientRefusedAfterCopy();
            InvalidAdditionalRefusedAfterCopy();
            NullParameterBoundaries();
            MaterialBoundaries();
            LengthBoundaries();
            DiameterBoundaries();
            InductanceBoundaries();
            AlphaBoundaries();
            UnitBoundaries();
        }
        private static ParameterSpec Exact(string name,string unit,double value)
        {
            return ParameterSpec.Exact(name,unit,value,Evidence);
        }
        private static JumperConductorModel Model(ParameterSpec length=null,ParameterSpec diameter=null,
            ParameterSpec rho=null,ParameterSpec alpha=null,ParameterSpec inductance=null,string material="explicit conductor")
        {
            return new JumperConductorModel(material,length??Exact("length","m",.1),diameter??Exact("diameter","m",.0005),
                rho??Exact("rho","ohm*m",1.76e-8),alpha??Exact("alpha","1/K",.00393),inductance??Exact("L","H",1e-7));
        }
        private static ParameterSpec Contact() => Exact("contact","ohm",.02);
        private static void InventoryOrder()
        {
            var source=Model();
            var clone=JumperEditValue.Copy(source);
            var p=clone.Parameters.ToArray();
            Check(p.Length==5,"conductor copy retains five and only five inputs");
            Check(ReferenceEquals(p[0],clone.Length),"first input is explicit cut length");
            Check(ReferenceEquals(p[1],clone.Diameter),"second input is conductor diameter");
            Check(ReferenceEquals(p[2],clone.Resistivity25),"third input is reference resistivity");
            Check(ReferenceEquals(p[3],clone.TemperatureCoefficient),"fourth input is ambient coefficient");
            Check(ReferenceEquals(p[4],clone.Inductance),"fifth input is explicit lumped inductance");
        }
        private static void ParameterInventoryIsolation()
        {
            var source=Model();
            var clone=JumperEditValue.Copy(source);
            var exposed=clone.Parameters.ToArray();
            exposed[0]=Exact("replacement","m",1);
            Check(clone.Length.Typ==.1,"replacing enumerated array entry cannot replace conductor input");
            Check(source.Length.Typ==.1,"replacing copied inventory entry cannot change original cut length");
            Check(JumperEditValue.Same(source,clone),"enumeration container mutation cannot change copied model value");
        }
        private static void MaterialPreserved()
        {
            var source=Model(material:"alloy batch A / manual cut");
            var clone=JumperEditValue.Copy(source);
            Check(clone.Material==source.Material,"material label is not normalized into generic copper estimate");
            Check(!ReferenceEquals(source,clone),"conductor clone independently owned");
            Check(clone.Resistivity25.Provenance.Source==SourceKind.UserDefined,"material label cannot upgrade explicit evidence");
        }
        private static void LengthPreserved()
        {
            var source=Model(length:new ParameterSpec("cut","m",.09,.1,.11,Evidence));
            var clone=JumperEditValue.Copy(source);
            Check(clone.Length.Name=="cut"&&clone.Length.Unit=="m","cut length symbol and unit retained");
            Check(clone.Length.Min==.09&&clone.Length.Typ==.1&&clone.Length.Max==.11,"cut length uncertainty retained");
            Check(!ReferenceEquals(source.Length,clone.Length),"cut length parameter isolated");
            Check(!clone.Length.IsExact,"cut length copy does not erase tolerance");
        }
        private static void DiameterPreserved()
        {
            var source=Model(diameter:new ParameterSpec("bare.diameter","m",.0004,.0005,.0006,Evidence));
            var clone=JumperEditValue.Copy(source);
            Check(clone.Diameter.Name=="bare.diameter","bare conductor diameter not confused with insulation");
            Check(clone.Diameter.Min==.0004&&clone.Diameter.Max==.0006,"diameter uncertainty retained");
            Check(!ReferenceEquals(source.Diameter,clone.Diameter),"diameter metadata isolated");
            Check(clone.Diameter.Typ==.0005,"diameter copy does not convert metres to millimetres");
        }
        private static void ResistivityPreserved()
        {
            var source=Model(rho:new ParameterSpec("rho25","ohm*m",1.6e-8,1.7e-8,1.8e-8,Evidence));
            var clone=JumperEditValue.Copy(source);
            Check(clone.Resistivity25.Unit=="ohm*m","bulk resistivity dimension preserved");
            Check(clone.Resistivity25.Min==1.6e-8&&clone.Resistivity25.Max==1.8e-8,"bulk resistivity interval retained");
            Check(clone.Resistivity25.Typ==1.7e-8,"reference coefficient retained exactly");
            Check(!ReferenceEquals(source.Resistivity25,clone.Resistivity25),"bulk coefficient metadata isolated");
        }
        private static void AlphaPreserved()
        {
            var source=Model(alpha:new ParameterSpec("alpha","1/K",-.001,0,.001,Evidence));
            var clone=JumperEditValue.Copy(source);
            Check(clone.TemperatureCoefficient.Min==-.001,"negative supported alpha boundary retained");
            Check(clone.TemperatureCoefficient.Typ==0,"zero nominal alpha remains legal");
            Check(clone.TemperatureCoefficient.Max==.001,"positive alpha boundary retained");
            Check(clone.TemperatureCoefficient.Unit=="1/K","alpha dimension retained");
        }
        private static void InductancePreserved()
        {
            var source=Model(inductance:new ParameterSpec("series.L","H",0,1e-7,2e-7,Evidence));
            var clone=JumperEditValue.Copy(source);
            Check(clone.Inductance.Min==0,"explicit zero inductance corner retained");
            Check(clone.Inductance.Typ==1e-7&&clone.Inductance.Max==2e-7,"explicit lumped inductance interval retained");
            Check(clone.Inductance.Name=="series.L","inductance source symbol retained");
            Check(!ReferenceEquals(source.Inductance,clone.Inductance),"inductance metadata isolated");
        }
        private static void CopperEstimatePreserved()
        {
            var source=JumperConductorModel.Estimate(false,.12,.0006,2e-7);
            var clone=JumperEditValue.Copy(source);
            Check(clone.Resistivity25.Typ==1.76e-8,"generic copper reference value preserved");
            Check(clone.TemperatureCoefficient.Typ==.00393,"generic copper ambient coefficient preserved");
            Check(clone.Resistivity25.Provenance.Source==SourceKind.Estimated,"copied copper remains explicitly estimated");
            Check(clone.Resistivity25.Provenance.UncertaintyPct==100,"copied copper evidence uncertainty retained");
            Check(clone.Length.Typ==.12&&clone.Diameter.Typ==.0006,"explicit copper cut geometry retained");
        }
        private static void AluminiumEstimatePreserved()
        {
            var source=JumperConductorModel.Estimate(true,.12,.0006,2e-7);
            var clone=JumperEditValue.Copy(source);
            Check(clone.Resistivity25.Typ==2.88e-8,"generic aluminium reference value preserved");
            Check(clone.TemperatureCoefficient.Typ==.00403,"generic aluminium ambient coefficient preserved");
            Check(clone.Material==source.Material,"aluminium label not replaced with default copper");
            Check(clone.Inductance.Typ==2e-7,"aluminium copy retains explicit L rather than deriving from geometry");
            Check(JumperEditValue.Same(source,clone),"all aluminium source metadata retained");
        }
        private static void ExplicitEvidencePreserved()
        {
            var source=Model();
            var clone=JumperEditValue.Copy(source);
            var result=clone.ResistanceAt(25,Contact());
            Check(result.Provenance.Source==SourceKind.UserDefined,"all-explicit inputs remain user-defined not verified");
            Check(result.Provenance.Reference.Contains(source.Material),"derived evidence retains material attribution");
            Check(result.Unit=="ohm","derived output retains resistance dimension");
            Check(result.IsExact,"all exact supported inputs produce exact retained corners");
        }
        private static void ColdLawPreserved()
        {
            var source=Model();
            var clone=JumperEditValue.Copy(source);
            var actual=clone.ResistanceAt(-50,Contact());
            double expected=.02+4*1.76e-8*.1*(1+.00393*(-75))/(Math.PI*.0005*.0005);
            Near(actual.Typ,expected,"copied conductor retains cold ambient reference law");
            Check(JumperEditValue.Same(actual,source.ResistanceAt(-50,Contact())),"cold result and evidence equal across copy");
            Check(actual.Min>0,"cold copied conductor remains positive at supported endpoint");
        }
        private static void HotLawPreserved()
        {
            var source=Model();
            var clone=JumperEditValue.Copy(source);
            var actual=clone.ResistanceAt(150,Contact());
            double expected=.02+4*1.76e-8*.1*(1+.00393*125)/(Math.PI*.0005*.0005);
            Near(actual.Typ,expected,"copied conductor retains hot ambient reference law");
            Check(JumperEditValue.Same(actual,source.ResistanceAt(150,Contact())),"hot result and evidence equal across copy");
            Check(actual.Typ>clone.ResistanceAt(25,Contact()).Typ,"positive alpha still raises hot resistance");
        }
        private static void UncertaintyPreserved()
        {
            var source=Model(new ParameterSpec("length","m",.09,.1,.11,Evidence),
                new ParameterSpec("diameter","m",.0004,.0005,.0006,Evidence),
                new ParameterSpec("rho","ohm*m",1.6e-8,1.7e-8,1.8e-8,Evidence),
                new ParameterSpec("alpha","1/K",.003,.004,.005,Evidence));
            var clone=JumperEditValue.Copy(source);
            foreach(double temperature in new[] {-50.0,25.0,150.0})
            {
                var expected=source.ResistanceAt(temperature,Contact());
                var actual=clone.ResistanceAt(temperature,Contact());
                Check(JumperEditValue.Same(actual,expected),"copy retains all existing corner propagation at cold/reference/hot ambient");
                Check(actual.Min<actual.Typ&&actual.Typ<actual.Max,"copied interval does not collapse to nominal");
            }
        }
        private static void ZeroAdditionalResistance()
        {
            var clone=JumperEditValue.Copy(Model());
            var actual=clone.ResistanceAt(25,Exact("contact","ohm",0));
            double expected=4*1.76e-8*.1/(Math.PI*.0005*.0005);
            Near(actual.Typ,expected,"zero contact contribution retains positive bulk resistance");
            Check(actual.Min>0&&actual.IsExact,"zero contact does not zero or broaden explicit conductor result");
        }
        private static void AdditionalResistanceUncertainty()
        {
            var clone=JumperEditValue.Copy(Model());
            var contact=new ParameterSpec("contact","ohm",.01,.02,.03,Evidence);
            var zero=clone.ResistanceAt(25,Exact("zero","ohm",0));
            var result=clone.ResistanceAt(25,contact);
            Near(result.Min-zero.Min,.01,"additional lower contact corner retained after model copy");
            Near(result.Typ-zero.Typ,.02,"additional nominal contact corner retained after model copy");
            Near(result.Max-zero.Max,.03,"additional upper contact corner retained after model copy");
            Check(!result.IsExact,"contact uncertainty not erased by exact conductor geometry");
        }
        private static void LengthScaling()
        {
            var a=JumperEditValue.Copy(Model());
            var b=JumperEditValue.Copy(Model(length:Exact("length","m",.2)));
            var zero=Exact("contact","ohm",0);
            Near(b.ResistanceAt(25,zero).Typ,2*a.ResistanceAt(25,zero).Typ,"copied explicit cut length retains linear bulk scaling");
            Check(a.Length.Typ==.1&&b.Length.Typ==.2,"length scaling comparison cannot mutate source models");
        }
        private static void DiameterScaling()
        {
            var a=JumperEditValue.Copy(Model());
            var b=JumperEditValue.Copy(Model(diameter:Exact("diameter","m",.001)));
            var zero=Exact("contact","ohm",0);
            Near(b.ResistanceAt(25,zero).Typ,a.ResistanceAt(25,zero).Typ/4,"copied explicit diameter retains inverse area scaling");
            Check(a.Diameter.Typ==.0005&&b.Diameter.Typ==.001,"diameter scaling comparison preserves both explicit inputs");
        }
        private static void InductanceDoesNotChangeDcResistance()
        {
            var a=JumperEditValue.Copy(Model(inductance:Exact("L","H",0)));
            var b=JumperEditValue.Copy(Model(inductance:Exact("L","H",1)));
            Check(JumperEditValue.Same(a.ResistanceAt(25,Contact()),b.ResistanceAt(25,Contact())),"explicit series inductance not folded into DC bulk resistance");
            Check(a.Inductance.Typ==0&&b.Inductance.Typ==1,"both supported lumped inductance endpoints retained");
        }
        private static void AllInputsSupportIsolated()
        {
            var source=Model();
            foreach(var parameter in source.Parameters)
                parameter.Validity=new ValidityRange("ambient","C",-20,85);
            var clone=JumperEditValue.Copy(source);
            foreach(var parameter in clone.Parameters)
            {
                Check(parameter.Validity.Unit=="C"&&parameter.Validity.Max==85,"all conductor input support dimensions retained");
                parameter.Validity=null;
            }
            Check(source.Parameters.All(p=>p.Validity!=null),"clearing all clone support records cannot alter original inputs");
            Check(clone.Parameters.All(p=>p.Validity==null),"all copied input support independently mutable");
        }
        private static void AllInputsFrequencyIsolated()
        {
            var source=Model();
            foreach(var parameter in source.Parameters)
                parameter.ValidWithinFrequency(1,10000);
            var clone=JumperEditValue.Copy(source);
            foreach(var parameter in clone.Parameters)
                parameter.ValidWithinFrequency(10,1000);
            Check(source.Parameters.All(p=>p.FrequencyValidity.Min==1),"all original lower frequency bounds isolated from clone edits");
            Check(source.Parameters.All(p=>p.FrequencyValidity.Max==10000),"all original upper frequency bounds isolated from clone edits");
            Check(clone.Parameters.All(p=>p.FrequencyValidity.Max==1000),"all copied frequency supports independently editable");
        }
        private static void CopyOfCopyIsolated()
        {
            var source=Model();
            var first=JumperEditValue.Copy(source);
            var second=JumperEditValue.Copy(first);
            first.Diameter.ValidWithin(1e-6,.001);
            Check(source.Diameter.Validity==null,"intermediate copy edit cannot change original diameter support");
            Check(second.Diameter.Validity==null,"intermediate copy edit cannot change later snapshot support");
            Check(JumperEditValue.Same(source,second),"second generation retains full original input value");
        }
        private static void WireCopyRetainsModel()
        {
            var f=new JumperLifecycleFixture();
            var clone=f.Current().Clone();
            Check(JumperEditValue.Same(f.Current().Conductor,clone.Conductor),"wire domain snapshot retains complete conductor record");
            clone.Conductor.Resistivity25.ValidWithinFrequency(1,100);
            Check(f.Current().Conductor.Resistivity25.FrequencyValidity==null,"wire clone bulk support independently mutable");
            Check(f.Current().Conductor.Length.Typ==.1,"wire clone cannot replace explicit cut length");
        }
        private static void WorkspaceCopyRetainsModel()
        {
            var f=new JumperLifecycleFixture();
            var clone=f.Workspace.Clone();
            clone.Jumpers[0].Conductor.TemperatureCoefficient.ValidWithin(-.002,.002);
            Check(f.Current().Conductor.TemperatureCoefficient.Validity==null,"workspace snapshot alpha support isolated");
            Check(clone.Jumpers[0].Conductor.Material==f.Current().Conductor.Material,"workspace clone material evidence label retained");
            Check(clone.Jumpers[0].Conductor.Inductance.Typ==1e-7,"workspace clone lumped inductance retained");
        }
        private static void HistoryCopyRetainsModel()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var before=change.Before;
            before.Conductor.Resistivity25.ValidWithin(1e-8,3e-8);
            Check(change.Before.Conductor.Resistivity25.Validity==null,"history before conductor coefficient privately owned");
            change.Apply(f.Context,false);
            Check(JumperEditValue.Same(f.Current().Conductor,change.After.Conductor),"history adoption retains complete original material law");
            change.Undo(f.Context,false);
            Check(f.Current().Conductor.Resistivity25.Validity==null,"history undo cannot import exposed-copy support mutation");
        }
        private static void DraftBuildRetainsModel()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperGeometryText.FromWire(f.Moved()).Build(f.Context);
            Check(JumperEditValue.Same(candidate.Conductor,f.Current().Conductor),"text draft build retains full conductor source values");
            candidate.Conductor.Inductance.ValidWithinFrequency(1,100);
            Check(f.Current().Conductor.Inductance.FrequencyValidity==null,"built draft inductance support not aliased");
            Check(candidate.Conductor.Length.Typ==.1,"text draft geometry cannot recalculate cut length");
        }
        private static void ReversedWireRetainsModel()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Reverse(f.Workspace,f.Current());
            Check(candidate.Start.Equals(f.Hole(1)),"reverse fixture actually changes endpoint orientation");
            Check(JumperEditValue.Same(candidate.Conductor,f.Current().Conductor),"reverse retains same material law and explicit geometry");
            candidate.Conductor.Length.ValidWithin(.01,1);
            Check(f.Current().Conductor.Length.Validity==null,"reverse result conductor metadata separately owned");
        }
        private static void InvalidAmbientRefusedAfterCopy()
        {
            var clone=JumperEditValue.Copy(Model());
            foreach(double temperature in new[] {-50.001,150.001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                RejectArgument(()=>clone.ResistanceAt(temperature,Contact()),"copy cannot relax supported ambient law envelope");
            Check(clone.TemperatureCoefficient.Typ==.00393,"unsupported ambient refusal cannot rewrite alpha");
        }
        private static void InvalidAdditionalRefusedAfterCopy()
        {
            var clone=JumperEditValue.Copy(Model());
            RejectArgument(()=>clone.ResistanceAt(25,null),"copy still requires explicit contact resistance");
            RejectArgument(()=>clone.ResistanceAt(25,Exact("wrong","V",.02)),"copy cannot accept voltage as additional resistance");
            RejectArgument(()=>clone.ResistanceAt(25,Exact("negative","ohm",-.01)),"copy cannot accept negative contact coefficient");
            Check(clone.Length.Typ==.1,"invalid additional input cannot change cut length");
        }
        private static void NullParameterBoundaries()
        {
            var p=Model();
            RejectArgument(()=>new JumperConductorModel("m",null,p.Diameter,p.Resistivity25,p.TemperatureCoefficient,p.Inductance),"missing length refused");
            RejectArgument(()=>new JumperConductorModel("m",p.Length,null,p.Resistivity25,p.TemperatureCoefficient,p.Inductance),"missing diameter refused");
            RejectArgument(()=>new JumperConductorModel("m",p.Length,p.Diameter,null,p.TemperatureCoefficient,p.Inductance),"missing resistivity refused");
            RejectArgument(()=>new JumperConductorModel("m",p.Length,p.Diameter,p.Resistivity25,null,p.Inductance),"missing alpha refused");
            RejectArgument(()=>new JumperConductorModel("m",p.Length,p.Diameter,p.Resistivity25,p.TemperatureCoefficient,null),"missing inductance refused");
        }
        private static void MaterialBoundaries()
        {
            foreach(string material in new[] {null,""," ",new string('x',161)})
                RejectArgument(()=>Model(material:material),"missing or unbounded material attribution refused");
            var source=Model(material:new string('x',160));
            Check(JumperEditValue.Copy(source).Material.Length==160,"supported maximum material label survives copy");
        }
        private static void LengthBoundaries()
        {
            RejectArgument(()=>Model(length:Exact("length","m",0)),"zero cut length refused");
            RejectArgument(()=>Model(length:Exact("length","m",-.1)),"negative cut length refused");
            RejectArgument(()=>Model(length:Exact("length","m",100.001)),"unsupported cut length refused");
            var clone=JumperEditValue.Copy(Model(length:Exact("length","m",100)));
            Check(clone.Length.Typ==100,"supported maximum cut length preserved");
        }
        private static void DiameterBoundaries()
        {
            RejectArgument(()=>Model(diameter:Exact("diameter","m",0)),"zero diameter refused");
            RejectArgument(()=>Model(diameter:Exact("diameter","m",.5e-6)),"below-supported diameter refused");
            RejectArgument(()=>Model(diameter:Exact("diameter","m",.020001)),"above-supported diameter refused");
            Check(JumperEditValue.Copy(Model(diameter:Exact("diameter","m",1e-6))).Diameter.Typ==1e-6,"minimum supported diameter survives copy");
            Check(JumperEditValue.Copy(Model(diameter:Exact("diameter","m",.02))).Diameter.Typ==.02,"maximum supported diameter survives copy");
        }
        private static void InductanceBoundaries()
        {
            RejectArgument(()=>Model(inductance:Exact("L","H",-1e-9)),"negative lumped inductance refused");
            RejectArgument(()=>Model(inductance:Exact("L","H",1.000001)),"unsupported lumped inductance refused");
            Check(JumperEditValue.Copy(Model(inductance:Exact("L","H",0))).Inductance.Typ==0,"zero optional series L survives copy");
            Check(JumperEditValue.Copy(Model(inductance:Exact("L","H",1))).Inductance.Typ==1,"maximum supported series L survives copy");
        }
        private static void AlphaBoundaries()
        {
            RejectArgument(()=>Model(alpha:Exact("alpha","1/K",.02)),"alpha producing nonpositive cold factor refused");
            RejectArgument(()=>Model(alpha:Exact("alpha","1/K",-.01)),"alpha producing nonpositive hot factor refused");
            var clone=JumperEditValue.Copy(Model(alpha:Exact("alpha","1/K",0)));
            Near(clone.ResistanceAt(-50,Contact()).Typ,clone.ResistanceAt(150,Contact()).Typ,"zero alpha remains ambient-independent after copy");
            Check(clone.TemperatureCoefficient.Typ==0,"copy does not substitute default copper alpha for explicit zero");
        }
        private static void UnitBoundaries()
        {
            RejectArgument(()=>Model(length:Exact("length","mm",.1)),"cut length must be SI metres");
            RejectArgument(()=>Model(diameter:Exact("diameter","mm",.0005)),"diameter must be SI metres");
            RejectArgument(()=>Model(rho:Exact("rho","ohm",1e-8)),"resistivity cannot be interpreted as lumped resistance");
            RejectArgument(()=>Model(alpha:Exact("alpha","K",.004)),"temperature coefficient must be inverse kelvin");
            RejectArgument(()=>Model(inductance:Exact("L","mH",1e-7)),"explicit inductance must be SI henries");
        }
    }
}
