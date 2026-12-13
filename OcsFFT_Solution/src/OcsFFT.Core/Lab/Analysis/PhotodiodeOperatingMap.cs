using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotodiodeOperatingPoint
    {
        public double Volts { get; internal set; }
        public double AnodeCurrentAmps { get; internal set; }
        public double ConductanceSiemens { get; internal set; }
        public double DeliveredElectricalWatts { get; internal set; }
        public double TransmittedOpticalWatts { get; internal set; }
        public double PhotocurrentAmps { get; internal set; }
        public double CollectionScale { get; internal set; }
        public double? ConversionFraction { get; internal set; }
        public double? DifferentialFarads { get; internal set; }
        public double? ChargeCoulombs { get; internal set; }
        public double? FieldEnergyJoules { get; internal set; }
    }
    public sealed class PhotodiodeSpectralReadback
    {
        public double WavelengthMetres { get; internal set; }
        public double PhotonEnergyJoules { get; internal set; }
        public double TransmittedWatts { get; internal set; }
        public double IncidentPhotonRate { get; internal set; }
        public double CollectedElectronRate { get; internal set; }
        public double ResponsivityAmpsPerWatt { get; internal set; }
        public double CurrentAmps { get; internal set; }
        public double CurrentDerivativePerIrradiance { get; internal set; }
        public double CurrentDerivativePerEfficiency { get; internal set; }
        public double CurrentDerivativePerTransmission { get; internal set; }
        public double CurrentDerivativePerArea { get; internal set; }
        public double? CurrentDerivativePerIncidenceRadian { get; internal set; }
    }
    public sealed class PhotodiodeOperatingMap
    {
        public IReadOnlyList<PhotodiodeOperatingPoint> Points { get; }
        public IReadOnlyList<PhotodiodeSpectralReadback> Spectrum { get; }
        public double TemperatureKelvin { get; }
        public double ShortCircuitCurrentAmps { get; }
        public double? OpenCircuitVolts { get; }
        public PhotodiodeOperatingPoint MaximumPower { get; }
        public double? FillFactor { get; }
        public string OpticalDescription { get; }
        public bool HasReverseStorage { get; }
        private readonly PartValue _value;
        private readonly DiodeModel _model;
        private readonly PhotodiodeIlluminationModel _optical;
        private PhotodiodeOperatingMap(PartTemplate template,PartValue value,double temperature,double minimum,double maximum,int count,CancellationToken cancellation)
        {
            if(value?.Junction?.Illumination==null||template==null)
                throw new ArgumentException("Optical operating map needs an explicit photodiode spectral model.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum||count<3||count>2049)
                throw new ArgumentException("Finite ordered voltage interval and 3 .. 2049 samples required.");
            _value=value;
            _optical=value.Junction.Illumination;
            _optical.ValidatePackage(template.Definition.Value,template.Footprint);
            value.Junction.CheckVoltage(minimum);
            value.Junction.CheckVoltage(maximum);
            HasReverseStorage=value.Junction.Depletion!=null;
            if(HasReverseStorage)
            {
                value.Junction.Depletion.ValidateState(minimum);
                value.Junction.Depletion.ValidateState(maximum);
            }
            _model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,temperature,extension:value.Junction);
            TemperatureKelvin=temperature;
            OpticalDescription=_optical.Describe();
            Spectrum=SpectralRows(_optical).AsReadOnly();
            var points=new List<PhotodiodeOperatingPoint>();
            for(int i=0;i<count;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double voltage=i==count-1?maximum:minimum+(maximum-minimum)*i/(count-1);
                points.Add(Evaluate(voltage));
            }
            Points=points.AsReadOnly();
            ShortCircuitCurrentAmps=_model.Current(0,out _);
            if(!HasReverseStorage)
            {
                OpenCircuitVolts=FindOpenCircuit(cancellation);
                if(OpenCircuitVolts.HasValue)
                {
                    MaximumPower=FindMaximumPower(OpenCircuitVolts.Value,cancellation);
                    double denominator=OpenCircuitVolts.Value*Math.Abs(ShortCircuitCurrentAmps);
                    if(denominator>0) FillFactor=MaximumPower.DeliveredElectricalWatts/denominator;
                }
            }
        }
        public static PhotodiodeOperatingMap Create(PartTemplate template,PartValue value,double temperature,double minimum,double maximum,int count=201,CancellationToken cancellation=default(CancellationToken))
        {
            return new PhotodiodeOperatingMap(template,value,temperature,minimum,maximum,count,cancellation);
        }
        private PhotodiodeOperatingPoint Evaluate(double voltage)
        {
            _model.CheckValidity(voltage);
            double current=_model.Current(voltage,out double conductance);
            double power=-voltage*current;
            double transmitted=_optical.TotalTransmittedPower();
            var row=new PhotodiodeOperatingPoint
            {
                Volts=voltage,
                AnodeCurrentAmps=current,
                ConductanceSiemens=conductance,
                DeliveredElectricalWatts=power,
                TransmittedOpticalWatts=transmitted,
                PhotocurrentAmps=_optical.TotalPhotocurrent(),
                CollectionScale=1,
                ConversionFraction=transmitted>0&&power>=0?(double?)(power/transmitted):null
            };
            var storage=_value.Junction.Depletion;
            if(storage!=null)
            {
                double nominal=storage.ZeroBiasCapacitance.Typ;
                row.DifferentialFarads=storage.Differential(nominal,voltage);
                row.ChargeCoulombs=storage.Charge(nominal,voltage);
                row.FieldEnergyJoules=storage.Energy(nominal,voltage);
            }
            return row;
        }
        private double? FindOpenCircuit(CancellationToken cancellation)
        {
            double low=0;
            double high=_value.Junction.MaximumVoltage.Typ;
            if(_model.Current(low,out _)>=0) return 0;
            if(_model.Current(high,out _)<0) return null;
            for(int i=0;i<100;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double middle=low+(high-low)*.5;
                if(_model.Current(middle,out _)<0) low=middle; else high=middle;
            }
            double result=low+(high-low)*.5;
            _model.CheckValidity(result);
            return result;
        }
        private PhotodiodeOperatingPoint FindMaximumPower(double openCircuit,CancellationToken cancellation)
        {
            if(openCircuit==0) return Evaluate(0);
            double low=0;
            double high=openCircuit;
            // d(-V I)/dV = -(I+Vg). This monotone junction has one
            // positive-power maximum between Isc and Voc, even with Rs.
            for(int i=0;i<100;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double voltage=low+(high-low)*.5;
                double current=_model.Current(voltage,out double conductance);
                if(current+voltage*conductance<0) low=voltage; else high=voltage;
            }
            return Evaluate(low+(high-low)*.5);
        }
        private static List<PhotodiodeSpectralReadback> SpectralRows(PhotodiodeIlluminationModel model)
        {
            var rows=new List<PhotodiodeSpectralReadback>();
            foreach(var line in model.Lines)
            {
                double wavelength=line.Wavelength.Typ;
                double energy=PhotodiodeIlluminationModel.Planck*PhotodiodeIlluminationModel.SpeedOfLight/wavelength;
                double e=line.Irradiance.Typ;
                double area=model.ActiveArea.Typ;
                double projection=model.FrontProjection;
                double t=line.Transmission.Typ;
                double qe=line.QuantumEfficiency.Typ;
                double unit=PhotodiodeIlluminationModel.ElectronCharge/energy;
                double watts=model.TransmittedPower(line);
                double current=watts*model.Responsivity(line);
                rows.Add(new PhotodiodeSpectralReadback
                {
                    WavelengthMetres=wavelength,
                    PhotonEnergyJoules=energy,
                    TransmittedWatts=watts,
                    IncidentPhotonRate=watts/energy,
                    CollectedElectronRate=current/PhotodiodeIlluminationModel.ElectronCharge,
                    ResponsivityAmpsPerWatt=model.Responsivity(line),
                    CurrentAmps=current,
                    CurrentDerivativePerIrradiance=area*projection*t*qe*unit,
                    CurrentDerivativePerEfficiency=e*area*projection*t*unit,
                    CurrentDerivativePerTransmission=e*area*projection*qe*unit,
                    CurrentDerivativePerArea=e*projection*t*qe*unit,
                    CurrentDerivativePerIncidenceRadian=model.IncidenceAngle.Typ==Math.PI/2?(double?)null:model.IncidenceAngle.Typ>Math.PI/2?0:-e*area*Math.Sin(model.IncidenceAngle.Typ)*t*qe*unit
                });
            }
            return rows;
        }
        public string Describe()
        {
            var text=new StringBuilder(OpticalDescription);
            text.AppendLine("IMPOSED DC OPERATING MAP — NOT A CIRCUIT SOLUTION OR ACCEPTED TRAJECTORY");
            text.Append("Temperature ").Append(N(TemperatureKelvin)).Append(" K; Isc (anode current) ").Append(N(ShortCircuitCurrentAmps)).AppendLine(" A");
            if(HasReverseStorage)
                text.AppendLine("Reverse collection with explicit depletion Q(V). Forward photovoltaic optimization is deliberately not evaluated for this reverse-only storage model.");
            else
            {
                text.Append("Voc ").Append(OpenCircuitVolts.HasValue?N(OpenCircuitVolts.Value):"not bracketed inside declared terminal interval").AppendLine(" V");
                if(MaximumPower!=null)
                    text.Append("Maximum imposed DC photovoltaic output ").Append(N(MaximumPower.DeliveredElectricalWatts)).Append(" W at ").Append(N(MaximumPower.Volts)).Append(" V; fill factor ")
                        .AppendLine(FillFactor.HasValue?N(FillFactor.Value):"undefined for zero irradiance");
            }
            text.AppendLine("At the front/back grazing boundary the angle derivative is undefined and is left blank, not fabricated as a zero sensitivity.");
            text.AppendLine("Net generated power is checked against transmitted optical power. This inequality is not a complete energy/heat balance. Bias-source power in reverse operation is not attributed to the incident photons. No noise spectrum, optical modulation bandwidth, thermal rise, load matching circuit or safe-operating rating is inferred.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("# imposed DC map, not accepted circuit data\nvoltage_V,anode_current_A,conductance_S,delivered_electrical_W,transmitted_optical_W,photocurrent_A,conversion_fraction,Cdiff_F,Q_C,field_energy_J\n");
            foreach(var p in Points)
            {
                text.Append(N(p.Volts)).Append(',').Append(N(p.AnodeCurrentAmps)).Append(',').Append(N(p.ConductanceSiemens)).Append(',')
                    .Append(N(p.DeliveredElectricalWatts)).Append(',').Append(N(p.TransmittedOpticalWatts)).Append(',').Append(N(p.PhotocurrentAmps)).Append(',')
                    .Append(Optional(p.ConversionFraction)).Append(',').Append(Optional(p.DifferentialFarads)).Append(',').Append(Optional(p.ChargeCoulombs)).Append(',').Append(Optional(p.FieldEnergyJoules)).AppendLine();
            }
            return text.ToString();
        }
        public string SpectrumCsv()
        {
            var text=new StringBuilder("# supplied discrete spectral lines, no interpolation\nwavelength_m,photon_energy_J,transmitted_W,photon_rate_per_s,electron_rate_per_s,responsivity_A_per_W,photocurrent_A,dI_dE_A_per_W_m2,dI_dQE_A,dI_dT_A,dI_dArea_A_per_m2,dI_dAngle_A_per_rad\n");
            foreach(var p in Spectrum)
            {
                text.Append(N(p.WavelengthMetres)).Append(',').Append(N(p.PhotonEnergyJoules)).Append(',').Append(N(p.TransmittedWatts)).Append(',')
                    .Append(N(p.IncidentPhotonRate)).Append(',').Append(N(p.CollectedElectronRate)).Append(',').Append(N(p.ResponsivityAmpsPerWatt)).Append(',')
                    .Append(N(p.CurrentAmps)).Append(',').Append(N(p.CurrentDerivativePerIrradiance)).Append(',').Append(N(p.CurrentDerivativePerEfficiency)).Append(',')
                    .Append(N(p.CurrentDerivativePerTransmission)).Append(',').Append(N(p.CurrentDerivativePerArea)).Append(',').Append(Optional(p.CurrentDerivativePerIncidenceRadian)).AppendLine();
            }
            return text.ToString();
        }
        private static string Optional(double? value)
        {
            return value.HasValue?N(value.Value):"";
        }
        private static string N(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite optical map output refused.");
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
