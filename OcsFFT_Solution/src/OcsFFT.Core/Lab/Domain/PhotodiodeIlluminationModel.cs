using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class PhotodiodeSpectralLine
    {
        public ParameterSpec Wavelength { get; }
        public ParameterSpec Irradiance { get; }
        public ParameterSpec QuantumEfficiency { get; }
        public ParameterSpec Transmission { get; }
        public IEnumerable<ParameterSpec> Parameters => new[] {Wavelength,Irradiance,QuantumEfficiency,Transmission};
        public PhotodiodeSpectralLine(ParameterSpec wavelength,ParameterSpec irradiance,ParameterSpec quantumEfficiency,ParameterSpec transmission)
        {
            PhotodiodeIlluminationModel.Check(wavelength,"wavelength","m",1e-7,3e-6);
            PhotodiodeIlluminationModel.Check(irradiance,"irradiance","W/m2",0,1e5);
            PhotodiodeIlluminationModel.Check(quantumEfficiency,"quantumEfficiency","1",0,1);
            PhotodiodeIlluminationModel.Check(transmission,"transmission","1",0,1);
            Wavelength=wavelength; Irradiance=irradiance; QuantumEfficiency=quantumEfficiency; Transmission=transmission;
        }
    }
    /// <summary>Prescribed stationary collimated spectral lines, not a lux
    /// conversion, ray tracer, calibrated spectral interpolation or actuator.</summary>
    public sealed class PhotodiodeIlluminationModel
    {
        public const double Planck=6.62607015e-34;
        public const double SpeedOfLight=299792458;
        public const double ElectronCharge=1.602176634e-19;
        public const string Definition="diode.photodiode.educational";
        public const int MaximumLines=32;
        public ParameterSpec ActiveArea { get; }
        public ParameterSpec IncidenceAngle { get; }
        public ParameterSpec AzimuthAngle { get; }
        public ParameterSpec MaximumPhotocurrent { get; }
        public ParameterSpec MaximumFrequency { get; }
        public IReadOnlyList<PhotodiodeSpectralLine> Lines { get; }
        public IEnumerable<ParameterSpec> GeometryParameters => new[] {ActiveArea,IncidenceAngle,AzimuthAngle,MaximumPhotocurrent,MaximumFrequency};
        public IEnumerable<ParameterSpec> Parameters
        {
            get { foreach(var p in GeometryParameters) yield return p; foreach(var line in Lines) foreach(var p in line.Parameters) yield return p; }
        }
        public double FrontProjection => IncidenceAngle.Typ>=Math.PI/2?0:Math.Cos(IncidenceAngle.Typ);
        public double ApertureRadiusMetres => Math.Sqrt(ActiveArea.Typ/Math.PI);
        public PhotodiodeIlluminationModel(ParameterSpec area,ParameterSpec incidence,ParameterSpec azimuth,ParameterSpec maximumCurrent,ParameterSpec maximumFrequency,IEnumerable<PhotodiodeSpectralLine> lines)
        {
            Check(area,"activeArea","m2",1e-12,1e-3); Check(incidence,"incidenceAngle","rad",0,Math.PI);
            Check(azimuth,"azimuthAngle","rad",0,2*Math.PI); Check(maximumCurrent,"maximumPhotocurrent","A",1e-15,1);
            Check(maximumFrequency,"maximumFrequency","Hz",1,1e12);
            if(lines==null) throw new ArgumentNullException(nameof(lines));
            var list=new List<PhotodiodeSpectralLine>(); var wavelengths=new HashSet<double>();
            foreach(var line in lines)
            {
                if(line==null||list.Count>=MaximumLines||!wavelengths.Add(line.Wavelength.Typ))
                    throw new ArgumentException("Optical spectrum requires 1 .. 32 nonnull unique wavelengths. Combine coincident lines explicitly.");
                list.Add(line);
            }
            if(list.Count==0) throw new ArgumentException("Keep at least one explicit spectral line, even for a dark zero-irradiance setting.");
            ActiveArea=area; IncidenceAngle=incidence; AzimuthAngle=azimuth;
            MaximumPhotocurrent=maximumCurrent; MaximumFrequency=maximumFrequency; Lines=list.AsReadOnly();
            if(TotalPhotocurrent()>MaximumPhotocurrent.Typ) throw new ArgumentException("Collected photocurrent exceeds the explicit linear-collection ceiling; saturation is not extrapolated.");
        }
        internal static void Check(ParameterSpec p,string name,string unit,double minimum,double maximum)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ||p.Typ<minimum||p.Typ>maximum)
                throw new ArgumentException("Exact attributed finite optical setting in explicit SI bounds required: "+name);
            if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Optical setting is outside attributed value validity: "+name);
        }
        public double Responsivity(PhotodiodeSpectralLine line)
        { return ElectronCharge*line.Wavelength.Typ/(Planck*SpeedOfLight)*line.QuantumEfficiency.Typ; }
        public double TransmittedPower(PhotodiodeSpectralLine line)
        { return line.Irradiance.Typ*ActiveArea.Typ*FrontProjection*line.Transmission.Typ; }
        public double TotalPhotocurrent()
        {
            double total=0;
            foreach(var line in Lines) total+=TransmittedPower(line)*Responsivity(line);
            if(!double.IsFinite(total)||total<0) throw new ArgumentException("Nonfinite/negative spectral collection arithmetic.");
            return total;
        }
        public double TotalTransmittedPower()
        {
            double total=0; foreach(var line in Lines) total+=TransmittedPower(line);
            if(!double.IsFinite(total)||total<0) throw new ArgumentException("Nonfinite/negative transmitted optical power.");
            return total;
        }
        public ParameterSpec Photocurrent()
        {
            return ParameterSpec.Exact("Iphoto","A",TotalPhotocurrent(),new Provenance(SourceKind.UserDefined,
                "Computed stationary spectral photocurrent: sum(E * area * front cosine * transmission * QE * q * wavelength / (h*c))",
                "All geometry and spectral input attribution retained separately; deterministic settings are not manufacturer zero-uncertainty data."));
        }
        public void RequirePhotocurrent(ParameterSpec p)
        {
            double expected=TotalPhotocurrent();
            if(p==null||p.Name!="Iphoto"||p.Unit!="A"||p.Min!=expected||p.Typ!=expected||p.Max!=expected)
                throw new ArgumentException("Spectral geometry owns photocurrent. Edit irradiance/QE/transmission/area/angle, not an unrelated imposed current.");
        }
        public void ValidatePackage(string definition,PartFootprint footprint)
        {
            if(definition!=Definition||footprint==null||footprint.Style!=FootprintStyle.PhotodiodeWindow
                ||2*ApertureRadiusMetres>Math.Min(footprint.BodyLengthM,footprint.BodyWidthM)*.7)
                throw new ArgumentException("Optical collection needs the supported photodiode window and an active circular aperture that fits its declared body; no resizing or phantom terminals.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>MaximumFrequency.Typ)
                throw new InvalidOperationException("Photodiode electrical use exceeds its explicit owner-declared frequency ceiling; no transit bandwidth is inferred.");
            foreach(var p in Parameters)
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)||frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Optical setting is outside its separate attributed value/frequency interval.");
        }
        public void CheckConductionPower(double voltage,double anodeToCathodeCurrent)
        {
            double delivered=-voltage*anodeToCathodeCurrent;
            if(!double.IsFinite(delivered)||delivered>TotalTransmittedPower()*(1+1e-10)+1e-24)
                throw new InvalidOperationException("This static diode/illumination fit would deliver more net photovoltaic electrical power than its transmitted optical input. No hidden optical energy or clipping is inserted.");
        }
        public PhotodiodeIlluminationModel AtIrradianceScale(double scale,Provenance provenance)
        {
            if(!double.IsFinite(scale)||scale<0||scale>1e6) throw new ArgumentException("Finite explicit optical intensity scale in 0 .. 1e6 required.");
            var lines=new List<PhotodiodeSpectralLine>();
            foreach(var line in Lines) lines.Add(new PhotodiodeSpectralLine(line.Wavelength,
                ParameterSpec.Exact("irradiance","W/m2",line.Irradiance.Typ*scale,provenance),line.QuantumEfficiency,line.Transmission));
            return new PhotodiodeIlluminationModel(ActiveArea,IncidenceAngle,AzimuthAngle,MaximumPhotocurrent,MaximumFrequency,lines);
        }
        public static PhotodiodeIlluminationModel Educational()
        {
            var p=new Provenance(SourceKind.Estimated,"Explicit generic photodiode optical settings; not measured spectral sensitivity, manufacturer geometry or an optical calibration",null,100);
            return new PhotodiodeIlluminationModel(ParameterSpec.Exact("activeArea","m2",1e-6,p),ParameterSpec.Exact("incidenceAngle","rad",0,p),
                ParameterSpec.Exact("azimuthAngle","rad",0,p),ParameterSpec.Exact("maximumPhotocurrent","A",.001,p),ParameterSpec.Exact("maximumFrequency","Hz",1e6,p),
                new[] {new PhotodiodeSpectralLine(ParameterSpec.Exact("wavelength","m",850e-9,p),ParameterSpec.Exact("irradiance","W/m2",0,p),
                    ParameterSpec.Exact("quantumEfficiency","1",.7,p),ParameterSpec.Exact("transmission","1",.9,p))});
        }
        public string Describe()
        {
            var text=new StringBuilder("PRESCRIBED STATIONARY SPECTRAL PHOTODIODE COLLECTION\n");
            text.Append("Active area ").Append(N(ActiveArea.Typ)).Append(" m2; aperture radius ").Append(N(ApertureRadiusMetres)).AppendLine(" m");
            text.Append("Incidence ").Append(N(IncidenceAngle.Typ)).Append(" rad; package-relative azimuth ").Append(N(AzimuthAngle.Typ)).Append(" rad; front projected fraction ").AppendLine(N(FrontProjection));
            foreach(var line in Lines) text.Append("Line ").Append(N(line.Wavelength.Typ*1e9)).Append(" nm; irradiance ").Append(N(line.Irradiance.Typ)).Append(" W/m2; QE ")
                .Append(N(line.QuantumEfficiency.Typ)).Append("; transmission ").Append(N(line.Transmission.Typ)).Append("; collected ").Append(N(TransmittedPower(line)*Responsivity(line))).AppendLine(" A");
            text.Append("Transmitted input ").Append(N(TotalTransmittedPower())).Append(" W; computed photocurrent ").Append(N(TotalPhotocurrent())).AppendLine(" A cathode to anode");
            text.AppendLine("Irradiance is defined on a plane normal to each collimated line, before the window. All lines share the explicit direction. Back-face incidence collects zero by the front-only geometry law. Transmission and QE are distinct supplied fractions; QE <= 1 excludes avalanche/photoconductive gain. No lux conversion, spectral interpolation, spatial ray tracing, optical transit delay, saturation law, temperature response, heat model or manufacturer spectrum is invented.");
            text.AppendLine("Incident illumination is fixed during a run. Electrical AC holds it fixed and uses the illuminated DC bias; no optical modulation or photon waveform is synthesized. Changing settings resets electrical initialization. Optional reverse depletion storage and forward photovoltaic DC are distinct supported modes, not inferred injection/recovery physics.");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
