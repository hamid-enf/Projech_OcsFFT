using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricFrequencyPoint
    {
        public DielectricLocalResponse Isothermal { get; }
        public DielectricLocalResponse Electrothermal { get; }
        public double Hertz => Isothermal.Hertz;
        public double AdmittanceMagnitude => Electrothermal.Admittance.Magnitude;
        public double PrincipalPhaseDegrees => Electrothermal.Admittance.Phase*180/Math.PI;
        public double UnwrappedPhaseDegrees { get; internal set; }
        public double? RelativeThermalAdmittanceChange { get; }
        internal DielectricFrequencyPoint(DielectricLocalResponse isothermal,DielectricLocalResponse electrothermal)
        {
            if(isothermal.Hertz!=electrothermal.Hertz||isothermal.Component!=electrothermal.Component||isothermal.Path!=electrothermal.Path||isothermal.ActualSeconds!=electrothermal.ActualSeconds)
                throw new ArgumentException("Matched local dielectric mode comparison at one actual accepted endpoint and frequency required.");
            Isothermal=isothermal;
            Electrothermal=electrothermal;
            UnwrappedPhaseDegrees=PrincipalPhaseDegrees;
            RelativeThermalAdmittanceChange=isothermal.Admittance.Magnitude>1e-300?(electrothermal.Admittance-isothermal.Admittance).Magnitude/isothermal.Admittance.Magnitude:null;
        }
    }
    public sealed class DielectricFrequencySweep
    {
        public string Component { get; }
        public string Path { get; }
        public double ActualSeconds { get; }
        public IReadOnlyList<DielectricFrequencyPoint> Points { get; }
        public double? FirstRepresentedRelaxationLossPeakHz { get; }
        public bool AnyNondecayingFrozenState { get; }
        public DielectricFrequencySweep(PhysicalAssemblyRun run,string componentId,string pathId,int index,double first,double last,int count)
        {
            if(run==null||first<=0||!double.IsFinite(first)||!double.IsFinite(last)||last<=first||count<3||count>301) throw new ArgumentException("Actual dielectric run, positive increasing LOCAL frequency endpoints and 3–301 log samples required.");
            var rows=new List<DielectricFrequencyPoint>();
            for(int sample=0;sample<count;sample++)
            {
                double fraction=sample/(double)(count-1);
                double hertz=sample==0?first:sample==count-1?last:Math.Exp(Math.Log(first)+(Math.Log(last)-Math.Log(first))*fraction);
                var isothermal=new DielectricLocalResponse(run,componentId,pathId,index,hertz,false);
                var electrothermal=new DielectricLocalResponse(run,componentId,pathId,index,hertz,true);
                var row=new DielectricFrequencyPoint(isothermal,electrothermal);
                if(rows.Count>0)
                {
                    double phase=row.PrincipalPhaseDegrees,previous=rows.Last().UnwrappedPhaseDegrees;
                    while(phase-previous>180) phase-=360;
                    while(phase-previous< -180) phase+=360;
                    row.UnwrappedPhaseDegrees=phase;
                }
                rows.Add(row);
            }
            for(int sample=1;sample<rows.Count-1;sample++)
            {
                double before=rows[sample-1].Isothermal.RelaxationAdmittance.Real/rows[sample-1].Hertz;
                double here=rows[sample].Isothermal.RelaxationAdmittance.Real/rows[sample].Hertz;
                double after=rows[sample+1].Isothermal.RelaxationAdmittance.Real/rows[sample+1].Hertz;
                if(here>before&&here>=after)
                {
                    FirstRepresentedRelaxationLossPeakHz=rows[sample].Hertz;
                    break;
                }
            }
            Component=componentId;
            Path=pathId;
            ActualSeconds=rows[0].Isothermal.ActualSeconds;
            Points=rows.AsReadOnly();
            AnyNondecayingFrozenState=rows.Any(r=>!r.Electrothermal.FrozenHomogeneousStateDecays);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL added dielectric path frequency comparison / "+Component+" / "+Path+"\n");
            text.AppendLine("Actual accepted source endpoint = "+N(ActualSeconds)+" s; represented frequencies "+N(Points.First().Hertz)+" .. "+N(Points.Last().Hertz)+" Hz; count = "+Points.Count);
            text.AppendLine("Each frequency compares two independently evaluated local Jacobians: actual T held fixed versus retained two-way electrothermal feedback. Both use actual accepted V, independent polarization and temperature; neither rewires MAIN or computes a periodic steady state.");
            text.AppendLine("First represented interior maximum of isothermal relaxation Re(Y)/f = "+(FirstRepresentedRelaxationLossPeakHz.HasValue?N(FirstRepresentedRelaxationLossPeakHz.Value)+" Hz":"not represented"));
            text.AppendLine("That maximum is a sampled relaxation-loss indicator, not a fitted manufacturer dielectric spectrum. No peak outside this sampled range, between-sample extremum or certified relaxation time is inferred.");
            text.AppendLine("Any nondecaying frozen electrothermal homogeneous state = "+AnyNondecayingFrozenState+"; local pole signs are not a full nonlinear circuit stability certificate.");
            text.AppendLine("Hz | iso Re(Y) S | iso Im(Y) S | electrothermal Re(Y) S | electrothermal Im(Y) S | unwrapped phase deg | apparent C F | relative thermal change");
            foreach(var p in Points)
                text.AppendLine(N(p.Hertz)+" | "+N(p.Isothermal.Admittance.Real)+" | "+N(p.Isothermal.Admittance.Imaginary)+" | "+N(p.Electrothermal.Admittance.Real)+" | "+N(p.Electrothermal.Admittance.Imaginary)+" | "+N(p.UnwrappedPhaseDegrees)+" | "+(p.Electrothermal.ApparentFarads.HasValue?N(p.Electrothermal.ApparentFarads.Value):"unavailable")+" | "+(p.RelativeThermalAdmittanceChange.HasValue?N(p.RelativeThermalAdmittanceChange.Value):"unresolved zero isothermal admittance"));
            text.AppendLine("Values are peak infinitesimal phasor derivatives. Apparent Im(Y)/omega may cease to be a passive material capacitance under bias-powered thermal feedback; it must not be substituted for retained physical C or energy. Original semiconductor/coil/contact/fuse dynamics are outside this added-path local response.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,path,actual_seconds,local_hz,isothermal_real_s,isothermal_imag_s,electrothermal_real_s,electrothermal_imag_s,principal_phase_deg,unwrapped_phase_deg,apparent_farads,relative_thermal_change,both_frozen_poles_decay,scope\n");
            foreach(var p in Points)
            {
                var fields=new List<string> {Q(Component),Q(Path)};
                fields.AddRange(new[] {ActualSeconds,p.Hertz,p.Isothermal.Admittance.Real,p.Isothermal.Admittance.Imaginary,p.Electrothermal.Admittance.Real,p.Electrothermal.Admittance.Imaginary,p.PrincipalPhaseDegrees,p.UnwrappedPhaseDegrees}.Select(N));
                fields.Add(p.Electrothermal.ApparentFarads.HasValue?N(p.Electrothermal.ApparentFarads.Value):"");
                fields.Add(p.RelativeThermalAdmittanceChange.HasValue?N(p.RelativeThermalAdmittanceChange.Value):"");
                fields.Add(p.Electrothermal.FrozenHomogeneousStateDecays?"true":"false");
                fields.Add("local_added_dielectric_path_not_MAIN_rewiring");
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
