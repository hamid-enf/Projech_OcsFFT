using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class IncandescentLampModel
    {
        public string Id { get; }
        public double ReferenceOhms { get; }
        public double ReferenceKelvin { get; }
        public double AlphaPerKelvin { get; }
        public double HeatCapacityJoulesPerKelvin { get; }
        public double ConductionWattsPerKelvin { get; }
        public double FilamentAreaSquareMetres { get; }
        public double Emissivity { get; }
        public double MinimumKelvin { get; }
        public double MaximumKelvin { get; }
        public double MaximumAbsAmps { get; }
        public double EnvelopeTransmission { get; }
        public Provenance Provenance { get; }
        public IncandescentLampModel(string id,double referenceOhms,double referenceKelvin,double alpha,double heatCapacity,double conduction,double area,double emissivity,
            double minimumKelvin,double maximumKelvin,double maximumAbsAmps,double transmission,Provenance provenance)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||string.IsNullOrWhiteSpace(provenance?.Reference)) throw new ArgumentException("Attributed incandescent filament model required.");
            Bound(referenceOhms,.001,1e6);
            Bound(referenceKelvin,100,1000);
            Bound(alpha,0,.02);
            Bound(heatCapacity,1e-9,100);
            Bound(conduction,0,100);
            Bound(area,1e-12,1);
            Bound(emissivity,.001,1);
            Bound(minimumKelvin,100,1000);
            Bound(maximumKelvin,minimumKelvin+1,5000);
            Bound(maximumAbsAmps,1e-6,100);
            Bound(transmission,0,1);
            if(1+alpha*(minimumKelvin-referenceKelvin)<=0) throw new ArgumentException("Filament R(T) must stay positive over its entire declared temperature range.");
            Id=id;
            ReferenceOhms=referenceOhms;
            ReferenceKelvin=referenceKelvin;
            AlphaPerKelvin=alpha;
            HeatCapacityJoulesPerKelvin=heatCapacity;
            ConductionWattsPerKelvin=conduction;
            FilamentAreaSquareMetres=area;
            Emissivity=emissivity;
            MinimumKelvin=minimumKelvin;
            MaximumKelvin=maximumKelvin;
            MaximumAbsAmps=maximumAbsAmps;
            EnvelopeTransmission=transmission;
            Provenance=provenance;
        }
        private static void Bound(double value,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded filament coefficient required.");
        }
        public void RequireKelvin(double temperature)
        {
            if(!double.IsFinite(temperature)||temperature<MinimumKelvin||temperature>MaximumKelvin) throw new ArgumentException("Filament state lies outside explicitly supported isothermal-material temperature range.");
        }
        public double Resistance(double temperature)
        {
            RequireKelvin(temperature);
            return ReferenceOhms*(1+AlphaPerKelvin*(temperature-ReferenceKelvin));
        }
        public double RadiationToAmbient(double temperature,double ambientKelvin)
        {
            RequireKelvin(temperature);
            RequireKelvin(ambientKelvin);
            return Emissivity*5.670374419e-8*FilamentAreaSquareMetres*(Math.Pow(temperature,4)-Math.Pow(ambientKelvin,4));
        }
        public double ConductionToAmbient(double temperature,double ambientKelvin)
        {
            RequireKelvin(temperature);
            RequireKelvin(ambientKelvin);
            return ConductionWattsPerKelvin*(temperature-ambientKelvin);
        }
        public double EnthalpyAboveAmbient(double temperature,double ambientKelvin)
        {
            RequireKelvin(temperature);
            RequireKelvin(ambientKelvin);
            return HeatCapacityJoulesPerKelvin*(temperature-ambientKelvin);
        }
        public static IncandescentLampModel Educational()
        {
            return new IncandescentLampModel("lamp.incandescent.educational",2,293.15,.004,2e-5,2e-5,2e-6,.35,250,3500,2,.9,
                new Provenance(SourceKind.UserDefined,"Educational constant-C thermal filament with imposed linear R(T), gray emissivity and conductive loss; not manufacturer tungsten calibration or lamp rating"));
        }
        public string Describe()
        {
            return Id+": filament R(T)=Rref*[1+alpha*(T−Tref)]; constant heat capacity; gray radiation sigma*epsilon*A*(T^4−Tamb^4) plus linear support conduction. "+
                "Temperature boundary ["+MinimumKelvin+", "+MaximumKelvin+"] K; absolute current boundary "+MaximumAbsAmps+" A. No gas convection, detailed tungsten resistivity, evaporation, inrush failure, filament mechanics, envelope heating or life prediction. "+Provenance;
        }
    }
    public sealed class LampPackage
    {
        public string Id { get; }
        public double BulbRadius { get; }
        public double BulbHeight { get; }
        public double BaseRadius { get; }
        public double BaseHeight { get; }
        public double FilamentSpan { get; }
        public double FilamentCoilRadius { get; }
        public double WireRadius { get; }
        public int DisplayCoilTurns { get; }
        public Provenance Provenance { get; }
        public LampPackage(string id,double bulbRadius,double bulbHeight,double baseRadius,double baseHeight,double filamentSpan,double coilRadius,double wireRadius,int displayTurns,Provenance provenance)
        {
            var dimensions=new[] {bulbRadius,bulbHeight,baseRadius,baseHeight,filamentSpan,coilRadius,wireRadius};
            if(string.IsNullOrWhiteSpace(id)||dimensions.Any(v=>!double.IsFinite(v)||v<=0||v>.5)||baseRadius>=bulbRadius||filamentSpan>=2*bulbRadius
                ||coilRadius>=bulbRadius*.5||wireRadius>=coilRadius*.3||displayTurns<1||displayTurns>32||string.IsNullOrWhiteSpace(provenance?.Reference))
                throw new ArgumentException("Independent bounded lamp package/filament display dimensions required.");
            Id=id;
            BulbRadius=bulbRadius;
            BulbHeight=bulbHeight;
            BaseRadius=baseRadius;
            BaseHeight=baseHeight;
            FilamentSpan=filamentSpan;
            FilamentCoilRadius=coilRadius;
            WireRadius=wireRadius;
            DisplayCoilTurns=displayTurns;
            Provenance=provenance;
        }
        public static LampPackage Educational()
        {
            return new LampPackage("LAMP-BULB-EDU",.005,.014,.003,.005,.005,.0005,.00006,12,
                new Provenance(SourceKind.UserDefined,"Representative lamp envelope, base and display filament; no manufacturer CAD or actual winding-turn qualification"));
        }
    }
}
