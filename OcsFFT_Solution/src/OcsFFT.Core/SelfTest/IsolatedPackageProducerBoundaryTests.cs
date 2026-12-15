using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class IsolatedPackageProducerBoundaryTests
    {
        public static void Run()
        {
            Exact();
            OnePass();
            TooMany();
            Infinite();
            Throwing();
            Empty();
            Null();
            NullItem();
            Missing();
            Extra();
            Reverse();
            DuplicateNames();
            DuplicateNumbers();
            Renumbered();
            CaseSensitive();
            ArrayIsolation();
            ListIsolation();
            ReadOnly();
            AllFamilies();
            PerFamilyBudget();
            Recovery();
        }
        private static void Exact()
        {
            var p=CoupledBoundaryFixture.Package();
            var c=CoupledBoundaryFixture.Copy(p,p.Pins);
            CoupledBoundaryFixture.Check(c.Pins.Count==5,"relay keeps five explicit terminals");
            CoupledBoundaryFixture.Check(c.Pins.Select(x=>x.Id).SequenceEqual(new[] {"coil+","coil-","COM","NC","NO"}),"relay pin order explicit");
            CoupledBoundaryFixture.Check(c.Provenance.Reference==p.Provenance.Reference,"physical attribution retained");
        }
        private static void OnePass()
        {
            var p=CoupledBoundaryFixture.Package();
            var input=new Producer<IsolatedPackagePin>(i=>p.Pins[i],5);
            var c=CoupledBoundaryFixture.Copy(p,input);
            CoupledBoundaryFixture.Check(c.Pins.Count==5,"one-pass relay pins accepted");
            CoupledBoundaryFixture.Check(input.Reads==5,"relay exact producer read count");
            CoupledBoundaryFixture.Check(input.Enumerations==1,"relay producer consumed once");
            CoupledBoundaryFixture.Check(input.Disposed,"relay exact producer disposed");
        }
        private static void TooMany()
        {
            var p=CoupledBoundaryFixture.Package();
            var input=new Producer<IsolatedPackagePin>(i=>p.Pins[i%5],100);
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,input),"relay pin count bounded before full materialization");
            CoupledBoundaryFixture.Check(input.Reads==6,"relay stops at sixth item");
            CoupledBoundaryFixture.Check(input.Disposed,"relay oversized producer disposed");
            CoupledBoundaryFixture.Check(input.Enumerations==1,"relay oversized producer not retried");
        }
        private static void Infinite()
        {
            var p=CoupledBoundaryFixture.Package();
            var input=new Producer<IsolatedPackagePin>(i=>p.Pins[i%5]);
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,input),"infinite relay pin inventory refused");
            CoupledBoundaryFixture.Check(input.Reads==6,"infinite relay producer stops at family cardinality plus one");
            CoupledBoundaryFixture.Check(input.Disposed,"infinite relay producer disposed");
        }
        private static void Throwing()
        {
            var p=CoupledBoundaryFixture.Package();
            var input=new Producer<IsolatedPackagePin>(i=>p.Pins[i],5) {ThrowAt=2};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>CoupledBoundaryFixture.Copy(p,input),"physical producer error cannot return partial relay package");
            CoupledBoundaryFixture.Check(input.Reads==3,"relay failure stops at exact authored read");
            CoupledBoundaryFixture.Check(input.Disposed,"relay failure disposes producer");
            CoupledBoundaryFixture.Check(p.Pins.Count==5,"relay failure leaves source inventory");
        }
        private static void Empty()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,Array.Empty<IsolatedPackagePin>()),"relay cannot be pinless");
            CoupledBoundaryFixture.Check(p.Pins.Count==5,"empty-copy refusal cannot clear source");
        }
        private static void Null()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,null),"relay requires actual pin producer");
            CoupledBoundaryFixture.Check(p.Pins[0].Id=="coil+","null-copy refusal cannot clear source head");
        }
        private static void NullItem()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToArray();
            pins[2]=null;
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,pins),"relay cannot contain null common terminal");
            CoupledBoundaryFixture.Check(p.Pins[2].Id=="COM","null row cannot overwrite source common terminal");
        }
        private static void Missing()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,p.Pins.Take(4)),"relay NO terminal cannot be omitted");
            CoupledBoundaryFixture.Check(p.Pins.Last().Id=="NO","missing-copy refusal preserves actual NO terminal");
        }
        private static void Extra()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,p.Pins.Concat(p.Pins.Take(1))),"extra relay terminal cannot be ignored");
            CoupledBoundaryFixture.Check(p.Pins.Count==5,"extra-copy refusal cannot append source terminal");
        }
        private static void Reverse()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,p.Pins.Reverse()),"relay physical order cannot imply hidden electrical remap");
            CoupledBoundaryFixture.Check(p.Pins[0].Number==1,"reverse refusal leaves source numbering");
        }
        private static void DuplicateNames()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToArray();
            var old=pins[1];
            pins[1]=new IsolatedPackagePin(pins[0].Id,2,old.BodyAnchor,old.End);
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,pins),"duplicate coil+ cannot hide coil- terminal");
            CoupledBoundaryFixture.Check(p.Pins[1].Id=="coil-","duplicate refusal cannot relabel source coil");
        }
        private static void DuplicateNumbers()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToArray();
            var old=pins[1];
            pins[1]=new IsolatedPackagePin(old.Id,1,old.BodyAnchor,old.End);
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,pins),"duplicate physical number refused");
            CoupledBoundaryFixture.Check(p.Pins[1].Number==2,"duplicate refusal retains source number");
        }
        private static void Renumbered()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.Select(pin=>new IsolatedPackagePin(pin.Id,pin.Number+1,pin.BodyAnchor,pin.End));
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,pins),"distinct but reordered numbering cannot hide pin remap");
            CoupledBoundaryFixture.Check(p.Pins[0].Number==1,"renumber refusal cannot change source first number");
        }
        private static void CaseSensitive()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToArray();
            var old=pins[2];
            pins[2]=new IsolatedPackagePin("com",old.Number,old.BodyAnchor,old.End);
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,pins),"lowercase common cannot alias explicit COM contract");
            CoupledBoundaryFixture.Check(p.Pins[2].Id=="COM","case refusal cannot normalize source label");
        }
        private static void ArrayIsolation()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToArray();
            var c=CoupledBoundaryFixture.Copy(p,pins);
            pins[0]=null;
            CoupledBoundaryFixture.Check(c.Pins[0]!=null,"caller array cannot clear retained relay pin");
            CoupledBoundaryFixture.Check(c.Pins[0].Id=="coil+","caller array cannot rename retained pin");
            CoupledBoundaryFixture.Check(c.Pins.Count==5,"caller array cannot change cardinality");
        }
        private static void ListIsolation()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=p.Pins.ToList();
            var c=CoupledBoundaryFixture.Copy(p,pins);
            pins.Clear();
            CoupledBoundaryFixture.Check(c.Pins.Count==5,"caller list clear cannot erase relay package");
            CoupledBoundaryFixture.Check(c.Pins[4].Id=="NO","caller list clear preserves last terminal");
        }
        private static void ReadOnly()
        {
            var p=CoupledBoundaryFixture.Package();
            var pins=(IList<IsolatedPackagePin>)p.Pins;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins.Clear(),"relay package inventory externally read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pins[0]=null,"relay pin replacement externally refused");
            CoupledBoundaryFixture.Check(p.Pins.Count==5,"failed external mutations retain inventory");
        }
        private static void AllFamilies()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=CoupledBoundaryFixture.Package(family);
                var c=CoupledBoundaryFixture.Copy(p,p.Pins);
                CoupledBoundaryFixture.Check(c.Family==family,"every existing coupled family remains constructible");
                CoupledBoundaryFixture.Check(c.Pins.Count==IsolatedFamilyPackage.PinNames(family).Count,"actual family pin count retained");
                CoupledBoundaryFixture.Check(c.MaximumSpan==p.MaximumSpan,"bounded materialization cannot alter physical span");
            }
        }
        private static void PerFamilyBudget()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var p=CoupledBoundaryFixture.Package(family);
                var input=new Producer<IsolatedPackagePin>(i=>p.Pins[i%p.Pins.Count]);
                CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,input),"every existing family infinite producer bounded");
                CoupledBoundaryFixture.Check(input.Reads==p.Pins.Count+1,"family-specific inventory budget stops at first excess");
                CoupledBoundaryFixture.Check(input.Disposed,"every family refused producer disposed");
            }
        }
        private static void Recovery()
        {
            var p=CoupledBoundaryFixture.Package();
            CoupledBoundaryFixture.Reject(()=>CoupledBoundaryFixture.Copy(p,p.Pins.Take(1)),"invalid intermediate copy refused");
            var c=CoupledBoundaryFixture.Copy(p,p.Pins);
            CoupledBoundaryFixture.Check(c.Pins.Count==5,"valid copy available after refusal");
            CoupledBoundaryFixture.Check(c.MotionClearance==p.MotionClearance,"recovery preserves relay motion envelope");
        }
    }
}
