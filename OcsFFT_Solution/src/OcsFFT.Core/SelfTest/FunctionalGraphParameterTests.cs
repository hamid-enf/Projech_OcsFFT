using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalGraphParameterTests
    {
        public static void Run()
        {
            PassiveEdits();
            PassiveRefusals();
            AttributionRefusals();
            SourceEdits();
            SourceRefusals();
            TimelineEdits();
            TimelineRefusals();
            AmplifierInventory();
            AmplifierEdit();
            AmplifierAttribution();
            AmplifierRefusals();
            GeneralIcEdit();
            GeneralIcRefusals();
            LinearPassEdit();
            LinearPassRefusals();
            AmbientEdit();
            AmbientRefusals();
        }
        private static void PassiveEdits()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.Passive("resistor",1800,Attribution);
            session.Passive("capacitor",3e-6,Attribution);
            session.Passive("inductor",.02,Attribution);
            var graph=session.Current;
            Near(Part(graph,"resistor").Value.Typ,1800,0,"independent resistance selection");
            Near(Part(graph,"capacitor").Value.Typ,3e-6,0,"independent capacitance selection");
            Near(Part(graph,"inductor").Value.Typ,.02,0,"independent inductance selection");
            Check(Part(graph,"resistor").Value.Unit=="ohm","resistance edit preserves dimensional unit");
            Check(Part(graph,"capacitor").Value.Unit=="F","capacitance edit preserves dimensional unit");
            Check(Part(graph,"inductor").Value.Unit=="H","inductance edit preserves dimensional unit");
            foreach(string id in new[] {"resistor","capacitor","inductor"})
            {
                var old=Part(initial,id);
                var changed=Part(graph,id);
                Check(changed.Terminals.SequenceEqual(old.Terminals),"coefficient edit preserves named terminals "+id);
                Check(ReferenceEquals(changed.Pose,old.Pose),"coefficient edit preserves exact pose "+id);
                Check(ReferenceEquals(changed.BodyEvidence,old.BodyEvidence),"coefficient edit preserves independent body evidence "+id);
                Check(changed.Value.Provenance.Reference==Attribution,"coefficient change stores explicit owner attribution "+id);
                Check(changed.Value.Provenance.Source==SourceKind.UserDefined,"coefficient change cannot claim manufacturer calibration "+id);
            }
            Check(ReferenceEquals(Part(initial,"source"),Part(graph,"source")),"passive edits do not reconstruct source");
            Check(ReferenceEquals(Part(initial,"load"),Part(graph,"load")),"passive edits do not retune unrelated load");
            Check(Bytes(PhysicalAssemblyJson.Read(Bytes(graph)))==Bytes(graph),"edited RCL snapshot roundtrips exactly");
        }
        private static void PassiveRefusals()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.Passive("source",10,Attribution),"source support is not an editable passive coefficient");
            Refuse(session,()=>session.Passive("resistor",0,Attribution),"zero resistance cannot silently become a wire");
            Refuse(session,()=>session.Passive("resistor",double.NaN,Attribution),"NaN resistance");
            Refuse(session,()=>session.Passive("capacitor",double.PositiveInfinity,Attribution),"infinite capacitance");
            Refuse(session,()=>session.Passive("capacitor",1e-16,Attribution),"capacitance below declared support");
            Refuse(session,()=>session.Passive("capacitor",1.1,Attribution),"capacitance above declared support");
            Refuse(session,()=>session.Passive("inductor",1e-13,Attribution),"inductance below declared support");
            Refuse(session,()=>session.Passive("inductor",101,Attribution),"inductance above declared support");
            Refuse(session,()=>session.Passive("resistor",1e-7,Attribution),"resistance below declared support");
            Refuse(session,()=>session.Passive("resistor",1e12+1,Attribution),"resistance above declared support");
        }
        private static void AttributionRefusals()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.Passive("resistor",1100,null),"null passive attribution");
            Refuse(session,()=>session.Passive("resistor",1100,""),"empty passive attribution");
            Refuse(session,()=>session.Passive("resistor",1100," \t\n"),"whitespace passive attribution");
            Refuse(session,()=>session.Passive("resistor",1100,new string('a',3001)),"unbounded passive attribution");
            session.Passive("resistor",1100,new string('a',3000));
            Check(Part(session.Current,"resistor").Value.Provenance.Reference.Length==3000,"bounded passive attribution remains untruncated");
            session.Undo();
            Refuse(session,()=>session.ConstantSource("source",2,5,null),"source attribution cannot be synthesized");
            Refuse(session,()=>session.Source("source",0,new[] {new AssemblyDriveEdge(.0005,2)},5," "),"timeline attribution cannot be whitespace");
        }
        private static void SourceEdits()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.ConstantSource("source",-3,12,Attribution);
            var part=Part(session.Current,"source");
            Near(part.Drive.At(0),-3,0,"signed source initial level retained");
            Near(part.Drive.At(.0005),-3,0,"signed source active interval retained");
            Near(part.Drive.At(.001),-3,0,"constant source remains constant at duration equality");
            Near(part.SeriesOhms,12,0,"source edit stores actual independent finite resistance");
            Near(part.Value.Typ,Part(initial,"source").Value.Typ,0,"source edit does not rewrite declared voltage support");
            Check(part.Drive.Evidence.Reference==Attribution,"source waveform stores owner attribution");
            Check(part.Terminals.SequenceEqual(Part(initial,"source").Terminals),"source edit does not swap polarity terminals");
            Check(ReferenceEquals(part.Pose,Part(initial,"source").Pose),"source edit does not move source package");
            Check(ReferenceEquals(Part(session.Current,"resistor"),Part(initial,"resistor")),"source edit does not retune load network");
            session.Undo();
            Near(Part(session.Current,"source").Drive.At(.0005),2,0,"source undo restores original independent stimulus");
            session.Redo();
            Near(Part(session.Current,"source").SeriesOhms,12,0,"source redo restores actual resistance");
        }
        private static void SourceRefusals()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.ConstantSource("load",2,5,Attribution),"load is not a source");
            Refuse(session,()=>session.ConstantSource("source",double.NaN,5,Attribution),"NaN source EMF");
            Refuse(session,()=>session.ConstantSource("source",1001,5,Attribution),"source above independent declared voltage support");
            Refuse(session,()=>session.ConstantSource("source",-1001,5,Attribution),"source below signed voltage support");
            Refuse(session,()=>session.ConstantSource("source",2,0,Attribution),"zero internal source resistance cannot be invented");
            Refuse(session,()=>session.ConstantSource("source",2,double.NaN,Attribution),"nonfinite source resistance");
            Refuse(session,()=>session.ConstantSource("source",2,1e9+1,Attribution),"source resistance above declared support");
            Refuse(session,()=>session.ConstantSource("missing",2,5,Attribution),"unknown source identity");
        }
        private static void TimelineEdits()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            var edges=new[] {new AssemblyDriveEdge(.00025,3),new AssemblyDriveEdge(.00075,-1)};
            session.Source("source",1,edges,20,Attribution);
            var part=Part(session.Current,"source");
            Near(part.Drive.At(0),1,0,"timeline retains independently selected initial level");
            Near(part.Drive.At(.00025),3,0,"timeline uses right-sided first edge equality");
            Near(part.Drive.At(.0005),3,0,"timeline plateau remains explicit between edges");
            Near(part.Drive.At(.00075),-1,0,"timeline uses right-sided signed final edge equality");
            Near(part.Drive.At(.001),-1,0,"timeline final value retained through experiment end");
            Near(part.SeriesOhms,20,0,"timeline source stores actual finite resistance");
            Check(part.Drive.Timeline.Edges.Count==2,"all explicit source edges retained");
            Check(part.Drive.Timeline.Evidence.Reference==Attribution,"timeline attribution preserved independently of package evidence");
            edges[0]=new AssemblyDriveEdge(.0003,9);
            Near(part.Drive.At(.00025),3,0,"changing caller edge array cannot mutate accepted source timeline");
            Check(Bytes(PhysicalAssemblyJson.Read(Bytes(session.Current)))==Bytes(session.Current),"edited explicit source graph roundtrips exactly");
        }
        private static void TimelineRefusals()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.Source("resistor",0,new[] {new AssemblyDriveEdge(.0005,2)},5,Attribution),"passive cannot acquire source drive");
            Refuse(session,()=>session.Source("source",1001,new[] {new AssemblyDriveEdge(.0005,2)},5,Attribution),"timeline initial EMF exceeds source support");
            Refuse(session,()=>session.Source("source",0,new[] {new AssemblyDriveEdge(.0005,1001)},5,Attribution),"timeline edge EMF exceeds source support");
            Refuse(session,()=>session.Source("source",0,new[] {new AssemblyDriveEdge(.002,2)},5,Attribution),"timeline edge beyond experiment duration");
            Refuse(session,()=>session.Source("source",0,null,5,Attribution),"missing edge inventory");
            Refuse(session,()=>session.Source("source",0,Array.Empty<AssemblyDriveEdge>(),5,Attribution),"empty edge inventory");
            Refuse(session,()=>session.Source("source",0,new[] {new AssemblyDriveEdge(.0007,1),new AssemblyDriveEdge(.0003,2)},5,Attribution),"reversed source edge inventory");
            Refuse(session,()=>session.Source("source",0,new[] {new AssemblyDriveEdge(.0005,1),new AssemblyDriveEdge(.0005,2)},5,Attribution),"duplicate source edge times");
        }
        private static void AmplifierInventory()
        {
            var model=OperationalAmplifierModel.Educational();
            var values=FunctionalGraphSession.AmplifierCoefficients(model);
            Check(values.Count==12,"editable amplifier coefficient inventory is complete and bounded");
            Near(values["dcGain"],model.DcOpenLoopGain,0,"amplifier gain inventory reflects actual model");
            Near(values["poleHz"],model.DominantPoleHz,0,"amplifier pole inventory reflects actual model");
            Near(values["slewVoltsPerSecond"],model.SlewVoltsPerSecond,0,"amplifier slew inventory reflects actual model");
            Near(values["outputOhms"],model.OutputOhms,0,"amplifier output resistance inventory");
            Near(values["outputLimitAmps"],model.OutputLimitAmps,0,"amplifier current compliance inventory");
            Near(values["differentialOhms"],model.InputDifferentialOhms,0,"amplifier differential input resistance inventory");
            Near(values["offsetVolts"],model.InputOffsetVolts,0,"amplifier offset inventory");
            Near(values["quiescentAmps"],model.QuiescentAmps,0,"amplifier quiescent current inventory");
            Near(values["minimumSupplyVolts"],model.MinimumSupplyVolts,0,"amplifier minimum supply inventory");
            Near(values["maximumSupplyVolts"],model.MaximumSupplyVolts,0,"amplifier maximum supply inventory");
            Near(values["outputHeadroomVolts"],model.OutputHeadroomVolts,0,"amplifier output headroom inventory");
            Near(values["inputHeadroomVolts"],model.InputHeadroomVolts,0,"amplifier input headroom inventory");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>FunctionalGraphSession.AmplifierCoefficients(null),"amplifier coefficient inspection requires explicit model");
        }
        private static void AmplifierEdit()
        {
            var initial=AssemblyAnalogRecipes.Amplifier();
            var before=initial.Components.Single(p=>p.Analog?.Amplifier!=null);
            var session=new FunctionalGraphSession(initial);
            var original=FunctionalGraphSession.AmplifierCoefficients(before.Analog.Amplifier);
            session.AmplifierCoefficient(before.Id,"offsetVolts",.002,Attribution);
            var after=Part(session.Current,before.Id);
            var changed=FunctionalGraphSession.AmplifierCoefficients(after.Analog.Amplifier);
            Near(changed["offsetVolts"],.002,0,"amplifier offset edit reaches actual model");
            foreach(var value in original.Where(p=>p.Key!="offsetVolts"))
                Near(changed[value.Key],value.Value,0,"offset edit preserves unrelated amplifier coefficient "+value.Key);
            Check(ReferenceEquals(before.Analog.Package,after.Analog.Package),"amplifier edit preserves independent physical package");
            Check(before.Terminals.SequenceEqual(after.Terminals),"amplifier edit preserves actual external wiring");
            Check(ReferenceEquals(before.Pose,after.Pose),"amplifier edit preserves physical placement");
            Check(after.Analog.Amplifier.Provenance.Reference.Contains(Attribution,StringComparison.Ordinal),"amplifier evidence contains actual owner attribution");
            Check(after.Analog.Amplifier.Provenance.Reference.Contains("not individual manufacturer calibration",StringComparison.Ordinal),"amplifier evidence does not upgrade untouched assumptions");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"amplifier edit is atomically undoable");
        }
        private static void AmplifierAttribution()
        {
            var initial=AssemblyAnalogRecipes.Amplifier();
            var id=initial.Components.Single(p=>p.Analog?.Amplifier!=null).Id;
            var session=new FunctionalGraphSession(initial);
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",.001,null),"null owner evidence cannot be replaced by automatic disclaimer");
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",.001,""),"empty owner evidence cannot be replaced by automatic disclaimer");
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",.001," \t\n"),"whitespace owner evidence cannot be replaced by disclaimer");
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",.001,new string('a',3001)),"unbounded amplifier owner evidence");
            session.AmplifierCoefficient(id,"offsetVolts",.001,Attribution);
            var accepted=session.Current;
            session.Undo();
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",.002,null),"blank evidence with pending amplifier redo");
            session.Redo();
            Check(ReferenceEquals(session.Current,accepted),"rejected evidence cannot destroy accepted amplifier redo state");
        }
        private static void AmplifierRefusals()
        {
            var initial=AssemblyAnalogRecipes.Amplifier();
            var id=initial.Components.Single(p=>p.Analog?.Amplifier!=null).Id;
            var session=new FunctionalGraphSession(initial);
            Refuse(session,()=>session.AmplifierCoefficient(id,"unknown",1,Attribution),"unknown amplifier coefficient");
            Refuse(session,()=>session.AmplifierCoefficient(id,"dcGain",double.NaN,Attribution),"nonfinite amplifier gain");
            Refuse(session,()=>session.AmplifierCoefficient(id,"offsetVolts",1.1,Attribution),"offset outside actual amplifier support");
            Refuse(session,()=>session.AmplifierCoefficient(id,"dcGain",.5,Attribution),"gain below supported macro limit");
            Refuse(session,()=>session.AmplifierCoefficient(id,"outputOhms",0,Attribution),"zero output resistance cannot make ideal amplifier");
            Refuse(session,()=>session.AmplifierCoefficient(id,"minimumSupplyVolts",1,Attribution),"supply edit violating retained input/output headroom constraints");
            Refuse(session,()=>session.AmplifierCoefficient(id,"maximumSupplyVolts",4,Attribution),"maximum supply below retained minimum");
            Refuse(session,()=>session.AmplifierCoefficient("missing","offsetVolts",0,Attribution),"unknown amplifier identity");
        }
        private static void GeneralIcEdit()
        {
            var initial=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=initial.Components.Single(p=>p.Analog?.GeneralIc!=null);
            var session=new FunctionalGraphSession(initial);
            double old=before.Analog.GeneralIc.V("maximumStep");
            session.GeneralCoefficient(before.Id,"maximumStep",old*.5,Attribution);
            var after=Part(session.Current,before.Id);
            Near(after.Analog.GeneralIc.V("maximumStep"),old*.5,0,"general IC coefficient stored in retained actual model");
            Check(after.Analog.GeneralIc.Function==before.Analog.GeneralIc.Function,"coefficient edit cannot change IC function");
            Check(ReferenceEquals(after.Analog.Package,before.Analog.Package),"IC coefficient edit preserves exact package");
            Check(after.Terminals.SequenceEqual(before.Terminals),"IC coefficient edit preserves exact pin mapping");
            Check(ReferenceEquals(after.Pose,before.Pose),"IC coefficient edit preserves pose");
            Near(before.Analog.GeneralIc.V("maximumStep"),old,0,"original IC coefficients remain immutable");
            Check(Bytes(PhysicalAssemblyJson.Read(Bytes(session.Current)))==Bytes(session.Current),"edited general IC graph roundtrips exactly");
        }
        private static void GeneralIcRefusals()
        {
            var initial=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var id=initial.Components.Single(p=>p.Analog?.GeneralIc!=null).Id;
            var session=new FunctionalGraphSession(initial);
            Refuse(session,()=>session.GeneralCoefficient(id,"unknown",1,Attribution),"unknown general IC coefficient");
            Refuse(session,()=>session.GeneralCoefficient(id,"maximumStep",double.NaN,Attribution),"NaN general IC step support");
            Refuse(session,()=>session.GeneralCoefficient(id,"maximumStep",0,Attribution),"zero general IC step support");
            Refuse(session,()=>session.GeneralCoefficient(id,"maximumStep",1e-6," "),"blank general IC coefficient attribution");
            Refuse(session,()=>session.GeneralCoefficient("missing","maximumStep",1e-6,Attribution),"unknown general IC identity");
        }
        private static void LinearPassEdit()
        {
            var initial=LinearPassRecipes.Wired(LinearPassPolarity.Positive,true);
            var before=initial.Components.Single(p=>p.Analog?.LinearPass!=null);
            var session=new FunctionalGraphSession(initial);
            double old=before.Analog.LinearPass.V("thermalResistance");
            session.PassCoefficient(before.Id,"thermalResistance",old*1.1,Attribution);
            var after=Part(session.Current,before.Id);
            Near(after.Analog.LinearPass.V("thermalResistance"),old*1.1,0,"pass coefficient changes actual independent thermal path");
            Check(ReferenceEquals(before.Analog.Package,after.Analog.Package),"pass thermal edit does not infer package geometry");
            Check(before.Terminals.SequenceEqual(after.Terminals),"pass thermal edit cannot rewire adjustment pin");
            Check(before.Analog.LinearPass.Adjustable==after.Analog.LinearPass.Adjustable,"pass coefficient edit preserves adjustable topology");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"pass coefficient edit restores exact prior signed construction on undo");
        }
        private static void LinearPassRefusals()
        {
            var initial=LinearPassRecipes.Wired(LinearPassPolarity.Positive,true);
            var id=initial.Components.Single(p=>p.Analog?.LinearPass!=null).Id;
            var session=new FunctionalGraphSession(initial);
            Refuse(session,()=>session.PassCoefficient(id,"unknown",1,Attribution),"unknown pass coefficient");
            Refuse(session,()=>session.PassCoefficient(id,"thermalResistance",0,Attribution),"zero pass thermal resistance");
            Refuse(session,()=>session.PassCoefficient(id,"thermalResistance",double.PositiveInfinity,Attribution),"infinite pass thermal resistance");
            Refuse(session,()=>session.PassCoefficient(id,"thermalResistance",10,null),"missing pass coefficient evidence");
            Refuse(session,()=>session.PassCoefficient("missing","thermalResistance",10,Attribution),"unknown pass component");
        }
        private static void AmbientEdit()
        {
            var initial=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=initial.Components.Single(p=>p.Analog?.GeneralIc!=null);
            var session=new FunctionalGraphSession(initial);
            session.Ambient(before.Id,300,Attribution);
            var after=Part(session.Current,before.Id);
            Near(after.Environment.At(0),300,0,"ambient edit stores explicit prescribed initial temperature");
            Near(after.Environment.At(initial.Duration),300,0,"ambient edit stays constant through retained experiment");
            Check(ReferenceEquals(before.Analog,after.Analog),"ambient edit does not retune thermal model coefficients");
            Check(before.Terminals.SequenceEqual(after.Terminals),"ambient edit cannot change graph wiring");
            Check(after.Environment.Evidence.Reference==Attribution,"ambient evidence is independent of device provenance");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"ambient edit restores exact original environment on undo");
        }
        private static void AmbientRefusals()
        {
            var initial=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var id=initial.Components.Single(p=>p.Analog?.GeneralIc!=null).Id;
            var session=new FunctionalGraphSession(initial);
            Refuse(session,()=>session.Ambient(id,double.NaN,Attribution),"NaN ambient");
            Refuse(session,()=>session.Ambient(id,0,Attribution),"ambient outside declared Kelvin support");
            Refuse(session,()=>session.Ambient(id,300," "),"ambient without attribution");
            var passive=new FunctionalGraphSession(Passive());
            Refuse(passive,()=>passive.Ambient("resistor",300,Attribution),"primitive cannot invent a junction thermal law");
            var amplifier=AssemblyAnalogRecipes.Amplifier();
            var ampId=amplifier.Components.Single(p=>p.Analog?.Amplifier!=null).Id;
            var ampSession=new FunctionalGraphSession(amplifier);
            Refuse(ampSession,()=>ampSession.Ambient(ampId,300,Attribution),"opamp package appearance cannot invent modeled thermal state");
        }
    }
}
