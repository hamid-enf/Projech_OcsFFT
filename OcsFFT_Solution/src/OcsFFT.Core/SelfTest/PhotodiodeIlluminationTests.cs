using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class PhotodiodeIlluminationTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic optical fixture, not a manufacturer response curve");
        private static ParameterSpec P(string name,string unit,double value)
        {
            return ParameterSpec.Exact(name,unit,value,Fixture);
        }
        private static PhotodiodeSpectralLine Line(double wavelength,double irradiance,double qe,double transmission)
        {
            return new PhotodiodeSpectralLine(P("wavelength","m",wavelength),P("irradiance","W/m2",irradiance),
                P("quantumEfficiency","1",qe),P("transmission","1",transmission));
        }
        private static PhotodiodeIlluminationModel Optical(double angle=0,double area=1e-6)
        {
            return new PhotodiodeIlluminationModel(P("activeArea","m2",area),P("incidenceAngle","rad",angle),P("azimuthAngle","rad",0),
                P("maximumPhotocurrent","A",.01),P("maximumFrequency","Hz",1e6),new[] {Line(850e-9,10,.7,.9),Line(650e-9,4,.5,.8)});
        }
        public static void Run()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId(PhotodiodeIlluminationModel.Definition));
            var initial=template.NewValue();
            SelfTestHost.Check(initial.Junction.Illumination!=null&&!initial.Junction.HasOpticalDrive,"new photodiode explicitly retains dark spectral settings instead of inferring light from scene color");
            var optical=Optical();
            optical.ValidatePackage(template.Definition.Value,template.Footprint);
            double first=10e-6*.9*.7*PhotodiodeIlluminationModel.ElectronCharge*850e-9/(PhotodiodeIlluminationModel.Planck*PhotodiodeIlluminationModel.SpeedOfLight);
            double second=4e-6*.8*.5*PhotodiodeIlluminationModel.ElectronCharge*650e-9/(PhotodiodeIlluminationModel.Planck*PhotodiodeIlluminationModel.SpeedOfLight);
            Close(optical.TotalPhotocurrent(),first+second,1e-13,"sum of independent supplied spectral lines gives explicit photocurrent");
            Close(optical.TotalTransmittedPower(),12.2e-6,1e-13,"window transmission applied once before QE");
            Close(Optical(Math.PI/3).TotalPhotocurrent(),optical.TotalPhotocurrent()*.5,1e-13,"front cosine projection halves optical collection at sixty degrees");
            Close(Optical(Math.PI/2).TotalPhotocurrent(),0,0,"grazing incidence collects exact zero rather than cosine roundoff photons");
            Close(Optical(Math.PI).TotalTransmittedPower(),0,0,"back incidence does not invent negative optical power");
            Close(Optical(0,2e-6).TotalPhotocurrent(),2*optical.TotalPhotocurrent(),1e-13,"active area determines current without using exterior body area");
            Close(optical.AtIrradianceScale(2,Fixture).TotalPhotocurrent(),2*optical.TotalPhotocurrent(),1e-13,"stationary intensity scaling preserves independent spectral coefficients");
            Reject(()=>Line(850e-9,1,1.1,1),"QE above unity cannot silently become avalanche gain");
            Reject(()=>Line(850e-9,-1,.5,1),"negative irradiance refused");
            Reject(()=>Line(850e-9,1,.5,1.1),"window transmission above unity refused");
            Reject(()=>Line(double.NaN,1,.5,1),"nonfinite wavelength refused");
            Reject(()=>Optical(0,1e-4).ValidatePackage(template.Definition.Value,template.Footprint),"active aperture cannot extend outside its windowed package");
            Reject(()=>optical.ValidatePackage("diode.zener.educational",template.Footprint),"optical aperture cannot be relabeled as a Zener");
            Reject(()=>optical.CheckFrequency(1e6+1),"optical-owner electrical frequency ceiling enforced");
            Reject(()=>optical.CheckConductionPower(1,-1),"static fit cannot produce one watt from microwatt optical input");
            Reject(()=>optical.RequirePhotocurrent(P("Iphoto","A",0)),"arbitrary current cannot override geometry-owned spectral current");
            var value=new PartValue(initial.Primary,initial.Source,initial.SeriesResistance,junction:initial.Junction.WithIllumination(optical));
            var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,300,extension:value.Junction);
            double dark=new DiodeModel(initial.Primary,initial.Source,initial.SeriesResistance,300,extension:initial.Junction).Current(-2,out _);
            double light=model.Current(-2,out _);
            Close(dark-light,optical.TotalPhotocurrent(),1e-9,"reverse stationary photocurrent participates in actual diode conduction law");
            var map=PhotodiodeOperatingMap.Create(template,value,300,-3,.6,101);
            SelfTestHost.Check(map.OpenCircuitVolts.HasValue&&map.OpenCircuitVolts.Value>0,"photovoltaic open circuit bracketed only within declared valid interval");
            SelfTestHost.Check(map.MaximumPower!=null&&map.MaximumPower.DeliveredElectricalWatts>0,"net generated DC power found inside zero-to-Voc interval");
            SelfTestHost.Check(map.MaximumPower.DeliveredElectricalWatts<=optical.TotalTransmittedPower(),"conditional photovoltaic power respects transmitted optical budget");
            SelfTestHost.Check(map.FillFactor.HasValue&&map.FillFactor.Value>0&&map.FillFactor.Value<1,"positive bounded conditional fill factor");
            foreach(var row in map.Spectrum)
                Close(row.CollectedElectronRate*PhotodiodeIlluminationModel.ElectronCharge,row.CurrentAmps,1e-13,"spectral photon/electron rate readback closes to current");
            var intensity=PhotodiodeIntensitySweep.Create(template,value,300,-2,2,11);
            Close(intensity.Points[0].AnodeCurrentAmps,intensity.DarkAnodeCurrentAmps,1e-13,"intensity zero returns same imposed dark operating state");
            SelfTestHost.Check(intensity.Points.Last().AnodeCurrentAmps<intensity.Points[0].AnodeCurrentAmps,"increasing prescribed optical intensity changes actual reverse conduction current");
            Persistence(template,value);
            Endpoint(template,value,model);
            var stored=initial.Junction;
            var depletion=JunctionDepletionModel.Educational(20e-12,.7,.5,-30,1e6,"Synthetic reverse optical fixture");
            var reverse=new JunctionExtension(stored.BreakdownVoltage,stored.BreakdownCurrent,stored.BreakdownSlope,stored.BreakdownTemperatureCoefficient,
                optical.Photocurrent(),stored.MinimumVoltage,P("Vmax","V",0),stored.Basis,depletion:depletion,illumination:optical);
            var reverseValue=new PartValue(initial.Primary,initial.Source,P("Rs","ohm",0),junction:reverse);
            var reverseMap=PhotodiodeOperatingMap.Create(template,reverseValue,300,-5,0,21);
            SelfTestHost.Check(reverseMap.HasReverseStorage&&!reverseMap.OpenCircuitVolts.HasValue&&reverseMap.MaximumPower==null,"reverse-only charge mode does not pretend to evaluate forward photovoltaic optimum");
            SelfTestHost.Check(reverseMap.Points.All(p=>p.DifferentialFarads>0&&p.FieldEnergyJoules>=0),"reverse spectral diode retains explicit depletion charge and field energy");
            Reject(()=>PhotodiodeOperatingMap.Create(template,reverseValue,300,-5,.1),"reverse-only charge cannot be previewed at forward bias");
        }
        private static void Persistence(PartTemplate template,PartValue value)
        {
            var project=new LabProject();
            var owner=new ComponentInstanceId("photo1");
            project.Graph.AddComponent(owner,template.Definition,"PHOTO1");
            project.Graph.SetPins(owner,template.Pins);
            project.Values.Set(owner,value);
            string json=project.ToJson();
            var loaded=LabProject.FromJson(json);
            PartValue restored=null;
            SelfTestHost.Check(loaded.Project!=null&&loaded.Project.Values.TryGet(owner,out restored),"schema 36 optical model round trip loads explicit owner");
            if(restored!=null)
            {
                SelfTestHost.Check(restored.Junction.Illumination.Lines.Count==2,"all supplied spectral lines survive save/load");
                Close(restored.Junction.Illumination.TotalPhotocurrent(),value.Junction.Photocurrent.Typ,0,"derived current is preserved exactly with optical inputs");
            }
            string duplicate=json.Replace("\"geometry\":{","\"geometry\":{},\"geometry\":{");
            SelfTestHost.Check(LabProject.FromJson(duplicate).Project==null,"duplicate nested optical record refused");
            var old=value.Junction;
            var legacy=new JunctionExtension(old.BreakdownVoltage,old.BreakdownCurrent,old.BreakdownSlope,old.BreakdownTemperatureCoefficient,
                old.Photocurrent,old.MinimumVoltage,old.MaximumVoltage,old.Basis);
            project.Values.Set(owner,new PartValue(value.Primary,value.Source,value.SeriesResistance,junction:legacy));
            string legacyJson=project.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 35");
            var migrated=LabProject.FromJson(legacyJson);
            PartValue legacyRestored=null;
            SelfTestHost.Check(migrated.Project!=null&&migrated.Project.Values.TryGet(owner,out legacyRestored)&&legacyRestored.Junction.Illumination==null,
                "legacy imposed photocurrent does not acquire an invented optical spectrum during migration");
        }
        private static void Endpoint(PartTemplate template,PartValue value,DiodeModel model)
        {
            var owner=new ComponentInstanceId("photo1");
            var a=new NetId("photo-a");
            var b=new NetId("photo-b");
            var diode=new DiodeElement(owner,a,b,model);
            double current=model.Current(-2,out _);
            var state=new TransientBranchState(owner,a,b,1,-2,current,0,false,true);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {state}};
            var endpoint=PhotodiodeEndpoint.Create(owner,template,value,new[] {diode},run);
            Close(endpoint.ConductionCurrentAmps,current,0,"accepted endpoint retains conduction current, not ideal photocurrent substituted for terminal current");
            SelfTestHost.Check(endpoint.ConductionConversionFraction==null,"reverse biased absorption is not called photovoltaic conversion");
            run.Time=new[] {2.0};
            Reject(()=>PhotodiodeEndpoint.Create(owner,template,value,new[] {diode},run),"stale photodiode branch timestamp refused");
        }
        private static void Close(double actual,double expected,double tolerance,string detail)
        {
            SelfTestHost.Check(Math.Abs(actual-expected)<=1e-24+tolerance*Math.Max(Math.Abs(actual),Math.Abs(expected)),detail);
        }
        private static void Reject(Action action,string detail)
        {
            bool rejected=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,detail);
        }
    }
}
