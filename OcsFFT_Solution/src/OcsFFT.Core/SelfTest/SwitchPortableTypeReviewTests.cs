using System;
using System.Text.Json.Nodes;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableTypeReviewTests
    {
        public static void Run()
        {
            BooleanVersion();
            QuotedVersion();
            BooleanPoleCount();
            FractionalPoleCount();
            FractionalPositionCount();
            FractionalRest();
            BooleanScalar();
            ArrayScalar();
            ObjectUnit();
            NumericIdentity();
            BooleanRoutePole();
            FractionalThrow();
            QuotedClosure();
            BooleanClosure();
            ObjectBounce();
            QuotedBounce();
            BooleanDimension();
            ArrayPoint();
            QuotedCoordinate();
            BooleanDiameter();
            FractionalCommandPole();
            FractionalCommandPosition();
            QuotedCommandTime();
            BooleanField();
            ArrayExperiment();
            ObjectEvidence();
            QuotedUncertainty();
            BooleanSupportMinimum();
            ArraySupportQuantity();
        }
        private static void BooleanVersion()
        {
            var r = Record();
            r["schemaVersion"] = true;
            Refuse(r, "boolean schema cannot coerce to version one");
        }
        private static void QuotedVersion()
        {
            var r = Record();
            r["schemaVersion"] = "1";
            Refuse(r, "quoted version cannot coerce to integer authority");
        }
        private static void BooleanPoleCount()
        {
            var r = Record();
            r["electrical"]["poles"] = true;
            Refuse(r, "boolean pole inventory refused");
        }
        private static void FractionalPoleCount()
        {
            var r = Record();
            r["electrical"]["poles"] = 1.5;
            Refuse(r, "fractional pole inventory cannot truncate");
        }
        private static void FractionalPositionCount()
        {
            var r = Record();
            r["electrical"]["positions"] = 2.5;
            Refuse(r, "fractional mechanical position inventory cannot truncate");
        }
        private static void FractionalRest()
        {
            var r = Record();
            r["electrical"]["rest"] = .5;
            Refuse(r, "fractional rest cannot snap to nearest position");
        }
        private static void BooleanScalar()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["value"] = false;
            Refuse(r, "boolean contact resistance cannot become ideal short");
        }
        private static void ArrayScalar()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["value"] = new JsonArray(.05);
            Refuse(r, "singleton scalar array cannot be flattened");
        }
        private static void ObjectUnit()
        {
            var r = Record();
            r["electrical"]["settings"]["closedResistance"]["unit"] = new JsonObject { ["name"] = "ohm" };
            Refuse(r, "nested unit authority not accepted as SI unit text");
        }
        private static void NumericIdentity()
        {
            var r = Record();
            r["physical"]["id"] = 123;
            Refuse(r, "numeric body id cannot silently stringify");
        }
        private static void BooleanRoutePole()
        {
            var r = Record();
            r["electrical"]["routes"][0]["pole"] = false;
            Refuse(r, "boolean route pole cannot become first pole");
        }
        private static void FractionalThrow()
        {
            var r = Record();
            r["electrical"]["routes"][0]["throw"] = .25;
            Refuse(r, "fractional contact throw cannot truncate");
        }
        private static void QuotedClosure()
        {
            var r = Record();
            r["electrical"]["routes"][0]["closedPositions"][0] = "0";
            Refuse(r, "quoted closure position cannot coerce");
        }
        private static void BooleanClosure()
        {
            var r = Record();
            r["electrical"]["routes"][0]["closedPositions"][0] = false;
            Refuse(r, "boolean closure position cannot become rest");
        }
        private static void ObjectBounce()
        {
            var r = Record();
            r["bounce"] = new JsonObject { ["toggle"] = .5 };
            Refuse(r, "object bounce source cannot become ordered sequence");
        }
        private static void QuotedBounce()
        {
            var r = Record();
            r["bounce"][0] = "0.1";
            Refuse(r, "quoted bounce fraction cannot coerce");
        }
        private static void BooleanDimension()
        {
            var r = Record();
            r["physical"]["height"] = true;
            Refuse(r, "boolean height cannot become one metre");
        }
        private static void ArrayPoint()
        {
            var r = Record();
            r["physical"]["pins"][0]["anchor"] = new JsonArray(0, 0, 0);
            Refuse(r, "positional point array cannot replace named coordinates");
        }
        private static void QuotedCoordinate()
        {
            var r = Record();
            r["physical"]["pins"][0]["anchor"]["x"] = "0";
            Refuse(r, "quoted coordinate cannot coerce to physical point");
        }
        private static void BooleanDiameter()
        {
            var r = Record();
            r["physical"]["pins"][0]["diameter"] = false;
            Refuse(r, "boolean terminal diameter cannot become zero");
        }
        private static void FractionalCommandPole()
        {
            var r = Record();
            r["commands"][0]["pole"] = .5;
            Refuse(r, "fractional command pole cannot truncate");
        }
        private static void FractionalCommandPosition()
        {
            var r = Record();
            r["commands"][0]["position"] = .5;
            Refuse(r, "fractional commanded selection cannot snap");
        }
        private static void QuotedCommandTime()
        {
            var r = Record();
            r["commands"][0]["seconds"] = "0.02";
            Refuse(r, "quoted command clock cannot coerce");
        }
        private static void BooleanField()
        {
            var r = Record();
            r["commands"][0]["fieldTesla"] = false;
            Refuse(r, "boolean magnetic field cannot coerce");
        }
        private static void ArrayExperiment()
        {
            var r = Record();
            r["experiment"] = new JsonArray();
            Refuse(r, "array experiment cannot become named settings authority");
        }
        private static void ObjectEvidence()
        {
            var r = Record();
            r["physical"]["provenance"]["reference"] = new JsonObject { ["url"] = "retained" };
            Refuse(r, "nested evidence reference cannot silently stringify");
        }
        private static void QuotedUncertainty()
        {
            var r = Record();
            r["physical"]["provenance"]["uncertaintyPct"] = "5";
            Refuse(r, "quoted uncertainty cannot coerce to measured support");
        }
        private static void BooleanSupportMinimum()
        {
            var r = Record(SwitchBoundaryFixture.Supported(.01, .1));
            r["electrical"]["settings"]["closedResistance"]["validitySupport"]["minimum"] = false;
            Refuse(r, "boolean support bound cannot become zero");
        }
        private static void ArraySupportQuantity()
        {
            var r = Record(SwitchBoundaryFixture.Supported(.01, .1));
            r["electrical"]["settings"]["closedResistance"]["validitySupport"]["quantity"] = new JsonArray("axis");
            Refuse(r, "support label array cannot flatten to text");
        }
    }
}
