using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Three independent electrical junctions sharing one terminal.
    /// Red uses the PartValue primary/emission/Rs; green and blue are explicit.</summary>
    public sealed class RgbLedModel
    {
        public bool CommonAnode { get; }
        public ParameterSpec GreenSaturation { get; }
        public ParameterSpec GreenEmission { get; }
        public ParameterSpec GreenResistance { get; }
        public ParameterSpec BlueSaturation { get; }
        public ParameterSpec BlueEmission { get; }
        public ParameterSpec BlueResistance { get; }
        public IEnumerable<ParameterSpec> Parameters
        {
            get { return new[]{GreenSaturation,GreenEmission,GreenResistance,BlueSaturation,BlueEmission,BlueResistance}; }
        }
        public RgbLedModel(bool commonAnode,ParameterSpec greenSaturation,ParameterSpec greenEmission,ParameterSpec greenResistance,
            ParameterSpec blueSaturation,ParameterSpec blueEmission,ParameterSpec blueResistance)
        {
            Check(greenSaturation,"IsG","A",true); Check(greenEmission,"nG","",true); Check(greenResistance,"RsG","ohm",false);
            Check(blueSaturation,"IsB","A",true); Check(blueEmission,"nB","",true); Check(blueResistance,"RsB","ohm",false);
            CommonAnode=commonAnode;
            GreenSaturation=greenSaturation; GreenEmission=greenEmission; GreenResistance=greenResistance;
            BlueSaturation=blueSaturation; BlueEmission=blueEmission; BlueResistance=blueResistance;
        }
        private static void Check(ParameterSpec p,string name,string unit,bool positive)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min>p.Typ||p.Typ>p.Max||(positive?p.Min<=0:p.Min<0)||(p.Validity!=null&&!p.Validity.Contains(p.Typ)))
                throw new ArgumentException("Invalid attributed RGB coefficient: "+name);
        }
        public void ValidateAt(PartValue value,double kelvin)
        {
            if(value?.Junction?.Rgb!=this)
                throw new ArgumentException("RGB model must belong to the supplied physical value.");
            if(!double.IsFinite(kelvin)||kelvin<=0)
                throw new ArgumentException("RGB temperature must be finite absolute kelvin.");
            ValidateElectrical(value.Primary,"Is","A",true,1);
            ValidateElectrical(value.Source,"n","",true,10);
            ValidateElectrical(value.SeriesResistance,"Rs","ohm",false,1e9);
            ValidateElectrical(GreenSaturation,"IsG","A",true,1);
            ValidateElectrical(GreenEmission,"nG","",true,10);
            ValidateElectrical(GreenResistance,"RsG","ohm",false,1e9);
            ValidateElectrical(BlueSaturation,"IsB","A",true,1);
            ValidateElectrical(BlueEmission,"nB","",true,10);
            ValidateElectrical(BlueResistance,"RsB","ohm",false,1e9);
            value.Junction.CheckTemperature(kelvin,300);
        }
        private static void ValidateElectrical(ParameterSpec parameter,string name,string unit,bool positive,double maximum)
        {
            Check(parameter,name,unit,positive);
            if(parameter.Max>maximum)
                throw new ArgumentException("RGB coefficient exceeds the supported numerical guard: "+name);
            if(parameter.Provenance==null)
                throw new ArgumentException("RGB coefficient needs explicit provenance: "+name);
            if(parameter.Validity!=null&&(!parameter.Validity.Contains(parameter.Min)||!parameter.Validity.Contains(parameter.Max)))
                throw new ArgumentException("RGB coefficient bounds extend outside attributed value validity: "+name);
            if(parameter.FrequencyValidity!=null)
            {
                double low=parameter.FrequencyValidity.Min??0;
                double high=parameter.FrequencyValidity.Max??double.MaxValue;
                if(!double.IsFinite(low)||!double.IsFinite(high)||low<0||high<low)
                    throw new ArgumentException("Invalid RGB frequency validity interval: "+name);
            }
        }
        public static bool IsDefinition(string id)
        { return id=="led.rgb.common-cathode.educational"||id=="led.rgb.common-anode.educational"; }
        public static RgbLedModel Educational(bool anode)
        {
            var p=new Provenance(SourceKind.Estimated,"Three-junction RGB electrical starting values; no manufacturer or optical calibration",null,100);
            return new RgbLedModel(anode,ParameterSpec.Exact("IsG","A",3e-22,p),ParameterSpec.Exact("nG","",2,p),ParameterSpec.Exact("RsG","ohm",10,p),
                ParameterSpec.Exact("IsB","A",1e-25,p),ParameterSpec.Exact("nB","",2,p),ParameterSpec.Exact("RsB","ohm",12,p));
        }
        public static ComponentInstanceId Branch(ComponentInstanceId owner,int channel)
        {
            if(owner.IsEmpty||channel<0||channel>2) throw new ArgumentException("RGB branch needs an owner and channel 0..2.");
            return new ComponentInstanceId("$rgb."+owner.Value+"."+new[]{"red","green","blue"}[channel]);
        }
        public static string ColorPin(int channel)
        {
            if(channel<0||channel>2) throw new ArgumentOutOfRangeException(nameof(channel));
            return new[]{"red","green","blue"}[channel];
        }
        public DiodeModel Junction(PartValue value,int channel,double kelvin)
        {
            if(value?.Junction?.Rgb!=this||channel<0||channel>2) throw new ArgumentException("RGB value/model identity or channel mismatch.");
            ValidateAt(value,kelvin);
            var isat=channel==0?value.Primary:channel==1?GreenSaturation:BlueSaturation;
            var emission=channel==0?value.Source:channel==1?GreenEmission:BlueEmission;
            var resistance=channel==0?value.SeriesResistance:channel==1?GreenResistance:BlueResistance;
            return new DiodeModel(isat,emission,resistance,kelvin,extension:value.Junction.WithoutRgb());
        }
        public string Describe()
        {
            return "Four physical pins: red, common, green, blue. Three independent electrical junctions with "+(CommonAnode?"common anode":"common cathode")
                +". Red Is/n/Rs are the main editor fields; green and blue have separate attributed parameters. No current sharing is invented between color pins."
                +" Each channel requires its own limiting circuit. Lens color and displayed current levels do not establish luminous flux, spectrum, chromaticity, white balance, thermal coupling, wavelength or manufacturer ratings.";
        }
    }
}
