using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerDerivativeRow
    {
        public string Quantity { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Numerical { get; }
        public double Probe { get; }
        public string DifferenceKind { get; }
        public double Difference => Numerical-Analytic;
        public double RelativeDifference => Math.Abs(Difference)/Math.Max(1e-30,Math.Max(Math.Abs(Numerical),Math.Abs(Analytic)));
        internal OpticalCouplerDerivativeRow(string quantity,string unit,double analytic,double numerical,double probe,string kind)
        {
            Quantity=quantity;
            Unit=unit;
            Analytic=analytic;
            Numerical=numerical;
            Probe=probe;
            DifferenceKind=kind;
        }
    }
    public sealed class OpticalCouplerDerivativeReview
    {
        public string Component { get; }
        public int Endpoint { get; }
        public IReadOnlyList<OpticalCouplerDerivativeRow> Rows { get; }
        public OpticalCouplerDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint,double junctionProbeVolts,double opticalProbeJoules)
        {
            if(!double.IsFinite(junctionProbeVolts)||junctionProbeVolts<=0||!double.IsFinite(opticalProbeJoules)||opticalProbeJoules<=0) throw new ArgumentException("Explicit positive finite dimensioned derivative probes required.");
            var actual=new OpticalCouplerInterval(run,component,endpoint);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.OpticalCoupler;
            double junction=actual.JunctionVolts,led=actual.LedKelvin,detector=actual.DetectorKelvin,u=actual.OpticalEnergy;
            if(junction-junctionProbeVolts<m.V("minimumJunctionVolts")||junction+junctionProbeVolts>Math.Min(m.V("maximumJunctionVolts"),40*m.ThermalVolts(led))) throw new ArgumentException("Requested full junction derivative stencil exceeds accepted exponential/voltage support; probe is not silently clipped.");
            if(u+opticalProbeJoules>m.V("maximumOpticalJoules")) throw new ArgumentException("Requested optical derivative stencil exceeds reservoir support.");
            Component=component;
            Endpoint=endpoint;
            double leftI=m.JunctionCurrent(junction-junctionProbeVolts,led),rightI=m.JunctionCurrent(junction+junctionProbeVolts,led);
            double gj=(rightI-leftI)/(2*junctionProbeVolts),seriesReduction=1/(1+m.V("ledSeriesOhms")*gj);
            double numericalTerminal=gj*seriesReduction;
            double numericalEmission=(m.EmittedWatts(junction+junctionProbeVolts,led)-m.EmittedWatts(junction-junctionProbeVolts,led))/(2*junctionProbeVolts)*seriesReduction;
            var analytic=new OpticalCouplerLocalResponse(run,component,endpoint,1000);
            bool central=u>=opticalProbeJoules;
            double numericalPhoto=central?
                (m.OutputSiemens(u+opticalProbeJoules,detector)-m.OutputSiemens(u-opticalProbeJoules,detector))/(2*opticalProbeJoules):
                (m.OutputSiemens(u+opticalProbeJoules,detector)-m.OutputSiemens(u,detector))/opticalProbeJoules;
            double temperatureProbe=.001;
            if(led-temperatureProbe<m.V("minimumKelvin")||led+temperatureProbe>m.V("maximumKelvin")) throw new ArgumentException("Separate thermal-current derivative stencil exceeds actual die support.");
            double numericalThermal=(m.JunctionCurrent(junction,led+temperatureProbe)-m.JunctionCurrent(junction,led-temperatureProbe))/(2*temperatureProbe);
            double thermal=m.ThermalVolts(led),is0=m.SaturationCurrent(led),x=junction/thermal;
            double saturationSlope=is0*(3/led+m.V("activationKelvin")/(led*led));
            double analyticThermal=saturationSlope*(Math.Exp(x)-1)-is0*Math.Exp(x)*x/led;
            Rows=Array.AsReadOnly(new[] {
                new OpticalCouplerDerivativeRow("LED terminal incremental conductance","S",analytic.LedIncrementalSiemens,numericalTerminal,junctionProbeVolts,"central junction voltage then actual series reduction"),
                new OpticalCouplerDerivativeRow("emitted optical power / terminal voltage","W/V",analytic.EmissionDerivative,numericalEmission,junctionProbeVolts,"central junction voltage then actual series reduction"),
                new OpticalCouplerDerivativeRow("detector conductance / optical energy","S/J",analytic.ConductancePerOpticalJoule,numericalPhoto,opticalProbeJoules,central?"central optical energy":"forward optical energy at lower boundary"),
                new OpticalCouplerDerivativeRow("junction current / LED kelvin at fixed junction volts","A/K",analyticThermal,numericalThermal,temperatureProbe,"central fixed-junction thermal probe")
            });
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" SEPARATE local derivative witness at actual endpoint #"+Endpoint+"\n");
            foreach(var row in Rows)
                text.AppendLine(row.Quantity+" ["+row.Unit+"] | analytic "+N(row.Analytic)+" | finite difference "+N(row.Numerical)+" | difference "+N(row.Difference)+" | relative "+N(row.RelativeDifference)+" | explicit probe "+N(row.Probe)+" | "+row.DifferenceKind);
            text.AppendLine("This is a separate local coefficient comparison, not a time-domain perturbation solve. Die temperatures, optical inventory or junction voltage are held fixed as stated per row. Analytic slopes are compared with independently sampled constitutive functions, including actual internal series-R reduction. One-sided optical differences near zero have different truncation error than central differences. Probe-size dependence, cancellation, and saturation can dominate relative error; no unrequested tolerance is silently declared a pass. The thermal slope is reported but is NOT added to the fixed-temperature frequency-response matrix. No hardware or manufacturer validation is implied.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("quantity,unit,analytic,numerical,difference,relative_difference,probe,stencil\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",Q(row.Quantity),row.Unit,N(row.Analytic),N(row.Numerical),N(row.Difference),N(row.RelativeDifference),N(row.Probe),Q(row.DifferenceKind)));
            return text.ToString();
        }
    }
}
