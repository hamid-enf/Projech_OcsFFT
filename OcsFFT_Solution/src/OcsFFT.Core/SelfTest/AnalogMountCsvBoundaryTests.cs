using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Parts;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogMountCsvBoundaryTests
    {
        public static void Run()
        {
            CompleteRows();
            FieldInventory();
            PinInventory();
            CapabilityFields();
            RefusalFields();
            CultureIndependent();
            EmptyCsv();
            InputBound();
            SnapshotRows();
        }
        private static List<string[]> Parse(string text)
        {
            var rows=new List<string[]>();
            var fields=new List<string>();
            var field=new StringBuilder();
            bool quoted=false;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];
                if(c=='"')
                {
                    if(quoted&&i+1<text.Length&&text[i+1]=='"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else quoted=!quoted;
                }
                else if(c==','&&!quoted)
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else if(c=='\n'&&!quoted)
                {
                    fields.Add(field.ToString());
                    field.Clear();
                    rows.Add(fields.ToArray());
                    fields.Clear();
                }
                else field.Append(c);
            }
            if(quoted||field.Length!=0||fields.Count!=0)
                throw new ArgumentException("Authored CSV witness requires complete quoted fields and terminal newline.");
            return rows;
        }
        private static AnalogMountInventory Inventory()
        {
            return AnalogMountInventory.Inspect(new AnalogCatalog().Entries);
        }
        private static void CompleteRows()
        {
            var inventory=Inventory();
            var rows=Parse(inventory.Csv());
            Check(rows.Count==inventory.Rows.Count+1,"CSV includes exactly one header plus one row per actual selectable library entry");
            Check(rows.Skip(1).Select(r=>r[0]).SequenceEqual(inventory.Rows.Select(r=>r.Key)),"CSV row identities follow deterministic exact-key inventory order");
        }
        private static void FieldInventory()
        {
            var inventory=Inventory();
            var rows=Parse(inventory.Csv());
            Check(rows.All(r=>r.Length==9),"quoted names and refusal text do not change CSV column count");
            for(int i=0;i<inventory.Rows.Count;i++)
            {
                var row=inventory.Rows[i];
                var fields=rows[i+1];
                Check(fields[1]==row.Name,"CSV preserves full unescaped display name");
                Check(fields[2]==row.Route.ToString(),"CSV preserves explicit native/retained/connector route classification");
            }
        }
        private static void PinInventory()
        {
            var inventory=Inventory();
            var rows=Parse(inventory.Csv());
            for(int i=0;i<inventory.Rows.Count;i++)
            {
                var expected=inventory.Rows[i];
                var actual=rows[i+1];
                Check(int.Parse(actual[3],CultureInfo.InvariantCulture)==expected.Pins.Count,"CSV pin count includes every actual device terminal");
                Check(actual[4]==string.Join(" | ",expected.Pins),"CSV pin inventory cannot fall back to generic first-two-pin mapping");
            }
        }
        private static void CapabilityFields()
        {
            var inventory=Inventory();
            var rows=Parse(inventory.Csv());
            for(int i=0;i<inventory.Rows.Count;i++)
            {
                var expected=inventory.Rows[i];
                var actual=rows[i+1];
                Check(actual[5]==(expected.CanAttachRigidCarrier?"true":"false"),"CSV capability flag matches actual carrier-construction boundary");
                if(expected.CanAttachRigidCarrier)
                {
                    Near(double.Parse(actual[6],CultureInfo.InvariantCulture),expected.CarrierLength.Value,"CSV carrier length is actual separately declared geometry");
                    Near(double.Parse(actual[7],CultureInfo.InvariantCulture),expected.CarrierWidth.Value,"CSV carrier width is actual separately declared geometry");
                }
                else Check(actual[6]==""&&actual[7]=="","unsupported carrier route has no invented numerical outline");
            }
        }
        private static void RefusalFields()
        {
            var inventory=Inventory();
            var rows=Parse(inventory.Csv());
            for(int i=0;i<inventory.Rows.Count;i++)
                Check(rows[i+1][8]==(inventory.Rows[i].CarrierRefusal??""),"CSV retains full unsupported-route explanation without dropping punctuation");
        }
        private static void CultureIndependent()
        {
            var inventory=Inventory();
            string before=inventory.Csv();
            var original=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(inventory.Csv()==before,"decimal-comma locale cannot corrupt machine-readable carrier dimensions");
            }
            finally
            {
                CultureInfo.CurrentCulture=original;
            }
        }
        private static void EmptyCsv()
        {
            var empty=AnalogMountInventory.Inspect(Array.Empty<AnalogCatalogEntry>());
            var rows=Parse(empty.Csv());
            Check(rows.Count==1&&rows[0].Length==9,"empty explicit inventory still has one well-formed schema row");
        }
        private static void InputBound()
        {
            var entry=new AnalogCatalog().Entries.First();
            Reject(()=>AnalogMountInventory.Inspect(Enumerable.Repeat(entry,1001)),"mount inventory refuses input exceeding explicit row budget");
        }
        private static void SnapshotRows()
        {
            var source=new AnalogCatalog().Entries.Take(2).ToList();
            var inventory=AnalogMountInventory.Inspect(source);
            string before=inventory.Csv();
            source.Clear();
            Check(inventory.Rows.Count==2,"mount inventory owns its selected row snapshot");
            Check(inventory.Csv()==before,"caller selection mutation cannot rewrite published inventory");
        }
    }
}
