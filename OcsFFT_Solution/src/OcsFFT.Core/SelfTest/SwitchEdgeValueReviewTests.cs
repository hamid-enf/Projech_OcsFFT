using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchEdgeValueReviewTests
    {
        public static void Run()
        {
            ExactValues();
            MissingEdgeId();
            MissingCommandId();
            MissingRouteId();
            InvalidEdgeId();
            InvalidCommandId();
            InvalidRouteId();
            MaximumIdentities();
            ZeroClock();
            NegativeClock();
            NonfiniteClock();
            MaximumClock();
            MinimumClock();
            OpenTransition();
            BounceTransition();
            IndependentFlags();
        }
        private static SwitchContactEdge Edge(string id = "edge", string command = "command", string route = "route", double seconds = .02, bool closed = true, bool bounce = false)
        {
            return new SwitchContactEdge(id, command, route, seconds, closed, bounce);
        }
        private static void ExactValues()
        {
            var edge = Edge();
            Check(edge.Id == "edge", "contact edge retains exact explicit identity");
            Check(edge.CommandId == "command", "contact edge retains command attribution");
            Check(edge.RouteId == "route", "contact edge retains route attribution");
            Check(edge.Seconds == .02, "contact edge retains physical clock");
            Check(edge.ClosedAfter, "contact edge retains post-boundary closed state");
            Check(!edge.IsBounce, "ordinary transfer edge not mislabeled bounce");
        }
        private static void MissingEdgeId()
        {
            Reject(() => Edge(id: null), "edge identity cannot be absent");
            Reject(() => Edge(id: ""), "edge identity cannot be empty");
        }
        private static void MissingCommandId()
        {
            Reject(() => Edge(command: null), "edge cannot lose source command identity");
            Reject(() => Edge(command: " "), "edge command identity cannot be whitespace");
        }
        private static void MissingRouteId()
        {
            Reject(() => Edge(route: null), "edge cannot lose retained route identity");
            Reject(() => Edge(route: ""), "edge route identity cannot be empty");
        }
        private static void InvalidEdgeId()
        {
            Reject(() => Edge(id: "edge 1"), "edge identity cannot contain whitespace");
            Reject(() => Edge(id: new string('e', 121)), "edge identity cannot exceed bounded identity vocabulary");
        }
        private static void InvalidCommandId()
        {
            Reject(() => Edge(command: "command,1"), "edge command attribution cannot contain CSV delimiter");
            Reject(() => Edge(command: new string('c', 121)), "edge command attribution above identity budget refused");
        }
        private static void InvalidRouteId()
        {
            Reject(() => Edge(route: "route/1"), "edge route attribution cannot contain path separator");
            Reject(() => Edge(route: new string('r', 121)), "edge route attribution above identity budget refused");
        }
        private static void MaximumIdentities()
        {
            var edge = Edge(new string('e', 120), new string('c', 120), new string('r', 120));
            Check(edge.Id.Length == 120, "maximum direct edge identity retained");
            Check(edge.CommandId.Length == 120, "maximum direct command attribution retained");
            Check(edge.RouteId.Length == 120, "maximum direct route attribution retained");
        }
        private static void ZeroClock()
        {
            Reject(() => Edge(seconds: 0), "edge cannot replace initialization with zero-time command transition");
        }
        private static void NegativeClock()
        {
            Reject(() => Edge(seconds: -double.Epsilon), "negative subnormal edge clock refused");
            Reject(() => Edge(seconds: -1), "negative edge clock refused");
        }
        private static void NonfiniteClock()
        {
            Reject(() => Edge(seconds: double.NaN), "NaN edge clock refused");
            Reject(() => Edge(seconds: double.PositiveInfinity), "infinite edge clock refused");
            Reject(() => Edge(seconds: double.NegativeInfinity), "negative infinite edge clock refused");
        }
        private static void MaximumClock()
        {
            Check(Edge(seconds: 1000000).Seconds == 1000000, "edge maximum query-supported clock retained");
            Reject(() => Edge(seconds: 1000001), "edge beyond query clock support refused");
        }
        private static void MinimumClock()
        {
            Check(Edge(seconds: double.Epsilon).Seconds == double.Epsilon, "edge minimum positive clock retains exact subnormal value");
            Check(Edge(seconds: double.Epsilon).ClosedAfter, "minimum positive edge preserves constitutive target state");
        }
        private static void OpenTransition()
        {
            var edge = Edge(closed: false);
            Check(!edge.ClosedAfter, "ordinary opening edge retains explicit open target");
            Check(!edge.IsBounce, "ordinary opening does not infer bounce from target state");
        }
        private static void BounceTransition()
        {
            var edge = Edge(bounce: true);
            Check(edge.IsBounce, "explicit bounce edge remains labeled bounce");
            Check(edge.ClosedAfter, "bounce closing edge retains post-transition state");
        }
        private static void IndependentFlags()
        {
            var edge = Edge(closed: false, bounce: true);
            Check(edge.IsBounce, "bounce classification independent of opening state");
            Check(!edge.ClosedAfter, "opening bounce independent of event classification");
            Check(edge.Seconds == .02, "event classification cannot alter physical clock");
        }
    }
}
