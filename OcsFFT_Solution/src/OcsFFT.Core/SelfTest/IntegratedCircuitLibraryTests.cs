using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class IntegratedCircuitLibraryTests
    {
        public static void Run()
        {
            var library=IcCandidateCatalog.LoadEmbedded();
            SelfTestHost.Check(library.Parts.Count==124,"complete requested manufacturer-bound research identities are retained, not counted as implemented components");
            SelfTestHost.Check(library.Parts.All(p=>p.Lifecycle==IcLifecycle.Unknown&&p.PinoutIds.Count==0&&p.ModelIds.Count==0),"unverified commercial candidates cannot acquire invented lifecycle, package pins or macro model bindings");
            SelfTestHost.Check(library.Parts.All(p=>p.Specifications.All(s=>s.State==IcEvidenceState.Unknown&&!s.Minimum.HasValue&&!s.Typical.HasValue&&!s.Maximum.HasValue)),"unextracted original min/typ/max remain truly absent rather than zero or assumed typical");
            SelfTestHost.Check(library.Search("LM2662").Single().Family=="charge-pump","LM2662 is not silently registered as an inductive boost/inverting power stage");
            SelfTestHost.Check(library.Search("SN74HC595").Count==1&&library.Search("SN74LS74").Count==1,"HC and LS remain separately searchable exact manufacturer profiles");
            SelfTestHost.Check(library.Search("MT3608").Count==0,"ambiguous manufacturer MT3608 remains explicitly blocked rather than assigned a guessed vendor");
            string json=IcLibraryJson.Write(library);
            SelfTestHost.Check(IcLibraryJson.Write(IcLibraryJson.Read(json))==json,"complete candidate source/specification/Unknown evidence survives strict library roundtrip");
            Reject(()=>IcLibraryJson.Read(json.Replace("\"Version\": 1","\"Version\": 1,\"Version\": 1")));
            Reject(()=>library.RequirePlacement(library.Parts[0].Id,"guessed-package","guessed-model"));
            Reject(()=>new IcLibraryMerge(library,library));
            var session=new IcLibraryEditSession(library);
            session.AdoptSnapshot(IcLibraryJson.Read(json));
            SelfTestHost.Check(session.CanUndo&&ReferenceEquals(session.Undo(),library)&&session.CanRedo,"local evidence snapshots support nonmutating undo/redo independently from MAIN circuit state");
            Reject(()=>new IcSpecification("test","V",null,5,null,IcEvidenceState.Unknown,"not extracted",null));
            var typical=new IcSpecification("test","V",null,5,null,IcEvidenceState.Estimated,"explicit educational assumption",null);
            Reject(()=>typical.RequireQuotedLimit(true));
            Reject(()=>new IcDocument("bad-source","Texas Instruments","https://example.com/fake.pdf","123","A","","2026-12-06",IcEvidenceState.ManufacturerVerified));
            SelfTestHost.Check(IcLibraryReport.Deliverables(library).Count==10,"nine required data tables plus explicit scope/empty-inventory report are exported together");
            SelfTestHost.Check(IcReadinessReview.Inspect(library,library.Parts[0].Id).Any(g=>!g.Satisfied),"candidate library does not masquerade as validated current execution support");
            foreach(var polarity in Enum.GetValues<LinearPassPolarity>())
                foreach(bool adjustable in new[] {false,true})
                {
                    var model=LinearPassIcModel.Educational(polarity,adjustable);
                    string record=LinearPassJson.Write(model);
                    SelfTestHost.Check(LinearPassJson.Write(LinearPassJson.Read(record))==record,"signed adjustable/fixed pass model preserves all attributed startup/thermal/control inputs");
                    SelfTestHost.Check(model.Pass(12,5,.1,false)>0&&model.Pass(5,5,.1,false)==0,"finite pass headroom supports load conduction and explicit dropout");
                    SelfTestHost.Check(model.Pass(12,5,.1,true)==0,"thermal disable blocks actual pass branch, not just its display");
                    SelfTestHost.Check(model.Limit(0)<model.Limit(5),"explicit short-circuit foldback is independent of regulator polarity");
                    SelfTestHost.Check(model.NextShutdown(false,model.V("shutdownKelvin"))&&!model.NextShutdown(true,model.V("restartKelvin")),"accepted thermal hysteresis retains independent trip and restart thresholds");
                    SelfTestHost.Check(model.AdjustCurrent(.1,0,0)==0,"unpowered reference branch cannot pump ADJ above OUT");
                    SelfTestHost.Check(model.AdjustCurrent(.1,1,1.1)==0,"reference branch has no reverse-current substitute law");
                    if(adjustable)
                        SelfTestHost.Check(Math.Abs(model.AdjustCurrent(.1,model.V("reference")*.5,0)-model.V("adjustAmps")*.5)<1e-15,"reference branch has declared finite startup compliance");
                    Reject(()=>model.RequireTerminals(1,5,0));
                    var construction=LinearPassRecipes.Construction(polarity,adjustable);
                    SelfTestHost.Check(construction.Package.Pins.Count==(adjustable?4:3),"educational extra RETURN terminal is explicit and never labelled manufacturer LM317 pinout");
                    string nested=AssemblyAnalogJson.Write(construction);
                    SelfTestHost.Check(AssemblyAnalogJson.Write(AssemblyAnalogJson.Read(nested))==nested,"new analog format three retains package and independent pass model without replacing previous model formats");
                    var document=LinearPassRecipes.Wired(polarity,adjustable);
                    var shortDocument=new PhysicalAssemblyDocument(document.Id,document.Step,.0008,document.Nodes,document.Components);
                    var run=PhysicalAssemblyRun.Solve(shortDocument);
                    var receipt=new LinearPassInterval(run,"regulator",run.Samples.Count-1);
                    SelfTestHost.Check(Math.Abs(receipt.ElectricalClosure)<1e-8&&Math.Abs(receipt.CombinedClosure)<1e-6,"signed actual terminal work reconstructs physical heating, junction storage and ambient export");
                    SelfTestHost.Check(receipt.Output*model.Sign>=0,"actual solved negative and positive output polarity follows independent signed regulator construction");
                    var energy=AssemblyAnalogReceipts.Reconstruct(run).Where(p=>p.Component=="regulator").ToArray();
                    SelfTestHost.Check(energy.Length==run.Samples.Count-1,"new analog energy adapter does not fall through to an unrelated opamp receipt");
                }
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"unverified/incomplete/reverse-powered or replacement-without-regression IC state is explicitly refused");
        }
    }
}
