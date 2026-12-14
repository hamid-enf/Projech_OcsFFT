using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Linear reversible shared-core approximation. The rank-one
    /// magnetizing matrix plus positive leakage is positive definite for k<1.
    /// No saturation, hysteresis, temperature, insulation or loss calibration.</summary>
    public sealed class MagneticAssemblyModel
    {
        public TransformerConstruction Transformer { get; }
        public ParameterSpec Coupling { get; }
        public ParameterSpec TurnsRatio { get; }
        public ParameterSpec WindingResistance { get; }
        public int WindingCount { get; }
        public bool ReverseSecondary { get; }
        public IEnumerable<ParameterSpec> Parameters => new[]{Coupling,TurnsRatio,WindingResistance};
        public MagneticAssemblyModel(int windingCount,bool reverseSecondary,ParameterSpec coupling,ParameterSpec turnsRatio,ParameterSpec resistance,TransformerConstruction transformer=null)
        {
            if(windingCount<2||windingCount>3) throw new ArgumentException("Supported magnetic assemblies have two or three windings.");
            Check(coupling,"k","1",0,.9999);
            Check(turnsRatio,"turnsRatio","1",.01,100);
            Check(resistance,"Rw","ohm",.000001,1e6);
            if(transformer!=null&&(transformer.WindingCount!=windingCount||reverseSecondary||transformer.Value("coupling")!=coupling.Typ
                ||transformer.Ratio(1)!=turnsRatio.Typ||transformer.Resistance(0).Typ!=resistance.Typ))
                throw new ArgumentException("Transformer construction and legacy magnetic summary disagree; no partial override.");
            Transformer=transformer;
            WindingCount=windingCount; ReverseSecondary=reverseSecondary;
            Coupling=coupling; TurnsRatio=turnsRatio; WindingResistance=resistance;
        }
        private static void Check(ParameterSpec p,string name,string unit,double minimum,double maximum)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min<minimum||p.Max>maximum||p.Min>p.Typ||p.Typ>p.Max||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                throw new ArgumentException("Invalid attributed magnetic coefficient: "+name);
        }
        public static bool IsDefinition(string id)
        {
            return TransformerPresets.Supports(id)||id=="inductor.coupled.educational"||id=="inductor.common-mode.educational"||id=="inductor.three-winding.educational";
        }
        public static MagneticAssemblyModel Educational(string id)
        {
            if(TransformerPresets.Supports(id)) return TransformerPresets.Magnetic(id);
            if(!IsDefinition(id)) throw new ArgumentException("Unknown magnetic assembly definition.");
            var p=new Provenance(SourceKind.Estimated,"Linear educational shared-core and leakage model; not manufacturer calibrated",null,100);
            return new MagneticAssemblyModel(id=="inductor.three-winding.educational"?3:2,false,
                ParameterSpec.Exact("k","1",id=="inductor.common-mode.educational"?.995:.98,p),
                ParameterSpec.Exact("turnsRatio","1",1,p),ParameterSpec.Exact("Rw","ohm",.5,p));
        }
        public void ValidatePrimary(ParameterSpec primary)
        {
            if(primary?.Name!="L"||primary.Unit!="H"||!double.IsFinite(primary.Min)||!double.IsFinite(primary.Max)
                ||primary.Min<=0||primary.Max>1e6||primary.Min>primary.Typ||primary.Typ>primary.Max)
                throw new ArgumentException("Magnetic primary needs finite attributed L bounds within (0,1e6] H.");
            if(primary.Validity!=null&&!primary.Validity.Contains(primary.Typ))
                throw new ArgumentException("Primary inductance lies outside its attributed value interval.");
            if(Transformer!=null&&Math.Abs(primary.Typ-Transformer.Primary().Typ)>1e-12*Math.Max(primary.Typ,Transformer.Primary().Typ))
                throw new ArgumentException("Transformer primary L must agree with its retained reluctance construction.");
            for(int i=0;i<WindingCount;i++)
            {
                Inductance(primary.Min,i,i);
                Inductance(primary.Max,i,i);
            }
            CheckFrequency(0);
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>1e9) throw new ArgumentException("Magnetic frequency must be finite in 0..1e9 Hz numerical budget.");
            foreach(var parameter in Parameters)
            {
                if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ)) throw new InvalidOperationException("Magnetic coefficient outside declared value validity: "+parameter.Name);
                if(frequency>0&&parameter.FrequencyValidity!=null&&!parameter.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Magnetic coefficient outside declared frequency validity: "+parameter.Name);
            }
        }
        public double Ratio(int winding)
        {
            if(winding<0||winding>=WindingCount) throw new ArgumentOutOfRangeException(nameof(winding));
            return Transformer!=null?Transformer.Ratio(winding):winding==0?1:TurnsRatio.Typ;
        }
        public int DotSign(int winding) { Ratio(winding); return Transformer!=null?Transformer.Dot(winding):winding>0&&ReverseSecondary?-1:1; }
        public ParameterSpec Resistance(int winding) { Ratio(winding); return Transformer?.Resistance(winding)??WindingResistance; }
        public static int DefinitionWindings(string id)
        {
            if(!IsDefinition(id)) throw new ArgumentException("Unknown magnetic definition.");
            return TransformerPresets.Supports(id)?TransformerPresets.WindingCount(id):id=="inductor.three-winding.educational"?3:2;
        }
        public double Inductance(double primary,int row,int column)
        {
            if(!double.IsFinite(primary)||primary<=0||primary>1e6) throw new ArgumentException("Magnetic primary inductance must be finite in (0,1e6] H.");
            double value=primary*Ratio(row)*Ratio(column)*(row==column?1:Coupling.Typ*DotSign(row)*DotSign(column));
            if(!double.IsFinite(value)||Math.Abs(value)>1e12) throw new ArgumentException("Magnetic inductance matrix exceeds supported scale.");
            return value;
        }
        public double Energy(double primary,IReadOnlyList<double> currents)
        {
            if(currents==null||currents.Count!=WindingCount) throw new ArgumentException("Complete winding-current vector required.");
            double leakage=0,magnetizing=0;
            for(int i=0;i<WindingCount;i++)
            {
                if(!double.IsFinite(currents[i])) throw new ArgumentException("Nonfinite winding current.");
                double scaled=Ratio(i)*currents[i];
                leakage+=scaled*scaled; magnetizing+=DotSign(i)*scaled;
            }
            double result=.5*primary*((1-Coupling.Typ)*leakage+Coupling.Typ*magnetizing*magnetizing);
            if(!double.IsFinite(result)||result<0) throw new InvalidOperationException("Magnetic energy overflow; no state accepted.");
            return result;
        }
        public double[] Flux(double primary,IReadOnlyList<double> currents)
        {
            Energy(primary,currents); var flux=new double[WindingCount];
            for(int i=0;i<WindingCount;i++) for(int j=0;j<WindingCount;j++) flux[i]+=Inductance(primary,i,j)*currents[j];
            foreach(double value in flux) if(!double.IsFinite(value)) throw new InvalidOperationException("Magnetic flux overflow.");
            return flux;
        }
        public string Describe()
        {
            if(Transformer!=null) return Transformer.Describe();
            return WindingCount+" electrically isolated windings, linear shared-core matrix; k="+Coupling.Typ.ToString("G7",CultureInfo.InvariantCulture)
                +", secondary/primary turns="+TurnsRatio.Typ.ToString("G7",CultureInfo.InvariantCulture)+". Pin order: w1.dot, w1.end, w2.dot, w2.end, then optional w3.dot/w3.end."
                +" Positive current enters each labelled dot; reversing secondary dot orientation changes mutual signs. Explicit winding DCR and positive leakage."
                +" Common-mode suppression depends on the external current directions; the family name does not impose common-mode excitation."
                +" No saturation, core loss, hysteresis, interwinding capacitance, temperature law, insulation rating, safety isolation or manufacturer qualification.";
        }
    }
}
