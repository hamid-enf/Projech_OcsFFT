using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchTopologyConstraintBoundaryTests
    {
        public static void Run()
        {
            Identity();
            PoleSupport();
            ThrowSupport();
            PinIdentity();
            DistinctTerminals();
            PositionBounds();
            PoleCount();
            PositionCount();
            RestPosition();
            UnknownEnums();
            MissingPole();
            MultipleCommons();
            DuplicateThrows();
            SharedPoleCommon();
            SharedThrowPin();
            CommonThrowCollision();
            OutsidePole();
            OutsidePosition();
            MultiClosure();
            CanonicalTerminals();
            RouteOrder();
            FailedTopologyEdit();
            ParameterPreflight();
            ModelDescription();
        }
        private static ContactSwitchModel Build(int poles,int positions,int rest,params SwitchContactRoute[] routes)
        {
            return new ContactSwitchModel("fixture.topology",ContactSwitchAction.Maintained,ContactTransfer.BreakBeforeMake,poles,positions,rest,routes,Inputs());
        }
        private static void Identity()
        {
            Reject(()=>new SwitchContactRoute("bad id",0,0,"c","t",new[] {0}),"route identity closed ASCII alphabet");
            Reject(()=>new SwitchContactRoute(new string('r',121),0,0,"c","t",new[] {0}),"route identity length bounded");
            Check(new SwitchContactRoute(new string('r',120),0,0,"c","t",new[] {0}).Id.Length==120,"maximum route identity retained");
        }
        private static void PoleSupport()
        {
            Reject(()=>new SwitchContactRoute("r",-1,0,"c","t",new[] {0}),"negative route pole refused");
            Reject(()=>new SwitchContactRoute("r",8,0,"c","t",new[] {0}),"route pole above seven refused");
            Check(new SwitchContactRoute("r",7,0,"c","t",new[] {0}).Pole==7,"standalone maximum route pole accepted");
        }
        private static void ThrowSupport()
        {
            Reject(()=>new SwitchContactRoute("r",0,-1,"c","t",new[] {0}),"negative throw index refused");
            Reject(()=>new SwitchContactRoute("r",0,16,"c","t",new[] {0}),"throw index beyond fifteen refused");
            Check(new SwitchContactRoute("r",0,15,"c","t",new[] {0}).Throw==15,"standalone maximum throw index accepted");
        }
        private static void PinIdentity()
        {
            Reject(()=>new SwitchContactRoute("r",0,0,"bad pin","t",new[] {0}),"common pin identity explicit");
            Reject(()=>new SwitchContactRoute("r",0,0,"c","bad pin",new[] {0}),"throw pin identity explicit");
            Reject(()=>new SwitchContactRoute("r",0,0,null,"t",new[] {0}),"common pin cannot be absent");
        }
        private static void DistinctTerminals()
        {
            Reject(()=>new SwitchContactRoute("r",0,0,"same","same",new[] {0}),"route cannot short its own terminals by identity");
            var r=new SwitchContactRoute("r",0,0,"C","c",new[] {0});
            Check(r.CommonPin!=r.ThrowPin,"case-distinct actual terminals remain ordinal");
        }
        private static void PositionBounds()
        {
            Reject(()=>Route(positions:new[] {-1}),"negative closed position refused");
            Reject(()=>Route(positions:new[] {16}),"closed position above fifteen refused");
            Check(Route(positions:new[] {15}).ClosedAt(15),"standalone maximum closed position retained");
        }
        private static void PoleCount()
        {
            Reject(()=>Build(0,2,0,Route()),"zero model poles refused");
            Reject(()=>Build(9,2,0,Route()),"model poles beyond eight refused");
            Check(Model().PoleCount==1,"minimum supported pole count intact");
        }
        private static void PositionCount()
        {
            Reject(()=>Build(1,1,0,Route()),"single-position model refused");
            Reject(()=>Build(1,17,0,Route()),"model positions beyond sixteen refused");
            Check(Build(1,16,0,Route(positions:new[] {15})).PositionCount==16,"maximum positions supported with explicit closure");
        }
        private static void RestPosition()
        {
            Reject(()=>Build(1,2,-1,Route()),"negative rest refused");
            Reject(()=>Build(1,2,2,Route()),"rest outside actual positions refused");
            Check(Build(1,2,1,Route()).RestPosition==1,"nonzero explicit rest accepted");
        }
        private static void UnknownEnums()
        {
            var m=Model();
            Reject(()=>new ContactSwitchModel(m.Id,(ContactSwitchAction)999,m.Transfer,1,2,0,m.Routes,Inputs(m)),"unknown action refused");
            Reject(()=>new ContactSwitchModel(m.Id,m.Action,(ContactTransfer)999,1,2,0,m.Routes,Inputs(m)),"unknown transfer refused");
        }
        private static void MissingPole()
        {
            Reject(()=>Build(2,2,0,Route()),"every declared pole requires explicit route inventory");
            Check(Model().Routes.Count==2,"missing pole refusal cannot alter earlier model");
        }
        private static void MultipleCommons()
        {
            var a=new SwitchContactRoute("a",0,0,"c0","t0",new[] {0});
            var b=new SwitchContactRoute("b",0,1,"c1","t1",new[] {1});
            Reject(()=>Build(1,2,0,a,b),"single pole cannot silently own two commons");
        }
        private static void DuplicateThrows()
        {
            var a=new SwitchContactRoute("a",0,0,"c","t0",new[] {0});
            var b=new SwitchContactRoute("b",0,0,"c","t1",new[] {1});
            Reject(()=>Build(1,2,0,a,b),"single pole throw indices distinct");
        }
        private static void SharedPoleCommon()
        {
            var a=new SwitchContactRoute("a",0,0,"c","t0",new[] {0});
            var b=new SwitchContactRoute("b",1,0,"c","t1",new[] {1});
            Reject(()=>Build(2,2,0,a,b),"independent poles cannot silently share common terminal");
        }
        private static void SharedThrowPin()
        {
            var a=new SwitchContactRoute("a",0,0,"c0","t",new[] {0});
            var b=new SwitchContactRoute("b",1,0,"c1","t",new[] {1});
            Reject(()=>Build(2,2,0,a,b),"independent throws cannot silently share terminal");
        }
        private static void CommonThrowCollision()
        {
            var a=new SwitchContactRoute("a",0,0,"c0","c1",new[] {0});
            var b=new SwitchContactRoute("b",1,0,"c1","t",new[] {1});
            Reject(()=>Build(2,2,0,a,b),"one pole throw cannot silently alias another pole common");
        }
        private static void OutsidePole()
        {
            var route=new SwitchContactRoute("a",1,0,"c","t",new[] {0});
            Reject(()=>Build(1,2,0,route),"route must fit actual declared pole inventory");
        }
        private static void OutsidePosition()
        {
            Reject(()=>Build(1,2,0,Route(positions:new[] {2})),"route closure must fit actual declared position inventory");
            Check(Build(1,3,0,Route(positions:new[] {2})).PositionCount==3,"same explicit route valid when actual position exists");
        }
        private static void MultiClosure()
        {
            var m=Build(1,3,0,Route(positions:new[] {0,2}));
            Check(m.Routes.Single().ClosedAt(0),"explicit multi-position closure includes first position");
            Check(!m.Routes.Single().ClosedAt(1),"multi-position closure does not imply adjacent closure");
            Check(m.Routes.Single().ClosedAt(2),"explicit multi-position closure includes last position");
        }
        private static void CanonicalTerminals()
        {
            var m=Model();
            Check(m.TerminalIds.Count==3,"selector common plus two throws explicit");
            Check(m.TerminalIds.Distinct().Count()==3,"terminal inventory distinct");
            Check(m.Routes.All(r=>m.TerminalIds.Contains(r.CommonPin)&&m.TerminalIds.Contains(r.ThrowPin)),"every route endpoint belongs to actual inventory");
        }
        private static void RouteOrder()
        {
            var m=Model();
            var reversed=Rebuild(m,routes:m.Routes.Reverse());
            Check(reversed.Routes.First().Id==m.Routes.Last().Id,"route declaration order retained rather than hidden remap");
            Check(reversed.TerminalIds.OrderBy(x=>x).SequenceEqual(m.TerminalIds.OrderBy(x=>x)),"route reordering cannot change endpoint set");
        }
        private static void FailedTopologyEdit()
        {
            var m=Model();
            Reject(()=>Rebuild(m,routes:Array.Empty<SwitchContactRoute>()),"invalid route replacement refused");
            Check(m.Routes.Count==2,"failed topology reconstruction leaves original routes");
            Check(m.TerminalIds.Count==3,"failed topology reconstruction leaves original pins");
        }
        private static void ParameterPreflight()
        {
            var m=Model();
            var source=new PackageBoundaryFixture.Producer<SwitchContactRoute>(i=>m.Routes[i%2]);
            var values=Inputs(m);
            values.Remove("closedResistance");
            Reject(()=>Rebuild(m,routes:source,values:values),"invalid scalar inventory refused before external route enumeration");
            Check(source.Enumerations==0,"invalid scalars do not open route source");
            Check(source.Reads==0,"invalid scalars consume no route");
        }
        private static void ModelDescription()
        {
            string text=Model().Describe();
            Check(text.Contains("finite resistance"),"description retains finite-contact limitation");
            Check(text.Contains("not a simulated arc"),"description cannot imply arc physics");
            Check(text.Contains("not measured random statistics"),"description discloses deterministic bounce");
            Check(text.Contains("no manufacturer calibration",StringComparison.OrdinalIgnoreCase)||text.Contains("manufacturer calibration"),"description retains calibration limitation");
        }
    }
}
