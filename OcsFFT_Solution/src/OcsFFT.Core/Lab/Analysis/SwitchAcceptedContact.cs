using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SwitchAcceptedContact
    {
        public string RouteId { get; }
        public ComponentInstanceId Primitive { get; }
        public double PhysicalSeconds { get; }
        public bool Closed { get; }
        public double ResistanceOhms { get; }
        public double AcceptedVolts { get; }
        public double AcceptedAmps { get; }
        public double AcceptedWatts { get; }
        private SwitchAcceptedContact(SwitchCircuitCompilation compilation,SwitchCircuitContactBinding binding,TransientResult accepted)
        {
            double time=accepted.Time[accepted.Time.Length-1];
            var matches=accepted.BranchStates.Where(s=>s!=null&&s.Owner==binding.Primitive).ToList();
            if(matches.Count!=1) throw new ArgumentException("Switch endpoint needs exactly one accepted contact primitive: "+binding.RouteId);
            var state=matches[0];
            if(state.Kind!=ElementKind.Resistor||state.IsStorage||state.IsDiode||!state.IsCurrentDetermined||state.PhysicalSeconds!=time
                ||state.TerminalA!=binding.Common||state.TerminalB!=binding.Throw||state.StoredEnergyJoules!=0||state.StorageDissipationWatts.HasValue)
                throw new ArgumentException("Contact endpoint is stale, undetermined or has different terminal/kind semantics.");
            bool closed=compilation.Plan.ClosedAt(binding.RouteId,time);
            double resistance=compilation.Plan.Model.Resistance(closed,compilation.Settings.AmbientCelsius);
            Close(state.VoltageAminusB,state.CurrentAtoBAmps*resistance,1e-10,"Accepted contact V does not close to its scheduled R*I.");
            Close(state.AbsorbedPowerWatts,state.CurrentAtoBAmps*state.CurrentAtoBAmps*resistance,1e-16,"Accepted contact dissipation does not close to I^2R.");
            if(state.AbsorbedPowerWatts<0) throw new ArgumentException("Passive switch contact cannot publish negative dissipation.");
            RouteId=binding.RouteId;
            Primitive=binding.Primitive;
            PhysicalSeconds=time;
            Closed=closed;
            ResistanceOhms=resistance;
            AcceptedVolts=state.VoltageAminusB;
            AcceptedAmps=state.CurrentAtoBAmps;
            AcceptedWatts=state.AbsorbedPowerWatts;
        }
        public static IReadOnlyList<SwitchAcceptedContact> Inspect(SwitchCircuitCompilation compilation,TransientResult accepted)
        {
            if(compilation==null||accepted==null||!accepted.Ok||accepted.Time==null||accepted.Time.Length==0||accepted.BranchStates==null)
                throw new ArgumentException("Successful accepted switch publication and its retained compilation required.");
            double time=accepted.Time[accepted.Time.Length-1];
            if(!double.IsFinite(time)||time<compilation.Plan.EndSeconds||time>compilation.Settings.DurationSeconds)
                throw new ArgumentException("Endpoint must lie after contact settling inside the retained experiment interval.");
            var receipts=accepted.ScheduledEventReceipts??Array.Empty<TransientEventReceipt>();
            if(receipts.Length!=compilation.Changes.Count||accepted.PendingScheduledChanges!=0)
                throw new ArgumentException("Switch endpoint lacks all retained contact-law change receipts.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var receipt in receipts)
            {
                if(receipt==null||!ids.Add(receipt.Id)) throw new ArgumentException("Null or duplicate switch event receipt.");
                var change=compilation.Changes.SingleOrDefault(c=>c.Id==receipt.Id);
                if(change==null||receipt.Owner!=change.Owner||receipt.Kind!=ElementKind.Resistor||receipt.BoundarySeconds!=change.TimeSeconds
                    ||receipt.FirstAcceptedSampleSeconds<=receipt.BoundarySeconds||receipt.FirstAcceptedSampleSeconds>time)
                    throw new ArgumentException("Accepted contact receipt differs from retained scheduled contact event.");
                var edge=compilation.Plan.Edges.Single(e=>"switch-event."+e.Id==receipt.Id);
                var binding=compilation.Contacts.Single(c=>c.RouteId==edge.RouteId);
                var law=receipt.AppliedLaw;
                if(law==null||law.TerminalA!=binding.Common||law.TerminalB!=binding.Throw||law.Unit!="ohm"
                    ||law.Value!=compilation.Plan.Model.Resistance(edge.ClosedAfter,compilation.Settings.AmbientCelsius))
                    throw new ArgumentException("Contact receipt does not retain the actual expected resistance and terminal pair.");
            }
            return compilation.Contacts.Select(c=>new SwitchAcceptedContact(compilation,c,accepted)).ToList().AsReadOnly();
        }
        private static void Close(double actual,double expected,double floor,string message)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new ArgumentException(message);
        }
        public string Describe()
        {
            return RouteId+": accepted t="+N(PhysicalSeconds)+" s; "+(Closed?"closed":"finite-open")+"; R="+N(ResistanceOhms)+" ohm; V="+N(AcceptedVolts)+" V; I="+N(AcceptedAmps)+" A; P="+N(AcceptedWatts)+" W. No temperature, contact wear or arc inferred.";
        }
        public static string Csv(IEnumerable<SwitchAcceptedContact> contacts)
        {
            var text=new StringBuilder("# Actual accepted endpoint contact branches; not a thermal/arc or lifetime rating.\nroute,primitive,time_s,closed,R_ohm,V,A,W\n");
            foreach(var c in contacts)
                text.Append(c.RouteId).Append(',').Append(c.Primitive.Value).Append(',').Append(N(c.PhysicalSeconds)).Append(',').Append(c.Closed?"true":"false").Append(',')
                    .Append(N(c.ResistanceOhms)).Append(',').Append(N(c.AcceptedVolts)).Append(',').Append(N(c.AcceptedAmps)).Append(',').Append(N(c.AcceptedWatts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
