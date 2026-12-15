using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEnvelopePlacementBoundaryTests
    {
        public static void Run()
        {
            Origin();
            TranslationX();
            TranslationY();
            TranslationZ();
            QuarterTurn();
            HalfTurn();
            ThreeQuarterTurn();
            FullTurn();
            NegativeQuarterTurn();
            ObliqueTurn();
            TranslationAfterRotation();
            DefinitionSnapshot();
            PlacementSnapshot();
            SeparationAfterTranslation();
            OverlapAfterTranslation();
            QueryIndependent();
            CableProjectionAfterRotation();
            MirrorTranslation();
            HeightInvariant();
            EightCornerContainment();
            RepeatedCreation();
            ReportSingleInvalidMargin();
        }
        private static ProjectPhysicalEnvelope Create(double x=0,double y=0,double z=0,double angle=0)
        {
            return ProjectPhysicalEnvelope.Create(CircuitReviewFixture.Part(),new Placement(x,y,z,angle));
        }
        private static void Origin()
        {
            var body=Create();
            Check(body.MinX<0&&body.MaxX>0,"origin body straddles local X center");
            Check(body.MinY<0&&body.MaxY>0,"origin body straddles local Y center");
            Check(body.MinZ<0&&body.MaxZ>0,"origin body straddles local Z center");
            Near(body.MinX,-body.MaxX,"primitive resistor body centered in X");
            Near(body.MinY,-body.MaxY,"primitive resistor body centered in Y");
            Near(body.MinZ,-body.MaxZ,"primitive resistor body centered in Z");
        }
        private static void TranslationX()
        {
            var origin=Create();
            var body=Create(x:.1);
            Near(body.MinX,origin.MinX+.1,"placement X shifts minimum body X");
            Near(body.MaxX,origin.MaxX+.1,"placement X shifts maximum body X");
            Near(body.MinY,origin.MinY,"placement X cannot shift body Y");
            Near(body.MaxZ,origin.MaxZ,"placement X cannot shift body Z");
        }
        private static void TranslationY()
        {
            var origin=Create();
            var body=Create(y:.1);
            Near(body.MinY,origin.MinY+.1,"placement Y shifts minimum body Y");
            Near(body.MaxY,origin.MaxY+.1,"placement Y shifts maximum body Y");
            Near(body.MinX,origin.MinX,"placement Y cannot shift body X");
            Near(body.MaxZ,origin.MaxZ,"placement Y cannot shift body Z");
        }
        private static void TranslationZ()
        {
            var origin=Create();
            var body=Create(z:.1);
            Near(body.MinZ,origin.MinZ+.1,"placement Z shifts minimum body Z");
            Near(body.MaxZ,origin.MaxZ+.1,"placement Z shifts maximum body Z");
            Near(body.MinX,origin.MinX,"placement Z cannot shift body X");
            Near(body.MaxY,origin.MaxY,"placement Z cannot shift body Y");
        }
        private static void QuarterTurn()
        {
            var origin=Create();
            var body=Create(angle:Math.PI/2);
            Near(body.MinX,origin.MinY,"quarter turn swaps centered body X/Y minimum extents");
            Near(body.MaxX,origin.MaxY,"quarter turn swaps centered body X/Y maximum extents");
            Near(body.MinY,origin.MinX,"quarter turn maps long local X to world Y");
            Near(body.MaxY,origin.MaxX,"quarter turn maps positive local X to world Y");
        }
        private static void HalfTurn()
        {
            var origin=Create();
            var body=Create(angle:Math.PI);
            Near(body.MinX,origin.MinX,"centered primitive half turn retains X minimum");
            Near(body.MaxX,origin.MaxX,"centered primitive half turn retains X maximum");
            Near(body.MinY,origin.MinY,"centered primitive half turn retains Y minimum");
            Near(body.MaxY,origin.MaxY,"centered primitive half turn retains Y maximum");
        }
        private static void ThreeQuarterTurn()
        {
            var quarter=Create(angle:Math.PI/2);
            var body=Create(angle:3*Math.PI/2);
            Near(body.MinX,quarter.MinX,"opposite quarter turns give same centered primitive X bounds");
            Near(body.MaxY,quarter.MaxY,"opposite quarter turns give same centered primitive Y bounds");
            Near(body.MinZ,quarter.MinZ,"opposite quarter turns retain Z bounds");
        }
        private static void FullTurn()
        {
            var origin=Create();
            var body=Create(angle:2*Math.PI);
            Near(body.MinX,origin.MinX,"full turn preserves X minimum within rounding");
            Near(body.MaxX,origin.MaxX,"full turn preserves X maximum within rounding");
            Near(body.MinY,origin.MinY,"full turn preserves Y minimum within rounding");
            Near(body.MaxY,origin.MaxY,"full turn preserves Y maximum within rounding");
        }
        private static void NegativeQuarterTurn()
        {
            var positive=Create(angle:Math.PI/2);
            var negative=Create(angle:-Math.PI/2);
            Near(negative.MinX,positive.MinX,"negative quarter turn preserves centered primitive extent");
            Near(negative.MaxY,positive.MaxY,"negative quarter turn preserves centered primitive Y extent");
            Near(negative.MaxZ,positive.MaxZ,"rotation sign cannot change body ceiling");
        }
        private static void ObliqueTurn()
        {
            var origin=Create();
            var body=Create(angle:Math.PI/4);
            double half=(origin.MaxX+origin.MaxY)/Math.Sqrt(2);
            Near(body.MinX,-half,"oblique AABB minimum uses all transformed corners");
            Near(body.MaxX,half,"oblique AABB maximum uses all transformed corners");
            Near(body.MinY,-half,"45-degree centered primitive has matching Y extent");
            Near(body.MaxY,half,"45-degree centered primitive maximum Y extent");
        }
        private static void TranslationAfterRotation()
        {
            var rotated=Create(angle:Math.PI/4);
            var body=Create(.1,.2,.3,Math.PI/4);
            Near(body.MinX,rotated.MinX+.1,"world translation applied after local rotation in X");
            Near(body.MinY,rotated.MinY+.2,"world translation applied after local rotation in Y");
            Near(body.MaxZ,rotated.MaxZ+.3,"world height independent of planar rotation");
        }
        private static void DefinitionSnapshot()
        {
            var definition=CircuitReviewFixture.Part();
            var before=definition.Construction();
            ProjectPhysicalEnvelope.Create(definition,new Placement(.1,.2,.3,.4));
            var after=definition.Construction();
            Check(before.Length==after.Length,"envelope creation cannot resize retained primitive length");
            Check(before.Width==after.Width,"envelope creation cannot resize retained primitive width");
            Check(before.Height==after.Height,"envelope creation cannot resize retained primitive height");
            Check(before.Pose.X==after.Pose.X,"envelope creation cannot introduce competing retained pose");
        }
        private static void PlacementSnapshot()
        {
            var pose=new Placement(.1,.2,.3,.4);
            ProjectPhysicalEnvelope.Create(CircuitReviewFixture.Part(),pose);
            Check(pose.X==.1&&pose.Y==.2,"envelope creation cannot rewrite caller planar placement");
            Check(pose.Z==.3,"envelope creation cannot rewrite caller height");
            Check(pose.RotationRadians==.4,"envelope creation cannot rewrite caller rotation");
        }
        private static void SeparationAfterTranslation()
        {
            var first=Create();
            var second=Create(x:.1);
            Near(first.Separation(second),.1-(first.MaxX-first.MinX),"translated body separation accounts for actual full body length");
            Check(!first.Intersects(second),"well-separated translated bodies do not intersect");
            Near(second.Separation(first),first.Separation(second),"translated separation symmetric");
        }
        private static void OverlapAfterTranslation()
        {
            var first=Create();
            var second=Create(x:first.MaxX*.5);
            Check(first.Intersects(second),"small translation leaves actual bodies overlapping");
            Near(first.Separation(second),0,"overlapping translated bodies have zero separation");
            Check(second.Intersects(first),"translated overlap symmetric");
        }
        private static void QueryIndependent()
        {
            var first=Create();
            var second=Create(.1,.1,.1,.2);
            double min=first.MinX,max=first.MaxX;
            first.Intersects(second,.01);
            first.Separation(second);
            Check(first.MinX==min&&first.MaxX==max,"intersection/separation cannot mutate created body envelope");
            Check(second.MinZ>first.MaxZ,"queries cannot move remote body down to contact");
        }
        private static void CableProjectionAfterRotation()
        {
            var body=Create(.1,.2,.3,Math.PI/2);
            var cable=body.CableObstacle();
            Check(cable.Left==body.MinX&&cable.Right==body.MaxX,"cable obstacle projects rotated world X bounds");
            Check(cable.Bottom==body.MinY&&cable.Top==body.MaxY,"cable obstacle projects rotated world Y bounds");
            Check(cable.Height==body.MaxZ,"cable obstacle uses world not local ceiling");
            Check(!cable.Block,"rotated body projection remains non-electrical obstacle metadata");
        }
        private static void MirrorTranslation()
        {
            var positive=Create(x:.1,y:.2,z:.3);
            var negative=Create(x:-.1,y:-.2,z:-.3);
            Near(negative.MinX,-positive.MaxX,"opposite centered translation mirrors X interval");
            Near(negative.MaxY,-positive.MinY,"opposite centered translation mirrors Y interval");
            Near(negative.MinZ,-positive.MaxZ,"opposite centered translation mirrors Z interval");
        }
        private static void HeightInvariant()
        {
            var origin=Create(z:.1);
            var body=Create(z:.1,angle:.783);
            Near(body.MinZ,origin.MinZ,"arbitrary planar rotation retains body floor");
            Near(body.MaxZ,origin.MaxZ,"arbitrary planar rotation retains body ceiling");
            Near(body.MaxZ-body.MinZ,origin.MaxZ-origin.MinZ,"planar rotation cannot inflate physical height");
        }
        private static void EightCornerContainment()
        {
            var local=Create();
            const double angle=.713;
            var world=Create(.1,.2,.3,angle);
            foreach(double x in new[] {local.MinX,local.MaxX})
                foreach(double y in new[] {local.MinY,local.MaxY})
                    foreach(double z in new[] {local.MinZ,local.MaxZ})
                    {
                        double wx=.1+x*Math.Cos(angle)-y*Math.Sin(angle);
                        double wy=.2+x*Math.Sin(angle)+y*Math.Cos(angle);
                        Check(wx>=world.MinX-1e-12&&wx<=world.MaxX+1e-12,"every transformed body corner inside world X AABB");
                        Check(wy>=world.MinY-1e-12&&wy<=world.MaxY+1e-12,"every transformed body corner inside world Y AABB");
                        Check(.3+z>=world.MinZ-1e-12&&.3+z<=world.MaxZ+1e-12,"every transformed body corner inside world Z AABB");
                    }
        }
        private static void RepeatedCreation()
        {
            var first=Create(.1,.2,.3,.4);
            var second=Create(.1,.2,.3,.4);
            Check(first.MinX==second.MinX&&first.MaxX==second.MaxX,"fixed retained definition/pose produces deterministic X envelope");
            Check(first.MinY==second.MinY&&first.MaxY==second.MaxY,"fixed retained definition/pose produces deterministic Y envelope");
            Check(!ReferenceEquals(first,second),"repeated creation returns independent immutable envelopes");
        }
        private static void ReportSingleInvalidMargin()
        {
            var part=CircuitReviewFixture.Part();
            var project=ProjectPhysicalEdits.Add(new LabProject(),CircuitReviewFixture.First,part,new Placement(.1,.1,.1,0),"R1");
            string before=project.ToJson();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,double.NaN),"single-part report cannot bypass invalid margin validation");
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,-.001),"single-part report refuses negative margin before pair loop");
            Check(project.ToJson()==before,"invalid single-part review cannot edit authoritative project");
        }
    }
}
