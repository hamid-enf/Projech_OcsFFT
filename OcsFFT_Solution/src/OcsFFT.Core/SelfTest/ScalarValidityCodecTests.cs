using System;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ScalarValidityCodecTests
    {
        public static void Run()
        {
            Absent();
            Bounded();
            OpenLower();
            OpenUpper();
            BothOpen();
            ForeignDimension();
            EmptyLabels();
            Singleton();
            LegacyBounded();
            LegacyAbsent();
            LegacyHalfPair();
            LegacyReversed();
            LowerConflict();
            UpperConflict();
            NullConflict();
            MissingQuantity();
            MissingUnit();
            LabelBudgets();
            NonfiniteRecord();
            ReversedRecord();
            UnsupportedFrequency();
            NullArguments();
            CaptureIsolation();
            RestoreIsolation();
            RecordRoundtrip();
            CaptureLabelBudgets();
            LegacyAbsenceReplacesPreviousSupport();
            FailedRestorePreservesPreviousSupport();
        }
        private static ScalarValidityRecord Record(string quantity="coefficient",string unit="ohm",double? minimum=0,double? maximum=100)
        {
            return new ScalarValidityRecord {Quantity=quantity,Unit=unit,Minimum=minimum,Maximum=maximum};
        }
        private static void Absent()
        {
            var value=P();
            Check(ScalarValidityJson.Capture(value)==null,"absent scalar support has no extension record");
            ScalarValidityJson.Restore(value,null,null,null);
            Check(value.Validity==null,"absent legacy fields remain absent");
            Check(value.FrequencyValidity==null,"scalar codec cannot invent frequency support");
            Check(value.Typ==10,"support codec cannot alter nominal");
        }
        private static void Bounded()
        {
            var value=P().ValidWithin(0,100);
            var record=ScalarValidityJson.Capture(value);
            Check(record.Minimum==0,"capture retains lower boundary");
            Check(record.Maximum==100,"capture retains upper boundary");
            Check(record.Quantity=="coefficient","capture retains quantity");
            Check(record.Unit=="ohm","capture retains dimension");
            var reopened=P();
            ScalarValidityJson.Restore(reopened,0,100,record);
            Range(reopened.Validity,value.Validity,"bounded codec roundtrip");
        }
        private static void OpenLower()
        {
            var value=P().ValidWithin(null,100);
            var record=ScalarValidityJson.Capture(value);
            Check(!record.Minimum.HasValue,"capture preserves open lower");
            Check(record.Maximum==100,"capture preserves finite upper");
            var reopened=P();
            ScalarValidityJson.Restore(reopened,null,100,record);
            Range(reopened.Validity,value.Validity,"open lower codec roundtrip");
            Check(reopened.Validity.Contains(-1),"restored open lower remains open");
        }
        private static void OpenUpper()
        {
            var value=P().ValidWithin(0,null);
            var record=ScalarValidityJson.Capture(value);
            Check(record.Minimum==0,"capture preserves finite lower");
            Check(!record.Maximum.HasValue,"capture preserves open upper");
            var reopened=P();
            ScalarValidityJson.Restore(reopened,0,null,record);
            Range(reopened.Validity,value.Validity,"open upper codec roundtrip");
            Check(reopened.Validity.Contains(double.MaxValue),"restored open upper remains open");
        }
        private static void BothOpen()
        {
            var value=P().ValidWithin(null,null);
            var record=ScalarValidityJson.Capture(value);
            Check(record!=null,"explicit unbounded support not omitted");
            Check(!record.Minimum.HasValue&&!record.Maximum.HasValue,"explicit unbounded support retains null bounds");
            var reopened=P();
            ScalarValidityJson.Restore(reopened,null,null,record);
            Check(reopened.Validity!=null,"unbounded support remains distinct from absence after restore");
            Range(reopened.Validity,value.Validity,"fully open codec roundtrip");
        }
        private static void ForeignDimension()
        {
            var value=P();
            value.Validity=new ValidityRange("ambient","C",-20,85);
            var record=ScalarValidityJson.Capture(value);
            var reopened=P();
            ScalarValidityJson.Restore(reopened,-20,85,record);
            Check(reopened.Validity.Quantity=="ambient","codec cannot replace support quantity with parameter name");
            Check(reopened.Validity.Unit=="C","codec cannot replace support unit with parameter unit");
            Check(reopened.Unit=="ohm","support dimension cannot reinterpret coefficient dimension");
        }
        private static void EmptyLabels()
        {
            var value=P();
            ScalarValidityJson.Restore(value,0,100,Record("","",0,100));
            Check(value.Validity.Quantity=="","explicit empty normalized support quantity retained");
            Check(value.Validity.Unit=="","explicit empty normalized support unit retained");
            Check(value.Validity.Min==0,"empty labels cannot erase lower boundary");
            Check(value.Validity.Max==100,"empty labels cannot erase upper boundary");
        }
        private static void Singleton()
        {
            var value=P().ValidWithin(10,10);
            var record=ScalarValidityJson.Capture(value);
            var reopened=P();
            ScalarValidityJson.Restore(reopened,10,10,record);
            Check(reopened.Validity.Min==10,"singleton lower preserved");
            Check(reopened.Validity.Max==10,"singleton upper preserved");
            Check(reopened.Validity.Contains(10),"singleton includes nominal after restore");
            Check(!reopened.Validity.Contains(11),"singleton not widened after restore");
        }
        private static void LegacyBounded()
        {
            var value=P();
            ScalarValidityJson.Restore(value,0,100,null);
            Check(value.Validity.Quantity==value.Name,"old bounded records retain legacy name-derived quantity");
            Check(value.Validity.Unit==value.Unit,"old bounded records retain legacy coefficient unit");
            Check(value.Validity.Min==0,"old lower support preserved");
            Check(value.Validity.Max==100,"old upper support preserved");
        }
        private static void LegacyAbsent()
        {
            var value=P();
            ScalarValidityJson.Restore(value,null,null,null);
            Check(value.Validity==null,"old null pair remains absent not explicit unbounded claim");
            Check(value.Name=="coefficient","legacy absence cannot alter symbol");
            Check(value.Unit=="ohm","legacy absence cannot alter dimension");
            Check(value.Provenance.Reference==Source.Reference,"legacy absence cannot alter evidence");
        }
        private static void LegacyHalfPair()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,0,null,null),"old lower-only record remains ambiguous and refused");
            Reject(()=>ScalarValidityJson.Restore(value,null,100,null),"old upper-only record remains ambiguous and refused");
            Check(value.Validity==null,"legacy half-pair refusal cannot partly set support");
            Check(value.Typ==10,"legacy half-pair refusal cannot alter scalar");
        }
        private static void LegacyReversed()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,100,0,null),"old reversed pair refused");
            Check(value.Validity==null,"old reversed pair refusal leaves support absent");
            Reject(()=>ScalarValidityJson.Restore(value,double.NaN,100,null),"old NaN pair refused");
            Check(value.Validity==null,"old NaN pair refusal leaves support absent");
        }
        private static void LowerConflict()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,1,100,Record()),"explicit and legacy lower boundaries must agree");
            Check(value.Validity==null,"lower conflict cannot partially restore explicit metadata");
            Check(value.Typ==10,"lower conflict cannot overwrite nominal");
        }
        private static void UpperConflict()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,0,99,Record()),"explicit and legacy upper boundaries must agree");
            Check(value.Validity==null,"upper conflict leaves original support absent");
            Check(value.Provenance.Reference==Source.Reference,"upper conflict cannot relabel evidence");
        }
        private static void NullConflict()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,null,100,Record()),"explicit finite lower cannot disagree with legacy null");
            Reject(()=>ScalarValidityJson.Restore(value,0,null,Record()),"explicit finite upper cannot disagree with legacy null");
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(minimum:null)),"explicit open lower cannot disagree with legacy finite boundary");
            Check(value.Validity==null,"all representation conflicts leave support absent");
        }
        private static void MissingQuantity()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(quantity:null)),"explicit support quantity cannot be null");
            Check(value.Validity==null,"missing quantity refusal leaves original support");
        }
        private static void MissingUnit()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(unit:null)),"explicit support dimension cannot be null");
            Check(value.Validity==null,"missing unit refusal leaves original support");
        }
        private static void LabelBudgets()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(quantity:new string('q',101))),"support quantity budget enforced");
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(unit:new string('u',41))),"support unit budget enforced");
            ScalarValidityJson.Restore(value,0,100,Record(new string('q',100),new string('u',40)));
            Check(value.Validity.Quantity.Length==100,"maximum supported quantity retained");
            Check(value.Validity.Unit.Length==40,"maximum supported support unit retained");
        }
        private static void NonfiniteRecord()
        {
            var value=P();
            Reject(()=>ScalarValidityJson.Restore(value,double.PositiveInfinity,null,Record(minimum:double.PositiveInfinity,maximum:null)),"matching explicit infinite boundary still refused");
            Reject(()=>ScalarValidityJson.Restore(value,null,double.NegativeInfinity,Record(minimum:null,maximum:double.NegativeInfinity)),"matching explicit negative infinite boundary refused");
            Check(value.Validity==null,"nonfinite restore cannot install invalid support");
        }
        private static void ReversedRecord()
        {
            var value=P().ValidWithin(0,100);
            var original=value.Validity;
            Reject(()=>ScalarValidityJson.Restore(value,100,0,Record(minimum:100,maximum:0)),"matching but reversed explicit interval refused");
            Check(ReferenceEquals(original,value.Validity),"failed restore preserves existing valid support object");
            Check(value.Validity.Max==100,"failed restore preserves existing upper bound");
        }
        private static void UnsupportedFrequency()
        {
            var value=P().ValidWithinFrequency(1,1000);
            Reject(()=>ScalarValidityJson.Capture(value),"scalar codec cannot silently discard a frequency restriction");
            Check(value.FrequencyValidity.Max==1000,"capture refusal retains original frequency claim");
            Check(value.Validity==null,"capture refusal cannot convert frequency to scalar support");
        }
        private static void NullArguments()
        {
            Reject(()=>ScalarValidityJson.Capture(null),"capture requires explicit scalar");
            Reject(()=>ScalarValidityJson.Restore(null,null,null,null),"restore requires explicit scalar");
            Check(P().Typ==10,"null codec inputs cannot change later independent parameter");
        }
        private static void CaptureIsolation()
        {
            var value=P().ValidWithin(0,100);
            var record=ScalarValidityJson.Capture(value);
            record.Minimum=5;
            record.Maximum=50;
            record.Quantity="changed";
            Check(value.Validity.Min==0,"mutable DTO lower cannot mutate domain range");
            Check(value.Validity.Max==100,"mutable DTO upper cannot mutate domain range");
            Check(value.Validity.Quantity=="coefficient","mutable DTO quantity cannot mutate domain range");
        }
        private static void RestoreIsolation()
        {
            var value=P();
            var record=Record();
            ScalarValidityJson.Restore(value,0,100,record);
            record.Unit="V";
            record.Minimum=5;
            Check(value.Validity.Unit=="ohm","restored range cannot alias mutable DTO unit");
            Check(value.Validity.Min==0,"restored range cannot alias mutable DTO lower");
            Check(value.Validity.Max==100,"restored range retains original DTO upper");
        }
        private static void LegacyAbsenceReplacesPreviousSupport()
        {
            var value=P().ValidWithin(0,100);
            ScalarValidityJson.Restore(value,null,null,null);
            Check(value.Validity==null,"restoring absent support clears previous support rather than leaking stale claim");
            Check(value.Typ==10,"restoring absence retains coefficient nominal");
            Check(value.Unit=="ohm","restoring absence retains coefficient dimension");
            Check(value.Provenance.Reference==Source.Reference,"restoring absence retains coefficient evidence");
        }
        private static void FailedRestorePreservesPreviousSupport()
        {
            var value=P();
            value.Validity=new ValidityRange("ambient","C",-20,85);
            var original=value.Validity;
            Reject(()=>ScalarValidityJson.Restore(value,0,100,Record(quantity:null)),"invalid support identity refused before replacing previous range");
            Check(ReferenceEquals(value.Validity,original),"failed support identity restore preserves previous range object");
            Check(value.Validity.Quantity=="ambient","failed restore preserves previous quantity");
            Check(value.Validity.Unit=="C","failed restore preserves previous dimension");
            Reject(()=>ScalarValidityJson.Restore(value,0,null,null),"legacy incomplete replacement refused before mutating previous range");
            Check(value.Validity.Min== -20,"failed legacy replacement preserves previous lower");
            Check(value.Validity.Max==85,"failed legacy replacement preserves previous upper");
        }
        private static void CaptureLabelBudgets()
        {
            var value=P();
            value.Validity=new ValidityRange(new string('q',101),"ohm",0,100);
            Reject(()=>ScalarValidityJson.Capture(value),"writer cannot emit a quantity label its own reader refuses");
            Check(value.Validity.Quantity.Length==101,"capture refusal cannot truncate caller quantity");
            value.Validity=new ValidityRange("coefficient",new string('u',41),0,100);
            Reject(()=>ScalarValidityJson.Capture(value),"writer cannot emit a support unit its own reader refuses");
            Check(value.Validity.Unit.Length==41,"capture refusal cannot truncate caller dimension");
            value.Validity=new ValidityRange(new string('q',100),new string('u',40),0,100);
            var record=ScalarValidityJson.Capture(value);
            Check(record.Quantity.Length==100,"writer accepts supported maximum quantity label");
            Check(record.Unit.Length==40,"writer accepts supported maximum support dimension");
        }
        private static void RecordRoundtrip()
        {
            var original=Record("ambient","C",null,85);
            string text=JsonSerializer.Serialize(original,Options);
            var reopened=JsonSerializer.Deserialize<ScalarValidityRecord>(text,Options);
            Check(reopened.Quantity=="ambient","support DTO JSON retains quantity");
            Check(reopened.Unit=="C","support DTO JSON retains unit");
            Check(!reopened.Minimum.HasValue,"support DTO JSON retains open lower");
            Check(reopened.Maximum==85,"support DTO JSON retains finite upper");
            Check(JsonSerializer.Serialize(reopened,Options)==text,"support DTO canonical JSON deterministic");
        }
    }
}
