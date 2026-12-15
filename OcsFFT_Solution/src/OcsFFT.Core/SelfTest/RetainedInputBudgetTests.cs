using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedInputBudgetTests
    {
        public static void Run()
        {
            ExactMaximum();
            MaximumPlusOneRules();
            MaximumPlusOneValues();
            InfiniteRules();
            InfiniteValues();
            ThrowingRules();
            ThrowingValues();
            OnePassRules();
            OnePassValues();
            NullRules();
            NullValues();
            EmptyRules();
            EmptyValues();
            NullRuleItem();
            NullValueItem();
            DuplicateRules();
            DuplicateValues();
            CallerRulesCopied();
            CallerValuesCopied();
            EducationalMaximum();
            EducationalInfinite();
            EducationalNull();
            PrimitiveTerminalsBounded();
            PrimitiveTerminalsDisposed();
            PrimitiveOnePass();
        }
        private sealed class Producer<T> : IEnumerable<T>
        {
            private readonly Func<int,T> _make;
            private readonly int _maximum;
            internal int Reads;
            internal int Enumerations;
            internal bool Disposed;
            internal int ThrowAt=-1;
            internal Producer(Func<int,T> make,int maximum=int.MaxValue) {_make=make;_maximum=maximum;}
            public IEnumerator<T> GetEnumerator()
            {
                Enumerations++;
                if(Enumerations>1) throw new InvalidOperationException("One-pass source was enumerated twice");
                try
                {
                    for(int i=0;i<_maximum;i++)
                    {
                        Reads++;
                        if(i==ThrowAt) throw new InvalidOperationException("Authored producer exception");
                        yield return _make(i);
                    }
                }
                finally {Disposed=true;}
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static InstrumentedRule R(int i) => Rule("p"+i);
        private static ParameterSpec V(int i) => ParameterSpec.Exact("p"+i,"ohm",10,Source);
        private static InstrumentedInputs Build(IEnumerable<InstrumentedRule> rules,IEnumerable<ParameterSpec> values)
        {
            return new InstrumentedInputs("bounded",rules,values);
        }
        private static void ExactMaximum()
        {
            var result=Build(Enumerable.Range(0,100).Select(R),Enumerable.Range(0,100).Select(V));
            Check(result.Rules.Count==100,"maximum 100-rule inventory accepted");
            Check(result.Export().Count==100,"maximum 100-input inventory accepted");
            Check(result["p0"]==10,"first maximum-budget coefficient retained");
            Check(result["p99"]==10,"last maximum-budget coefficient retained");
            Check(result.Export()[99].Name=="p99","last export follows rule order");
        }
        private static void MaximumPlusOneRules()
        {
            var rules=new Producer<InstrumentedRule>(R,101);
            Reject(()=>Build(rules,new[] {V(0)}),"101st rule refused before values contract");
            Check(rules.Reads==101,"rule refusal occurs at first excess item");
            Check(rules.Disposed,"over-budget rules iterator disposed");
            Check(rules.Enumerations==1,"over-budget rules traversed once");
        }
        private static void MaximumPlusOneValues()
        {
            var values=new Producer<ParameterSpec>(V,101);
            Reject(()=>Build(new[] {R(0)},values),"101st value refused before shape check");
            Check(values.Reads==101,"value refusal occurs at first excess item");
            Check(values.Disposed,"over-budget value iterator disposed");
            Check(values.Enumerations==1,"over-budget values traversed once");
        }
        private static void InfiniteRules()
        {
            var rules=new Producer<InstrumentedRule>(R);
            Reject(()=>Build(rules,new[] {V(0)}),"unbounded rules producer cannot be fully materialized");
            Check(rules.Reads==101,"unbounded rules stop at 101");
            Check(rules.Disposed,"unbounded rules disposed on refusal");
            Check(rules.Enumerations==1,"unbounded rules require no second enumeration");
        }
        private static void InfiniteValues()
        {
            var values=new Producer<ParameterSpec>(V);
            Reject(()=>Build(new[] {R(0)},values),"unbounded values producer cannot be fully materialized");
            Check(values.Reads==101,"unbounded values stop at 101");
            Check(values.Disposed,"unbounded values disposed on refusal");
            Check(values.Enumerations==1,"unbounded values require no second enumeration");
        }
        private static void ThrowingRules()
        {
            var rules=new Producer<InstrumentedRule>(R,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Build(rules,new[] {V(0)}),"rules producer error propagated");
            Check(rules.Reads==2,"throwing rules stop at producer error");
            Check(rules.Disposed,"throwing rule producer disposed");
            Check(rules.Enumerations==1,"throwing rule producer not retried");
        }
        private static void ThrowingValues()
        {
            var values=new Producer<ParameterSpec>(V,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Build(new[] {R(0)},values),"value producer error propagated");
            Check(values.Reads==2,"throwing values stop at producer error");
            Check(values.Disposed,"throwing value producer disposed");
            Check(values.Enumerations==1,"throwing value producer not retried");
        }
        private static void OnePassRules()
        {
            var rules=new Producer<InstrumentedRule>(R,2);
            var result=Build(rules,new[] {V(0),V(1)});
            Check(result.Rules.Count==2,"finite one-pass rules accepted");
            Check(rules.Reads==2,"finite one-pass rules read exactly once");
            Check(rules.Disposed,"successful rule producer disposed");
            Check(rules.Enumerations==1,"successful rule producer not re-enumerated");
        }
        private static void OnePassValues()
        {
            var values=new Producer<ParameterSpec>(V,2);
            var result=Build(new[] {R(0),R(1)},values);
            Check(result.Export().Count==2,"finite one-pass values accepted");
            Check(values.Reads==2,"finite one-pass values read exactly once");
            Check(values.Disposed,"successful value producer disposed");
            Check(values.Enumerations==1,"successful value producer not re-enumerated");
        }
        private static void NullRules()
        {
            Reject(()=>Build(null,new[] {V(0)}),"null rule producer refused");
            Check(Build(new[] {R(0)},new[] {V(0)})["p0"]==10,"null producer refusal leaves later independent construction usable");
        }
        private static void NullValues()
        {
            Reject(()=>Build(new[] {R(0)},null),"null value producer refused");
            Check(Build(new[] {R(0)},new[] {V(0)}).Export().Count==1,"null values refusal has no shared inventory side effect");
        }
        private static void EmptyRules()
        {
            Reject(()=>Build(Array.Empty<InstrumentedRule>(),Array.Empty<ParameterSpec>()),"empty independent law refused");
            Reject(()=>Build(Array.Empty<InstrumentedRule>(),new[] {V(0)}),"values cannot invent missing law rules");
        }
        private static void EmptyValues()
        {
            Reject(()=>Build(new[] {R(0)},Array.Empty<ParameterSpec>()),"missing required coefficient refused");
            Reject(()=>Build(new[] {R(0),R(1)},new[] {V(0)}),"incomplete later coefficient refused");
        }
        private static void NullRuleItem()
        {
            Reject(()=>Build(new InstrumentedRule[] {null},new[] {V(0)}),"null law rule refused");
            Reject(()=>Build(new[] {R(0),null},new[] {V(0),V(1)}),"null later law rule refused");
        }
        private static void NullValueItem()
        {
            Reject(()=>Build(new[] {R(0)},new ParameterSpec[] {null}),"null model input refused");
            Reject(()=>Build(new[] {R(0),R(1)},new[] {V(0),null}),"null later model input refused");
        }
        private static void DuplicateRules()
        {
            Reject(()=>Build(new[] {R(0),R(0)},new[] {V(0),V(1)}),"duplicate law key refused");
            Check(R(0).Key=="p0","duplicate refusal does not rename rule");
        }
        private static void DuplicateValues()
        {
            Reject(()=>Build(new[] {R(0),R(1)},new[] {V(0),V(0)}),"duplicate input key refused");
            Check(V(0).Name=="p0","duplicate refusal does not rename input");
        }
        private static void CallerRulesCopied()
        {
            var rules=new[] {R(0)};
            var result=Build(rules,new[] {V(0)});
            rules[0]=R(1);
            Check(result.Rules[0].Key=="p0","caller replacing rule array cannot rewrite retained inventory");
            Check(result["p0"]==10,"caller array mutation cannot remove retained coefficient");
            Reject(()=>{var unused=result["p1"];},"caller array mutation cannot add coefficient");
        }
        private static void CallerValuesCopied()
        {
            var values=new[] {V(0)};
            var result=Build(new[] {R(0)},values);
            values[0]=ParameterSpec.Exact("p0","ohm",20,Changed);
            Check(result["p0"]==10,"caller replacing input array cannot mutate private nominal");
            Check(result.Export()[0].Provenance.Reference==Source.Reference,"caller replacing input array cannot relabel private evidence");
        }
        private static void EducationalMaximum()
        {
            var values=InstrumentedInputs.Educational(Enumerable.Range(0,100).Select(R)).ToArray();
            Check(values.Length==100,"educational synthesis accepts maximum supported law inventory");
            Check(values[0].Name=="p0","educational synthesis retains first rule identity");
            Check(values[99].Name=="p99","educational synthesis retains last rule identity");
            Check(values.All(v=>v.Provenance.Source==SourceKind.UserDefined),"educational inventory never claims manufacturer evidence");
        }
        private static void EducationalInfinite()
        {
            var rules=new Producer<InstrumentedRule>(R);
            Reject(()=>InstrumentedInputs.Educational(rules).ToArray(),"educational helper bounds untrusted rule producer");
            Check(rules.Reads==101,"educational helper stops at first excess rule");
            Check(rules.Disposed,"educational helper disposes rejected rule producer");
            Check(rules.Enumerations==1,"educational helper consumes one pass");
        }
        private static void EducationalNull()
        {
            Reject(()=>InstrumentedInputs.Educational(null).ToArray(),"educational null rule inventory refused");
            Reject(()=>InstrumentedInputs.Educational(new InstrumentedRule[] {null}).ToArray(),"educational null rule item has controlled refusal");
            Check(InstrumentedInputs.Educational(new[] {R(0)}).Single().Typ==10,"educational helper recovers after malformed inventory");
        }
        private static KeyValuePair<string,string> Terminal(int index)
        {
            return new KeyValuePair<string,string>(index==0?"P":index==1?"N":"extra"+index,index==0?"positive":"negative");
        }
        private static void PrimitiveTerminalsBounded()
        {
            var terminals=new Producer<KeyValuePair<string,string>>(Terminal);
            Reject(()=>Primitive(terminals:terminals),"primitive terminal inventory cannot be materialized unbounded");
            Check(terminals.Reads==3,"two-pin primitive stops at third terminal");
            Check(terminals.Enumerations==1,"primitive terminal producer consumed once");
        }
        private static void PrimitiveTerminalsDisposed()
        {
            var terminals=new Producer<KeyValuePair<string,string>>(Terminal,3);
            Reject(()=>Primitive(terminals:terminals),"primitive excess terminal refused");
            Check(terminals.Disposed,"primitive excess terminal producer disposed");
            Check(terminals.Reads==3,"primitive excess terminal consumes no fourth item");
        }
        private static void PrimitiveOnePass()
        {
            var terminals=new Producer<KeyValuePair<string,string>>(Terminal,2);
            var result=Primitive(terminals:terminals);
            Check(result.Terminals.Count==2,"primitive accepts exact one-pass terminal inventory");
            Check(result.Terminals["P"]=="positive","primitive keeps positive explicit node");
            Check(result.Terminals["N"]=="negative","primitive keeps negative explicit node");
            Check(terminals.Reads==2,"primitive exact terminal producer read exactly once");
            Check(terminals.Disposed,"primitive successful terminal producer disposed");
            Check(terminals.Enumerations==1,"primitive terminal inventory not re-enumerated");
        }
    }
}
