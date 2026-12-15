using System;
using System.Text.Json.Nodes;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableNullReviewTests
    {
        public static void Run()
        {
            RootElectrical();
            RootPhysical();
            RootCommands();
            RootBounce();
            RootExperiment();
            ElectricalId();
            ElectricalAction();
            ElectricalTransfer();
            ElectricalSettings();
            ElectricalRoutes();
            SettingRow();
            SettingValue();
            SettingUnit();
            SettingProvenance();
            PhysicalPins();
            PhysicalPin();
            PhysicalAnchor();
            PhysicalEnd();
            CommandRow();
            CommandId();
            CommandKind();
            Method();
            Load();
            EvidenceReference();
            EvidenceSource();
            SupportBoundNull();
            OptionalEvidenceNull();
        }
        private static void RootElectrical()
        {
            var r = Record();
            r["electrical"] = null;
            Refuse(r, "null electrical authority cannot infer factory model");
        }
        private static void RootPhysical()
        {
            var r = Record();
            r["physical"] = null;
            Refuse(r, "null physical authority cannot infer package from electrical ID");
        }
        private static void RootCommands()
        {
            var r = Record();
            r["commands"] = null;
            Refuse(r, "null commands cannot infer educational history");
        }
        private static void RootBounce()
        {
            var r = Record();
            r["bounce"] = null;
            Refuse(r, "null bounce cannot infer random or quiet pattern");
        }
        private static void RootExperiment()
        {
            var r = Record();
            r["experiment"] = null;
            Refuse(r, "null experiment cannot infer solver setup");
        }
        private static void ElectricalId()
        {
            var r = Record();
            r["electrical"]["id"] = null;
            Refuse(r, "null electrical identity refused");
        }
        private static void ElectricalAction()
        {
            var r = Record();
            r["electrical"]["action"] = null;
            Refuse(r, "null actuator action cannot default maintained");
        }
        private static void ElectricalTransfer()
        {
            var r = Record();
            r["electrical"]["transfer"] = null;
            Refuse(r, "null transfer cannot default BBM");
        }
        private static void ElectricalSettings()
        {
            var r = Record();
            r["electrical"]["settings"] = null;
            Refuse(r, "null setting inventory cannot infer numeric defaults");
        }
        private static void ElectricalRoutes()
        {
            var r = Record();
            r["electrical"]["routes"] = null;
            Refuse(r, "null route inventory cannot infer first-two-pin switch");
        }
        private static void SettingRow()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"] = null;
            Refuse(r, "null scalar record cannot become ideal contact");
        }
        private static void SettingValue()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["value"] = null;
            Refuse(r, "null coefficient cannot become zero");
        }
        private static void SettingUnit()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["unit"] = null;
            Refuse(r, "null coefficient unit cannot become SI implicitly");
        }
        private static void SettingProvenance()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["provenance"] = null;
            Refuse(r, "null scalar evidence cannot become user-defined provenance");
        }
        private static void PhysicalPins()
        {
            var r = Record();
            r["physical"]["pins"] = null;
            Refuse(r, "null physical pin inventory cannot infer electrical terminal geometry");
        }
        private static void PhysicalPin()
        {
            var r = Record();
            r["physical"]["pins"].AsArray()[0] = null;
            Refuse(r, "null physical pin row refused");
        }
        private static void PhysicalAnchor()
        {
            var r = Record();
            r["physical"]["pins"][0]["anchor"] = null;
            Refuse(r, "null body anchor cannot become origin");
        }
        private static void PhysicalEnd()
        {
            var r = Record();
            r["physical"]["pins"][0]["end"] = null;
            Refuse(r, "null exposed endpoint cannot become anchor");
        }
        private static void CommandRow()
        {
            var r = Record();
            r["commands"].AsArray()[0] = null;
            Refuse(r, "null command row cannot be skipped");
        }
        private static void CommandId()
        {
            var r = Record();
            r["commands"][0]["id"] = null;
            Refuse(r, "null command identity cannot receive automatic id");
        }
        private static void CommandKind()
        {
            var r = Record();
            r["commands"][0]["kind"] = null;
            Refuse(r, "null command kind cannot be inferred from position");
        }
        private static void Method()
        {
            var r = Record();
            r["experiment"]["method"] = null;
            Refuse(r, "null integration method cannot default silently");
        }
        private static void Load()
        {
            var r = Record();
            r["experiment"]["load"] = null;
            Refuse(r, "null load cannot infer capacitive experiment");
        }
        private static void EvidenceReference()
        {
            var r = Record();
            r["physical"]["provenance"]["reference"] = null;
            Refuse(r, "null body provenance reference refused");
        }
        private static void EvidenceSource()
        {
            var r = Record();
            r["physical"]["provenance"]["source"] = null;
            Refuse(r, "null body evidence kind cannot infer verified source");
        }
        private static void SupportBoundNull()
        {
            var source = SwitchBoundaryFixture.Supported();
            var loaded = Enf.OcsFFT.Core.Lab.Domain.SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Assembly.Electrical["closedResistance"].Validity != null, "explicit both-null support bounds remain an explicit range");
            Check(loaded.Assembly.Electrical["closedResistance"].Validity.Min == null, "null minimum intentionally unbounded");
            Check(loaded.Assembly.Electrical["closedResistance"].Validity.Max == null, "null maximum intentionally unbounded");
        }
        private static void OptionalEvidenceNull()
        {
            var r = Record();
            r["physical"]["provenance"]["pageOrFigure"] = null;
            r["physical"]["provenance"]["revision"] = null;
            r["physical"]["provenance"]["uncertaintyPct"] = null;
            var loaded = Enf.OcsFFT.Core.Lab.Domain.SwitchExperimentDocument.FromJson(r.ToJsonString());
            Check(loaded.Assembly.Physical.Provenance.PageOrFigure == "", "optional null page follows immutable provenance normalization");
            Check(loaded.Assembly.Physical.Provenance.Revision == "", "optional null revision follows immutable provenance normalization");
            Check(loaded.Assembly.Physical.Provenance.UncertaintyPct == null, "user-defined optional uncertainty remains null");
        }
    }
}
