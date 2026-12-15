using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchScalarSnapshotBoundaryTests
    {
        public static void Run()
        {
            ConstructorIsolation();
            IndexIsolation();
            ExportIsolation();
            IndependentReads();
            SupportDimensions();
            LowerSupport();
            UpperSupport();
            ExplicitOpen();
            SingletonSupport();
            InputDictionary();
            WrongUnit();
            WrongName();
            MissingInput();
            ExtraInput();
            NullInput();
            NullRow();
            Interval();
            Unsupported();
            Frequency();
            BlankEvidence();
            IndependentEvidence();
            NoOpEdit();
            ChangedEdit();
            UnrelatedEdit();
        }
        private static void ConstructorIsolation()
        {
            var m=Model();
            var values=Inputs(m);
            var next=Rebuild(m,values:values);
            values["closedResistance"].Validity=new ValidityRange("other","other",null,null);
            Check(next["closedResistance"].Validity==null,"caller support assignment cannot alter retained contact law");
            Check(next.Resistance(true,25)==.05,"caller metadata cannot change numerical contact law");
        }
        private static void IndexIsolation()
        {
            var m=Model();
            var p=m["closedResistance"];
            p.Validity=new ValidityRange("other","other",0,1);
            p.ValidWithinFrequency(1,1000);
            Check(m["closedResistance"].Validity==null,"indexer returns independent support container");
            Check(m["closedResistance"].FrequencyValidity==null,"indexer cannot inject frequency dependence after validation");
            Check(m.Resistance(true,25)==.05,"export mutation cannot change reference contact resistance");
        }
        private static void ExportIsolation()
        {
            var m=Model();
            foreach(var p in m.Parameters) p.Validity=new ValidityRange("other","other",null,null);
            Check(m.Parameters.All(p=>p.Validity==null),"ordered export cannot mutate any retained support");
            Check(m.Parameters.Count()==ContactSwitchModel.Keys.Count,"export isolation retains complete input inventory");
        }
        private static void IndependentReads()
        {
            var m=Model();
            var a=m["closedResistance"];
            var b=m["closedResistance"];
            Check(!ReferenceEquals(a,b),"repeated index reads independently owned");
            Check(!ReferenceEquals(a,m.Parameters.First(p=>p.Name==a.Name)),"index and sequence do not alias mutable scalar metadata");
            Check(ReferenceEquals(a.Provenance,b.Provenance),"immutable evidence can remain shared");
        }
        private static void SupportDimensions()
        {
            var doc=Supported(.01,.1);
            CheckSupport(doc.Assembly.Electrical["closedResistance"],.01,.1);
            CheckSupport(doc.Assembly.Electrical.Parameters.Single(p=>p.Name=="closedResistance"),.01,.1);
            Check(doc.Assembly.Electrical["closedResistance"].Unit=="ohm","foreign support unit cannot relabel coefficient unit");
        }
        private static void LowerSupport()
        {
            var m=Supported(.01,null).Assembly.Electrical;
            CheckSupport(m["closedResistance"],.01,null);
            Check(m.Resistance(true,25)==.05,"lower support cannot modify law value");
        }
        private static void UpperSupport()
        {
            var m=Supported(null,.1).Assembly.Electrical;
            CheckSupport(m["closedResistance"],null,.1);
            Check(m.PoleCount==1,"upper support cannot alter pole count");
        }
        private static void ExplicitOpen()
        {
            var m=Supported().Assembly.Electrical;
            CheckSupport(m["closedResistance"],null,null);
            Check(m["closedResistance"].Validity!=null,"explicit unbounded support differs from absent annotation");
        }
        private static void SingletonSupport()
        {
            var m=Supported(.05,.05).Assembly.Electrical;
            CheckSupport(m["closedResistance"],.05,.05);
            Check(m["closedResistance"].Validity.Contains(.05),"support endpoints inclusive");
            Check(!m["closedResistance"].Validity.Contains(.06),"singleton annotation excludes other values");
        }
        private static void InputDictionary()
        {
            var m=Model();
            var values=Inputs(m);
            var next=Rebuild(m,values:values);
            values.Clear();
            Check(next.Parameters.Count()==14,"caller dictionary clear cannot erase validated inputs");
            Check(next["openResistance"].Typ==1e8,"caller dictionary clear cannot erase explicit leakage");
        }
        private static void WrongUnit()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","V",.05,Evidence);
            Reject(()=>Rebuild(m,values:values),"contact resistance cannot be mislabeled as voltage");
        }
        private static void WrongName()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"]=ParameterSpec.Exact("different","ohm",.05,Evidence);
            Reject(()=>Rebuild(m,values:values),"dictionary key cannot hide mismatched coefficient identity");
        }
        private static void MissingInput()
        {
            var m=Model();
            var values=Inputs(m);
            Check(values.Remove("closedResistance"),"fixture removes required coefficient");
            Reject(()=>Rebuild(m,values:values),"missing contact coefficient cannot infer default");
        }
        private static void ExtraInput()
        {
            var m=Model();
            var values=Inputs(m);
            values.Add("invented",ParameterSpec.Exact("invented","1",1,Evidence));
            Reject(()=>Rebuild(m,values:values),"extra model coefficient cannot be silently ignored");
        }
        private static void NullInput()
        {
            var m=Model();
            Reject(()=>new ContactSwitchModel(m.Id,m.Action,m.Transfer,m.PoleCount,m.PositionCount,m.RestPosition,m.Routes,null),"null scalar inventory refused");
        }
        private static void NullRow()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"]=null;
            Reject(()=>Rebuild(m,values:values),"null scalar row refused");
        }
        private static void Interval()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"]=new ParameterSpec("closedResistance","ohm",.04,.05,.06,Evidence);
            Reject(()=>Rebuild(m,values:values),"exact switch law cannot silently choose uncertain nominal");
        }
        private static void Unsupported()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"].Validity=new ValidityRange("r","ohm",.1,1);
            Reject(()=>Rebuild(m,values:values),"nominal must lie inside retained support");
        }
        private static void Frequency()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"].ValidWithinFrequency(1,1000);
            Reject(()=>Rebuild(m,values:values),"scalar contact law refuses frequency-dependent input");
            Check(m["closedResistance"].FrequencyValidity==null,"refused input cannot mutate source law");
        }
        private static void BlankEvidence()
        {
            var m=Model();
            var values=Inputs(m);
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","ohm",.05,new Provenance(SourceKind.UserDefined," "));
            Reject(()=>Rebuild(m,values:values),"blank attribution cannot enter retained switch scalar");
        }
        private static void IndependentEvidence()
        {
            var m=Model();
            var values=Inputs(m);
            var evidence=new Provenance(SourceKind.UserDefined,"source","page",2,"revision");
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","ohm",.05,evidence);
            var next=Rebuild(m,values:values);
            Check(ReferenceEquals(next["closedResistance"].Provenance,evidence),"immutable scalar evidence retained exactly");
            Check(next["closedResistance"].Provenance.UncertaintyPct==2,"source uncertainty distinct from scalar exactness");
        }
        private static void NoOpEdit()
        {
            var m=Supported(.01,.1).Assembly.Electrical;
            var next=m.With("closedResistance",.05,null);
            CheckSupport(next["closedResistance"],.01,.1);
            Check(next["closedResistance"].Provenance.Reference==m["closedResistance"].Provenance.Reference,"no-op edit preserves evidence");
        }
        private static void ChangedEdit()
        {
            var m=Supported(.01,.1).Assembly.Electrical;
            var next=m.With("closedResistance",.06,Evidence);
            CheckSupport(next["closedResistance"],.01,.1);
            Check(next["closedResistance"].Typ==.06,"explicit changed value adopted");
            Check(m["closedResistance"].Typ==.05,"functional edit leaves source value");
            Check(ReferenceEquals(next["closedResistance"].Provenance,Evidence),"changed value uses supplied evidence");
        }
        private static void UnrelatedEdit()
        {
            var m=Supported().Assembly.Electrical;
            var next=m.With("openResistance",2e8,Evidence);
            CheckSupport(next["closedResistance"],null,null);
            Check(next["openResistance"].Typ==2e8,"unrelated leakage edit retained");
            Check(m["openResistance"].Typ==1e8,"unrelated functional edit cannot mutate source");
        }
    }
}
