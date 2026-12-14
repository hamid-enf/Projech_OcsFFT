using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class TransformerPresets
    {
        public static bool Supports(string id)
        {
            return id=="transformer.power.educational"||id=="transformer.flyback.educational"||id=="transformer.audio.educational";
        }
        public static int WindingCount(string id)
        {
            if(!Supports(id)) throw new ArgumentException("Unknown transformer definition.");
            return id=="transformer.audio.educational"?3:2;
        }
        public static TransformerConstruction Create(string id)
        {
            int n=WindingCount(id);
            bool flyback=id=="transformer.flyback.educational",audio=id=="transformer.audio.educational";
            var values=new Dictionary<string,double>(StringComparer.Ordinal) {
                {"bodyLength",.024},{"bodyWidth",.018},{"bodyHeight",.018},{"limbWidth",.003},{"windingRadius",.005},
                {"leadDiameter",.0006},{"coreArea",36e-6},{"magneticPath",.065},{"relativePermeability",flyback?1500:audio?1000:2000},
                {"coreGap",flyback?.0004:0},{"coupling",flyback?.97:.99},{"coreLossResistance",audio?20000:100000},
                {"interwindingCapacitance",flyback?15e-12:40e-12},{"copperResistivity",1.72e-8},{"copperAlpha",.0039},
                {"referenceCelsius",20},{"windingCelsius",25},{"maximumAbsFluxDensity",flyback?.2:.8}
            };
            for(int i=0;i<n;i++)
            {
                double turns=i==0?(flyback?80:400):flyback?32:audio?200:80;
                values.Add(TransformerConstruction.Key(i,"turns"),turns);
                values.Add(TransformerConstruction.Key(i,"wireDiameter"),i==0?.00018:.0003);
                values.Add(TransformerConstruction.Key(i,"meanTurnLength"),.04+i*.003);
                values.Add(TransformerConstruction.Key(i,"dot"),audio&&i==2?-1:1);
                values.Add(TransformerConstruction.Key(i,"selfCapacitance"),20e-12);
            }
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit educational transformer assumptions; no manufacturer ordering code, drawing, B-H curve or certified operating rating");
            var parameters=TransformerConstruction.Rules(n).Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],provenance));
            return new TransformerConstruction(id+".construction",flyback?TransformerBodyStyle.FerriteBobbin:TransformerBodyStyle.LaminatedShell,n,parameters);
        }
        public static MagneticAssemblyModel Magnetic(string id)
        {
            var construction=Create(id);
            return construction.ToMagnetic();
        }
        public static MagneticAssemblyModel ToMagnetic(this TransformerConstruction construction)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            var provenance=new Provenance(SourceKind.UserDefined,"Derived from retained explicit transformer construction; not manufacturer calibrated");
            return new MagneticAssemblyModel(construction.WindingCount,false,
                ParameterSpec.Exact("k","1",construction.Value("coupling"),construction.Parameter("coupling").Provenance),
                ParameterSpec.Exact("turnsRatio","1",construction.Ratio(1),provenance),construction.Resistance(0),construction);
        }
    }
}
