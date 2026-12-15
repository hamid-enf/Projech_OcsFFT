using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class TransformerStrictRecordBoundaryTests
    {
        public static void Run()
        {
            Blank();
            Malformed();
            DuplicateRoot();
            DuplicateRow();
            DuplicateSupport();
            UnknownRoot();
            UnknownRow();
            MissingVersion();
            WrongVersion();
            WrongLaw();
            NumericStyle();
            WrongStyleCase();
            InvalidWindingCount();
            NullParameters();
            MissingParameters();
            OversizedParameters();
            NullRow();
            DuplicateCoefficient();
            MissingCoefficient();
            UnknownCoefficient();
            NullReference();
            OversizedReference();
            NullPage();
            NullRevision();
            NegativeUncertainty();
            NumericSource();
            WrongValueType();
            WrongUnit();
            OutOfSupport();
            MissingRequiredBound();
            ExtraDocument();
            ErrorBoundary();
        }
        private static void Refuse(JsonObject root,string reason)
        {
            string wire=root.ToJsonString();
            Reject(()=>TransformerConstructionJson.Read(wire),reason);
            Check(root.ToJsonString()==wire,"strict transformer refusal cannot sanitize caller record");
        }
        private static void Blank()
        {
            Reject(()=>TransformerConstructionJson.Read(null),"null transformer record refused");
            Reject(()=>TransformerConstructionJson.Read(""),"empty transformer record refused through argument contract");
            Reject(()=>TransformerConstructionJson.Read(" \n\t"),"blank transformer record refused");
            Reject(()=>TransformerConstructionJson.Read(new string(' ',131073)),"oversized transformer record refused before parse");
        }
        private static void Malformed()
        {
            Reject(()=>TransformerConstructionJson.Read("{"),"truncated transformer object refused through argument contract");
            Reject(()=>TransformerConstructionJson.Read("[]"),"transformer root array refused");
            Reject(()=>TransformerConstructionJson.Read("true"),"transformer root boolean refused");
            Reject(()=>TransformerConstructionJson.Read("null"),"transformer null root refused");
        }
        private static void DuplicateRoot()
        {
            string wire=TransformerConstructionJson.Write(Transformer());
            wire=wire.Replace("\"Version\":","\"Version\": 99, \"Version\":");
            Reject(()=>TransformerConstructionJson.Read(wire),"duplicate transformer version cannot hide unsupported authority");
        }
        private static void DuplicateRow()
        {
            string wire=TransformerConstructionJson.Write(Transformer());
            wire=wire.Replace("\"Name\":","\"Name\": \"invented\", \"Name\":");
            Reject(()=>TransformerConstructionJson.Read(wire),"duplicate transformer row name refused");
        }
        private static void DuplicateSupport()
        {
            var p=Transformer();
            var values=p.Parameters.ToArray();
            values[0]=Support(values[0]);
            string wire=TransformerConstructionJson.Write(Rebuild(p,values));
            wire=wire.Replace("\"Quantity\":","\"Quantity\": \"other\", \"Quantity\":");
            Reject(()=>TransformerConstructionJson.Read(wire),"duplicate support quantity cannot choose hidden metadata authority");
        }
        private static void UnknownRoot()
        {
            var root=TransformerRecord();
            root["ImplicitTopology"]=new JsonObject();
            Refuse(root,"unknown transformer root field refused");
        }
        private static void UnknownRow()
        {
            var root=TransformerRecord();
            TransformerRow(root)["FrequencyOverride"]=1000;
            Refuse(root,"unknown coefficient field cannot introduce silent frequency law");
        }
        private static void MissingVersion()
        {
            var root=TransformerRecord();
            Check(root.Remove("Version"),"fixture removes required transformer version");
            Refuse(root,"missing transformer schema version refused");
        }
        private static void WrongVersion()
        {
            var root=TransformerRecord();
            root["Version"]=99;
            Refuse(root,"unknown transformer schema refused");
        }
        private static void WrongLaw()
        {
            var root=TransformerRecord();
            root["Law"]="invented nonlinear core";
            Refuse(root,"unknown transformer law cannot be inferred");
        }
        private static void NumericStyle()
        {
            var root=TransformerRecord();
            root["Style"]="0";
            Refuse(root,"numeric style string refused");
        }
        private static void WrongStyleCase()
        {
            var root=TransformerRecord();
            root["Style"]="laminatedshell";
            Refuse(root,"style names remain explicit case-sensitive contract");
        }
        private static void InvalidWindingCount()
        {
            var root=TransformerRecord();
            root["WindingCount"]=1;
            Refuse(root,"single winding cannot become transformer");
            root["WindingCount"]=4;
            Refuse(root,"unsupported fourth winding refused");
        }
        private static void NullParameters()
        {
            var root=TransformerRecord();
            root["Parameters"]=null;
            Refuse(root,"null transformer coefficient inventory refused");
        }
        private static void MissingParameters()
        {
            var root=TransformerRecord();
            Check(root.Remove("Parameters"),"fixture removes explicit coefficient inventory");
            Refuse(root,"missing transformer coefficient array cannot infer preset values");
        }
        private static void OversizedParameters()
        {
            var root=TransformerRecord();
            var rows=root["Parameters"].AsArray();
            var first=rows[0].DeepClone();
            while(rows.Count<41) rows.Add(first.DeepClone());
            Refuse(root,"portable transformer coefficient array above budget refused");
        }
        private static void NullRow()
        {
            var root=TransformerRecord();
            root["Parameters"].AsArray()[0]=null;
            Refuse(root,"null transformer coefficient row refused");
        }
        private static void DuplicateCoefficient()
        {
            var root=TransformerRecord();
            root["Parameters"].AsArray()[1]=TransformerRow(root).DeepClone();
            Refuse(root,"duplicate transformer coefficient cannot hide missing independent dimension");
        }
        private static void MissingCoefficient()
        {
            var root=TransformerRecord();
            root["Parameters"].AsArray().RemoveAt(0);
            Refuse(root,"missing transformer body dimension cannot be inferred from display");
        }
        private static void UnknownCoefficient()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Name"]="invented";
            Refuse(root,"unknown transformer coefficient cannot replace actual law input");
        }
        private static void NullReference()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Reference"]=null;
            Refuse(root,"null transformer attribution refused");
        }
        private static void OversizedReference()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Reference"]=new string('r',4097);
            Refuse(root,"overbudget transformer attribution refused");
        }
        private static void NullPage()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Page"]=null;
            Refuse(root,"null explicit transformer page field refused");
        }
        private static void NullRevision()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Revision"]=null;
            Refuse(root,"null explicit transformer revision field refused");
        }
        private static void NegativeUncertainty()
        {
            var root=TransformerRecord();
            TransformerRow(root)["UncertaintyPct"]=-1;
            Refuse(root,"negative transformer source uncertainty refused");
        }
        private static void NumericSource()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Source"]="5";
            Refuse(root,"numeric source enum string refused");
        }
        private static void WrongValueType()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Value"]="0.024";
            Refuse(root,"quoted transformer scalar cannot be silently coerced");
            TransformerRow(root)["Value"]=true;
            Refuse(root,"boolean transformer scalar refused");
        }
        private static void WrongUnit()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Unit"]="mm";
            Refuse(root,"portable transformer cannot guess unit conversion");
        }
        private static void OutOfSupport()
        {
            var root=TransformerRecord();
            TransformerRow(root)["Value"]=.5;
            Refuse(root,"portable body dimension beyond law support refused");
        }
        private static void MissingRequiredBound()
        {
            var root=TransformerRecord();
            Check(TransformerRow(root).Remove("MinimumValidity"),"fixture removes required legacy nullable support member");
            Refuse(root,"missing required nullable support field remains an incomplete record");
        }
        private static void ExtraDocument()
        {
            string wire=TransformerConstructionJson.Write(Transformer())+" {}";
            Reject(()=>TransformerConstructionJson.Read(wire),"second trailing transformer authority refused");
        }
        private static void ErrorBoundary()
        {
            try {TransformerConstructionJson.Read("{");}
            catch(ArgumentException error)
            {
                Check(error.ParamName=="json","malformed transformer error identifies external argument");
                Check(error.InnerException is System.Text.Json.JsonException,"transformer argument boundary preserves parse failure cause");
                Check(TransformerConstructionJson.Read(TransformerConstructionJson.Write(Transformer())).WindingCount==2,"malformed refusal cannot poison next valid import");
                return;
            }
            Check(false,"malformed transformer must refuse through argument contract");
        }
    }
}
