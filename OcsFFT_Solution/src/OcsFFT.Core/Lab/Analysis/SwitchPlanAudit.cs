using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SwitchContactDwell
    {
        public string RouteId { get; internal set; }
        public double StartSeconds { get; internal set; }
        public double EndSeconds { get; internal set; }
        public bool Closed { get; internal set; }
        public double DurationSeconds => EndSeconds-StartSeconds;
    }
    public sealed class SwitchPoleDwell
    {
        public int Pole { get; internal set; }
        public double StartSeconds { get; internal set; }
        public double EndSeconds { get; internal set; }
        public IReadOnlyList<string> ClosedRoutes { get; internal set; }
        public bool AllOpen => ClosedRoutes.Count==0;
        public bool Bridged => ClosedRoutes.Count>1;
        public double DurationSeconds => EndSeconds-StartSeconds;
    }
    public sealed class SwitchRouteDuty
    {
        public string RouteId { get; internal set; }
        public double ClosedSeconds { get; internal set; }
        public double OpenSeconds { get; internal set; }
        public double ClosedFraction => ClosedSeconds/(ClosedSeconds+OpenSeconds);
        public int ClosingEdges { get; internal set; }
        public int OpeningEdges { get; internal set; }
        public int BounceEdges { get; internal set; }
        public double ShortestDwellSeconds { get; internal set; }
        public double LongestDwellSeconds { get; internal set; }
    }
    public sealed class SwitchPlanAudit
    {
        public SwitchActuationPlan Plan { get; }
        public double DurationSeconds { get; }
        public IReadOnlyList<SwitchContactDwell> ContactDwells { get; }
        public IReadOnlyList<SwitchPoleDwell> PoleDwells { get; }
        public IReadOnlyList<SwitchRouteDuty> RouteDuty { get; }
        public IReadOnlyList<string> Observations { get; }
        public SwitchPlanAudit(SwitchActuationPlan plan,double durationSeconds)
        {
            Plan=plan??throw new ArgumentNullException(nameof(plan));
            if(!double.IsFinite(durationSeconds)||durationSeconds<=plan.EndSeconds)
                throw new ArgumentException("Audit horizon must extend beyond full retained settling.");
            DurationSeconds=durationSeconds;
            var contacts=new List<SwitchContactDwell>();
            var poles=new List<SwitchPoleDwell>();
            var duty=new List<SwitchRouteDuty>();
            var observations=new List<string>();
            foreach(var route in plan.Model.Routes)
            {
                double start=0;
                bool closed=route.ClosedAt(plan.Model.RestPosition);
                var edges=plan.Edges.Where(e=>e.RouteId==route.Id).ToList();
                foreach(var edge in edges)
                {
                    if(edge.ClosedAfter==closed) throw new ArgumentException("Contact plan contains redundant non-transition edge: "+edge.Id);
                    if(edge.Seconds<=start) throw new ArgumentException("One route has coincident/non-increasing contact edges; finite dwell is ambiguous.");
                    contacts.Add(new SwitchContactDwell {RouteId=route.Id,StartSeconds=start,EndSeconds=edge.Seconds,Closed=closed});
                    start=edge.Seconds;
                    closed=edge.ClosedAfter;
                }
                contacts.Add(new SwitchContactDwell {RouteId=route.Id,StartSeconds=start,EndSeconds=durationSeconds,Closed=closed});
                var routeDwells=contacts.Where(d=>d.RouteId==route.Id).ToList();
                var item=new SwitchRouteDuty {
                    RouteId=route.Id,
                    ClosedSeconds=routeDwells.Where(d=>d.Closed).Sum(d=>d.DurationSeconds),
                    OpenSeconds=routeDwells.Where(d=>!d.Closed).Sum(d=>d.DurationSeconds),
                    ClosingEdges=edges.Count(e=>e.ClosedAfter),
                    OpeningEdges=edges.Count(e=>!e.ClosedAfter),
                    BounceEdges=edges.Count(e=>e.IsBounce),
                    ShortestDwellSeconds=routeDwells.Min(d=>d.DurationSeconds),
                    LongestDwellSeconds=routeDwells.Max(d=>d.DurationSeconds)
                };
                if(Math.Abs(item.ClosedSeconds+item.OpenSeconds-durationSeconds)>1e-10*Math.Max(1,durationSeconds))
                    throw new ArgumentException("Contact dwell partition does not cover audit horizon.");
                duty.Add(item);
            }
            for(int pole=0;pole<plan.Model.PoleCount;pole++)
            {
                var routes=plan.Model.Routes.Where(r=>r.Pole==pole).ToList();
                var ids=new HashSet<string>(routes.Select(r=>r.Id),StringComparer.Ordinal);
                var boundaries=plan.Edges.Where(e=>ids.Contains(e.RouteId)).Select(e=>e.Seconds)
                    .Concat(new[] {0.0,durationSeconds}).Distinct().OrderBy(t=>t).ToList();
                for(int i=1;i<boundaries.Count;i++)
                {
                    double begin=boundaries[i-1],end=boundaries[i];
                    var closed=routes.Where(r=>plan.ClosedAt(r.Id,begin,true)).Select(r=>r.Id).ToList().AsReadOnly();
                    poles.Add(new SwitchPoleDwell {Pole=pole,StartSeconds=begin,EndSeconds=end,ClosedRoutes=closed});
                }
                double bridged=poles.Where(d=>d.Pole==pole&&d.Bridged).Sum(d=>d.DurationSeconds);
                double open=poles.Where(d=>d.Pole==pole&&d.AllOpen).Sum(d=>d.DurationSeconds);
                observations.Add("Pole "+pole+": all-open "+N(open)+" s; simultaneous closed throws "+N(bridged)+" s. These include bounce and declared multi-closure positions.");
                if(bridged>0&&plan.Model.Transfer==ContactTransfer.BreakBeforeMake)
                    observations.Add("Pole "+pole+": BBM label does not guarantee no simultaneous conduction once explicit bounce/position topology is included; inspect pole dwell export.");
            }
            foreach(var motion in plan.Motions)
            {
                if(motion.EndSeconds<motion.SettledSeconds)
                    observations.Add(motion.CommandId+" pole "+motion.Pole+": kinematic actuator stops before contact settling; moving preview is not proof of a stable contact.");
                else if(motion.EndSeconds>motion.SettledSeconds)
                    observations.Add(motion.CommandId+" pole "+motion.Pole+": contact settles before kinematic actuator travel ends.");
            }
            if(plan.Model["bounceSeconds"].Typ>0&&plan.Bounce.NormalizedToggleTimes.Count==0)
                observations.Add("Nonzero bounce duration with no explicit toggles: settling delay remains retained, but no random bounce is invented.");
            observations.Add("Operating force is an attributed input only. No spring/mass/friction law is inferred, and no force-travel energy is claimed.");
            ContactDwells=contacts.AsReadOnly();
            PoleDwells=poles.AsReadOnly();
            RouteDuty=duty.AsReadOnly();
            Observations=observations.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("EXACT CONTACT PLAN DWELL AUDIT (not solved circuit evidence)\n");
            foreach(var item in RouteDuty)
            {
                text.Append(item.RouteId).Append(": closed ").Append(N(item.ClosedSeconds)).Append(" s; open ").Append(N(item.OpenSeconds))
                    .Append(" s; duty ").Append(N(item.ClosedFraction)).Append("; closing/opening/bounce edges ")
                    .Append(item.ClosingEdges).Append('/').Append(item.OpeningEdges).Append('/').Append(item.BounceEdges)
                    .Append("; shortest dwell ").Append(N(item.ShortestDwellSeconds)).AppendLine(" s");
            }
            foreach(string observation in Observations) text.AppendLine(observation);
            return text.ToString();
        }
        public string ContactsCsv()
        {
            var text=new StringBuilder("# Exact event intervals: state after start boundary until end; boundary samples themselves are left-sided.\nroute,start_s,end_s,duration_s,closed\n");
            foreach(var dwell in ContactDwells)
                text.Append(dwell.RouteId).Append(',').Append(N(dwell.StartSeconds)).Append(',').Append(N(dwell.EndSeconds)).Append(',')
                    .Append(N(dwell.DurationSeconds)).Append(',').Append(dwell.Closed?"true":"false").AppendLine();
            return text.ToString();
        }
        public string PolesCsv()
        {
            var text=new StringBuilder("# Exact interval simultaneous closures; not an isolation or safety rating.\npole,start_s,end_s,all_open,bridged,closed_routes\n");
            foreach(var dwell in PoleDwells)
                text.Append(dwell.Pole).Append(',').Append(N(dwell.StartSeconds)).Append(',').Append(N(dwell.EndSeconds)).Append(',')
                    .Append(dwell.AllOpen?"true":"false").Append(',').Append(dwell.Bridged?"true":"false").Append(',')
                    .Append(string.Join(";",dwell.ClosedRoutes)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
