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
            ConflictColumns();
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
        private static void CsvComma()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Named("datum,comma")).ToCsv());
            Check(rows[1][0]=="datum,comma","owner containing comma stays in one CSV field");
            Check(rows[1].Length==10,"quoted comma does not alter schema width");
        }
        private static void CsvQuote()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Named("datum\"quoted")).ToCsv());
            Check(rows[1][0]=="datum\"quoted","owner quote round trips through doubled quote encoding");
        }
        private static void CsvNewline()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(Named("datum\nmultiline")).ToCsv());
            Check(rows.Count==2&&rows[1][0]=="datum\nmultiline","embedded newline quoted, not extra owner row");
        }
        private static void FormulaEscape()
        {
            foreach(string id in new[] {"=datum","+datum","-datum","@datum"," datum","\tdatum"})
            {
                var rows=Parse(PhysicalSceneBodyReview.Inspect(Named(id)).ToCsv());
                Check(rows[1][0]=="'"+id,"spreadsheet-dangerous first character escaped: "+id);
                Check(rows[1].Length==10,"escaped identifier does not alter CSV schema");
            }
        }
        private static void ConflictColumns()
        {
            var report=PhysicalSceneBodyReview.Inspect(CoincidentNative());
            var rows=Parse(report.ConflictCsv());
            Check(rows.Count>1,"known collision exports contact row");
            Check(rows.All(r=>r.Length==5),"every conflict row has fixed schema width");
            Check(rows[1][0]==Owner.Value&&rows[1][1]==Other.Value,"canonical conflict owner order");
            Check(rows[1][2]=="original-device-body-and-actuator","moving solid role exported");
            Check(rows[1][3]=="declared-native-package-reserve","native obstacle role exported");
        }
        private static void ConflictMargin()
        {
            var rows=Parse(PhysicalSceneBodyReview.Inspect(CoincidentNative(),margin:.00125).ConflictCsv());
            Near(double.Parse(rows[1][4],CultureInfo.InvariantCulture),.00125,"CSV includes actual pair margin without unit conversion");
        }
        private static void ConflictIdentityEscape()
        {
            var source=AddRetained(Project(Primitive()),"=formula",MountMotionFixture.Current(Project(Primitive())));
            var rows=Parse(PhysicalSceneBodyReview.Inspect(source).ConflictCsv());
            Check(rows[1][0]=="'=formula","conflict CSV protects imported owner identifier too");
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
