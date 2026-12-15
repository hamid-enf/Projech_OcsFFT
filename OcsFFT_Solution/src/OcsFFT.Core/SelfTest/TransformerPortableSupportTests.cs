using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class TransformerPortableSupportTests
    {
        public static void Run()
        {
            LegacyAbsent();
            LegacyClosed();
            NewClosed();
            NewLower();
            NewUpper();
            NewUnbounded();
            MultipleSupports();
            AllPresets();
            SameDetectsQuantity();
            SameDetectsUnit();
            SameDetectsOpen();
            SourcePreserved();
            RecordIndependent();
            ReadIndependent();
            UnrelatedRows();
            LegacyHalfLower();
            LegacyHalfUpper();
            ConflictingLower();
            ConflictingUpper();
            ConflictingOpen();
            MissingQuantity();
            MissingUnit();
            MissingMinimum();
            MissingMaximum();
            NullQuantity();
            NullUnit();
            OversizedQuantity();
            OversizedUnit();
            UnknownSupportField();
            ReversedSupport();
            ExcludedNominal();
            WrongSupportType();
            WriterLabelBudget();
            CanonicalRoundtrip();
            MaximumLabelRoundtrip();
            NullExtensionLegacyPair();
            EndpointSupport();
            UnsupportedExtensionRecovery();
        }
        private static TransformerConstruction WithSupport(double? low,double? high)
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],low,high);
            return Rebuild(p,values);
        }
        private static TransformerConstruction Roundtrip(TransformerConstruction p) => TransformerConstructionJson.Read(TransformerConstructionJson.Write(p));
        private static JsonObject Supported() => TransformerRecord(WithSupport(.02,.03));
        private static JsonObject Metadata(JsonObject root) => TransformerRow(root)["ValiditySupport"].AsObject();
        private static void Refuse(JsonObject root,string reason)
        {
            string text=root.ToJsonString();
            Reject(()=>TransformerConstructionJson.Read(text),reason);
            Check(root.ToJsonString()==text,"refusal cannot sanitize caller transformer record");
        }
        private static void LegacyAbsent()
        {
            var p=Transformer();
            string wire=TransformerConstructionJson.Write(p);
            Check(!wire.Contains("ValiditySupport"),"absent transformer support keeps legacy wire unchanged");
            var next=Roundtrip(p);
            Check(next.Parameter("bodyLength").Validity==null,"legacy absent support stays absent");
            Check(TransformerConstructionJson.Same(p,next),"legacy absent transformer canonical roundtrip");
        }
        private static void LegacyClosed()
        {
            var root=TransformerRecord();
            var row=TransformerRow(root);
            row["MinimumValidity"]=.02;
            row["MaximumValidity"]=.03;
            var p=TransformerConstructionJson.Read(root.ToJsonString()).Parameter("bodyLength");
            Check(p.Validity.Min==.02,"legacy lower support retained");
            Check(p.Validity.Max==.03,"legacy upper support retained");
            Check(p.Validity.Quantity=="bodyLength","legacy support uses parameter axis");
            Check(p.Validity.Unit=="m","legacy support uses parameter unit");
        }
        private static void NewClosed()
        {
            var next=Roundtrip(WithSupport(.02,.03));
            CheckSupport(next.Parameter("bodyLength"),.02,.03,"portable transformer closed support");
            Check(next.Value("bodyLength")==.024,"portable support cannot rescale retained body length");
        }
        private static void NewLower()
        {
            var next=Roundtrip(WithSupport(.02,null));
            CheckSupport(next.Parameter("bodyLength"),.02,null,"portable transformer lower-only support");
            Check(next.Value("bodyLength")==.024,"lower-only support cannot change scalar");
        }
        private static void NewUpper()
        {
            var next=Roundtrip(WithSupport(null,.03));
            CheckSupport(next.Parameter("bodyLength"),null,.03,"portable transformer upper-only support");
            Check(next.WindingCount==2,"upper-only support cannot change winding count");
        }
        private static void NewUnbounded()
        {
            var next=Roundtrip(WithSupport(null,null));
            CheckSupport(next.Parameter("bodyLength"),null,null,"portable transformer explicit unbounded support");
            Check(next.Parameter("bodyLength").Validity!=null,"explicit support not lost as null annotation");
        }
        private static void MultipleSupports()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0],.02,null);
            values[1]=Support(values[1],null,.03);
            var next=Roundtrip(Rebuild(p,values));
            CheckSupport(next.Parameter("bodyLength"),.02,null,"first portable independent support");
            CheckSupport(next.Parameter("bodyWidth"),null,.03,"second portable independent support");
            Check(next.Parameter("bodyHeight").Validity==null,"absent third support not invented");
        }
        private static void AllPresets()
        {
            foreach(string id in new[] {"transformer.power.educational","transformer.flyback.educational","transformer.audio.educational"})
            {
                var p=TransformerPresets.Create(id);
                var values=p.Parameters.ToArray();
                values[0]=Support(values[0]);
                var next=Roundtrip(Rebuild(p,values));
                CheckSupport(next.Parameter("bodyLength"),null,null,"all existing transformer preset support persistence");
                Check(next.WindingCount==p.WindingCount,"all presets retain independent winding inventory");
                Check(next.Style==p.Style,"all presets retain physical core style");
            }
        }
        private static void SameDetectsQuantity()
        {
            var a=WithSupport(.02,.03);
            var values=a.Parameters.ToArray();
            values[0].Validity=new ValidityRange("different axis","fixture unit",.02,.03);
            var b=Rebuild(a,values);
            Check(!TransformerConstructionJson.Same(a,b),"same scalar/bounds but changed support quantity not treated as same construction");
            Check(a.Value("bodyLength")==b.Value("bodyLength"),"quantity witness differs only in metadata");
        }
        private static void SameDetectsUnit()
        {
            var a=WithSupport(.02,.03);
            var values=a.Parameters.ToArray();
            values[0].Validity=new ValidityRange("retained support axis","different unit",.02,.03);
            Check(!TransformerConstructionJson.Same(a,Rebuild(a,values)),"same scalar/bounds but changed support unit not treated as same");
        }
        private static void SameDetectsOpen()
        {
            var absent=Transformer();
            var explicitOpen=WithSupport(null,null);
            Check(!TransformerConstructionJson.Same(absent,explicitOpen),"absent and explicit unbounded support remain distinct retained constructions");
            Check(TransformerConstructionJson.Same(explicitOpen,Roundtrip(explicitOpen)),"explicit unbounded support stable under canonical comparison");
        }
        private static void SourcePreserved()
        {
            var p=WithSupport(.02,.03);
            var values=p.Parameters.ToArray();
            var source=new Provenance(SourceKind.UserDefined,"attribution","page",2,"revision");
            values[0]=Support(ParameterSpec.Exact("bodyLength","m",.024,source),.02,.03);
            var row=Roundtrip(Rebuild(p,values)).Parameter("bodyLength");
            Check(row.Provenance.Reference=="attribution","portable source reference retained");
            Check(row.Provenance.PageOrFigure=="page","portable source page retained");
            Check(row.Provenance.Revision=="revision","portable source revision retained");
            Check(row.Provenance.UncertaintyPct==2,"portable source uncertainty retained");
            CheckSupport(row,.02,.03,"source and support independently retained");
        }
        private static void RecordIndependent()
        {
            var source=WithSupport(.02,.03);
            var record=TransformerRecord(source);
            Metadata(record)["Quantity"]="edited";
            CheckSupport(source.Parameter("bodyLength"),.02,.03,"mutable wire DTO cannot alter source transformer");
            var loaded=TransformerConstructionJson.Read(record.ToJsonString());
            Check(loaded.Parameter("bodyLength").Validity.Quantity=="edited","explicit wire edit adopted only by new construction");
        }
        private static void ReadIndependent()
        {
            string wire=TransformerConstructionJson.Write(WithSupport(.02,.03));
            var first=TransformerConstructionJson.Read(wire);
            var second=TransformerConstructionJson.Read(wire);
            first.Parameter("bodyLength").Validity=null;
            CheckSupport(second.Parameter("bodyLength"),.02,.03,"independent transformer read ownership");
            Check(!ReferenceEquals(first,second),"transformer reads do not share construction instance");
        }
        private static void UnrelatedRows()
        {
            var p=WithSupport(.02,.03);
            var next=Roundtrip(p);
            foreach(var row in p.Parameters.Where(x=>x.Name!="bodyLength"))
            {
                var loaded=next.Parameter(row.Name);
                Check(loaded.Typ==row.Typ,"support extension cannot change unrelated transformer coefficient");
                Check(loaded.Unit==row.Unit,"support extension cannot relabel unrelated coefficient unit");
                Check(loaded.Validity==null,"support extension cannot attach annotation to unrelated row");
            }
        }
        private static void LegacyHalfLower()
        {
            var root=TransformerRecord();
            TransformerRow(root)["MinimumValidity"]=.02;
            Refuse(root,"legacy lower-only transformer support needs explicit metadata");
        }
        private static void LegacyHalfUpper()
        {
            var root=TransformerRecord();
            TransformerRow(root)["MaximumValidity"]=.03;
            Refuse(root,"legacy upper-only transformer support needs explicit metadata");
        }
        private static void ConflictingLower()
        {
            var root=Supported();
            Metadata(root)["Minimum"]=.021;
            Refuse(root,"conflicting transformer lower support authorities refused");
        }
        private static void ConflictingUpper()
        {
            var root=Supported();
            Metadata(root)["Maximum"]=.029;
            Refuse(root,"conflicting transformer upper support authorities refused");
        }
        private static void ConflictingOpen()
        {
            var root=Supported();
            Metadata(root)["Minimum"]=null;
            Refuse(root,"open explicit support cannot disagree with finite legacy bound");
        }
        private static void MissingQuantity()
        {
            var root=Supported();
            Check(Metadata(root).Remove("Quantity"),"fixture removes required support quantity");
            Refuse(root,"missing support quantity refused");
        }
        private static void MissingUnit()
        {
            var root=Supported();
            Check(Metadata(root).Remove("Unit"),"fixture removes required support unit");
            Refuse(root,"missing support unit refused");
        }
        private static void MissingMinimum()
        {
            var root=Supported();
            Check(Metadata(root).Remove("Minimum"),"fixture removes explicit minimum member");
            Refuse(root,"missing nullable minimum member is not explicit open support");
        }
        private static void MissingMaximum()
        {
            var root=Supported();
            Check(Metadata(root).Remove("Maximum"),"fixture removes explicit maximum member");
            Refuse(root,"missing nullable maximum member refused");
        }
        private static void NullQuantity()
        {
            var root=Supported();
            Metadata(root)["Quantity"]=null;
            Refuse(root,"null support quantity refused");
        }
        private static void NullUnit()
        {
            var root=Supported();
            Metadata(root)["Unit"]=null;
            Refuse(root,"null support unit refused");
        }
        private static void OversizedQuantity()
        {
            var root=Supported();
            Metadata(root)["Quantity"]=new string('q',101);
            Refuse(root,"overbudget support quantity refused");
        }
        private static void OversizedUnit()
        {
            var root=Supported();
            Metadata(root)["Unit"]=new string('u',41);
            Refuse(root,"overbudget support unit refused");
        }
        private static void UnknownSupportField()
        {
            var root=Supported();
            Metadata(root)["PhysicsOverride"]=true;
            Refuse(root,"unknown support property cannot introduce hidden transformer physics");
        }
        private static void ReversedSupport()
        {
            var root=Supported();
            TransformerRow(root)["MinimumValidity"]=.03;
            TransformerRow(root)["MaximumValidity"]=.02;
            Metadata(root)["Minimum"]=.03;
            Metadata(root)["Maximum"]=.02;
            Refuse(root,"consistent but reversed support authorities still refused");
        }
        private static void ExcludedNominal()
        {
            var root=Supported();
            TransformerRow(root)["MinimumValidity"]=.025;
            Metadata(root)["Minimum"]=.025;
            Refuse(root,"consistent support excluding coefficient nominal refused by law");
        }
        private static void WrongSupportType()
        {
            var root=Supported();
            TransformerRow(root)["ValiditySupport"]=new JsonArray();
            Refuse(root,"support array cannot replace strict support object");
        }
        private static void WriterLabelBudget()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0].Validity=new ValidityRange(new string('q',101),"m",null,null);
            var next=Rebuild(p,values);
            Reject(()=>TransformerConstructionJson.Write(next),"writer refuses lossy overbudget support quantity");
            values[0].Validity=new ValidityRange("q",new string('u',41),null,null);
            Reject(()=>TransformerConstructionJson.Write(Rebuild(p,values)),"writer refuses overbudget support unit");
        }
        private static void MaximumLabelRoundtrip()
        {
            var p=Transformer();
            var rows=p.Parameters.ToArray();
            string quantity=new string('q',100),unit=new string('u',40);
            rows[0].Validity=new ValidityRange(quantity,unit,null,null);
            var next=Roundtrip(Rebuild(p,rows)).Parameter("bodyLength");
            Check(next.Validity.Quantity==quantity,"maximum portable transformer quantity retained without truncation");
            Check(next.Validity.Unit==unit,"maximum portable transformer unit retained without truncation");
            Check(next.Validity.Min==null&&next.Validity.Max==null,"maximum labels retain explicit open bounds");
        }
        private static void NullExtensionLegacyPair()
        {
            var root=TransformerRecord();
            TransformerRow(root)["MinimumValidity"]=.02;
            TransformerRow(root)["MaximumValidity"]=.03;
            TransformerRow(root)["ValiditySupport"]=null;
            var next=TransformerConstructionJson.Read(root.ToJsonString()).Parameter("bodyLength");
            Check(next.Validity.Quantity=="bodyLength","null optional extension retains legacy parameter quantity");
            Check(next.Validity.Unit=="m","null optional extension retains legacy parameter unit");
            Check(next.Validity.Min==.02&&next.Validity.Max==.03,"null extension cannot erase complete legacy bounds");
        }
        private static void EndpointSupport()
        {
            var next=Roundtrip(WithSupport(.024,.024)).Parameter("bodyLength");
            CheckSupport(next,.024,.024,"portable singleton transformer support");
            Check(next.Validity.Contains(next.Typ),"portable singleton includes actual nominal");
            Check(!next.Validity.Contains(.025),"portable singleton cannot expand during serialization");
            Check(next.IsExact,"support singleton cannot alter scalar uncertainty contract");
        }
        private static void UnsupportedExtensionRecovery()
        {
            var root=Supported();
            Metadata(root)["unit"]=true;
            Refuse(root,"wrong-case extension field cannot alias required Unit");
            var p=WithSupport(.02,null);
            string before=TransformerConstructionJson.Write(p);
            Reject(()=>TransformerConstructionJson.Read("{"),"malformed intervening record refused");
            Check(TransformerConstructionJson.Write(p)==before,"malformed record cannot mutate independent retained transformer");
            CheckSupport(Roundtrip(p).Parameter("bodyLength"),.02,null,"portable support remains usable after failed read");
        }
        private static void CanonicalRoundtrip()
        {
            var p=WithSupport(.02,null);
            string wire=TransformerConstructionJson.Write(p);
            string second=TransformerConstructionJson.Write(TransformerConstructionJson.Read(wire));
            Check(wire==second,"new transformer support record canonical roundtrip");
            Check(wire.Contains("ValiditySupport"),"new support metadata actually emitted");
            Check(wire.Contains("retained support axis"),"new support quantity actually serialized");
        }
    }
}
