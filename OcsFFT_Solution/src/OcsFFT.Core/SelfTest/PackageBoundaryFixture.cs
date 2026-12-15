using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PackageBoundaryFixture
    {
        internal static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Authored unrun package/support boundary fixture");
        internal static void Check(bool value,string name) => SelfTestHost.Check(value,"package boundary: "+name);
        internal static void Reject(Action action,string name) => SelfTestHost.CheckThrows<ArgumentException>(action,"package refusal: "+name);
        internal static void Near(double a,double b,string name) => Check(double.IsFinite(a)&&Math.Abs(a-b)<1e-12,name);
        internal static AssemblyAnalogEnvelope Inline(IEnumerable<string> names=null)
        {
            return AssemblyAnalogEnvelope.Inline("fixture.package",.02,.01,.004,names??new[] {"P","N"},Evidence);
        }
        internal static AssemblyAnalogEnvelope Envelope(IEnumerable<AssemblyAnalogPin> pins=null)
        {
            return new AssemblyAnalogEnvelope("fixture.package",.02,.01,.004,"body","lead",Evidence,pins??Inline().Pins);
        }
        internal static InstrumentedPackage Package(InstrumentedFamily family=InstrumentedFamily.NtcThermistor)
        {
            return InstrumentedPackage.Educational(family);
        }
        internal static InstrumentedPackage Copy(InstrumentedPackage source,IEnumerable<InstrumentedPin> pins)
        {
            return new InstrumentedPackage(source.Id,source.Family,source.Length,source.Width,source.Height,source.LeadDiameter,
                source.WindowDiameter,source.MovingClearance,source.BodyMaterial,source.LeadMaterial,pins,source.Evidence);
        }
        internal static ProjectPhysicalSettings Settings(IEnumerable<KeyValuePair<string,double>> initial=null,bool nominal=false)
        {
            return new ProjectPhysicalSettings(.00001,.001,initial,nominal);
        }
        internal static KeyValuePair<string,double> Initial(string id,double value) => new KeyValuePair<string,double>(id,value);
        internal static CircuitGraph Graph(params string[] ids)
        {
            var result=new CircuitGraph();
            foreach(string id in ids) result.AddNet(new NetId(id),false);
            return result;
        }
        internal sealed class Producer<T> : IEnumerable<T>
        {
            private readonly Func<int,T> _item;
            private readonly int _count;
            internal int Reads;
            internal int Enumerations;
            internal bool Disposed;
            internal int ThrowAt=-1;
            internal Producer(Func<int,T> item,int count=int.MaxValue) {_item=item;_count=count;}
            public IEnumerator<T> GetEnumerator()
            {
                Enumerations++;
                if(Enumerations>1) throw new InvalidOperationException("Authored one-pass producer enumerated twice");
                try
                {
                    for(int i=0;i<_count;i++)
                    {
                        Reads++;
                        if(i==ThrowAt) throw new InvalidOperationException("Authored producer failure");
                        yield return _item(i);
                    }
                }
                finally {Disposed=true;}
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
