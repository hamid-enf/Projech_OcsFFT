using System;
using System.Text.Json.Nodes;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableAuthorityReviewTests
    {
        public static void Run()
        {
            RootUnknown();
            ElectricalUnknown();
            PhysicalUnknown();
            SettingUnknown();
            PinUnknown();
            AnchorUnknown();
            EndUnknown();
            RouteUnknown();
            CommandUnknown();
            ExperimentUnknown();
            EvidenceUnknown();
            SupportUnknown();
            MissingLaw();
            MissingVersion();
            MissingAction();
            MissingTransfer();
            MissingRest();
            MissingThrowPin();
            MissingCommonPin();
            MissingClosures();
            MissingActuatorAngle();
            MissingDiameter();
            MissingCoordinate();
            MissingCommandField();
            MissingCommandPole();
            MissingEvidenceRevision();
            MissingSupportMaximum();
            AlternateLaw();
            FutureVersion();
        }
        private static void RootUnknown()
        {
            var r = Record();
            r["inferredModel"] = "ideal";
            Refuse(r, "root refuses second constitutive authority");
        }
        private static void ElectricalUnknown()
        {
            var r = Record();
            r["electrical"]["idealContacts"] = true;
            Refuse(r, "electrical object refuses hidden ideal-contact mode");
        }
        private static void PhysicalUnknown()
        {
            var r = Record();
            r["physical"]["autoFit"] = true;
            Refuse(r, "physical object refuses display-driven dimension fitting");
        }
        private static void SettingUnknown()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["tolerance"] = .1;
            Refuse(r, "scalar row refuses unretained tolerance authority");
        }
        private static void PinUnknown()
        {
            var r = Record();
            r["physical"]["pins"][0]["electricalIndex"] = 0;
            Refuse(r, "pin row refuses index-based binding fallback");
        }
        private static void AnchorUnknown()
        {
            var r = Record();
            r["physical"]["pins"][0]["anchor"]["scale"] = 1000;
            Refuse(r, "anchor refuses unretained unit scaling");
        }
        private static void EndUnknown()
        {
            var r = Record();
            r["physical"]["pins"][0]["end"]["unit"] = "mm";
            Refuse(r, "endpoint refuses alternate dimensional authority");
        }
        private static void RouteUnknown()
        {
            var r = Record();
            r["electrical"]["routes"][0]["defaultClosed"] = true;
            Refuse(r, "route refuses alternate rest closure authority");
        }
        private static void CommandUnknown()
        {
            var r = Record();
            r["commands"][0]["interrupt"] = true;
            Refuse(r, "command refuses unsupported interruptible mechanics");
        }
        private static void ExperimentUnknown()
        {
            var r = Record();
            r["experiment"]["arcModel"] = "automatic";
            Refuse(r, "experiment refuses hidden arc physics");
        }
        private static void EvidenceUnknown()
        {
            var r = Record();
            r["physical"]["provenance"]["verified"] = true;
            Refuse(r, "provenance refuses manually asserted verification tier");
        }
        private static void SupportUnknown()
        {
            var r = Record(SwitchBoundaryFixture.Supported(.01, .1));
            r["electrical"]["settings"]["closedResistance"]["validitySupport"]["clamp"] = true;
            Refuse(r, "support refuses silent out-of-range clamping");
        }
        private static void MissingLaw()
        {
            var r = Record();
            Check(r.Remove("law"), "fixture removes actual constitutive law");
            Refuse(r, "missing law cannot infer existing law from filename");
        }
        private static void MissingVersion()
        {
            var r = Record();
            Check(r.Remove("schemaVersion"), "fixture removes actual schema version");
            Refuse(r, "missing schema version cannot assume current");
        }
        private static void MissingAction()
        {
            var r = Record();
            Check(r["electrical"].AsObject().Remove("action"), "fixture removes actual action");
            Refuse(r, "missing action cannot infer from package style");
        }
        private static void MissingTransfer()
        {
            var r = Record();
            Check(r["electrical"].AsObject().Remove("transfer"), "fixture removes actual transfer");
            Refuse(r, "missing transfer cannot infer BBM");
        }
        private static void MissingRest()
        {
            var r = Record();
            Check(r["electrical"].AsObject().Remove("rest"), "fixture removes actual rest");
            Refuse(r, "missing rest cannot infer first mechanical position");
        }
        private static void MissingThrowPin()
        {
            var r = Record();
            Check(r["electrical"]["routes"][0].AsObject().Remove("throwPin"), "fixture removes actual throw pin");
            Refuse(r, "missing throw pin cannot infer next terminal");
        }
        private static void MissingCommonPin()
        {
            var r = Record();
            Check(r["electrical"]["routes"][0].AsObject().Remove("commonPin"), "fixture removes actual common pin");
            Refuse(r, "missing common pin cannot infer first terminal");
        }
        private static void MissingClosures()
        {
            var r = Record();
            Check(r["electrical"]["routes"][0].AsObject().Remove("closedPositions"), "fixture removes actual closure inventory");
            Refuse(r, "missing closures cannot infer normally-open default");
        }
        private static void MissingActuatorAngle()
        {
            var r = Record();
            Check(r["physical"].AsObject().Remove("actuatorAngle"), "fixture removes actual angular travel");
            Refuse(r, "missing actuator angle cannot infer rendered angle");
        }
        private static void MissingDiameter()
        {
            var r = Record();
            Check(r["physical"]["pins"][0].AsObject().Remove("diameter"), "fixture removes actual terminal diameter");
            Refuse(r, "missing diameter cannot infer from package body");
        }
        private static void MissingCoordinate()
        {
            var r = Record();
            Check(r["physical"]["pins"][0]["anchor"].AsObject().Remove("z"), "fixture removes actual z coordinate");
            Refuse(r, "missing z cannot infer planar anchor");
        }
        private static void MissingCommandField()
        {
            var r = Record();
            Check(r["commands"][0].AsObject().Remove("fieldTesla"), "fixture removes actual field value");
            Refuse(r, "missing command field cannot infer zero");
        }
        private static void MissingCommandPole()
        {
            var r = Record();
            Check(r["commands"][0].AsObject().Remove("pole"), "fixture removes actual explicit nullable pole");
            Refuse(r, "missing nullable pole cannot infer gang semantics");
        }
        private static void MissingEvidenceRevision()
        {
            var r = Record();
            Check(r["physical"]["provenance"].AsObject().Remove("revision"), "fixture removes actual nullable evidence revision");
            Refuse(r, "missing revision field cannot masquerade as explicit null");
        }
        private static void MissingSupportMaximum()
        {
            var r = Record(SwitchBoundaryFixture.Supported(.01, .1));
            Check(r["electrical"]["settings"]["closedResistance"]["validitySupport"].AsObject().Remove("maximum"), "fixture removes actual support upper bound");
            Refuse(r, "missing support bound cannot silently become unbounded");
        }
        private static void AlternateLaw()
        {
            var r = Record();
            r["law"] = "ideal-contact-v1";
            Refuse(r, "alternate ideal law cannot silently use finite contact implementation");
        }
        private static void FutureVersion()
        {
            var r = Record();
            r["schemaVersion"] = 2;
            Refuse(r, "unknown future schema cannot use current assumptions");
        }
    }
}
