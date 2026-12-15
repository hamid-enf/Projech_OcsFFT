using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConnectorPathArithmeticBoundaryTests
    {
        public static void Run()
        {
            MinimumSigned();
            WrappedOnePath();
            WrappedMaximumPaths();
            MaximumSigned();
            PositiveOverflow();
            LargeNegative();
            AdjacentNegative();
            SupportedRange();
            RecoverAfterOverflowRefusal();
            FixedFamiliesIgnoreConnectorHint();
            SmallestConnectorCopy();
            LargestConnectorCopy();
            EndpointPairing();
            DistinctNumbering();
            SourceEvidence();
            SpanBounded();
            WidthTracksSupportedPaths();
        }
        private static InstrumentedPackage Connector(int paths) => InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,paths);
        private static void MinimumSigned()
        {
            Reject(()=>Connector(int.MinValue),"minimum integer path count refused before multiplication");
            Reject(()=>Connector(int.MinValue+1),"wrapped two-endpoint negative path count refused");
            Check(Connector(1).Pins.Count==2,"minimum valid connector remains available");
        }
        private static void WrappedOnePath()
        {
            int paths=-2147483647;
            Check(unchecked(paths*2)==2,"authored witness actually aliases valid physical count under unchecked multiplication");
            Reject(()=>Connector(paths),"negative huge connector path count cannot alias one physical path");
            Check(Connector(1).Width>0,"valid connector width remains independently positive");
        }
        private static void WrappedMaximumPaths()
        {
            int paths=int.MinValue+16;
            Check(unchecked(paths*2)==32,"authored maximum-count overflow witness aliases supported cardinality");
            Reject(()=>Connector(paths),"negative huge path count cannot alias supported maximum");
            Check(Connector(16).Pins.Count==32,"supported maximum unaffected by arithmetic guard");
        }
        private static void MaximumSigned()
        {
            Reject(()=>Connector(int.MaxValue),"maximum integer connector count refused without allocating requested inventory");
            Check(Connector(3).Pins.Count==6,"default-scale valid connector remains accepted after huge refusal");
        }
        private static void PositiveOverflow()
        {
            Reject(()=>Connector(1073741824),"positive overflow-to-negative endpoint count refused at path boundary");
            Reject(()=>Connector(1073741825),"positive near-overflow endpoint count refused at path boundary");
            Reject(()=>Connector(1073741840),"positive overflow count cannot bypass bounded physical inventory");
        }
        private static void LargeNegative()
        {
            Reject(()=>Connector(-1073741824),"large negative count refused independently of resulting endpoint arithmetic");
            Reject(()=>Connector(-1000000),"ordinary large negative path count refused");
            Reject(()=>Connector(-16),"negative supported-magnitude count refused");
        }
        private static void AdjacentNegative()
        {
            Reject(()=>Connector(-1),"negative adjacent path boundary refused");
            Reject(()=>Connector(0),"zero path boundary refused");
            Reject(()=>Connector(17),"first unsupported positive path boundary refused");
            Check(Connector(1).Pins.Count==2,"lower accepted boundary intact");
            Check(Connector(16).Pins.Count==32,"upper accepted boundary intact");
        }
        private static void SupportedRange()
        {
            for(int paths=1;paths<=16;paths++)
            {
                var package=Connector(paths);
                Check(package.Pins.Count==paths*2,"every supported connector path retains exactly two exposed ends");
                Check(package.Family==InstrumentedFamily.MatedConnector,"arithmetic guard cannot change connector family");
                Check(package.Pins.Last().Id=="P"+paths+".B","every supported connector keeps last explicit paired endpoint");
            }
        }
        private static void RecoverAfterOverflowRefusal()
        {
            Reject(()=>Connector(int.MinValue+1),"overflow alias refused before later valid construction");
            var package=Connector(2);
            Check(package.Pins.Select(p=>p.Id).SequenceEqual(new[] {"P1.A","P1.B","P2.A","P2.B"}),"overflow refusal cannot poison subsequent connector inventory");
            Check(package.MovingClearance>0,"subsequent connector retains actual moving half");
        }
        private static void FixedFamiliesIgnoreConnectorHint()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>().Where(f=>f!=InstrumentedFamily.MatedConnector))
            {
                var normal=InstrumentedPackage.Educational(family);
                var unusual=InstrumentedPackage.Educational(family,int.MinValue);
                Check(unusual.Pins.Count==normal.Pins.Count,"connector-only range guard does not redefine fixed family terminal contract");
                Check(unusual.Family==family,"connector hint cannot relabel nonconnector family");
            }
        }
        private static void SmallestConnectorCopy()
        {
            var source=Connector(1);
            var result=Copy(source,source.Pins);
            Check(result.Pins.Count==2,"smallest connector remains copyable after arithmetic repair");
            Check(result.Pins[0].Id=="P1.A","smallest connector copy keeps source endpoint label");
            Check(result.MovingClearance==source.MovingClearance,"smallest connector copy keeps moving geometry");
        }
        private static void LargestConnectorCopy()
        {
            var source=Connector(16);
            var result=Copy(source,source.Pins);
            Check(result.Pins.Count==32,"largest connector remains copyable within materialization budget");
            Check(result.Pins[31].Id=="P16.B","largest connector copy keeps last source endpoint");
            Check(result.Width==source.Width,"largest connector copy keeps independent body width");
        }
        private static void EndpointPairing()
        {
            var source=Connector(16);
            for(int path=1;path<=16;path++)
            {
                Check(source.Pins[(path-1)*2].Id=="P"+path+".A","supported path retains A endpoint at explicit paired position");
                Check(source.Pins[(path-1)*2+1].Id=="P"+path+".B","supported path retains B endpoint at explicit paired position");
                Check(source.Pins[(path-1)*2].EndX<source.Pins[(path-1)*2+1].EndX,"paired endpoints remain on opposite physical connector halves");
            }
        }
        private static void DistinctNumbering()
        {
            var source=Connector(16);
            Check(source.Pins.Select(p=>p.Number).Distinct().Count()==32,"maximum supported connector retains distinct physical numbers");
            Check(source.Pins.Min(p=>p.Number)==1,"connector numbering remains one-based");
            Check(source.Pins.Max(p=>p.Number)==32,"connector numbering does not inherit overflowing requested path count");
        }
        private static void SourceEvidence()
        {
            var source=Connector(16);
            Check(source.Evidence.Source==SourceKind.UserDefined,"arithmetic repair does not promote assumed connector evidence");
            Check(source.Evidence.Reference.Contains("Educational"),"arithmetic repair retains educational attribution");
            Check(source.Evidence.Reference.Contains("not manufacturer CAD"),"connector geometry remains explicitly non-CAD-qualified");
        }
        private static void SpanBounded()
        {
            foreach(int paths in new[] {1,8,16})
            {
                var source=Connector(paths);
                Check(double.IsFinite(source.MaximumSpan),"supported connector has finite conservative span");
                Check(source.MaximumSpan>0,"supported connector has positive conservative span");
                Check(source.MaximumSpan<1,"supported connector span remains bounded in SI metres");
            }
        }
        private static void WidthTracksSupportedPaths()
        {
            var source=Connector(16);
            var smaller=Connector(1);
            Check(source.Width>smaller.Width,"supported additional paths retain wider actual connector body");
            Check(source.Length==smaller.Length,"path count cannot change independent educational connector length convention");
            Check(source.Height==smaller.Height,"path count cannot change independent educational connector height convention");
            Check(source.MovingClearance==smaller.MovingClearance,"path count cannot silently alter connector motion support");
        }
    }
}
