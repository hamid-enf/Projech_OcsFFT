using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IncandescentLampSample
    {
        public double Seconds { get; internal set; }
        public double Kelvin { get; internal set; }
        public double Ohms { get; internal set; }
        public double SourceVolts { get; internal set; }
        public double LampVolts { get; internal set; }
        public double Amps { get; internal set; }
        public double JouleWatts { get; internal set; }
        public double SourceResistorWatts { get; internal set; }
        public double SourceWatts { get; internal set; }
        public double RadiationWatts { get; internal set; }
        public double ConductionWatts { get; internal set; }
        public double EnthalpyJoules { get; internal set; }
        public double ThermalEquationResidualWatts { get; internal set; }
        public double CumulativeInputJoules { get; internal set; }
        public double CumulativeLossJoules { get; internal set; }
        public double EnergyResidualJoules { get; internal set; }
        public double? VisibleRadiantWatts { get; internal set; }
    }
    public sealed class IncandescentLampFixture
    {
        public IncandescentLampModel Model { get; }
        public double AmbientKelvin { get; }
        public double SourceOhms { get; }
        public double OnVolts { get; }
        public double TurnOnSeconds { get; }
        public double TurnOffSeconds { get; }
        public IncandescentLampFixture(IncandescentLampModel model,double ambientKelvin,double sourceOhms,double onVolts,double turnOnSeconds,double turnOffSeconds)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequireKelvin(ambientKelvin);
            if(!double.IsFinite(sourceOhms)||sourceOhms<.0001||sourceOhms>1e6||!double.IsFinite(onVolts)||Math.Abs(onVolts)>1000
                ||!double.IsFinite(turnOnSeconds)||!double.IsFinite(turnOffSeconds)||turnOnSeconds<0||turnOffSeconds<=turnOnSeconds||turnOffSeconds>100)
                throw new ArgumentException("Finite bounded explicit voltage-source lamp fixture required.");
            AmbientKelvin=ambientKelvin;
            SourceOhms=sourceOhms;
            OnVolts=onVolts;
            TurnOnSeconds=turnOnSeconds;
            TurnOffSeconds=turnOffSeconds;
        }
        public double Voltage(double seconds) => seconds>=TurnOnSeconds&&seconds<TurnOffSeconds?OnVolts:0;
        public IncandescentLampRun Run(double maximumStep,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(maximumStep)||maximumStep<=0||!double.IsFinite(duration)||duration<=0||duration>100||Math.Ceiling(duration/maximumStep)>12000)
                throw new ArgumentException("Positive bounded thermal step/duration with at most 12000 nominal steps required.");
            double smallestResistance=Model.Resistance(AmbientKelvin),derivative=Model.ReferenceOhms*Model.AlphaPerKelvin;
            double maximumHeatingSlope=smallestResistance>=SourceOhms?0:OnVolts*OnVolts*derivative*(SourceOhms-smallestResistance)/Math.Pow(SourceOhms+smallestResistance,3);
            if(Model.HeatCapacityJoulesPerKelvin/maximumStep<=maximumHeatingSlope)
                throw new ArgumentException("Thermal step cannot guarantee a monotone implicit heating residual for this source/filament combination; reduce step.");
            var samples=new List<IncandescentLampSample>();
            var first=Sample(0,AmbientKelvin,Voltage(0));
            first.VisibleRadiantWatts=LampSpectrum.VisibleRadiantWatts(Model,AmbientKelvin);
            samples.Add(first);
            double t=0,temperature=AmbientKelvin,input=0,loss=0;
            int count=0;
            while(t<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>12003) throw new InvalidOperationException("Lamp accepted thermal interval budget exhausted.");
                double next=Math.Min(duration,t+maximumStep);
                foreach(double edge in new[] {TurnOnSeconds,TurnOffSeconds}) if(edge>t&&edge<next) next=edge;
                double dt=next-t;
                double emf=Voltage(t+.5*dt);
                if(Math.Abs(emf/(SourceOhms+Model.Resistance(temperature)))>Model.MaximumAbsAmps)
                    throw new InvalidOperationException("Lamp interval-start current exceeds declared support, including instantaneous turn-on inrush.");
                double lo=AmbientKelvin,hi=Model.MaximumKelvin;
                if(Residual(hi,temperature,dt,emf)<0) throw new InvalidOperationException("Implicit lamp step exceeds declared maximum filament temperature; no burnout waveform is invented.");
                double solved=temperature;
                for(int iteration=0;iteration<90;iteration++)
                {
                    solved=lo+(hi-lo)*.5;
                    double residual=Residual(solved,temperature,dt,emf);
                    if(residual>0) hi=solved; else lo=solved;
                }
                var sample=Sample(next,solved,emf);
                if(Math.Abs(sample.Amps)>Model.MaximumAbsAmps) throw new InvalidOperationException("Lamp current exceeds explicit model validity boundary; no fuse/filament failure guessed.");
                sample.ThermalEquationResidualWatts=Residual(solved,temperature,dt,emf);
                input+=dt*sample.JouleWatts;
                loss+=dt*(sample.RadiationWatts+sample.ConductionWatts);
                sample.CumulativeInputJoules=input;
                sample.CumulativeLossJoules=loss;
                sample.EnergyResidualJoules=input-loss-sample.EnthalpyJoules;
                if(Math.Abs(sample.EnergyResidualJoules)>1e-12+1e-7*Math.Max(input,Math.Abs(sample.EnthalpyJoules))) throw new InvalidOperationException("Lamp accepted endpoint thermal energy balance failed.");
                samples.Add(sample);
                t=next;
                temperature=solved;
            }
            foreach(var sample in samples) sample.VisibleRadiantWatts=LampSpectrum.VisibleRadiantWatts(Model,sample.Kelvin);
            return new IncandescentLampRun(this,maximumStep,samples);
        }
        private double Residual(double temperature,double previous,double dt,double emf)
        {
            double r=Model.Resistance(temperature),i=emf/(SourceOhms+r);
            return Model.HeatCapacityJoulesPerKelvin*(temperature-previous)/dt-i*i*r+
                Model.RadiationToAmbient(temperature,AmbientKelvin)+Model.ConductionToAmbient(temperature,AmbientKelvin);
        }
        private IncandescentLampSample Sample(double time,double temperature,double emf)
        {
            double r=Model.Resistance(temperature),i=emf/(SourceOhms+r);
            return new IncandescentLampSample {
                Seconds=time,Kelvin=temperature,Ohms=r,SourceVolts=emf,LampVolts=i*r,Amps=i,JouleWatts=i*i*r,
                SourceResistorWatts=i*i*SourceOhms,SourceWatts=emf*i,RadiationWatts=Model.RadiationToAmbient(temperature,AmbientKelvin),
                ConductionWatts=Model.ConductionToAmbient(temperature,AmbientKelvin),EnthalpyJoules=Model.EnthalpyAboveAmbient(temperature,AmbientKelvin)
            };
        }
    }
    public sealed class IncandescentLampRun
    {
        public IncandescentLampFixture Fixture { get; }
        public double MaximumStepSeconds { get; }
        public IReadOnlyList<IncandescentLampSample> Samples { get; }
        internal IncandescentLampRun(IncandescentLampFixture fixture,double maximumStep,List<IncandescentLampSample> samples)
        {
            Fixture=fixture;
            MaximumStepSeconds=maximumStep;
            Samples=samples.AsReadOnly();
        }
        public IncandescentLampSample AtOrBefore(double seconds)
        {
            if(!double.IsFinite(seconds)||seconds<0||seconds>Samples.Last().Seconds) throw new ArgumentException("Lamp cursor must lie inside accepted history.");
            int low=0,high=Samples.Count-1;
            while(low<high)
            {
                int middle=(low+high+1)/2;
                if(Samples[middle].Seconds<=seconds) low=middle; else high=middle-1;
            }
            return Samples[low];
        }
        public string Csv()
        {
            var text=new StringBuilder("# Implicit BE thermal accepted endpoints; source voltage at switching boundary denotes the left-interval drive, not a new right-limit solve.\ntime_s,filament_K,ohm,source_V,lamp_V,current_A,filament_W,source_R_W,source_W,radiation_to_ambient_W,conduction_to_ambient_W,enthalpy_J,input_J,loss_J,thermal_residual_W,energy_residual_J,emitted_visible_W\n");
            foreach(var s in Samples)
                text.Append(string.Join(",",new[] {s.Seconds,s.Kelvin,s.Ohms,s.SourceVolts,s.LampVolts,s.Amps,s.JouleWatts,s.SourceResistorWatts,s.SourceWatts,
                    s.RadiationWatts,s.ConductionWatts,s.EnthalpyJoules,s.CumulativeInputJoules,s.CumulativeLossJoules,s.ThermalEquationResidualWatts,s.EnergyResidualJoules,s.VisibleRadiantWatts.Value}.Select(N))).AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return Fixture.Model.Describe()+"\nAccepted implicit-BE thermal samples "+Samples.Count+"; maximum step "+N(MaximumStepSeconds)+
                " s; peak sampled temperature "+N(Samples.Max(s=>s.Kelvin))+" K; maximum |thermal energy residual| "+N(Samples.Max(s=>Math.Abs(s.EnergyResidualJoules)))+
                " J. Source circuit KVL and electrical input=filament Joule heat+source resistor heat are algebraic at each accepted endpoint. Constant-C enthalpy equals accepted Joule input minus ambient losses. This is a connected standalone source-R/lamp fixture, not general-project nonlinear thermal stamping. Temporal refinement is still required; BE energy closure is not accuracy proof.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public static class LampSpectrum
    {
        public static double ExitancePerMetre(IncandescentLampModel model,double kelvin,double wavelengthMetres)
        {
            if(model==null||!double.IsFinite(wavelengthMetres)||wavelengthMetres<1e-9||wavelengthMetres>.01) throw new ArgumentException("Explicit valid spectral wavelength required.");
            model.RequireKelvin(kelvin);
            const double h=6.62607015e-34,c=299792458,k=1.380649e-23;
            double exponent=h*c/(wavelengthMetres*k*kelvin);
            if(exponent>700) return 0;
            return model.Emissivity*2*Math.PI*h*c*c/(Math.Pow(wavelengthMetres,5)*(Math.Exp(exponent)-1));
        }
        public static double VisibleRadiantWatts(IncandescentLampModel model,double kelvin)
        {
            const int intervals=80;
            double first=380e-9,last=780e-9,step=(last-first)/intervals,sum=0;
            for(int index=0;index<=intervals;index++)
                sum+=(index==0||index==intervals?1:index%2==0?2:4)*ExitancePerMetre(model,kelvin,first+index*step);
            return sum*step/3*model.FilamentAreaSquareMetres*model.EnvelopeTransmission;
        }
        public static string Csv(IncandescentLampModel model,double kelvin)
        {
            var text=new StringBuilder("# Gray Planck spectral radiant output after assumed envelope transmission; not photometric lumens or manufacturer spectrum.\nwavelength_nm,spectral_exitance_W_per_m2_per_m,transmitted_spectral_power_W_per_nm\n");
            for(int nm=300;nm<=2500;nm+=5)
            {
                double exitance=ExitancePerMetre(model,kelvin,nm*1e-9);
                text.Append(nm).Append(',').Append(exitance.ToString("G17",CultureInfo.InvariantCulture)).Append(',')
                    .Append((exitance*model.FilamentAreaSquareMetres*model.EnvelopeTransmission*1e-9).ToString("G17",CultureInfo.InvariantCulture)).AppendLine();
            }
            return text.ToString();
        }
    }
}
