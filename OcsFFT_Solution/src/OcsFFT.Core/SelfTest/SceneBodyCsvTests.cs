using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SceneBodyCsvTests
    {
        public static void Run()
        {
            EmptyHeaders();
            BareRow();
            CarrierRows();
            NativeRow();
            UnresolvedRow();
            MarkerRow();
            BoundsColumns();
            InvariantCulture();
            StableOutput();
            CsvComma();
            CsvQuote();
            CsvNewline();
            FormulaEscape();
            InvalidOwnerIdentitiesRefused();
            ValidOwnerFormulaEscape();
            ConflictColumns();
            ConflictColumnsRetainedFirst();
            ConflictOrderingIndependentOfInsertion();
            ConflictMargin();
            ConflictIdentityEscape();
            NoBomOrCr();
            OwnerTruncation();
            CsvDoesNotEdit();
        }
        private static List<string[]> Parse(string csv)
        {
            var rows=new List<string[]>();
            var row=new List<string>();
            var cell=new StringBuilder();
            bool quoted=false;
            for(int index=0;index<csv.Length;index++)
            {
                char c=csv[index];
                if(c=='"')
                {
                    if(quoted&&index+1<csv.Length&&csv[index+1]=='"') { cell.Append('"'); index++; }
                    else quoted=!quoted;
                }
                else if(c==','&&!quoted) { row.Add(cell.ToString()); cell.Clear(); }
                else if(c=='\n'&&!quoted)
                {
                    row.Add(cell.ToString()); cell.Clear();
                    rows.Add(row.ToArray()); row.Clear();
                }
                else cell.Append(c);
            }
            Check(!quoted&&row.Count==0&&cell.Length==0,"CSV terminated and quoted cells closed");
            return rows;
        }
        private static LabProject Named(string id)
        {
            var project=new LabProject();
            project.Graph.AddComponent(new ComponentInstanceId(id),new ComponentDefinitionId("reference.voltage"),"GND");
            return project;
        }
        private static void EmptyHeaders()
        {
            var report=PhysicalSceneBodyReview.Inspect(new LabProject());
            var rows=Parse(report.ToCsv());
            Check(rows.Count==1&&rows[0].Length==10,"empty inventory CSV has one ten-column header");
            Check(rows[0][0]=="owner"&&rows[0][9]=="detail","inventory column ordering explicit");
            var pairs=Parse(report.ConflictCsv());
            Check(pairs.Count==1&&pairs[0].Length==5,"empty conflict CSV has one five-column header");
        }
        private static void BareRow()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Project(Primitive())).ToCsv());
            Check(rows.Count==2,"bare device exports exactly one solid row");
            Check(rows[1][0]==Owner.Value,"bare CSV owner");
            Check(rows[1][1]=="RetainedConstruction","bare CSV retained disposition");
            Check(rows[1][2]=="original-device-body-and-actuator","bare CSV solid role");
        }
        private static void CarrierRows()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Project(Primitive().WithCarrier())).ToCsv());
            Check(rows.Count==3,"carrier assembly exports separate device and PCB rows");
            Check(rows.Skip(1).All(r=>r.Length==10&&r[0]==Owner.Value),"both solids retain original assembly owner");
            Check(rows[2][2]=="separate-breakout-pcb","second solid actual separate carrier PCB");
        }
        private static void NativeRow()
        {
            var project=AddNative(new LabProject(),Other,new Placement());
            var rows=Parse(PhysicalSceneBodyReview.Inspect(project).ToCsv());
            Check(rows[1].Length==10,"actual native diagnostic text remains inside fixed ten-column export schema");
            Check(rows[1][1]=="NativeReserve","native CSV does not mislabel generic reserve as CAD");
            Check(rows[1][2]=="declared-native-package-reserve","native CSV role explicit");
            Check(rows[1][9].Contains("manufacturer"),"native CSV detail preserves scope caveat");
        }
        private static void UnresolvedRow()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Unknown(new LabProject())).ToCsv());
            Check(rows[1].Length==10,"unresolved owner still exports fixed ten-column schema");
            Check(rows[1][1]=="Unresolved","unresolved coverage classification exported");
            Check(rows[1].Skip(2).Take(7).All(string.IsNullOrEmpty),"unresolved geometry columns empty, not fabricated zero dimensions");
            Check(!string.IsNullOrEmpty(rows[1][9]),"unresolved detail explains missing coverage");
        }
        private static void MarkerRow()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Named("datum.marker")).ToCsv());
            Check(rows[1].Length==10&&rows[1][1]=="NonPhysicalMarker","datum CSV explicit nonphysical classification");
            Check(rows[1][3]==""&&rows[1][8]=="","datum marker does not get fake geometric coordinates");
        }
        private static void BoundsColumns()
        {
            var source=Project(Primitive());
            var report=PhysicalSceneBodyReview.Inspect(source);
            var row=Parse(report.ToCsv())[1];
            var envelope=report.Rows[0].Bodies.Boxes[0].Aabb();
            double Read(int index) => double.Parse(row[index],CultureInfo.InvariantCulture);
            Near(Read(3),envelope.MinX,"CSV min x");
            Near(Read(4),envelope.MaxX,"CSV max x");
            Near(Read(5),envelope.MinY,"CSV min y");
            Near(Read(6),envelope.MaxY,"CSV max y");
            Near(Read(7),envelope.MinZ,"CSV min z");
            Near(Read(8),envelope.MaxZ,"CSV max z");
        }
        private static void InvariantCulture()
        {
            var report=PhysicalSceneBodyReview.Inspect(Project(Primitive()));
            string expected=report.ToCsv();
            var before=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(report.ToCsv()==expected,"CSV remains invariant under comma-decimal UI culture");
                Check(Parse(report.ToCsv()).All(r=>r.Length==10),"culture does not inject numeric separator columns");
            }
            finally { CultureInfo.CurrentCulture=before; }
        }
        private static void StableOutput()
        {
            var source=AddRetained(Project(Primitive()),"a.other",new Placement(-.2,.1,.03,0));
            string one=PhysicalSceneBodyReview.Inspect(source).ToCsv();
            string two=PhysicalSceneBodyReview.Inspect(ProjectPhysicalEdits.Copy(source)).ToCsv();
            Check(one==two,"equivalent copied project produces stable body CSV");
            Check(Parse(one)[1][0]=="a.other","CSV ordinal inventory ordering");
        }
        private static string CellRoundTrip(string value)
        {
            // Exercise the production cell encoder directly. A ComponentInstanceId
            // intentionally cannot contain commas, quotes, whitespace or '='.
            var rows=Parse(PhysicalSceneBodyReview.Csv(value)+"\n");
            Check(rows.Count==1&&rows[0].Length==1,"encoded arbitrary text remains exactly one CSV cell");
            return rows[0][0];
        }
        private static void CsvComma()
        {
            Check(CellRoundTrip("detail,comma")=="detail,comma","comma in text stays in one CSV field");
        }
        private static void CsvQuote()
        {
            Check(CellRoundTrip("detail\"quoted")=="detail\"quoted","text quote round trips through doubled quote encoding");
        }
        private static void CsvNewline()
        {
            Check(CellRoundTrip("detail\nmultiline")=="detail\nmultiline","embedded text newline quoted, not an extra record");
        }
        private static void FormulaEscape()
        {
            foreach(string text in new[] {"=datum","+datum","-datum","@datum"," datum","\tdatum"})
                Check(CellRoundTrip(text)=="'"+text,"spreadsheet-dangerous text prefix protected: "+text);
        }
        private static void InvalidOwnerIdentitiesRefused()
        {
            foreach(string id in new[] {"datum,comma","datum\"quoted","datum\nmultiline","=datum","+datum","@datum"," datum","\tdatum"})
                Reject(()=>Named(id),"CSV coverage must not weaken domain identity validation: "+id);
        }
        private static void ValidOwnerFormulaEscape()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Named("-datum")).ToCsv());
            Check(rows.Count==2&&rows[1].Length==10,"valid formula-prefixed owner exports fixed inventory schema");
            Check(rows[1][0]=="'-datum","valid leading-minus identity protected by actual inventory exporter");
        }
        private static void ConflictColumns()
        {
            var report=PhysicalSceneBodyReview.Inspect(CoincidentNative());
            var rows=Parse(report.ConflictCsv());
            Check(rows.Count>1,"known collision exports contact row");
            Check(rows.All(r=>r.Length==5),"every conflict row has fixed schema width");
            // This is an unordered scene pair, not a moving/obstacle sweep.
            // carrier.other sorts before carrier.part under ordinal identity order.
            Check(string.CompareOrdinal(Other.Value,Owner.Value)<0,"authored native owner precedes retained owner ordinally");
            Check(rows.Skip(1).All(r=>r[0]==Other.Value&&r[1]==Owner.Value),"canonical conflict owner order");
            Check(rows.Skip(1).All(r=>r[2]=="declared-native-package-reserve"),"first owner's native solid role exported");
            Check(rows.Skip(1).All(r=>r[3]=="original-device-body-and-actuator"),"second owner's retained solid role exported");
        }
        private static LabProject OrderedConflict(bool nativeInsertedFirst)
        {
            var retained=new ComponentInstanceId("a.retained");
            var native=new ComponentInstanceId("z.native");
            var pose=new Placement(.2,.1,.03,0);
            if(nativeInsertedFirst)
            {
                var source=AddNative(new LabProject(),native,pose);
                return ProjectPhysicalEdits.Add(source,retained,Primitive(),pose,"R2");
            }
            var first=ProjectPhysicalEdits.Add(new LabProject(),retained,Primitive(),pose,"R2");
            return AddNative(first,native,pose);
        }
        private static void ConflictColumnsRetainedFirst()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(OrderedConflict(false)).ConflictCsv());
            Check(rows.Count>1&&rows.All(r=>r.Length==5),"retained-first conflict exports contact rows in fixed schema");
            Check(rows.Skip(1).All(r=>r[0]=="a.retained"&&r[1]=="z.native"),"retained owner precedes native owner when its actual identity sorts first");
            Check(rows.Skip(1).All(r=>r[2]=="original-device-body-and-actuator"&&r[3]=="declared-native-package-reserve"),"both solid roles remain attached to correct owner after pair ordering reverses");
        }
        private static void ConflictOrderingIndependentOfInsertion()
        {
            string retainedFirst=PhysicalSceneBodyReview.Inspect(OrderedConflict(false)).ConflictCsv();
            string nativeFirst=PhysicalSceneBodyReview.Inspect(OrderedConflict(true)).ConflictCsv();
            Check(retainedFirst==nativeFirst,"canonical scene conflict CSV depends on ordinal owner identity, not graph insertion order");
        }
        private static void ConflictMargin()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(CoincidentNative(),margin:.00125).ConflictCsv());
            Near(double.Parse(rows[1][4],CultureInfo.InvariantCulture),.00125,"CSV includes actual pair margin without unit conversion");
        }
        private static void ConflictIdentityEscape()
        {
            var source=AddRetained(Project(Primitive()),"-formula",MountMotionFixture.Current(Project(Primitive())));
            var rows=Parse(PhysicalSceneBodyReview.Inspect(source).ConflictCsv());
            Check(rows[1][0]=="'-formula","conflict CSV protects imported owner identifier too");
        }
        private static void NoBomOrCr()
        {
            string csv=PhysicalSceneBodyReview.Inspect(Project(Primitive())).ToCsv();
            Check(!csv.StartsWith("\ufeff",StringComparison.Ordinal),"export text has no hidden BOM");
            Check(!csv.Contains('\r')&&csv.EndsWith("\n",StringComparison.Ordinal),"deterministic LF and final record terminator");
        }
        private static void OwnerTruncation()
        {
            var source=AddRetained(Project(Primitive()),"z.omitted",new Placement(-.2,-.2,.03,0));
            var report=PhysicalSceneBodyReview.Inspect(source,ownerBudget:1);
            Check(report.OmittedOwners==1,"authored CSV truncation report records omission");
            Check(Parse(report.ToCsv()).Count==2,"CSV exports reviewed prefix only, not invented omitted body rows");
            Check(!report.ReviewComplete,"export availability does not certify complete inventory");
        }
        private static void CsvDoesNotEdit()
        {
            var source=CoincidentNative();
            string before=source.ToJson();
            var report=PhysicalSceneBodyReview.Inspect(source);
            report.ToCsv();
            report.ConflictCsv();
            SameDocument(source,before,"both export forms preserve original project");
        }
    }
}
