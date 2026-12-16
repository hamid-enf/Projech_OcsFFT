using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.RecoveryReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConflictKeyedRecordTests
    {
        public static void Run()
        {
            AllPresentUnchanged();
            AllAbsentUnchanged();
            ProposedAddition();
            WorkspaceAddition();
            ConvergedAddition();
            ProposedRemoval();
            WorkspaceRemoval();
            ConvergedRemoval();
            DifferentAddedOwners();
            ChangedReference();
            DivergentReference();
            ConvergedReference();
            RemoveVersusEdit();
            EditVersusRemove();
            PlacementOnly();
            PlacementDiverged();
            PlacementConverged();
            NetAddition();
            NetRemoval();
            NetConnectionConflict();
            NetGroundConflict();
            DetailScopes();
            DetailOrdering();
            HashLength();
            MissingHashEmpty();
            DistinctHashForEmptyString();
            RecordLengthReporting();
            DigestMatchesCanonicalRecord();
            ComponentKeyCaseSensitive();
            RemovedPlacementEvidence();
            NoDetailForScalar();
            NoRawReferenceExport();
        }
        private static void AllPresentUnchanged()
        {
            var review=OwnerStates(true,true,true);
            Check(review.Details.Count==0,"unchanged present component produces no delta row");
        }
        private static void AllAbsentUnchanged()
        {
            var review=OwnerStates(false,false,false);
            Check(review.Details.Count==0,"unchanged absent component produces no invented record");
        }
        private static void ProposedAddition()
        {
            var row=Detail(OwnerStates(false,true,false),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.ProposalOnly,"proposed owner addition");
            Check(!row.BaselineExists&&row.ProposalExists&&!row.WorkspaceExists,"addition existence flags exact");
        }
        private static void WorkspaceAddition()
        {
            var row=Detail(OwnerStates(false,false,true),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.WorkspaceOnly,"new workspace owner absent in proposal");
            Check(!row.BaselineExists&&!row.ProposalExists&&row.WorkspaceExists,"workspace addition absence/presence explicit");
        }
        private static void ConvergedAddition()
        {
            var row=Detail(OwnerStates(false,true,true),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.Converged,"equal owner additions");
            Check(row.ProposalDigest==row.WorkspaceDigest,"converged additions retain equal record digests");
        }
        private static void ProposedRemoval()
        {
            var row=Detail(OwnerStates(true,false,true),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.ProposalOnly,"proposal removes untouched owner");
            Check(row.BaselineExists&&!row.ProposalExists&&row.WorkspaceExists,"proposal removal explicit");
        }
        private static void WorkspaceRemoval()
        {
            var row=Detail(OwnerStates(true,true,false),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.WorkspaceOnly,"proposal would resurrect workspace-deleted owner");
            Check(row.BaselineExists&&row.ProposalExists&&!row.WorkspaceExists,"workspace removal explicit");
        }
        private static void ConvergedRemoval()
        {
            var row=Detail(OwnerStates(true,false,false),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.Converged,"both documents remove same owner");
            Check(row.ProposalDigest.Length==0&&row.WorkspaceDigest.Length==0,"both missing records use explicit absent digest");
        }
        private static void DifferentAddedOwners()
        {
            var baseline=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Add(baseline,Other,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var third=new ComponentInstanceId("other.workspace.owner");
            var actual=ProjectPhysicalEdits.Add(baseline,third,Primitive(),new Placement(.2,-.2,.03,0),"R3");
            var review=ProjectDocumentConflictReview.Inspect(baseline,proposed,actual);
            Disposition(Detail(review,"components",Other.Value),ProjectConflictDisposition.ProposalOnly,"proposal new owner detail");
            Disposition(Detail(review,"components",third.Value),ProjectConflictDisposition.WorkspaceOnly,"workspace new owner detail");
            Disposition(Section(review,"components"),ProjectConflictDisposition.Diverged,"whole components section differs on both sides");
        }
        private static void ChangedReference()
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Copy(first);
            second.Graph.Component(Owner).Reference="Rnew";
            var review=ProjectDocumentConflictReview.Inspect(first,second,first);
            Disposition(Detail(review,"components",Owner.Value),ProjectConflictDisposition.ProposalOnly,"reference edit belongs to existing owner record");
        }
        private static void DivergentReference()
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Copy(first);
            var third=ProjectPhysicalEdits.Copy(first);
            second.Graph.Component(Owner).Reference="Rproposal";
            third.Graph.Component(Owner).Reference="Rworkspace";
            var review=ProjectDocumentConflictReview.Inspect(first,second,third);
            Disposition(Detail(review,"components",Owner.Value),ProjectConflictDisposition.Diverged,"two references for same owner conflict");
        }
        private static void ConvergedReference()
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Copy(first);
            second.Graph.Component(Owner).Reference="Rsame";
            var review=ProjectDocumentConflictReview.Inspect(first,second,second);
            Disposition(Detail(review,"components",Owner.Value),ProjectConflictDisposition.Converged,"same changed reference converges");
        }
        private static void RemoveVersusEdit()
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Remove(first,Owner);
            var third=ProjectPhysicalEdits.Copy(first);
            third.Graph.Component(Owner).Reference="Rchanged";
            var row=Detail(ProjectDocumentConflictReview.Inspect(first,second,third),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.Diverged,"delete versus reference edit");
            Check(!row.ProposalExists&&row.WorkspaceExists,"delete/edit conflict exposes deletion side");
        }
        private static void EditVersusRemove()
        {
            var first=Project(Primitive());
            var second=ProjectPhysicalEdits.Copy(first);
            second.Graph.Component(Owner).Reference="Rchanged";
            var third=ProjectPhysicalEdits.Remove(first,Owner);
            var row=Detail(ProjectDocumentConflictReview.Inspect(first,second,third),"components",Owner.Value);
            Disposition(row,ProjectConflictDisposition.Diverged,"reference edit versus workspace deletion");
            Check(row.ProposalExists&&!row.WorkspaceExists,"edit/delete conflict exposes absent workspace owner");
        }
        private static void PlacementOnly()
        {
            var review=new Three().Review();
            Disposition(Detail(review,"placements",Owner.Value),ProjectConflictDisposition.ProposalOnly,"placement-only record edit");
            Check(!review.Details.Any(r=>r.Section=="components"),"moving owner does not fabricate changed definition or pin record");
        }
        private static void PlacementDiverged()
        {
            var source=Project(Primitive());
            var review=ProjectDocumentConflictReview.Inspect(source,Moved(source,.01),Moved(source,-.01));
            Disposition(Detail(review,"placements",Owner.Value),ProjectConflictDisposition.Diverged,"same owner moved to different poses");
        }
        private static void PlacementConverged()
        {
            var source=Project(Primitive());
            var target=Moved(source,.01);
            var review=ProjectDocumentConflictReview.Inspect(source,target,target);
            Disposition(Detail(review,"placements",Owner.Value),ProjectConflictDisposition.Converged,"same owner moved to equal pose");
        }
        private static void NetAddition()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            var net=new NetId("new.proposal.net");
            proposed.Graph.AddNet(net,false);
            var row=Detail(ProjectDocumentConflictReview.Inspect(source,proposed,source),"nets",net.Value);
            Disposition(row,ProjectConflictDisposition.ProposalOnly,"logical net added by proposal");
            Check(!row.BaselineExists&&row.ProposalExists,"new logical net has explicit missing baseline record");
        }
        private static void NetRemoval()
        {
            var source=NativeSource();
            var net=new NetId("empty.net");
            source.Graph.AddNet(net,false);
            var proposed=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.RemoveEmptyNet(net);
            var row=Detail(ProjectDocumentConflictReview.Inspect(source,proposed,source),"nets",net.Value);
            Disposition(row,ProjectConflictDisposition.ProposalOnly,"empty logical net removed by proposal");
        }
        private static void NetConnectionConflict()
        {
            var source=NativeSource();
            var net=new NetId("shared.net");
            source.Graph.AddNet(net,false);
            var proposed=ProjectPhysicalEdits.Copy(source);
            var actual=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.Connect(PinId.Of(Owner,"1"),net);
            actual.Graph.Connect(PinId.Of(Owner,"2"),net);
            var row=Detail(ProjectDocumentConflictReview.Inspect(source,proposed,actual),"nets",net.Value);
            Disposition(row,ProjectConflictDisposition.Diverged,"same net changed to different terminal memberships");
        }
        private static void NetGroundConflict()
        {
            var source=NativeSource();
            var net=new NetId("ground.candidate");
            source.Graph.AddNet(net,false);
            var proposed=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.Net(net).IsGround=true;
            var actual=ProjectPhysicalEdits.Copy(source);
            actual.Graph.Net(net).Name="renamed";
            var row=Detail(ProjectDocumentConflictReview.Inspect(source,proposed,actual),"nets",net.Value);
            Disposition(row,ProjectConflictDisposition.Diverged,"ground assignment versus renamed logical net");
        }
        private static void DetailScopes()
        {
            var review=new Three().Review();
            Check(review.Sections.All(r=>r.IsSectionSummary&&r.Key==""),"section summaries explicitly distinguished from keyed records");
            Check(review.Details.All(r=>!r.IsSectionSummary&&r.Key.Length>0),"keyed details carry actual stable record identity");
        }
        private static void DetailOrdering()
        {
            var source=NativeSource();
            var proposed=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.AddNet(new NetId("z.net"),false);
            proposed.Graph.AddNet(new NetId("a.net"),false);
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,source);
            var keys=review.Details.Where(r=>r.Section=="nets").Select(r=>r.Key).ToArray();
            Check(keys.SequenceEqual(new[] {"a.net","z.net"}),"keyed details use deterministic ordinal order, not insertion order");
        }
        private static void HashLength()
        {
            var row=Detail(new Three().Review(),"placements",Owner.Value);
            Check(row.BaselineDigest.Length==64&&row.ProposalDigest.Length==64&&row.WorkspaceDigest.Length==64,"present records expose full SHA256 digests");
        }
        private static void MissingHashEmpty()
        {
            var row=Detail(OwnerStates(false,true,false),"components",Owner.Value);
            Check(row.BaselineDigest.Length==0&&row.BaselineCharacters==0&&!row.BaselineExists,"missing record distinguished by existence flag and absent digest");
        }
        private static void DistinctHashForEmptyString()
        {
            var row=Section(Titles("","new",""),"title");
            Check(row.BaselineExists&&row.BaselineCharacters==2&&row.BaselineDigest.Length==64,"present empty string encoded as quoted JSON, not absent record");
        }
        private static void RecordLengthReporting()
        {
            var row=Section(Titles("a","longer title","a"),"title");
            Check(row.BaselineCharacters==3&&row.ProposalCharacters==14&&row.WorkspaceCharacters==3,"record lengths count canonical JSON characters including quotes");
        }
        private static void DigestMatchesCanonicalRecord()
        {
            var row=Section(Titles("a","b","a"),"title");
            string expected=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("\"a\"")));
            Check(row.BaselineDigest==expected&&row.WorkspaceDigest==expected,"record digest computed over exact canonical field representation");
        }
        private static void ComponentKeyCaseSensitive()
        {
            var source=Project(Primitive());
            var upper=new ComponentInstanceId("CARRIER.PART");
            var proposed=ProjectPhysicalEdits.Add(source,upper,Primitive(),new Placement(-.2,-.2,.03,0),"R2");
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,source);
            Check(review.Details.Any(r=>r.Section=="components"&&r.Key==upper.Value),"case-distinct owner identity retained rather than folded into existing component");
        }
        private static void RemovedPlacementEvidence()
        {
            var row=Detail(OwnerStates(true,false,true),"placements",Owner.Value);
            Check(row.BaselineExists&&!row.ProposalExists&&row.WorkspaceExists,"owner removal also exposes missing planned placement record");
        }
        private static void NoDetailForScalar()
        {
            var review=Titles("old","proposal","actual");
            Check(review.Details.Count==0&&review.Sections.Count==1,"scalar metadata is atomic section, not artificial character-level diff");
        }
        private static void NoRawReferenceExport()
        {
            var source=Project(Primitive());
            var proposed=ProjectPhysicalEdits.Copy(source);
            proposed.Graph.Component(Owner).Reference="private-reference-749";
            var review=ProjectDocumentConflictReview.Inspect(source,proposed,source);
            Check(!review.Csv().Contains("private-reference-749"),"keyed export includes owner identity and hashes, not raw component reference value");
        }
    }
}
