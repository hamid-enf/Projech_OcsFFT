using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum SceneBodyDisposition
    {
        RetainedConstruction,
        NativeReserve,
        NonPhysicalMarker,
        Unresolved
    }
    public sealed class SceneBodyRow
    {
        public ComponentInstanceId Owner { get; }
        public SceneBodyDisposition Disposition { get; }
        public PhysicalBodySet Bodies { get; }
        public string Detail { get; }
        internal SceneBodyRow(ComponentInstanceId owner,SceneBodyDisposition disposition,
            PhysicalBodySet bodies,string detail)
        {
            Owner=owner;
            Disposition=disposition;
            Bodies=bodies;
            Detail=detail;
        }
    }
    public sealed class SceneBodyPair
    {
        public ComponentInstanceId First { get; }
        public ComponentInstanceId Second { get; }
        public IReadOnlyList<BodyBoxContact> Contacts { get; }
        internal SceneBodyPair(SceneBodyRow first,SceneBodyRow second,IReadOnlyList<BodyBoxContact> contacts)
        {
            First=first.Owner;
            Second=second.Owner;
            Contacts=contacts;
        }
    }
    /// <summary>
    /// Bounded inspection of the actual project owner inventory. This is a report,
    /// not a solver result, and never edits placement, contacts or library metadata.
    /// </summary>
    public sealed class PhysicalSceneBodyReview
    {
        public const int DefaultOwnerBudget=512;
        public const int MaximumOwnerBudget=4096;
        public const int DefaultPairBudget=32768;
        public const int MaximumPairBudget=1048576;
        public IReadOnlyList<SceneBodyRow> Rows { get; }
        public IReadOnlyList<SceneBodyPair> Conflicts { get; }
        public int ProjectOwnerCount { get; }
        public int OmittedOwners { get; }
        public int TestedPairs { get; }
        public long PossibleKnownPairs { get; }
        public bool PairBudgetReached => TestedPairs<PossibleKnownPairs;
        public bool CoverageComplete => OmittedOwners==0&&!Rows.Any(r=>r.Disposition==SceneBodyDisposition.Unresolved);
        public bool ReviewComplete => CoverageComplete&&!PairBudgetReached;
        public bool NoKnownConflict => Conflicts.Count==0;
        public double Margin { get; }
        public int OwnerBudget { get; }
        public int PairBudget { get; }
        public string Scope => "Body-only oriented prism review; retained original device and PCB are separate solids. Native reserves are declared-footprint interaction guards, not manufacturer geometry. Leads, equipment, cable routing, safety and renderer overlays require independent evidence.";
        private PhysicalSceneBodyReview(LabProject project,int ownerBudget,int pairBudget,double margin)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(ownerBudget<1||ownerBudget>MaximumOwnerBudget)
                throw new ArgumentException("Scene body owner budget must be 1..4096.");
            if(pairBudget<1||pairBudget>MaximumPairBudget)
                throw new ArgumentException("Scene body pair budget must be 1..1048576.");
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Scene body margin must be a finite 0..20 mm.");
            OwnerBudget=ownerBudget;
            PairBudget=pairBudget;
            Margin=margin;
            var components=project.Graph.Components.OrderBy(c=>c.Id.Value,StringComparer.Ordinal).ToArray();
            ProjectOwnerCount=components.Length;
            OmittedOwners=Math.Max(0,components.Length-ownerBudget);
            var rows=new List<SceneBodyRow>();
            foreach(var component in components.Take(ownerBudget))
            {
                try
                {
                    if(project.PhysicalParts.TryGet(component.Id,out var retained))
                    {
                        retained.Validate(component);
                        if(!project.Placements.TryGet(component.Id,out var pose))
                            throw new ArgumentException("Retained owner lacks its authoritative placement.");
                        var bodies=PhysicalBodySet.Retained(retained,pose);
                        rows.Add(new SceneBodyRow(component.Id,SceneBodyDisposition.RetainedConstruction,
                            bodies,"Original package/actuator prism; breakout PCB is a separate solid where present."));
                    }
                    else
                    {
                        var native=NativeBodyBounds.Inspect(project,component.Id);
                        var disposition=native.Coverage==NativeBodyCoverage.DeclaredFootprint
                            ?SceneBodyDisposition.NativeReserve
                            :native.Coverage==NativeBodyCoverage.NonPhysicalMarker
                                ?SceneBodyDisposition.NonPhysicalMarker:SceneBodyDisposition.Unresolved;
                        rows.Add(new SceneBodyRow(component.Id,disposition,native.Bodies,native.Reason));
                    }
                }
                catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
                {
                    // A report records invalid imported owners without hiding them or
                    // claiming clearance because their body could not be constructed.
                    rows.Add(new SceneBodyRow(component.Id,SceneBodyDisposition.Unresolved,null,error.Message));
                }
            }
            Rows=rows.AsReadOnly();
            var known=rows.Where(r=>r.Bodies!=null).ToArray();
            PossibleKnownPairs=(long)known.Length*(known.Length-1)/2;
            var conflicts=new List<SceneBodyPair>();
            int tested=0;
            for(int first=0;first<known.Length&&tested<pairBudget;first++)
            {
                for(int second=first+1;second<known.Length&&tested<pairBudget;second++)
                {
                    tested++;
                    var contacts=known[first].Bodies.Contacts(known[second].Bodies,margin);
                    if(contacts.Count!=0)
                        conflicts.Add(new SceneBodyPair(known[first],known[second],contacts));
                }
            }
            TestedPairs=tested;
            Conflicts=conflicts.AsReadOnly();
        }
        public static PhysicalSceneBodyReview Inspect(LabProject project,
            int ownerBudget=DefaultOwnerBudget,int pairBudget=DefaultPairBudget,double margin=0)
        {
            return new PhysicalSceneBodyReview(project,ownerBudget,pairBudget,margin);
        }
        public void RequireCompleteKnownBodyReview()
        {
            if(!ReviewComplete)
                throw new ArgumentException("Scene body inventory or pair review is incomplete. "+
                    "Omitted owners: "+OmittedOwners+"; unresolved owners: "+
                    Rows.Count(r=>r.Disposition==SceneBodyDisposition.Unresolved)+
                    "; tested/possible known pairs: "+TestedPairs+"/"+PossibleKnownPairs+".");
            if(!NoKnownConflict)
                throw new ArgumentException("Known scene body conflicts remain: "+Conflicts.Count+" owner pair(s).");
        }
        private static string Number(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        internal static string Csv(string value)
        {
            value=value??"";
            // Spreadsheet formula escaping is separate from CSV quoting. Prefix
            // identifiers or imported messages before handing the CSV to a user.
            if(value.Length!=0&&("=+-@\t\r\n".IndexOf(value[0])>=0||char.IsWhiteSpace(value[0])))
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string ToCsv()
        {
            var text=new StringBuilder("owner,disposition,solid_role,min_x_m,max_x_m,min_y_m,max_y_m,min_z_m,max_z_m,detail\n");
            foreach(var row in Rows)
            {
                if(row.Bodies==null)
                {
                    text.Append(Csv(row.Owner.Value)).Append(',').Append(Csv(row.Disposition.ToString()))
                        .Append(",\"\",,,,,,,").Append(Csv(row.Detail)).Append('\n');
                    continue;
                }
                foreach(var solid in row.Bodies.Boxes)
                {
                    var box=solid.Aabb();
                    text.Append(Csv(row.Owner.Value)).Append(',').Append(Csv(row.Disposition.ToString())).Append(',')
                        .Append(Csv(solid.Role)).Append(',').Append(Number(box.MinX)).Append(',').Append(Number(box.MaxX)).Append(',')
                        .Append(Number(box.MinY)).Append(',').Append(Number(box.MaxY)).Append(',')
                        .Append(Number(box.MinZ)).Append(',').Append(Number(box.MaxZ)).Append(',')
                        .Append(Csv(row.Detail)).Append('\n');
                }
            }
            return text.ToString();
        }
        public string ConflictCsv()
        {
            var text=new StringBuilder("first_owner,second_owner,first_solid,second_solid,margin_m\n");
            foreach(var pair in Conflicts)
                foreach(var contact in pair.Contacts)
                    text.Append(Csv(pair.First.Value)).Append(',').Append(Csv(pair.Second.Value)).Append(',')
                        .Append(Csv(contact.FirstRole)).Append(',').Append(Csv(contact.SecondRole)).Append(',')
                        .Append(Number(Margin)).Append('\n');
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual scene body inventory\n");
            text.AppendLine(Scope);
            text.Append("Project owners: ").AppendLine(ProjectOwnerCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Inventoried owners: ").AppendLine(Rows.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("Omitted by explicit owner budget: ").AppendLine(OmittedOwners.ToString(CultureInfo.InvariantCulture));
            text.Append("Unresolved owners: ").AppendLine(Rows.Count(r=>r.Disposition==SceneBodyDisposition.Unresolved).ToString(CultureInfo.InvariantCulture));
            text.Append("Tested known-body pairs: ").Append(TestedPairs).Append('/').AppendLine(PossibleKnownPairs.ToString(CultureInfo.InvariantCulture));
            text.Append("Known conflicting owner pairs: ").AppendLine(Conflicts.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("Review complete within declared body scope: ").AppendLine(ReviewComplete?"yes":"no");
            foreach(var row in Rows.Where(r=>r.Disposition==SceneBodyDisposition.Unresolved))
                text.Append("Unresolved: ").Append(row.Owner.Value).Append(" — ").AppendLine(row.Detail);
            if(!ReviewComplete)
                text.AppendLine("Absence of a reported conflict is not a pass while bodies or pairs remain unreviewed.");
            text.AppendLine("This report does not execute a solver, alter a package, publish a waveform or certify mechanical safety.");
            return text.ToString();
        }
    }
}
