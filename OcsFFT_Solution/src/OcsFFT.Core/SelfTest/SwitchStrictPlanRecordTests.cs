using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchStrictPlanRecordTests
    {
        public static void Run()
        {
            MissingBounce();
            NullBounce();
            ExcessBounce();
            DuplicateBounce();
            ZeroBounce();
            UnitBounce();
            UnorderedBounce();
            QuotedBounce();
            MissingCommands();
            NullCommands();
            ExcessCommands();
            NullCommand();
            MissingIdentity();
            DuplicateIdentity();
            DuplicateTime();
            ReverseTime();
            Overlap();
            MissingKind();
            NumericKind();
            WrongKind();
            InvalidTime();
            QuotedTime();
            OverflowTime();
            WrongPosition();
            UnknownPosition();
            UnexpectedPole();
            UnexpectedField();
            UnknownCommandField();
            MissingExperiment();
            NullExperiment();
            TooShortDuration();
            EmptyCommandInventory();
            Recovery();
        }
        private static JsonArray Commands(JsonObject root) => root["commands"].AsArray();
        private static JsonObject C(JsonObject root,int i=0) => Commands(root)[i].AsObject();
        private static void MissingBounce()
        {
            var root=Record();
            Check(root.Remove("bounce"),"fixture removes explicit bounce law");
            Refuse(root,"missing bounce cannot infer no-bounce assumption");
        }
        private static void NullBounce()
        {
            var root=Record();
            root["bounce"]=null;
            Refuse(root,"null bounce array refused");
        }
        private static void ExcessBounce()
        {
            var root=Record();
            var b=root["bounce"].AsArray();
            b.Clear();
            for(int i=1;i<=33;i++) b.Add(i/34.0);
            Refuse(root,"portable bounce inventory above budget refused");
        }
        private static void DuplicateBounce()
        {
            var root=Record();
            root["bounce"]=new JsonArray(.2,.2);
            Refuse(root,"portable duplicate bounce times refused");
        }
        private static void ZeroBounce()
        {
            var root=Record();
            root["bounce"]=new JsonArray(0);
            Refuse(root,"portable bounce endpoint zero refused");
        }
        private static void UnitBounce()
        {
            var root=Record();
            root["bounce"]=new JsonArray(1);
            Refuse(root,"portable bounce endpoint one refused");
        }
        private static void UnorderedBounce()
        {
            var root=Record();
            root["bounce"]=new JsonArray(.6,.2);
            Refuse(root,"portable bounce order cannot be silently sorted");
        }
        private static void QuotedBounce()
        {
            var root=Record();
            root["bounce"]=new JsonArray("0.2");
            Refuse(root,"quoted bounce fraction cannot be coerced");
        }
        private static void MissingCommands()
        {
            var root=Record();
            Check(root.Remove("commands"),"fixture removes explicit actuation history");
            Refuse(root,"missing commands cannot become example plan");
        }
        private static void NullCommands()
        {
            var root=Record();
            root["commands"]=null;
            Refuse(root,"null command array refused");
        }
        private static void ExcessCommands()
        {
            var root=Record();
            var first=C(root).DeepClone();
            while(Commands(root).Count<257) Commands(root).Add(first.DeepClone());
            Refuse(root,"portable command count above existing budget refused");
        }
        private static void NullCommand()
        {
            var root=Record();
            Commands(root)[0]=null;
            Refuse(root,"null command row refused");
        }
        private static void MissingIdentity()
        {
            var root=Record();
            Check(C(root).Remove("id"),"fixture removes command identity");
            Refuse(root,"missing command identity cannot become array index");
        }
        private static void DuplicateIdentity()
        {
            var root=Record();
            C(root,1)["id"]=C(root)["id"].GetValue<string>();
            Refuse(root,"duplicate portable command identity refused");
        }
        private static void DuplicateTime()
        {
            var root=Record();
            C(root,1)["seconds"]=C(root)["seconds"].GetValue<double>();
            Refuse(root,"same-time portable commands require explicit unsupported ordering and are refused");
        }
        private static void ReverseTime()
        {
            var root=Record();
            C(root)["seconds"]=.2;
            Refuse(root,"portable command time order cannot be inferred");
        }
        private static void Overlap()
        {
            var root=Record();
            C(root,1)["seconds"]=.020001;
            Refuse(root,"portable command cannot interrupt unmodeled mechanical settling");
        }
        private static void MissingKind()
        {
            var root=Record();
            Check(C(root).Remove("kind"),"fixture removes explicit command kind");
            Refuse(root,"missing command kind cannot be inferred from body style");
        }
        private static void NumericKind()
        {
            var root=Record();
            C(root)["kind"]="2";
            Refuse(root,"numeric command kind refused");
        }
        private static void WrongKind()
        {
            var root=Record();
            C(root)["kind"]="Press";
            Refuse(root,"maintained selector cannot consume press command");
        }
        private static void InvalidTime()
        {
            var root=Record();
            C(root)["seconds"]=0;
            Refuse(root,"time-zero command cannot replace explicit rest initial state");
        }
        private static void QuotedTime()
        {
            var root=Record();
            C(root)["seconds"]="0.02";
            Refuse(root,"quoted command time refused");
        }
        private static void OverflowTime()
        {
            var root=Record();
            C(root)["seconds"]=1000001;
            Refuse(root,"command time beyond support refused");
        }
        private static void WrongPosition()
        {
            var root=Record();
            C(root)["position"]="1";
            Refuse(root,"quoted target position refused");
        }
        private static void UnknownPosition()
        {
            var root=Record();
            C(root)["position"]=2;
            Refuse(root,"command cannot select absent third mechanical position");
        }
        private static void UnexpectedPole()
        {
            var root=Record();
            C(root)["pole"]=0;
            Refuse(root,"gang selector cannot be reinterpreted as independent pole command");
        }
        private static void UnexpectedField()
        {
            var root=Record();
            C(root)["fieldTesla"]=.01;
            Refuse(root,"selector command cannot introduce magnetic field");
        }
        private static void UnknownCommandField()
        {
            var root=Record();
            C(root)["hiddenDelay"]=.001;
            Refuse(root,"unknown command physics refused");
        }
        private static void MissingExperiment()
        {
            var root=Record();
            Check(root.Remove("experiment"),"fixture removes explicit experiment setup");
            Refuse(root,"missing experiment cannot infer load network");
        }
        private static void NullExperiment()
        {
            var root=Record();
            root["experiment"]=null;
            Refuse(root,"null experiment setup refused");
        }
        private static void TooShortDuration()
        {
            var root=Record();
            root["experiment"].AsObject()["durationSeconds"]=.001;
            Refuse(root,"experiment must contain complete actuation plan");
        }
        private static void EmptyCommandInventory()
        {
            var root=Record();
            Commands(root).Clear();
            var next=SwitchExperimentDocument.FromJson(root.ToJsonString());
            Check(next.Plan.Commands.Count==0,"explicit empty command list remains valid rest-only experiment");
            Check(next.Plan.Edges.Count==0,"empty portable command list cannot infer demonstration sequence");
        }
        private static void Recovery()
        {
            var root=Record();
            C(root)["seconds"]=-1;
            Refuse(root,"invalid intermediate time refused");
            var next=SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(next.Plan.Commands.Count==2,"valid maintained example still available after refusal");
            Check(next.Plan.EndSeconds<next.Settings.DurationSeconds,"recovery retains complete plan within experiment");
        }
    }
}
