using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalGraphTimeGridTests
    {
        public static void Run()
        {
            RetainedGridEdit();
            BasicClockRefusals();
            ConstantDriveShortening();
            ExplicitSourceBoundary();
            ExplicitTimelineBoundary();
            EnvironmentBoundary();
            GeneralIcStepBoundary();
            SwitchPlanBoundary();
            MotorStepBoundary();
            RejectedGridKeepsRedo();
        }
        private static void RetainedGridEdit()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.TimeGrid(2e-5,.002);
            var changed=session.Current;
            Near(changed.Step,2e-5,0,"new common step stored independently of components");
            Near(changed.Duration,.002,0,"new experiment duration stored explicitly");
            Check(initial.Components.SequenceEqual(changed.Components),"time-grid edit preserves exact installed component objects");
            Check(initial.Nodes.SequenceEqual(changed.Nodes),"time-grid edit preserves all explicit initial conditions");
            Check(changed.Id==initial.Id,"time-grid edit preserves stable document identity");
            Check(session.Revision==1,"time-grid edit records a single accepted history revision");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"grid undo restores exact original snapshot");
            session.Redo();
            Check(ReferenceEquals(session.Current,changed),"grid redo restores exact accepted snapshot");
        }
        private static void BasicClockRefusals()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.TimeGrid(0,.001),"zero common step");
            Refuse(session,()=>session.TimeGrid(-1e-5,.001),"negative common step");
            Refuse(session,()=>session.TimeGrid(double.NaN,.001),"NaN common step");
            Refuse(session,()=>session.TimeGrid(double.PositiveInfinity,.001),"infinite common step");
            Refuse(session,()=>session.TimeGrid(1e-11,.001),"common step below supported clock resolution");
            Refuse(session,()=>session.TimeGrid(.002,.001),"duration shorter than selected common step");
            Refuse(session,()=>session.TimeGrid(1e-5,0),"zero duration");
            Refuse(session,()=>session.TimeGrid(1e-5,double.NaN),"NaN duration");
            Refuse(session,()=>session.TimeGrid(1e-5,double.PositiveInfinity),"infinite duration");
            Refuse(session,()=>session.TimeGrid(.001,10.001),"duration beyond retained clock domain");
            Refuse(session,()=>session.TimeGrid(1e-8,1),"nominal interval budget overflow");
        }
        private static void ConstantDriveShortening()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.TimeGrid(initial.Step,.0005);
            Near(session.Current.Duration,.0005,0,"constant source needs no fictitious transition at old duration");
            Near(Part(session.Current,"source").Drive.At(.0005),2,0,"shortened constant drive keeps represented value");
            Check(ReferenceEquals(Part(initial,"source"),Part(session.Current,"source")),"shortening does not rewrite constant source");
            Near(Part(session.Current,"capacitor").Environment.At(.0005),298.15,0,"constant ambient does not impose old duration boundary");
        }
        private static void ExplicitSourceBoundary()
        {
            var initial=Passive();
            var source=Part(initial,"source");
            var pulse=new AssemblyDrive(0,2,.0002,.0006,new Provenance(SourceKind.UserDefined,Attribution),.0001);
            var replacement=new AssemblyComponent(source.Id,source.Primitive,source.Value,source.SeriesOhms,
                source.Length,source.Width,source.Height,null,null,pulse,source.Environment,source.Pose,source.Terminals);
            var graph=new PhysicalAssemblyDocument(initial.Id,initial.Step,initial.Duration,initial.Nodes,
                initial.Components.Select(part=>part.Id==source.Id?replacement:part));
            var session=new FunctionalGraphSession(graph);
            double end=pulse.Off+pulse.RampSeconds;
            Refuse(session,()=>session.TimeGrid(graph.Step,end-1e-5),"shortening cannot remove explicit falling ramp tail");
            Refuse(session,()=>session.TimeGrid(graph.Step,.0001),"shortening cannot remove explicit source onset");
            session.TimeGrid(graph.Step,end);
            Near(session.Current.Duration,end,0,"duration equality retains entire explicit falling ramp");
            Check(ReferenceEquals(Part(session.Current,"source").Drive,pulse),"grid validation does not retune pulse edges");
            session.TimeGrid(graph.Step,.002);
            Near(Part(session.Current,"source").Drive.At(.001),0,0,"extending duration does not repeat one-shot pulse");
        }
        private static void ExplicitTimelineBoundary()
        {
            var session=new FunctionalGraphSession(Passive());
            session.Source("source",0,new[] {new AssemblyDriveEdge(.0003,2),new AssemblyDriveEdge(.0008,0)},5,Attribution);
            var waveform=session.Current;
            Refuse(session,()=>session.TimeGrid(waveform.Step,.0007),"shortening cannot discard any explicit source timeline edge");
            Refuse(session,()=>session.TimeGrid(waveform.Step,.0002),"shortening cannot discard the first explicit timeline edge");
            session.TimeGrid(waveform.Step,.0008);
            Near(session.Current.Duration,.0008,0,"last timeline edge at end remains represented");
            Check(Part(session.Current,"source").Drive.Timeline.Edges.Count==2,"grid equality preserves all timeline edges");
            session.Undo();
            Check(ReferenceEquals(session.Current,waveform),"timeline grid undo restores exact prior waveform snapshot");
        }
        private static void EnvironmentBoundary()
        {
            var initial=Passive();
            var load=Part(initial,"load");
            var evidence=new Provenance(SourceKind.UserDefined,Attribution);
            var environment=new AssemblyDrive(new AssemblyDriveTimeline(298.15,
                new[] {new AssemblyDriveEdge(.00075,300)},evidence));
            var replacement=new AssemblyComponent(load.Id,load.Primitive,load.Value,load.SeriesOhms,
                load.Length,load.Width,load.Height,null,null,load.Drive,environment,load.Pose,load.Terminals);
            var graph=new PhysicalAssemblyDocument(initial.Id,initial.Step,initial.Duration,initial.Nodes,
                initial.Components.Select(part=>part.Id==load.Id?replacement:part));
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.TimeGrid(graph.Step,.0007),"grid edit cannot discard explicit environment timeline edge");
            session.TimeGrid(graph.Step,.00075);
            Near(Part(session.Current,"load").Environment.At(.00075),300,0,"environment edge equality remains available");
            Check(ReferenceEquals(Part(session.Current,"load").Environment,environment),"clock edit never retunes prescribed environment");
        }
        private static void GeneralIcStepBoundary()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var model=graph.Components.Single(part=>part.Analog?.GeneralIc!=null).Analog.GeneralIc;
            var session=new FunctionalGraphSession(graph);
            double maximum=model.V("maximumStep");
            Refuse(session,()=>session.TimeGrid(maximum*1.01,graph.Duration),"step above actual installed general IC maximum");
            session.TimeGrid(maximum,graph.Duration);
            Near(session.Current.Step,maximum,0,"equality with installed IC sampling support is permitted");
            Check(ReferenceEquals(session.Current.Components.Single(part=>part.Analog?.GeneralIc!=null).Analog.GeneralIc,model),
                "grid support inspection never alters IC coefficients");
        }
        private static void SwitchPlanBoundary()
        {
            var graph=AssemblyAnalogRecipes.Switch();
            var selected=graph.Components.Single(part=>part.Analog?.Switch!=null);
            double end=selected.Analog.Switch.Plan.EndSeconds;
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.TimeGrid(graph.Step,end),"duration must include full actuation plan, not end at plan boundary");
            Refuse(session,()=>session.TimeGrid(graph.Step,end-graph.Step),"shortened duration cannot discard prescribed switch bounce");
            Check(ReferenceEquals(Part(session.Current,selected.Id).Analog.Switch,selected.Analog.Switch),
                "refused clock edit cannot trim actuator plan to fabricate support");
            session.TimeGrid(graph.Step,graph.Duration+graph.Step);
            Check(session.Current.Duration>graph.Duration,"duration extension retains complete switch plan");
            session.Undo();
            Check(ReferenceEquals(session.Current,graph),"switch grid undo restores exact pre-edit graph");
        }
        private static void MotorStepBoundary()
        {
            var graph=AssemblyAnalogRecipes.Create(AssemblyAnalogFamily.BrushMotor);
            var selected=graph.Components.Single(part=>part.Analog?.Motor!=null);
            double maximum=selected.Analog.Motor.Model.V("maximumStep");
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.TimeGrid(maximum*1.01,graph.Duration),"motor step support must be checked before clock edit acceptance");
            Check(ReferenceEquals(Part(session.Current,selected.Id).Analog.Motor,selected.Analog.Motor),
                "refused motor clock edit preserves independent mechanical and electrical construction");
            session.TimeGrid(maximum,graph.Duration);
            Near(session.Current.Step,maximum,0,"motor step equality retains declared support");
            Check(session.Current.Nodes.SequenceEqual(graph.Nodes),"motor grid edit does not replace actual initial state assumptions");
        }
        private static void RejectedGridKeepsRedo()
        {
            var graph=AssemblyAnalogRecipes.Switch();
            var session=new FunctionalGraphSession(graph);
            session.TimeGrid(graph.Step,graph.Duration+graph.Step);
            var accepted=session.Current;
            session.Undo();
            double end=graph.Components.Single(part=>part.Analog?.Switch!=null).Analog.Switch.Plan.EndSeconds;
            Refuse(session,()=>session.TimeGrid(graph.Step,end),"unsupported switch window with pending accepted redo");
            session.Redo();
            Check(ReferenceEquals(session.Current,accepted),"unsupported grid request cannot erase valid retained redo");
            Check(session.CanUndo&&!session.CanRedo,"redo stacks remain consistent after rejected grid request");
        }
    }
}
