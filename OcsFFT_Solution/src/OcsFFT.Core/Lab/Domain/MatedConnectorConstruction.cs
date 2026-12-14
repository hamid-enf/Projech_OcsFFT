using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ConnectorPath
    {
        public string Id { get; }
        public double ContactOhms { get; }
        public double LeadOhms { get; }
        public double ThermalCapacity { get; }
        public double AmbientConductance { get; }
        public Provenance Evidence { get; }
        public ConnectorPath(string id,double contactOhms,double leadOhms,double capacity,double conductance,Provenance evidence)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>40||string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Each connector path requires stable identity and attributed independent construction.");
            Range(contactOhms,1e-6,100,"Contact resistance");
            Range(leadOhms,1e-6,100,"Lead resistance");
            Range(capacity,1e-7,100,"Contact thermal capacity");
            Range(conductance,1e-7,100,"Contact to environment conductance");
            Id=id;
            ContactOhms=contactOhms;
            LeadOhms=leadOhms;
            ThermalCapacity=capacity;
            AmbientConductance=conductance;
            Evidence=evidence;
        }
    }
    public sealed class MatedConnectorConstruction
    {
        public InstrumentedInputs Inputs { get; }
        public IReadOnlyList<ConnectorPath> Paths { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("alpha","1/K",0,.02,.0039,"Assumed linear metal-path temperature coefficient"),
            Rule("referenceKelvin","K",200,400,298.15,"Reference metal resistance temperature"),
            Rule("minimumKelvin","K",150,300,230,"Lower supported contact temperature"),
            Rule("maximumKelvin","K",301,800,400,"Temperature support, not a certified connector rating"),
            Rule("maximumAmps","A",1e-6,1000,5,"Per-path absolute current support"),
            Rule("openOhms","ohm",1e6,1e14,1e10,"Unmated per-path insulation leakage"),
            Rule("minimumEngagement","m",1e-6,.1,.002,"Insertion depth at initial contact closure"),
            Rule("fullEngagement","m",1e-5,.2,.006,"Full insertion depth; no force/friction solution"),
            Rule("releaseDepth","m",0,.1,.0015,"Withdrawal threshold giving explicit contact hysteresis"),
            Rule("contactScale","1",0,100,3,"Additional constriction resistance at first engagement")
        });
        public MatedConnectorConstruction(string id,IEnumerable<ParameterSpec> values,IEnumerable<ConnectorPath> paths)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            var list=paths?.ToArray()??throw new ArgumentNullException(nameof(paths));
            if(list.Length<1||list.Length>16||list.Any(p=>p==null)||list.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=list.Length) throw new ArgumentException("One to sixteen independently attributed connector paths required.");
            if(Inputs["releaseDepth"]>=Inputs["minimumEngagement"]||Inputs["minimumEngagement"]>=Inputs["fullEngagement"]) throw new ArgumentException("Connector release/contact/full insertion depths must be strictly ordered.");
            if(1+Inputs["alpha"]*(Inputs["minimumKelvin"]-Inputs["referenceKelvin"])<=0) throw new ArgumentException("Metal resistance must remain positive over thermal support.");
            Paths=Array.AsReadOnly(list);
        }
        public bool Engaged(bool previous,double depth)
        {
            Range(depth,0,Inputs["fullEngagement"],"Prescribed connector insertion depth");
            return previous?depth>Inputs["releaseDepth"]:depth>=Inputs["minimumEngagement"];
        }
        public double Resistance(int index,double kelvin,double depth,bool engaged)
        {
            if(index<0||index>=Paths.Count) throw new ArgumentOutOfRangeException(nameof(index));
            Range(kelvin,Inputs["minimumKelvin"],Inputs["maximumKelvin"],"Connector metal temperature");
            Range(depth,0,Inputs["fullEngagement"],"Connector insertion depth");
            if(!engaged) return Inputs["openOhms"];
            double fraction=Math.Clamp((depth-Inputs["minimumEngagement"])/(Inputs["fullEngagement"]-Inputs["minimumEngagement"]),0,1);
            var path=Paths[index];
            double reference=path.LeadOhms+path.ContactOhms*(1+Inputs["contactScale"]*(1-fraction));
            return reference*(1+Inputs["alpha"]*(kelvin-Inputs["referenceKelvin"]));
        }
        public double ResistanceSlope(int index,double depth,bool engaged)
        {
            if(!engaged) return 0;
            return Resistance(index,Inputs["referenceKelvin"],depth,true)*Inputs["alpha"];
        }
        public double Current(int index,double source,double externalOhms,double kelvin,double depth,bool engaged)
        {
            Finite(source,"Connector source");
            Range(externalOhms,1e-6,1e12,"Connector external series/load resistance");
            double current=source/(externalOhms+Resistance(index,kelvin,depth,engaged));
            if(Math.Abs(current)>Inputs["maximumAmps"]) throw new InvalidOperationException("Connector current exceeds per-path construction support; no arc or damage law is guessed.");
            return current;
        }
        public static IReadOnlyList<ConnectorPath> EducationalPaths(int count)
        {
            if(count<1||count>16) throw new ArgumentOutOfRangeException(nameof(count));
            var evidence=new Provenance(SourceKind.UserDefined,"Assumed individual metal contacts; not a manufacturer connector specification");
            return Array.AsReadOnly(Enumerable.Range(1,count).Select(i=>new ConnectorPath("P"+i,.015+.002*(i-1),.005,.02,.01,evidence)).ToArray());
        }
    }
}
