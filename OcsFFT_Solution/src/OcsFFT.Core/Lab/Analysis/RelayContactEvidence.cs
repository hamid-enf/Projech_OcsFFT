using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class RelayContactEvidence
    {
        public static IReadOnlyList<AssemblyAnalogEvidenceRow> Rows(AssemblyComponent part)
        {
            var model=part?.Coupled?.RelayContacts??throw new ArgumentException("Actual retained compliant relay construction required.");
            var rows=new List<AssemblyAnalogEvidenceRow>();
            void Add(string inventory,string key,string unit,double? value,string meaning,Provenance evidence)
                => rows.Add(new AssemblyAnalogEvidenceRow(part.Id,inventory,key,unit,value,meaning,evidence));
            foreach(var p in model.Inputs.Export())
                Add("relay-contact-physics",p.Name,p.Unit,p.Typ,RelayContactPhysics.Rules.Single(r=>r.Key==p.Name).Meaning,p.Provenance);
            var g=model.Geometry;
            foreach(var item in new[] {("rest-x",g.RestX),("leaf-anchor-x",g.LeafAnchorX),("NO-y",g.NoY),("NC-y",g.NcY),("contact-z",g.Z),("pad-radius",g.PadRadius),("pad-thickness",g.PadThickness),("leaf-radius",g.LeafRadius)})
                Add("relay-contact-geometry",item.Item1,"m",item.Item2,"Independent retained internal contact geometry; does not infer electrical resistance, spring stiffness or thermal mass",g.Evidence);
            Add("relay-contact-geometry","material","",null,g.Material,g.Evidence);
            foreach(string key in new[] {"closedOhms","coilCelsius","pickupFraction","releaseFraction"})
            {
                var original=part.Coupled.Relay.Parameter(key);
                Add("relay-original-not-stamped",key,original.Unit,original.Typ,"Preserved original coefficient; compliant contacts use pressure and solved temperature, not the old logical contact/temperature fixture assumption",original.Provenance);
            }
            Add("relay-contact-contract","passive-force-split","",null,model.Describe(),new Provenance(SourceKind.UserDefined,"Explicit retained numerical and constitutive construction contract, not manufacturer qualification"));
            return rows.AsReadOnly();
        }
        public static string InitialStateDescription(AssemblyComponent part)
        {
            var model=part?.Coupled?.RelayContacts??throw new ArgumentException("Retained compliant relay initial construction required.");
            var relay=part.Coupled.Relay;
            double x=model.InitialPosition(relay),lambda=model.InitialLinkage(relay),velocity=model.Value("initialVelocity");
            var no=model.Contact(relay,true,x,velocity,model.Value("initialNoKelvin"));
            var nc=model.Contact(relay,false,x,velocity,model.Value("initialNcKelvin"));
            double magnetic=relay.MagneticEnergy(lambda,x);
            double kinetic=.5*relay.Value("mass")*velocity*velocity;
            double spring=relay.SpringPotential(x);
            double contact=no.ElasticEnergy+nc.ElasticEnergy;
            double reference=model.Value("referenceKelvin");
            double coilThermal=model.Value("coilThermalCapacity")*(model.Value("initialCoilKelvin")-reference);
            double noThermal=model.Value("noThermalCapacity")*(model.Value("initialNoKelvin")-reference);
            double ncThermal=model.Value("ncThermalCapacity")*(model.Value("initialNcKelvin")-reference);
            string N(double value) => value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture);
            var text=new StringBuilder("Explicit relay initial energy reservoirs, NOT a solved DC state\n");
            text.AppendLine("Initial armature position = "+N(x)+" m; linkage = "+N(lambda)+" V.s; displacement-rate state = "+N(velocity)+" m/s");
            text.AppendLine("Initial magnetic / kinetic / return-spring / contact elastic energies = "+N(magnetic)+" / "+N(kinetic)+" / "+N(spring)+" / "+N(contact)+" J");
            text.AppendLine("Initial coil-frame / NO / NC thermal energy relative to retained "+N(reference)+" K reference = "+N(coilThermal)+" / "+N(noThermal)+" / "+N(ncThermal)+" J");
            text.AppendLine("Signed thermal reference offsets are stored-state bookkeeping, not heat exported to ambient or an assertion of material heat capacity down to zero kelvin.");
            text.AppendLine("These independently retained reservoirs can release stored energy after start, even with zero source drive. Their initial values must not be silently reset to zero or counted as new source work.");
            text.AppendLine("Initial terminal current/work receipts remain unavailable. Initial position, field, velocity and temperatures are explicit assumptions rather than a fitted DC mechanical/electrical/thermal equilibrium.");
            return text.ToString();
        }
        public static string Describe(AssemblyComponent part)
        {
            var text=new StringBuilder("Actual relay independent physical/electrical/thermal evidence / "+part.Id+"\n");
            foreach(var row in Rows(part)) text.AppendLine(row.Inventory+" | "+row.Key+" = "+(row.Value.HasValue?row.Value.Value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture):"not a scalar")+" "+row.Unit+" | "+row.Meaning+" | "+row.Source);
            text.AppendLine(InitialStateDescription(part));
            return text.ToString();
        }
    }
}
