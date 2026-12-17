using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// Runs in the App battery: Core-only execution cannot exercise embedded
    /// WPF CAD. These are geometry/contracts, not screenshot acceptance.
    /// </summary>
    internal static class PackageAssetVisualTests
    {
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { CheckAll(); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { CheckAll(); } catch(Exception e) { failure=e; } });
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Embedded package artwork regression.",failure);
        }
        private static void CheckAll()
        {
            CheckAssets();
            CheckParserRefusals();
            CheckIndependentInstances();
            CheckPhysicalParts();
            CheckGenericIcPackage();
            CheckSemiconductorExteriors();
            CheckPinLegends();
            CheckCapacitors();
            CheckSavedValueMarkings();
            CheckCarrierSeating();
        }
        private static void Check(bool value,string text)=>SelfTestHost.Check(value,"body-only package CAD: "+text);
        private static void Near(double actual,double expected,string text)
            =>Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-9,text);
        private static void CheckAssets()
        {
            foreach(string id in PackageAssetLibrary.AssetIds)
            foreach(double scale in new[] {.001,.01,.1})
            {
                var group=PackageAssetLibrary.Create(id,scale*2,scale,scale*.8,.003);
                Check(group.IsFrozen,"published asset is immutable: "+id);
                var bounds=group.Bounds;
                Near(bounds.SizeX,scale*2,"retained length: "+id);
                Near(bounds.SizeY,scale,"retained width: "+id);
                Near(bounds.SizeZ,scale*.8,"retained height: "+id);
                Near(bounds.X,-scale,"body centred X: "+id);
                Near(bounds.Y,-scale*.5,"body centred Y: "+id);
                Near(bounds.Z,.003-scale*.4,"explicit centre height: "+id);
                foreach(GeometryModel3D geometry in group.Children)
                {
                    var mesh=(MeshGeometry3D)geometry.Geometry;
                    Check(mesh.IsFrozen&&geometry.Material.IsFrozen,"frozen mesh/material cache: "+id);
                    Check(mesh.Positions.Count==mesh.Normals.Count,"explicit face normals: "+id);
                    Check(mesh.TriangleIndices.Count>0&&mesh.TriangleIndices.Count%3==0,"triangulated exterior: "+id);
                    Check(mesh.TriangleIndices.All(i=>i>=0&&i<mesh.Positions.Count),"valid face indices: "+id);
                    Check(mesh.Normals.All(n=>double.IsFinite(n.X)&&double.IsFinite(n.Y)&&double.IsFinite(n.Z)&&Math.Abs(n.Length-1)<1e-9),"finite normalized normals: "+id);
                }
                for(int quarter=0;quarter<4;quarter++)
                {
                    var parent=new Model3DGroup(); parent.Children.Add(group);
                    var transform=new Transform3DGroup();
                    transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),90*quarter)));
                    transform.Children.Add(new TranslateTransform3D(.03,-.02,.007)); parent.Transform=transform;
                    Near(parent.Bounds.SizeX,quarter%2==0?scale*2:scale,"quarter-turn length: "+id);
                    Near(parent.Bounds.SizeY,quarter%2==0?scale:scale*2,"quarter-turn width: "+id);
                    Near(parent.Bounds.SizeZ,scale*.8,"rotation retains height: "+id);
                }
            }
        }
        private static void Refused(Action action,string description)
        {
            bool refused=false;
            try { action(); }
            catch(ArgumentException) { refused=true; }
            Check(refused,description);
        }
        private const string Triangle="# colour 0.1 0.2 0.3\nusemtl plastic\nv -0.5 -0.5 0\nv 0.5 -0.5 0\nv 0 0.5 0\nf 1 2 3\n";
        private static void CheckParserRefusals()
        {
            Check(PackageAssetLibrary.Read(new StringReader(Triangle)).Children.Count==1,"valid restricted OBJ accepted");
            Refused(()=>PackageAssetLibrary.Read(new StringReader("")),"empty mesh refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("f 1 2 3","f 1 2 9"))),"missing vertex refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("f 1 2 3","f -1 2 3"))),"relative indices refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("v 0 0.5 0","v NaN 0 0"))),"NaN refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("v 0 0.5 0","v 0 0.6 0"))),"outside-envelope vertex refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("# colour 0.1 0.2 0.3","# colour 2 0 0"))),"invalid colour refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle+"mtllib external.mtl\n")),"external file reference refused");
            Refused(()=>PackageAssetLibrary.Read(new StringReader(Triangle.Replace("f 1 2 3","f 1/1 2/2 3/3"))),"unsupported OBJ syntax refused");
            Refused(()=>PackageAssetLibrary.Create("unknown",.01,.01,.01),"unregistered resource refused");
            foreach(double invalid in new[] {0,-.1,double.NaN,double.PositiveInfinity})
            {
                Refused(()=>PackageAssetLibrary.Create("dip-body",invalid,.01,.01),"invalid length refused");
                Refused(()=>PackageAssetLibrary.Create("dip-body",.01,invalid,.01),"invalid width refused");
                Refused(()=>PackageAssetLibrary.Create("dip-body",.01,.01,invalid),"invalid height refused");
            }
            var culture=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(PackageAssetLibrary.Read(new StringReader(Triangle)).Children.Count==1,"OBJ invariant decimals on Swedish locale");
            }
            finally { CultureInfo.CurrentCulture=culture; }
        }
        private static void CheckIndependentInstances()
        {
            var first=PackageAssetLibrary.Create("radial-can",.01,.01,.02,0,Colors.Blue);
            var before=first.Bounds;
            var second=PackageAssetLibrary.Create("radial-can",.02,.02,.01,0,Colors.Red);
            Check(!ReferenceEquals(first,second),"each placed instance has its own immutable transform");
            Check(first.Bounds==before,"later scale/tint cannot mutate an earlier instance");
            var third=PackageAssetLibrary.Create("radial-can",.01,.01,.02,0,Colors.Blue);
            Check(third.Bounds==first.Bounds,"cache preserves deterministic dimensions");
        }
        private static void CheckPhysicalParts()
        {
            var catalog=new ProjectPhysicalCatalog();
            var parts=catalog.Entries.Select(e=>e.Create()).Where(p=>
                p.Construction().Analog?.Instrumentation!=null||p.Construction().Analog?.Multiplexer!=null||p.Construction().Analog?.TrackHold!=null).ToArray();
            Check(parts.Length>=3,"all three requested physical families exist in actual placement catalog");
            foreach(var bare in parts)
            foreach(var part in new[] {bare,bare.WithCarrier()})
            {
                var construction=part.Construction();
                string before=AssemblyAnalogJson.Write(construction.Analog);
                var pins=part.Pins.ToArray();
                var ends=pins.Select(part.LocalEndpoint).ToArray();
                var exterior=AssemblyAnalogVisual.Create(construction,null,null,false);
                var rememberedCutaway=AssemblyAnalogVisual.Create(construction,null,null,true);
                Check(exterior.Bounds==rememberedCutaway.Bounds,"remembered cutaway never replaces requested exterior: "+part.Name);
                var wrapped=BreakoutCarrierVisual.Wrap(part,exterior);
                Check(!wrapped.Bounds.IsEmpty,"both native and carrier bodies remain visible: "+part.Name);
                Check(AssemblyAnalogJson.Write(construction.Analog)==before,"artwork does not rewrite electrical law/package: "+part.Name);
                Check(part.Pins.SequenceEqual(pins),"ordered pin identity preserved: "+part.Name);
                for(int i=0;i<pins.Length;i++)
                {
                    var after=part.LocalEndpoint(pins[i]);
                    Near(after.X,ends[i].X,"pin X unchanged: "+pins[i]);
                    Near(after.Y,ends[i].Y,"pin Y unchanged: "+pins[i]);
                    Near(after.Z,ends[i].Z,"pin Z unchanged: "+pins[i]);
                    Check(pins.Where((p,index)=>index!=i).All(other=>
                    {
                        var endpoint=part.LocalEndpoint(other);
                        return Math.Abs(endpoint.X-after.X)+Math.Abs(endpoint.Y-after.Y)+Math.Abs(endpoint.Z-after.Z)>1e-9;
                    }),"no cosmetic terminal merging: "+pins[i]);
                }
            }
        }
        private static void CheckCarrierSeating()
        {
            var catalog=new ProjectPhysicalCatalog();
            var targets=catalog.Entries.Select(e=>e.Create()).Where(p=>
                p.Construction().Analog?.Instrumentation!=null||p.Construction().Analog?.Multiplexer!=null||p.Construction().Analog?.TrackHold!=null).ToArray();
            foreach(var native in targets)
            {
                var part=native.WithCarrier();
                var owner=new ComponentInstanceId("cad.seating");
                var source=ProjectPhysicalEdits.Add(new LabProject(),owner,part,new Placement(.2,.1,.03,0),"U1");
                // Pre-existing independent electrical identity must survive the
                // cosmetic preview and actual all-terminal contact publication.
                int pinIndex=0;
                foreach(string name in part.Pins)
                {
                    var net=new NetId("cad.pin."+(pinIndex++));
                    source.Graph.AddNet(net,false); source.Graph.Connect(PinId.Of(owner,name),net);
                }
                string before=source.ToJson();
                var search=PhysicalSeatCandidateSearch.Find(source,owner,BreadboardWorkspace.MainBoardId,maximumCandidates:64,independentStrips:true);
                var candidate=search.Candidates.FirstOrDefault(c=>c.Targets.Values.Select(v=>v.StripId).Distinct().Count()==part.Pins.Count);
                Check(candidate!=null,"carrier has independent actual board holes: "+part.Name);
                if(candidate==null) continue;
                var seated=ProjectPhysicalSeating.Seat(source,owner,candidate.Targets);
                Check(source.ToJson()==before,"actual contact publication never mutates source: "+part.Name);
                Check(seated.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==owner)==part.Pins.Count,"every actual pin has one contact: "+part.Name);
                foreach(string name in part.Pins)
                {
                    var pin=PinId.Of(owner,name);
                    var seat=seated.BreadboardSeats.Seats.Single(s=>s.Pin==pin);
                    Check(ProjectPhysicalSeating.Failure(seated.Graph,seated.Placements,seated.Breadboards,seated.PhysicalParts,seat)==null,
                        "saved carrier contact fits exact aperture/depth: "+name);
                    Check(seated.Graph.NetOf(pin)==source.Graph.NetOf(pin),"contact keeps explicit net identity: "+name);
                }
                string accepted=seated.ToJson();
                var acceptedPart=seated.PhysicalParts.Require(owner);
                var visible=BreakoutCarrierVisual.Wrap(acceptedPart,AssemblyAnalogVisual.Create(acceptedPart.Construction(),null,null,false));
                Check(!visible.Bounds.IsEmpty,"seated adapter still has visible exterior");
                Check(seated.ToJson()==accepted,"drawing accepted geometry does not change contacts or nets");
                var reopened=LabProject.FromJson(accepted);
                Check(reopened.Ok,"accepted contacted part round trips: "+part.Name);
                if(reopened.Ok)
                    foreach(string name in part.Pins)
                        Check(reopened.Project.Graph.NetOf(PinId.Of(owner,name))==seated.Graph.NetOf(PinId.Of(owner,name)),"saved terminal identity survives reopen: "+name);
            }
        }
        private static void CheckGenericIcPackage()
        {
            // The currently authored GeneralIc recipe is a generic single-row
            // inline body. Do not dress it with a two-row DIP shell that implies
            // a package/pin arrangement not present in the physical document.
            var descriptor=new ProjectPhysicalCatalog().Entries.Single(e=>e.Id=="analog.generalpurposeic");
            var part=descriptor.Create().Construction();
            var package=part.Analog.Package;
            Check(package.Id.StartsWith("general-ic.",StringComparison.Ordinal),
                "general IC retains its explicit generic inline package identity");
            Check(package.Pins.Count==part.PinIds.Count
                &&package.Pins.All(pin=>Math.Abs(pin.Anchor.Y)<1e-12&&Math.Abs(pin.End.Y)<1e-12),
                "general IC's single-row physical lead declaration is retained");
            var body=GeneralIcVisual.Create(part,null,null,false);
            Check(!body.Bounds.IsEmpty,"generic inline IC has a visible molded exterior");
            var completeIc=AssemblyAnalogVisual.Create(part,null,null,false);
            Check(!completeIc.Bounds.IsEmpty
                &&completeIc.Children.Count>=1+package.Pins.Count*3,
                "complete generic IC visual includes its physical leads and one printed number/alias per terminal");
            Check(Math.Abs(body.Bounds.SizeX-package.Length)<package.Length*.03,
                "generic inline IC visual preserves the declared package length");
            Check(Math.Abs(body.Bounds.SizeY-package.Width)<package.Width*.03,
                "generic inline IC visual preserves the declared package width");
            Check(body.Bounds.SizeZ>=package.Height&&body.Bounds.SizeZ<package.Height*1.08,
                "generic inline IC markings remain within a bounded molded package height");

            var regulator=new ProjectPhysicalCatalog().Entries
                .First(e=>e.Id.StartsWith("linear-pass.",StringComparison.Ordinal)).Create().Construction();
            var regulatorPackage=regulator.Analog.Package;
            Check(regulatorPackage.Pins.All(pin=>Math.Abs(pin.Anchor.Y)<1e-12
                &&Math.Abs(pin.End.Y)<1e-12),
                "generic linear-pass macro retains its explicitly declared single-row terminal arrangement");
            var regulatorBody=LinearPassIcVisual.Create(regulator,null,null,false);
            Check(!regulatorBody.Bounds.IsEmpty
                &&Math.Abs(regulatorBody.Bounds.SizeX-regulatorPackage.Length)<regulatorPackage.Length*.03
                &&Math.Abs(regulatorBody.Bounds.SizeY-regulatorPackage.Width)<regulatorPackage.Width*.03,
                "generic linear-pass macro uses a dimensionally matched molded body, not an implied DIP mesh");
            var completeRegulator=AssemblyAnalogVisual.Create(regulator,null,null,false);
            Check(!completeRegulator.Bounds.IsEmpty
                &&completeRegulator.Children.Count>=1+regulatorPackage.Pins.Count*3,
                "complete linear-pass macro shows all terminal leads and printed pin numbers/aliases");
        }
        private static void CheckSemiconductorExteriors()
        {
            var catalog=new ProjectPhysicalCatalog();
            foreach(string id in new[]{"analog.npn","analog.nmos"})
            {
                var descriptor=catalog.Entries.Single(e=>e.Id==id);
                var part=descriptor.Create().Construction();
                var package=part.Analog.Semiconductor.Package;
                var visual=AssemblyAnalogVisual.Create(part,null,null,false);
                Check(!visual.Bounds.IsEmpty,"retained semiconductor has a nonempty production exterior: "+id);
                Check(package.Style==DeviceBodyStyle.RoundedThroughHole
                    ?package.Id.Contains("roundedthroughhole",StringComparison.OrdinalIgnoreCase)
                    :package.Style==DeviceBodyStyle.PowerTab,
                    "semiconductor package style remains explicit and independently declared: "+id);
                Check(part.Analog.Package.Pins.Count==3,
                    "semiconductor exterior keeps three independently mapped package terminals: "+id);
            }
        }
        private static void CheckPinLegends()
        {
            Check(PackagePinMarkingVisual.ShortName("VDD")=="VDD"
                &&PackagePinMarkingVisual.ShortName("RESETN")=="RST"
                &&PackagePinMarkingVisual.ShortName("coil+")=="C+"
                &&PackagePinMarkingVisual.ShortName("SCLK")=="SCK",
                "package terminal legends preserve useful names using compact unambiguous aliases");
            var dip=ThreeStageInstrumentationModel.EducationalPackage();
            var dipBody=MoldedIcPackageVisual.CreateCad(dip.Length,dip.Width,dip.Height,"3-STAGE INA");
            int before=dipBody.Children.Count;
            PackagePinMarkingVisual.Add(dipBody,dip);
            Check(dipBody.Children.Count==before+dip.Pins.Count,
                "DIP-8 exterior prints one ordered pin identifier beside every physical lead");
            Check(dipBody.Bounds.SizeZ>dip.Height,
                "DIP pin legends sit on the exterior top face without changing the physical package dimensions");

            var instrumented=InstrumentedPackage.Educational(InstrumentedFamily.InstrumentationAmplifier);
            var instrumentedBody=new Model3DGroup();
            PackagePinMarkingVisual.Add(instrumentedBody,instrumented);
            Check(instrumentedBody.Children.Count==instrumented.Pins.Count,
                "instrumented IC pin labels use its explicit numbered package inventory");

            var coupled=IsolatedFamilyPackage.Educational(CoupledDeviceFamily.PhototransistorOptocoupler);
            var coupledBody=new Model3DGroup();
            PackagePinMarkingVisual.Add(coupledBody,coupled);
            Check(coupledBody.Children.Count==coupled.Pins.Count,
                "coupled DIP package labels use its explicit A/K/E/C pin contract");
        }
        private static void CheckSavedValueMarkings()
        {
            Check(PackageValueMarkingVisual.Format(4700,"ohm")=="4.7kΩ",
                "saved resistance is printed with a readable engineering prefix");
            Check(PackageValueMarkingVisual.Format(100e-6,"F")=="100µF",
                "saved capacitance is printed with a readable engineering prefix");
            Check(PackageValueMarkingVisual.Format(1e-3,"H")=="1mH",
                "saved inductance is printed with a readable engineering prefix");
            var resistor=PartLibrary.All.Single(t=>t.Definition.Value=="resistor.metal-film");
            var resistorValue=resistor.NewValue();
            Check(PackageValueMarkingVisual.TryResistorBands(resistorValue,out var bands)
                &&bands.Length==4,
                "1-kilohm 5-percent metal-film resistor receives two significant bands, multiplier and real tolerance band");
            var exactNoTolerance=new PartValue(ParameterSpec.Exact("R","ohm",4700,
                new Provenance(SourceKind.UserDefined,"resistor colour-code fixture")));
            Check(!PackageValueMarkingVisual.TryResistorBands(exactNoTolerance,out _),
                "an exact resistance without explicit tolerance does not acquire a fabricated tolerance band");

            var resistorBody=new Model3DGroup();
            int rendered=PackageValueMarkingVisual.AddAxialResistorBands(
                resistorBody,resistor.Footprint,resistorValue);
            Check(rendered==4&&resistorBody.Children.Count==4,
                "axial resistor gets four distinct physical value and tolerance bands");
            Check(!resistorBody.Bounds.IsEmpty,
                "axial resistor colour bands form visible mesh geometry");

            var axialInductor=PartLibrary.All.Single(t=>t.Definition.Value=="inductor.wirewound");
            var axialMark=PackageValueMarkingVisual.CreateInductorMarking(
                axialInductor.Footprint,"1mH");
            Check(axialMark.Children.Count==1&&!axialMark.Bounds.IsEmpty,
                "axial inductor value marking follows its cylindrical barrel");
            var drumInductor=PartLibrary.All.Single(t=>t.Definition.Value=="inductor.radial.drum.generic");
            var drumMark=PackageValueMarkingVisual.CreateInductorMarking(
                drumInductor.Footprint,"10µH");
            Check(drumMark.Children.Count==1&&!drumMark.Bounds.IsEmpty,
                "radial drum inductor value marking follows its cylindrical side");
            var smdInductor=PartLibrary.All.Single(t=>t.Definition.Value=="inductor.smd.ferrite.carrier.educational");
            var smdMark=PackageValueMarkingVisual.CreateInductorMarking(
                smdInductor.Footprint,"4.7µH");
            Check(smdMark.Children.Count==1&&!smdMark.Bounds.IsEmpty,
                "shielded SMD inductor receives a top-face value marking");

            var capacitor=PartLibrary.All.Single(t=>t.Definition.Value=="capacitor.electrolytic.generic");
            var exterior=PackageExterior.For(capacitor.Footprint);
            var baseline=new Model3DGroup();
            PackageExteriorVisual.AddMarkings(baseline,exterior,capacitor.Definition.Value,null);
            var markings=new Model3DGroup();
            PackageExteriorVisual.AddMarkings(markings,exterior,
                capacitor.Definition.Value,null,"100µF");
            Check(markings.Children.Count==baseline.Children.Count+1,
                "electrolytic capacitor artwork retains polarity markings and adds one saved capacitance inscription");
            Check(!markings.Bounds.IsEmpty,
                "capacitor value inscription is an actual visible exterior geometry");
        }
        private static void CheckCapacitors()
        {
            foreach(var template in PartLibrary.All)
            {
                if(!template.Definition.Value.StartsWith("capacitor.",StringComparison.Ordinal)) continue;
                var exterior=PackageExterior.For(template.Footprint);
                bool dedicated=template.Footprint.Style==FootprintStyle.CoinCan
                    ||template.Footprint.Style==FootprintStyle.AirVariable
                    ||template.Footprint.Style==FootprintStyle.CeramicTrimmer
                    ||template.Footprint.Style==FootprintStyle.RadialFilmCylinder
                    ||template.Footprint.Style==FootprintStyle.SupercapModule
                    ||template.Footprint.IsSmdCarrier;
                Check(PackageExteriorVisual.SupportsClosedCapacitorExterior(template.Footprint)!=dedicated,
                    "capacitor routes to exactly one package renderer: "+template.Definition.Value);
                Check(PackageExteriorVisual.TryCreateCadShell(exterior,template.Definition.Value,out var shell),
                    "library preview still owns a bounded exterior for: "+template.Definition.Value);
                Near(shell.Bounds.SizeX,exterior.ShellLength,"capacitor length retained");
                Near(shell.Bounds.SizeY,exterior.ShellWidth,"capacitor width retained");
                Near(shell.Bounds.SizeZ,exterior.ShellHeight,"capacitor height retained");
                Near(shell.Bounds.Z,exterior.ShellCentreZ-exterior.ShellHeight*.5,"native/carrier body datum retained");
                var posed=PackageExteriorVisual.Create(template.Footprint,template.Definition.Value);
                Check(!posed.Bounds.IsEmpty,"capacitor preview contains outer geometry");
            }
        }
    }
}
