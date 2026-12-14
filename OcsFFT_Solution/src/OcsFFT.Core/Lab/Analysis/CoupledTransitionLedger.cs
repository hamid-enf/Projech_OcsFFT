using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class CoupledTransitionReceipt
    {
        public string Event { get; internal set; }
        public double PriorAcceptedSeconds { get; internal set; }
        public double ObservedAcceptedSeconds { get; internal set; }
        public double? KnownInputBoundarySeconds { get; internal set; }
        public string PriorState { get; internal set; }
        public string AcceptedState { get; internal set; }
        public string Metric { get; internal set; }
        public string Unit { get; internal set; }
        public double AcceptedMetric { get; internal set; }
        public string Meaning { get; internal set; }
    }
    public static class CoupledTransitionLedger
    {
        public static IReadOnlyList<CoupledTransitionReceipt> Create(CoupledFamilyResult run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var result=new List<CoupledTransitionReceipt>();
            if(run.Relay!=null)
            {
                var samples=run.Relay.Samples;
                for(int i=1;i<samples.Count;i++)
                {
                    var a=samples[i-1];
                    var b=samples[i];
                    if(b.ContactChanged)
                        result.Add(new CoupledTransitionReceipt {
                            Event="SPDT-transfer",PriorAcceptedSeconds=a.Seconds,ObservedAcceptedSeconds=b.Seconds,PriorState=a.NormallyOpenClosed?"NO":"NC",AcceptedState=b.NormallyOpenClosed?"NO":"NC",
                            Metric="armature-position",Unit="m",AcceptedMetric=b.PositionMetres,Meaning="Endpoint-detected travel hysteresis; no bounce or exact continuous contact crossing time"
                        });
                }
            }
            else if(run.Thyristor!=null)
            {
                var samples=run.Thyristor.Samples;
                for(int i=1;i<samples.Count;i++)
                {
                    var a=samples[i-1];
                    var b=samples[i];
                    if(b.Transition)
                        result.Add(new CoupledTransitionReceipt {
                            Event="main-mode-change",PriorAcceptedSeconds=a.Seconds,ObservedAcceptedSeconds=b.Seconds,PriorState=a.Mode.ToString(),AcceptedState=b.Mode.ToString(),
                            Metric="post-mode-solve-main-current",Unit="A",AcceptedMetric=b.MainAmps,Meaning="Final accepted mode only; intermediate within-step trial modes and pre-transition threshold currents are not fabricated"
                        });
                }
            }
            else if(run.Fuse!=null)
            {
                var samples=run.Fuse.Samples;
                for(int i=1;i<samples.Count;i++)
                {
                    var a=samples[i-1];
                    var b=samples[i];
                    if(b.OpenedThisStep)
                        result.Add(new CoupledTransitionReceipt {
                            Event="irreversible-link-opening",PriorAcceptedSeconds=a.Seconds,ObservedAcceptedSeconds=b.Seconds,PriorState="solid-or-melting-conductive-link",AcceptedState="opened-finite-leakage",
                            Metric="link-enthalpy",Unit="J",AcceptedMetric=b.EnthalpyJoules,Meaning="Accepted-endpoint melting completion; not arc extinction or a rated clearing-time measurement"
                        });
                }
            }
            else
            {
                var samples=run.Optocoupler.Samples;
                foreach(var edge in new[] {run.Optocoupler.Fixture.TurnOnSeconds,run.Optocoupler.Fixture.TurnOffSeconds})
                {
                    var b=samples.FirstOrDefault(s=>s.Seconds>edge);
                    if(b==null) continue;
                    int index=samples.IndexOfReference(b);
                    var a=samples[Math.Max(0,index-1)];
                    bool on=edge==run.Optocoupler.Fixture.TurnOnSeconds;
                    result.Add(new CoupledTransitionReceipt {
                        Event=on?"LED-source-on":"LED-source-off",PriorAcceptedSeconds=a.Seconds,ObservedAcceptedSeconds=b.Seconds,KnownInputBoundarySeconds=edge,
                        PriorState=on?"LED-source-off":"LED-source-on",AcceptedState=on?"LED-driven":"photo-base-charge-decaying",
                        Metric="accepted-photo-base-charge",Unit="C",AcceptedMetric=b.BaseChargeCoulombs,
                        Meaning="Known prescribed input-source boundary and first subsequent accepted interval; not a claimed collector propagation delay or output logic threshold"
                    });
                }
            }
            return result.AsReadOnly();
        }
        private static int IndexOfReference<T>(this IReadOnlyList<T> samples,T selected) where T:class
        {
            for(int index=0;index<samples.Count;index++) if(ReferenceEquals(samples[index],selected)) return index;
            throw new ArgumentException("Selected event sample is not part of retained history.");
        }
        public static string Csv(CoupledFamilyResult run)
        {
            var text=new StringBuilder("# Observed accepted state classifications; interval endpoints are not guaranteed bounds on every unobserved continuous-time crossing. Known prescribed input boundaries are separately identified.\nevent,prior_accepted_s,observed_accepted_s,known_input_boundary_s,prior_state,accepted_state,metric,unit,accepted_metric,meaning\n");
            foreach(var r in Create(run))
                text.Append(r.Event).Append(',').Append(N(r.PriorAcceptedSeconds)).Append(',').Append(N(r.ObservedAcceptedSeconds)).Append(',')
                    .Append(r.KnownInputBoundarySeconds.HasValue?N(r.KnownInputBoundarySeconds.Value):"").Append(',').Append(r.PriorState).Append(',').Append(r.AcceptedState).Append(',')
                    .Append(r.Metric).Append(',').Append(r.Unit).Append(',').Append(N(r.AcceptedMetric)).Append(',').Append('"').Append(r.Meaning.Replace("\"","\"\"")).Append('"').AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
