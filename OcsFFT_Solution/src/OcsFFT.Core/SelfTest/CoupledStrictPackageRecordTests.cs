using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledStrictPackageRecordTests
    {
        public static void Run()
        {
            MissingPackage();
            NullPackage();
            MissingPins();
            NullPins();
            EmptyPins();
            ExcessPins();
            NullPin();
            WrongOrder();
            WrongNumber();
            WrongIdentity();
            DuplicateIdentity();
            DuplicateNumber();
            MissingAnchor();
            NullAnchor();
            ShortAnchor();
            LongAnchor();
            NullEnd();
            ShortEnd();
            UnboundedCoordinate();
            CoincidentLead();
            WrongStyle();
            NumericStyle();
            WrongFamily();
            NumericFamily();
            NonmovingClearance();
            NegativeClearance();
            InsufficientRelayClearance();
            NullSource();
            MissingSourceField();
            UnknownPackageField();
            UnknownPinField();
            EndpointRetention();
            NumberRetention();
            PhysicalEvidenceRetention();
            FailureRecovery();
        }
        private static JsonObject P(JsonObject root) => root["package"].AsObject();
        private static JsonArray Pins(JsonObject root) => P(root)["pins"].AsArray();
        private static JsonObject Pin(JsonObject root,int n=0) => Pins(root)[n].AsObject();
        private static void Refuse(JsonObject root,string reason)
        {
            string wire=root.ToJsonString();
            Reject(()=>CoupledFamilyJson.Read(wire),reason);
            Check(root.ToJsonString()==wire,"failed package import cannot sanitize caller record");
        }
        private static void MissingPackage()
        {
            var root=CoupledRecord();
            Check(root.Remove("package"),"fixture removes physical package authority");
            Refuse(root,"missing package cannot infer representative body");
        }
        private static void NullPackage()
        {
            var root=CoupledRecord();
            root["package"]=null;
            Refuse(root,"null package cannot create educational substitute");
        }
        private static void MissingPins()
        {
            var root=CoupledRecord();
            Check(P(root).Remove("pins"),"fixture removes required physical pin inventory");
            Refuse(root,"missing physical pin array refused");
        }
        private static void NullPins()
        {
            var root=CoupledRecord();
            P(root)["pins"]=null;
            Refuse(root,"null physical pin inventory refused");
        }
        private static void EmptyPins()
        {
            var root=CoupledRecord();
            Pins(root).Clear();
            Refuse(root,"empty physical inventory cannot bind relay");
        }
        private static void ExcessPins()
        {
            var root=CoupledRecord();
            var row=Pin(root).DeepClone();
            for(int n=0;n<4;n++) Pins(root).Add(row.DeepClone());
            Check(Pins(root).Count==9,"fixture exceeds portable pin budget");
            Refuse(root,"oversized portable physical pin inventory refused");
        }
        private static void NullPin()
        {
            var root=CoupledRecord();
            Pins(root)[0]=null;
            Refuse(root,"null physical pin row refused");
        }
        private static void WrongOrder()
        {
            var root=CoupledRecord();
            var first=Pins(root)[0].DeepClone();
            var last=Pins(root)[4].DeepClone();
            Pins(root)[0]=last;
            Pins(root)[4]=first;
            Refuse(root,"portable physical order cannot silently remap relay electrical terminals");
        }
        private static void WrongNumber()
        {
            var root=CoupledRecord();
            Pin(root)["number"]=16;
            Refuse(root,"distinct but noncanonical physical number refused");
        }
        private static void WrongIdentity()
        {
            var root=CoupledRecord();
            Pin(root)["id"]="COIL+";
            Refuse(root,"physical pin identity remains exact ordinal electrical contract");
        }
        private static void DuplicateIdentity()
        {
            var root=CoupledRecord();
            Pin(root,1)["id"]=Pin(root)["id"].GetValue<string>();
            Refuse(root,"duplicate physical identity cannot conceal missing coil return");
        }
        private static void DuplicateNumber()
        {
            var root=CoupledRecord();
            Pin(root,1)["number"]=1;
            Refuse(root,"duplicate physical number refused");
        }
        private static void MissingAnchor()
        {
            var root=CoupledRecord();
            Check(Pin(root).Remove("anchor"),"fixture removes body anchor");
            Refuse(root,"missing body anchor cannot become origin default");
        }
        private static void NullAnchor()
        {
            var root=CoupledRecord();
            Pin(root)["anchor"]=null;
            Refuse(root,"null body anchor refused");
        }
        private static void ShortAnchor()
        {
            var root=CoupledRecord();
            Pin(root)["anchor"]=new JsonArray(0,0);
            Refuse(root,"two-coordinate body anchor cannot infer Z");
        }
        private static void LongAnchor()
        {
            var root=CoupledRecord();
            Pin(root)["anchor"]=new JsonArray(0,0,0,0);
            Refuse(root,"four-coordinate body anchor cannot drop extra dimension");
        }
        private static void NullEnd()
        {
            var root=CoupledRecord();
            Pin(root)["end"]=null;
            Refuse(root,"null exposed endpoint refused");
        }
        private static void ShortEnd()
        {
            var root=CoupledRecord();
            Pin(root)["end"]=new JsonArray(0,0);
            Refuse(root,"incomplete endpoint cannot infer physical exposure");
        }
        private static void UnboundedCoordinate()
        {
            var root=CoupledRecord();
            Pin(root)["end"].AsArray()[0]=.5001;
            Refuse(root,"portable endpoint outside supported SI extent refused");
        }
        private static void CoincidentLead()
        {
            var root=CoupledRecord();
            Pin(root)["end"]=Pin(root)["anchor"].DeepClone();
            Refuse(root,"coincident portable anchor/end cannot imply exposed terminal");
        }
        private static void WrongStyle()
        {
            var root=CoupledRecord();
            P(root)["style"]="Cartridge";
            Refuse(root,"relay cannot acquire unrelated fuse body contract");
        }
        private static void NumericStyle()
        {
            var root=CoupledRecord();
            P(root)["style"]="0";
            Refuse(root,"numeric enum string cannot hide named physical style");
        }
        private static void WrongFamily()
        {
            var root=CoupledRecord();
            root["family"]="Fuse";
            Refuse(root,"family relabel cannot reinterpret retained relay coefficients and pins");
        }
        private static void NumericFamily()
        {
            var root=CoupledRecord();
            root["family"]="0";
            Refuse(root,"numeric family string refused");
        }
        private static void NonmovingClearance()
        {
            var root=CoupledRecord(Experiment(CoupledDeviceFamily.Fuse));
            P(root)["motionClearance"]=.001;
            Refuse(root,"stationary fuse cannot retain fictitious armature clearance");
        }
        private static void NegativeClearance()
        {
            var root=CoupledRecord();
            P(root)["motionClearance"]=-.001;
            Refuse(root,"negative relay motion clearance refused");
        }
        private static void InsufficientRelayClearance()
        {
            var root=CoupledRecord();
            P(root)["motionClearance"]=.0001;
            Refuse(root,"actual relay rest gap/travel must fit separately retained package clearance");
        }
        private static void NullSource()
        {
            var root=CoupledRecord();
            P(root)["source"]=null;
            Refuse(root,"physical package cannot lose attribution");
        }
        private static void MissingSourceField()
        {
            var root=CoupledRecord();
            Check(P(root)["source"].AsObject().Remove("reference"),"fixture removes physical source reference");
            Refuse(root,"missing required physical source field refused");
        }
        private static void UnknownPackageField()
        {
            var root=CoupledRecord();
            P(root)["manufacturerSafetyRating"]="certified";
            Refuse(root,"unknown package metadata cannot claim qualification");
        }
        private static void UnknownPinField()
        {
            var root=CoupledRecord();
            Pin(root)["implicitNet"]="ground";
            Refuse(root,"pin record cannot introduce competing graph topology");
        }
        private static void EndpointRetention()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=Experiment(family);
                var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
                for(int n=0;n<p.Package.Pins.Count;n++)
                {
                    var a=p.Package.Pins[n];
                    var b=next.Package.Pins[n];
                    Near(a.BodyAnchor.Distance(b.BodyAnchor),0,"portable body anchor retained exactly");
                    Near(a.End.Distance(b.End),0,"portable exposed endpoint retained exactly");
                    Check(a.Id==b.Id,"portable endpoint remains attached to exact physical label");
                }
            }
        }
        private static void NumberRetention()
        {
            var p=Experiment();
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
            Check(next.Package.Pins.Select(x=>x.Number).SequenceEqual(p.Package.Pins.Select(x=>x.Number)),"portable package explicit physical numbers retained");
            Check(next.Package.MotionClearance==p.Package.MotionClearance,"portable relay actual motion clearance retained");
            Check(next.Package.LeadDiameter==p.Package.LeadDiameter,"portable lead SI diameter retained");
        }
        private static void PhysicalEvidenceRetention()
        {
            var p=Experiment();
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
            Check(next.Package.Provenance.Source==SourceKind.UserDefined,"portable package cannot promote representative physical evidence");
            Check(next.Package.Provenance.Reference==p.Package.Provenance.Reference,"portable package source reference retained");
            Check(next.Package.Provenance.Reference.Contains("not manufacturer CAD"),"portable physical safety/CAD limitation retained");
        }
        private static void FailureRecovery()
        {
            var root=CoupledRecord();
            Pin(root)["number"]=0;
            Refuse(root,"invalid intermediate pin number refused");
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(Experiment()));
            Check(next.Package.Pins[0].Number==1,"valid package import remains available after malformed refusal");
            Check(next.Package.Pins.Count==5,"recovery retains complete relay terminal inventory");
        }
    }
}
