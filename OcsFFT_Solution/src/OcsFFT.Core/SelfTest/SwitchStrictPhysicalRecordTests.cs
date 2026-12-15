using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchStrictPhysicalRecordTests
    {
        public static void Run()
        {
            MissingPhysical();
            NullPhysical();
            UnknownPhysical();
            MissingPins();
            NullPins();
            EmptyPins();
            MissingPin();
            ExtraPin();
            NullPin();
            DuplicatePin();
            UnknownPin();
            WrongPinCase();
            MissingAnchor();
            NullAnchor();
            ShortAnchor();
            LongAnchor();
            WrongCoordinate();
            OutsideAnchor();
            CoincidentEnd();
            CollidingEnds();
            MissingDiameter();
            ZeroDiameter();
            OversizedDiameter();
            UnknownStyle();
            UnknownMaterial();
            InvalidLength();
            InvalidWidth();
            InvalidHeight();
            InvalidActuator();
            NegativeAngle();
            OversizedAngle();
            MissingEvidence();
            NullEvidence();
            BlankEvidence();
            UnknownEvidenceField();
            UnknownPinField();
            PhysicalRecovery();
        }
        private static void MissingPhysical()
        {
            var root=Record();
            Check(root.Remove("physical"),"fixture removes independent physical authority");
            Refuse(root,"missing body cannot infer educational geometry");
        }
        private static void NullPhysical()
        {
            var root=Record();
            root["physical"]=null;
            Refuse(root,"null physical body refused");
        }
        private static void UnknownPhysical()
        {
            var root=Record();
            Physical(root)["certifiedRating"]=true;
            Refuse(root,"unknown physical property cannot imply safety qualification");
        }
        private static void MissingPins()
        {
            var root=Record();
            Check(Physical(root).Remove("pins"),"fixture removes physical terminals");
            Refuse(root,"missing physical pins cannot derive from electrical drawing");
        }
        private static void NullPins()
        {
            var root=Record();
            Physical(root)["pins"]=null;
            Refuse(root,"null physical pins refused");
        }
        private static void EmptyPins()
        {
            var root=Record();
            Physical(root)["pins"].AsArray().Clear();
            Refuse(root,"pinless physical switch refused");
        }
        private static void MissingPin()
        {
            var root=Record();
            Physical(root)["pins"].AsArray().RemoveAt(0);
            Refuse(root,"physical inventory cannot omit electrical common");
        }
        private static void ExtraPin()
        {
            var root=Record();
            var pin=Pin(root).DeepClone().AsObject();
            pin["id"]="extra";
            Physical(root)["pins"].AsArray().Add(pin);
            Refuse(root,"extra physical terminal cannot silently lack electrical mapping");
        }
        private static void NullPin()
        {
            var root=Record();
            Physical(root)["pins"].AsArray()[0]=null;
            Refuse(root,"null physical pin row refused");
        }
        private static void DuplicatePin()
        {
            var root=Record();
            Pin(root,1)["id"]=Pin(root)["id"].GetValue<string>();
            Refuse(root,"duplicate physical identity cannot conceal missing terminal");
        }
        private static void UnknownPin()
        {
            var root=Record();
            Pin(root)["id"]="unknown";
            Refuse(root,"unknown physical label cannot satisfy electrical common");
        }
        private static void WrongPinCase()
        {
            var root=Record();
            Pin(root)["id"]="C0";
            Refuse(root,"physical/electrical binding remains ordinal");
        }
        private static void MissingAnchor()
        {
            var root=Record();
            Check(Pin(root).Remove("anchor"),"fixture removes physical anchor");
            Refuse(root,"missing anchor cannot become origin");
        }
        private static void NullAnchor()
        {
            var root=Record();
            Pin(root)["anchor"]=null;
            Refuse(root,"null anchor refused");
        }
        private static void ShortAnchor()
        {
            var root=Record();
            Pin(root)["anchor"]=new JsonObject {{"x",0},{"y",0}};
            Refuse(root,"two-coordinate anchor cannot infer Z");
        }
        private static void LongAnchor()
        {
            var root=Record();
            Pin(root)["anchor"]=new JsonObject {{"x",0},{"y",0},{"z",0},{"w",0}};
            Refuse(root,"four-coordinate anchor cannot drop extra dimension");
        }
        private static void WrongCoordinate()
        {
            var root=Record();
            Pin(root)["anchor"].AsObject()["x"]="0";
            Refuse(root,"quoted coordinate cannot be coerced");
        }
        private static void OutsideAnchor()
        {
            var root=Record();
            Pin(root)["anchor"].AsObject()["x"]=.4;
            Refuse(root,"actual terminal anchor must fit independent body");
        }
        private static void CoincidentEnd()
        {
            var root=Record();
            Pin(root)["end"]=Pin(root)["anchor"].DeepClone();
            Refuse(root,"coincident anchor/end cannot describe exposed terminal");
        }
        private static void CollidingEnds()
        {
            var root=Record();
            Pin(root,1)["end"]=Pin(root)["end"].DeepClone();
            Refuse(root,"distinct exposed terminal ends cannot collide");
        }
        private static void MissingDiameter()
        {
            var root=Record();
            Check(Pin(root).Remove("diameter"),"fixture removes physical lead diameter");
            Refuse(root,"missing lead diameter cannot become display-only line");
        }
        private static void ZeroDiameter()
        {
            var root=Record();
            Pin(root)["diameter"]=0;
            Refuse(root,"zero physical lead diameter refused");
        }
        private static void OversizedDiameter()
        {
            var root=Record();
            Pin(root)["diameter"]=.0201;
            Refuse(root,"lead diameter outside physical support refused");
        }
        private static void UnknownStyle()
        {
            var root=Record();
            Physical(root)["style"]="toggle";
            Refuse(root,"style names remain exact named enumeration");
        }
        private static void UnknownMaterial()
        {
            var root=Record();
            Physical(root)["bodyMaterial"]="0";
            Refuse(root,"numeric body-material enum refused");
        }
        private static void InvalidLength()
        {
            var root=Record();
            Physical(root)["length"]=0;
            Refuse(root,"zero physical body length refused");
        }
        private static void InvalidWidth()
        {
            var root=Record();
            Physical(root)["width"]=.5001;
            Refuse(root,"physical body width above support refused");
        }
        private static void InvalidHeight()
        {
            var root=Record();
            Physical(root)["height"]=-.01;
            Refuse(root,"negative physical body height refused");
        }
        private static void InvalidActuator()
        {
            var root=Record();
            Physical(root)["actuatorHeight"]=0;
            Refuse(root,"actuator retains independent nonzero physical envelope");
        }
        private static void NegativeAngle()
        {
            var root=Record();
            Physical(root)["actuatorAngle"]=-.1;
            Refuse(root,"negative retained angular travel refused");
        }
        private static void OversizedAngle()
        {
            var root=Record();
            Physical(root)["actuatorAngle"]=7;
            Refuse(root,"actuator angular travel beyond existing support refused");
        }
        private static void MissingEvidence()
        {
            var root=Record();
            Check(Physical(root).Remove("provenance"),"fixture removes physical attribution");
            Refuse(root,"physical evidence cannot derive from electrical coefficient source");
        }
        private static void NullEvidence()
        {
            var root=Record();
            Physical(root)["provenance"]=null;
            Refuse(root,"null physical evidence refused");
        }
        private static void BlankEvidence()
        {
            var root=Record();
            Physical(root)["provenance"].AsObject()["reference"]=" ";
            Refuse(root,"blank physical evidence refused at import");
        }
        private static void UnknownEvidenceField()
        {
            var root=Record();
            Physical(root)["provenance"].AsObject()["certified"]=true;
            Refuse(root,"evidence record cannot invent certification");
        }
        private static void UnknownPinField()
        {
            var root=Record();
            Pin(root)["implicitShort"]="c0";
            Refuse(root,"physical pin cannot introduce competing electrical topology");
        }
        private static void PhysicalRecovery()
        {
            var root=Record();
            Pin(root)["diameter"]=0;
            Refuse(root,"invalid intermediate physical import refused");
            var next=SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(next.Assembly.Physical.Pins.Count==3,"valid physical import remains available after refusal");
            Check(next.Assembly.Physical.Pins[0].Diameter==.0006,"recovery retains SI diameter");
        }
    }
}
