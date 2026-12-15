using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalOperatingBoundaryTests
    {
        private const string Evidence="Authored unrun physical operating-boundary witness";
        public static void Run()
        {
            DriverControls();
            DriverConstant();
            DriverTimeline();
            DriverSupportRefusals();
            DriverCoefficientCannotContradictBoundary();
            DriverConstructorSupport();
            DriverConstructorTimelineSupport();
            PortableRecordCannotLowerSourceSupport();
            PortableRecordCannotHideExcessivePlateau();
            FullAssemblyCannotImportContradictorySourceSupport();
            PrimitiveCoefficient();
            PrimitiveSeriesCoefficient();
            CoefficientIdentityRefusals();
            CoefficientValueRefusals();
            CoefficientEvidenceRefusals();
            ManualPosition();
            ManualPositionBoundaries();
            ManualPositionIsNotExternalTimeline();
            UnsupportedControlRefusals();
            BoundaryNullRefusal();
            ControlReviewIsReadOnly();
        }
        private static LabProject Project()
        {
            var builder=new AssemblyRecipeBuilder("fixture.operation");
            builder.Node("signal");
            builder.Primitive("driver",AssemblyPrimitive.VoltageDriver,"signal","0",10,0,0,AssemblyDrive.Constant(5),2);
            builder.Primitive("load",AssemblyPrimitive.Resistor,"signal","0",1000,.04,0);
            return ProjectPhysicalEdits.ImportAssembly(builder.Build(.00001,.001));
        }
        private static readonly ComponentInstanceId Driver=new ComponentInstanceId("assembly.driver");
        private static readonly ComponentInstanceId Load=new ComponentInstanceId("assembly.load");
        private static AssemblyComponent Construction(LabProject p,ComponentInstanceId id) => p.PhysicalParts.Require(id).Construction();
        private static void DriverControls()
        {
            var p=Project();
            var controls=ProjectPhysicalOperation.Controls(p.PhysicalParts.Require(Driver));
            SelfTestHost.Check(controls.Count==1&&controls[0].Key=="drive","driver controls: only actual prescribed EMF is exposed");
            SelfTestHost.Check(controls[0].Unit=="V","driver controls: external boundary retains voltage units");
            SelfTestHost.Check(ProjectPhysicalOperation.Controls(p.PhysicalParts.Require(Load)).Count==0,"driver controls: passive resistor is not exposed as external ideal voltage source");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalOperation.Controls(null),"driver controls: null physical construction refused");
        }
        private static void DriverConstant()
        {
            var source=Project();
            string saved=source.ToJson();
            var after=ProjectPhysicalOperation.SetConstant(source,Driver,"drive",-4);
            var c=Construction(after,Driver);
            SelfTestHost.Check(c.Drive.Before==-4&&c.Drive.During==-4,"driver constant: requested signed external EMF retained");
            SelfTestHost.Check(c.SeriesOhms==2,"driver constant: output remains finite resistance rather than ideal imposed node");
            SelfTestHost.Check(c.Value.Typ==10,"driver constant: declared support remains independent of current boundary value");
            SelfTestHost.Check(source.ToJson()==saved,"driver constant: source project remains exact");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(Driver,"P"))==source.Graph.NetOf(PinId.Of(Driver,"P")),"driver constant: external control edit cannot rewire source");
        }
        private static void DriverTimeline()
        {
            var source=Project();
            var drive=ProjectPhysicalSchedule.Timeline("initial,1\n.0001,-2\n.0002,3",Evidence);
            var after=ProjectPhysicalOperation.SetBoundary(source,Driver,"drive",drive);
            var retained=Construction(after,Driver).Drive;
            SelfTestHost.Check(retained.Timeline.Edges.Count==2,"driver timeline: complete explicit edge inventory adopted");
            SelfTestHost.Check(retained.At(0)==1&&retained.At(.0001)==-2&&retained.At(.0002)==3,"driver timeline: actual prescribed values retained");
            SelfTestHost.Check(retained.Evidence.Reference==Evidence,"driver timeline: human schedule attribution retained");
            SelfTestHost.Check(Construction(source,Driver).Drive.Timeline==null,"driver timeline: original constant source unchanged");
            SelfTestHost.Check(LabProject.FromJson(after.ToJson()).Ok,"driver timeline: retained schedule survives strict project reopen");
        }
        private static void DriverSupportRefusals()
        {
            var source=Project();
            string saved=source.ToJson();
            foreach(double value in new[] {10.001,-10.001,double.NaN,double.PositiveInfinity})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetConstant(source,Driver,"drive",value),"driver support: boundary outside declared finite source support refused");
            var excessive=ProjectPhysicalSchedule.Timeline("initial,0\n.0001,11",Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetBoundary(source,Driver,"drive",excessive),"driver support: later timeline edge cannot bypass amplitude support");
            SelfTestHost.Check(source.ToJson()==saved,"driver support: failed boundary edits do not leak");
            var exact=ProjectPhysicalOperation.SetConstant(source,Driver,"drive",-10);
            SelfTestHost.Check(Construction(exact,Driver).Drive.Before==-10,"driver support: exact signed amplitude boundary remains accepted");
        }
        private static void DriverCoefficientCannotContradictBoundary()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,Driver,"value",4,Evidence),"driver coefficient support: reducing declared support below existing EMF is refused");
            SelfTestHost.Check(source.ToJson()==saved,"driver coefficient support: refused support change preserves boundary and coefficient");
            var exact=ProjectPhysicalOperation.Coefficient(source,Driver,"value",5,Evidence);
            SelfTestHost.Check(Construction(exact,Driver).Value.Typ==5&&Construction(exact,Driver).Drive.Before==5,"driver coefficient support: exact existing amplitude remains supported");
            var timed=ProjectPhysicalOperation.SetBoundary(source,Driver,"drive",ProjectPhysicalSchedule.Timeline("initial,0\n.0001,-8",Evidence));
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(timed,Driver,"value",7,Evidence),"driver coefficient support: reducing support must inspect every retained timeline plateau");
        }
        private static AssemblyComponent Source(double support,AssemblyDrive drive)
        {
            var value=ParameterSpec.Exact("support","V",support,new Provenance(SourceKind.UserDefined,Evidence));
            return new AssemblyComponent("source",AssemblyPrimitive.VoltageDriver,value,2,.01,.005,.005,null,null,drive,AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),AssemblyRecipeBuilder.Links("P","signal","N","0"));
        }
        private static void DriverConstructorSupport()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>Source(4,AssemblyDrive.Constant(5)),"driver construction support: direct construction cannot bypass operating editor guard");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Source(4,AssemblyDrive.Constant(-5)),"driver construction support: signed negative amplitude uses absolute support");
            var valid=Source(5,AssemblyDrive.Constant(-5));
            SelfTestHost.Check(valid.Drive.Before==-5&&valid.Value.Typ==5,"driver construction support: exact support magnitude accepted");
            var pulse=ProjectPhysicalSchedule.Pulse(0,6,.1,.2,.01,Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>Source(5,pulse),"driver construction support: pulse active boundary checked even if initial is zero");
            SelfTestHost.Check(pulse.During==6,"driver construction support: refused component cannot mutate immutable input drive");
        }
        private static void DriverConstructorTimelineSupport()
        {
            var later=ProjectPhysicalSchedule.Timeline("initial,0\n.1,3\n.2,-6",Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>Source(5,later),"driver timeline support: direct construction checks later negative plateau");
            var initial=ProjectPhysicalSchedule.Timeline("initial,6\n.1,0",Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>Source(5,initial),"driver timeline support: direct construction checks explicit initial boundary");
            var valid=Source(6,later);
            SelfTestHost.Check(valid.Drive.Timeline.MaximumAbsoluteValue==6,"driver timeline support: exact largest plateau is accepted");
            string encoded=PhysicalAssemblyJson.WriteComponentConstruction(valid);
            SelfTestHost.Check(PhysicalAssemblyJson.ReadComponentConstruction(encoded).Drive.Timeline.MaximumAbsoluteValue==6,"driver timeline support: strict portable roundtrip preserves valid support relation");
        }
        private static void PortableRecordCannotLowerSourceSupport()
        {
            var valid=Source(10,AssemblyDrive.Constant(5));
            string encoded=PhysicalAssemblyJson.WriteComponentConstruction(valid);
            var root=PhysicalPersistenceFixture.Object(encoded);
            root["value"].AsObject()["value"]=4;
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(root.ToJsonString()),"portable source support: direct JSON cannot lower support below retained EMF");
            SelfTestHost.Check(valid.Value.Typ==10&&valid.Drive.Before==5,"portable source support: malformed record cannot mutate source object");
            root["value"].AsObject()["value"]=5;
            var exact=PhysicalAssemblyJson.ReadComponentConstruction(root.ToJsonString());
            SelfTestHost.Check(exact.Value.Typ==5&&exact.Drive.Before==5,"portable source support: exact equality remains readable after explicit support edit");
        }
        private static void PortableRecordCannotHideExcessivePlateau()
        {
            var drive=ProjectPhysicalSchedule.Timeline("initial,0\n.1,2\n.2,-8",Evidence);
            string encoded=PhysicalAssemblyJson.WriteComponentConstruction(Source(10,drive));
            var root=PhysicalPersistenceFixture.Object(encoded);
            root["value"].AsObject()["value"]=7;
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(root.ToJsonString()),"portable timeline support: reader checks negative later plateau rather than only initial boundary");
            SelfTestHost.Check(drive.Timeline.Initial==0&&drive.Timeline.MaximumAbsoluteValue==8,"portable timeline support: refused metadata edit leaves original source schedule intact");
            root["value"].AsObject()["value"]=8;
            var exact=PhysicalAssemblyJson.ReadComponentConstruction(root.ToJsonString());
            SelfTestHost.Check(exact.Drive.At(.2)==-8,"portable timeline support: supported negative plateau roundtrips unchanged");
        }
        private static void FullAssemblyCannotImportContradictorySourceSupport()
        {
            var builder=new AssemblyRecipeBuilder("fixture.support.import");
            builder.Node("signal");
            builder.Primitive("source",AssemblyPrimitive.VoltageDriver,"signal","0",10,0,0,AssemblyDrive.Constant(5));
            string encoded=PhysicalAssemblyJson.Write(builder.Build(.00001,.001));
            var root=PhysicalPersistenceFixture.Object(encoded);
            root["components"].AsArray()[0]["value"]["value"]=4;
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.Read(root.ToJsonString()),"full source support: full assembly reader cannot bypass portable construction invariant");
            var original=PhysicalAssemblyJson.Read(encoded);
            SelfTestHost.Check(original.Components[0].Value.Typ==10,"full source support: original valid document remains independently readable");
            var main=ProjectPhysicalEdits.ImportAssembly(original);
            SelfTestHost.Check(Construction(main,new ComponentInstanceId("assembly.source")).Drive.Before==5,"full source support: valid main-project import preserves exact external boundary");
        }
        private static void PrimitiveCoefficient()
        {
            var source=Project();
            var after=ProjectPhysicalOperation.Coefficient(source,Load,"value",2200,Evidence);
            var c=Construction(after,Load);
            SelfTestHost.Check(c.Value.Typ==2200&&c.Value.Unit=="ohm","primitive coefficient: explicit resistor value retains correct unit");
            SelfTestHost.Check(c.Value.Provenance.Source==SourceKind.UserDefined&&c.Value.Provenance.Reference==Evidence,"primitive coefficient: changed value cannot inherit manufacturer attribution");
            SelfTestHost.Check(c.Length==Construction(source,Load).Length&&c.Width==Construction(source,Load).Width,"primitive coefficient: value change does not infer package resizing");
            SelfTestHost.Check(Construction(source,Load).Value.Typ==1000,"primitive coefficient: source law unchanged");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(Load,"P"))==source.Graph.NetOf(PinId.Of(Load,"P")),"primitive coefficient: graph topology remains explicit");
        }
        private static void PrimitiveSeriesCoefficient()
        {
            var source=Project();
            var after=ProjectPhysicalOperation.Coefficient(source,Driver,"seriesOhms",3,Evidence);
            SelfTestHost.Check(Construction(after,Driver).SeriesOhms==3,"series coefficient: requested finite output resistance retained");
            SelfTestHost.Check(Construction(after,Driver).Value.Typ==10&&Construction(after,Driver).Drive.Before==5,"series coefficient: output resistance change does not change support or EMF");
            SelfTestHost.Check(Construction(source,Driver).SeriesOhms==2,"series coefficient: source resistance unchanged");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,Driver,"seriesOhms",0,Evidence),"series coefficient: ideal output resistance cannot be introduced by numeric edit");
        }
        private static void CoefficientIdentityRefusals()
        {
            var source=Project();
            foreach(string key in new[] {null,"","Value","resistance","not-a-key"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,Load,key,1000,Evidence),"coefficient identity: exact editable key required");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,new ComponentInstanceId("missing"),"value",1000,Evidence),"coefficient identity: missing retained part refused");
        }
        private static void CoefficientValueRefusals()
        {
            var source=Project();
            string saved=source.ToJson();
            foreach(double value in new[] {0,-1,double.NaN,double.PositiveInfinity,double.NegativeInfinity,1e13})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,Load,"value",value,Evidence),"coefficient value: invalid resistor law refused at complete construction boundary");
            SelfTestHost.Check(source.ToJson()==saved,"coefficient value: failed numeric edits cannot change graph, law or pose");
        }
        private static void CoefficientEvidenceRefusals()
        {
            var source=Project();
            foreach(string evidence in new[] {null,""," ",new string('x',1501)})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.Coefficient(source,Load,"value",1000,evidence),"coefficient evidence: explicit bounded attribution required");
            var after=ProjectPhysicalOperation.Coefficient(source,Load,"value",1000,new string('x',1500));
            SelfTestHost.Check(Construction(after,Load).Value.Provenance.Reference.Length==1500,"coefficient evidence: exact attribution budget retained");
        }
        private static ComponentInstanceId Manual(LabProject source)
        {
            return source.PhysicalParts.Ids.Single(id=>Construction(source,id).Analog?.Potentiometer!=null);
        }
        private static void ManualPosition()
        {
            var source=PhysicalPersistenceFixture.Project();
            var id=Manual(source);
            var original=Construction(source,id).Analog.Potentiometer;
            var after=ProjectPhysicalOperation.SetConstant(source,id,"position",.75);
            var changed=Construction(after,id).Analog.Potentiometer;
            SelfTestHost.Check(changed.Position==.75,"manual position: explicit static mechanical fraction retained");
            SelfTestHost.Check(changed.Parameter("trackResistance").Typ==original.Parameter("trackResistance").Typ,"manual position: actuator does not rewrite end-to-end material resistance");
            SelfTestHost.Check(changed.Parameter("wiperResistance").Typ==original.Parameter("wiperResistance").Typ,"manual position: finite wiper contact remains separate from actuator fraction");
            foreach(string name in source.PhysicalParts.Require(id).Pins)
                SelfTestHost.Check(after.Graph.NetOf(PinId.Of(id,name))==source.Graph.NetOf(PinId.Of(id,name)),"manual position: every external terminal retains explicit main-net assignment");
        }
        private static void ManualPositionBoundaries()
        {
            var source=PhysicalPersistenceFixture.Project();
            var id=Manual(source);
            foreach(double position in new[] {0.0,1.0})
                SelfTestHost.Check(Construction(ProjectPhysicalOperation.SetConstant(source,id,"position",position),id).Analog.Potentiometer.Position==position,"manual position: exact mechanical travel endpoints accepted");
            foreach(double position in new[] {-.001,1.001,double.NaN,double.PositiveInfinity})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetConstant(source,id,"position",position),"manual position: out-of-travel or nonfinite actuator refused");
        }
        private static void ManualPositionIsNotExternalTimeline()
        {
            var source=PhysicalPersistenceFixture.Project();
            var id=Manual(source);
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetBoundary(source,id,"position",AssemblyDrive.Constant(.5)),"manual position: static retained geometry cannot be replaced by sampled external timeline");
            SelfTestHost.Check(source.ToJson()==saved,"manual position: refused external-state substitution preserves complete part");
        }
        private static void UnsupportedControlRefusals()
        {
            var source=Project();
            foreach(string key in new[] {null,"","environment","position","Drive"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetConstant(source,Driver,key,1),"control identity: driver exposes only exact existing drive control");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalOperation.SetConstant(source,Load,"drive",1),"control identity: passive load cannot be turned into source by control name");
        }
        private static void BoundaryNullRefusal()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalOperation.SetBoundary(source,Driver,"drive",null),"control boundary: null prescribed boundary refused");
            SelfTestHost.Check(source.ToJson()==saved,"control boundary: null refusal preserves source");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalOperation.SetConstant(null,Driver,"drive",1),"control boundary: missing authoritative project refused");
        }
        private static void ControlReviewIsReadOnly()
        {
            var source=Project();
            string saved=source.ToJson();
            string coefficients=ProjectPhysicalOperation.Coefficients(source.PhysicalParts.Require(Driver));
            SelfTestHost.Check(coefficients.Contains("V",StringComparison.Ordinal)&&coefficients.Contains("10",StringComparison.Ordinal),"control review: source support is visibly dimensional rather than confused with current EMF");
            ProjectPhysicalOperation.Describe(source.PhysicalParts.Require(Driver));
            SelfTestHost.Check(source.ToJson()==saved,"control review: operating and coefficient descriptions are read-only");
        }
    }
}
