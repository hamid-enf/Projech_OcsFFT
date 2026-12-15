using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchStrictElectricalRecordTests
    {
        public static void Run()
        {
            MissingElectrical();
            NullElectrical();
            WrongElectricalShape();
            UnknownElectrical();
            MissingSettings();
            NullSettings();
            MissingScalar();
            ExtraScalar();
            MissingValue();
            MissingUnit();
            MissingEvidence();
            NullEvidence();
            BlankReference();
            NumericSource();
            WrongUnit();
            WrongValueType();
            WrongValueShape();
            InvalidScalar();
            UnsupportedAmbientLaw();
            InvalidAction();
            InvalidTransfer();
            InvalidPoles();
            InvalidPositions();
            InvalidRest();
            MissingRoutes();
            NullRoutes();
            EmptyRoutes();
            NullRoute();
            MissingRouteField();
            UnknownRouteField();
            DuplicateRouteId();
            DuplicateThrow();
            SharedCommon();
            SharedThrow();
            OutOfRangeRoute();
            UnknownClosedPosition();
            DuplicateClosedPosition();
            MissingClosedPositions();
            WrongClosedPositionType();
            Recovery();
        }
        private static void MissingElectrical()
        {
            var root=Record();
            Check(root.Remove("electrical"),"fixture removes electrical authority");
            Refuse(root,"missing electrical object cannot infer default model");
        }
        private static void NullElectrical()
        {
            var root=Record();
            root["electrical"]=null;
            Refuse(root,"null electrical authority refused");
        }
        private static void WrongElectricalShape()
        {
            var root=Record();
            root["electrical"]=new JsonArray();
            Refuse(root,"electrical array cannot replace object");
        }
        private static void UnknownElectrical()
        {
            var root=Record();
            Electrical(root)["implicitGround"]="c0";
            Refuse(root,"electrical object cannot smuggle hidden topology");
        }
        private static void MissingSettings()
        {
            var root=Record();
            Check(Electrical(root).Remove("settings"),"fixture removes exact-law inputs");
            Refuse(root,"missing scalar inventory cannot become educational defaults");
        }
        private static void NullSettings()
        {
            var root=Record();
            Electrical(root)["settings"]=null;
            Refuse(root,"null scalar inventory refused");
        }
        private static void MissingScalar()
        {
            var root=Record();
            Check(Electrical(root)["settings"].AsObject().Remove("closedResistance"),"fixture removes required contact coefficient");
            Refuse(root,"missing coefficient cannot be inferred from body");
        }
        private static void ExtraScalar()
        {
            var root=Record();
            Electrical(root)["settings"].AsObject()["invented"]=Setting(root).DeepClone();
            Refuse(root,"extra law coefficient cannot be silently discarded");
        }
        private static void MissingValue()
        {
            var root=Record();
            Check(Setting(root).Remove("value"),"fixture removes scalar value");
            Refuse(root,"missing scalar cannot become zero");
        }
        private static void MissingUnit()
        {
            var root=Record();
            Check(Setting(root).Remove("unit"),"fixture removes SI unit");
            Refuse(root,"missing scalar unit cannot be inferred");
        }
        private static void MissingEvidence()
        {
            var root=Record();
            Check(Setting(root).Remove("provenance"),"fixture removes scalar evidence");
            Refuse(root,"missing attribution cannot infer manufacturer qualification");
        }
        private static void NullEvidence()
        {
            var root=Record();
            Setting(root)["provenance"]=null;
            Refuse(root,"null scalar attribution refused");
        }
        private static void BlankReference()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["reference"]=" ";
            Refuse(root,"blank imported scalar attribution refused");
        }
        private static void NumericSource()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["source"]="5";
            Refuse(root,"numeric source enum cannot hide named evidence category");
        }
        private static void WrongUnit()
        {
            var root=Record();
            Setting(root)["unit"]="mohm";
            Refuse(root,"import cannot guess milliohm conversion");
        }
        private static void WrongValueType()
        {
            var root=Record();
            Setting(root)["value"]="0.05";
            Refuse(root,"quoted scalar cannot be coerced");
        }
        private static void WrongValueShape()
        {
            var root=Record();
            Setting(root)["value"]=new JsonArray(.04,.05,.06);
            Refuse(root,"corner array cannot replace exact scalar");
        }
        private static void InvalidScalar()
        {
            var root=Record();
            Setting(root)["value"]=0;
            Refuse(root,"zero closed resistance cannot become ideal contact");
        }
        private static void UnsupportedAmbientLaw()
        {
            var root=Record();
            Setting(root,"resistanceAlpha")["value"]=-.02;
            var supported=SwitchExperimentDocument.FromJson(root.ToJsonString());
            Check(supported.Assembly.Electrical.Resistance(true,70)>0,"portable negative alpha retains positive law at 70 C");
            Setting(root,"maximumCelsius")["value"]=75.0;
            Refuse(root,"ambient law cannot become zero at retained 75 C endpoint");
            Setting(root,"maximumCelsius")["value"]=80.0;
            Refuse(root,"ambient law cannot become negative at retained 80 C endpoint");
        }
        private static void InvalidAction()
        {
            var root=Record();
            Electrical(root)["action"]="maintained";
            Refuse(root,"action names case-sensitive and explicit");
        }
        private static void InvalidTransfer()
        {
            var root=Record();
            Electrical(root)["transfer"]="0";
            Refuse(root,"numeric transfer enum refused");
        }
        private static void InvalidPoles()
        {
            var root=Record();
            Electrical(root)["poles"]=0;
            Refuse(root,"zero-pole topology refused");
        }
        private static void InvalidPositions()
        {
            var root=Record();
            Electrical(root)["positions"]=17;
            Refuse(root,"unsupported position count refused");
        }
        private static void InvalidRest()
        {
            var root=Record();
            Electrical(root)["rest"]=2;
            Refuse(root,"rest outside actual two-position topology refused");
        }
        private static void MissingRoutes()
        {
            var root=Record();
            Check(Electrical(root).Remove("routes"),"fixture removes routes");
            Refuse(root,"missing routes cannot infer first-two-pin closure");
        }
        private static void NullRoutes()
        {
            var root=Record();
            Electrical(root)["routes"]=null;
            Refuse(root,"null routes refused");
        }
        private static void EmptyRoutes()
        {
            var root=Record();
            Electrical(root)["routes"].AsArray().Clear();
            Refuse(root,"empty routes cannot describe switch");
        }
        private static void NullRoute()
        {
            var root=Record();
            Electrical(root)["routes"].AsArray()[0]=null;
            Refuse(root,"null route row refused");
        }
        private static void MissingRouteField()
        {
            var root=Record();
            Check(Row(root).Remove("commonPin"),"fixture removes explicit common identity");
            Refuse(root,"missing common cannot be inferred from route order");
        }
        private static void UnknownRouteField()
        {
            var root=Record();
            Row(root)["implicitNet"]="ground";
            Refuse(root,"route record cannot invent graph net");
        }
        private static void DuplicateRouteId()
        {
            var root=Record();
            Row(root,1)["id"]=Row(root)["id"].GetValue<string>();
            Refuse(root,"duplicate route identity refused");
        }
        private static void DuplicateThrow()
        {
            var root=Record();
            Row(root,1)["throw"]=0;
            Refuse(root,"same pole cannot duplicate throw index");
        }
        private static void SharedCommon()
        {
            var root=Record();
            Row(root,1)["commonPin"]="different";
            Refuse(root,"one pole cannot silently have two common terminals");
        }
        private static void SharedThrow()
        {
            var root=Record();
            Row(root,1)["throwPin"]=Row(root)["throwPin"].GetValue<string>();
            Refuse(root,"distinct routes cannot silently share throw pin");
        }
        private static void OutOfRangeRoute()
        {
            var root=Record();
            Row(root)["pole"]=1;
            Refuse(root,"route cannot refer to absent second pole");
        }
        private static void UnknownClosedPosition()
        {
            var root=Record();
            Row(root)["closedPositions"]=new JsonArray(2);
            Refuse(root,"closure outside actual position inventory refused");
        }
        private static void DuplicateClosedPosition()
        {
            var root=Record();
            Row(root)["closedPositions"]=new JsonArray(0,0);
            Refuse(root,"duplicate portable closure position refused");
        }
        private static void MissingClosedPositions()
        {
            var root=Record();
            Check(Row(root).Remove("closedPositions"),"fixture removes explicit closure list");
            Refuse(root,"missing closure list cannot infer NO or NC");
        }
        private static void WrongClosedPositionType()
        {
            var root=Record();
            Row(root)["closedPositions"]=new JsonArray("0");
            Refuse(root,"quoted closure index cannot be coerced");
        }
        private static void Recovery()
        {
            var root=Record();
            Setting(root)["value"]=-1;
            Refuse(root,"bad intermediate scalar refused");
            var next=SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(next.Assembly.Electrical["closedResistance"].Typ==.05,"valid model import remains available after refusal");
            Check(next.Assembly.Electrical.Routes.Count==2,"recovery retains complete selector topology");
        }
    }
}
