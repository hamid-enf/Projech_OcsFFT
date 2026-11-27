using System;
using Enf.OcsFFT.Core.Can;
namespace Enf.OcsFFT.Core
{
    internal static class Can64Tests
    {
        public static void Run()
        {
            SelfTestHost.Section("CAN/DBC bit-width edge cases");
            string dbc = @"BO_ 10 Intel: 8 E
 SG_ Signed : 0|64@1- (1,0) [0|1] """" E
BO_ 11 Motor: 8 E
 SG_ Signed : 7|64@0- (1,0) [0|1] """" E
BO_ 12 Wide: 8 E
 SG_ Unsigned : 0|64@1+ (1,0) [0|1] """" E
BO_ 13 Enum: 8 E
 SG_ Value : 0|40@1+ (1,0) [0|1] """" E
VAL_ 13 Value 1 ""ONE"" ;
";
            CanDatabase database = CanDatabase.Parse(dbc);
            var positiveIntel = new byte[] { 5, 0, 0, 0, 0, 0, 0, 0 };
            var positiveMotor = new byte[] { 0, 0, 0, 0, 0, 0, 0, 5 };
            var negative = new byte[] { 255, 255, 255, 255, 255, 255, 255, 255 };
            var minIntel = new byte[] { 0, 0, 0, 0, 0, 0, 0, 128 };
            var minMotor = new byte[] { 128, 0, 0, 0, 0, 0, 0, 0 };
            SelfTestHost.Check(CanDecoder.DecodeFrame(database, 10, positiveIntel)[0].RawValue == 5
                && CanDecoder.DecodeFrame(database, 10, negative)[0].RawValue == -1
                && CanDecoder.DecodeFrame(database, 10, minIntel)[0].RawValue == long.MinValue,
                "dbc: signed 64-bit Intel decodes 5, -1 and Int64.MinValue without a masked shift");
            SelfTestHost.Check(CanDecoder.DecodeFrame(database, 11, positiveMotor)[0].RawValue == 5
                && CanDecoder.DecodeFrame(database, 11, negative)[0].RawValue == -1
                && CanDecoder.DecodeFrame(database, 11, minMotor)[0].RawValue == long.MinValue,
                "dbc: valid Motorola 7|64 field parses and preserves both sign extremes");
            bool refused = false;
            try { CanDecoder.DecodeFrame(database, 12, minIntel); }
            catch (ArgumentException ex) { refused = ex.Message.Contains("beyond Int64.MaxValue"); }
            SelfTestHost.Check(refused && CanDecoder.DecodeFrame(database, 12, positiveIntel)[0].RawValue == 5,
                "dbc: unsigned values beyond Int64.MaxValue are refused, never returned negative");
            var enumRows = CanDecoder.DecodeFrame(database, 13,
                new byte[] { 1, 0, 0, 0, 1, 0, 0, 0 });
            SelfTestHost.Check(enumRows[0].RawValue == 4294967297L && enumRows[0].Label == null,
                "dbc: a 40-bit raw value cannot alias an int-sized VAL_ label");
            bool intelOutside = Rejects("7|2@1+");
            bool motorOutside = Rejects("0|2@0+");
            bool motorInside = !Rejects("7|8@0+");
            SelfTestHost.Check(intelOutside && motorOutside && motorInside,
                "dbc: Intel and Motorola fields are bounded by the actual message length");
            bool extendedRefused = false;
            try
            {
                CanDatabase.Parse("BO_ 1 Byte: 1 E\n SG_ Value : 0|8@1+ (1,0) [0|1] \"\" E\n"
                    + "SG_MUL_VAL_ 1 Value Select 1-2;\n");
            }
            catch (ArgumentException ex)
            {
                extendedRefused = ex.Message.Contains("line 3") && ex.Message.Contains("multiplexing");
            }
            SelfTestHost.Check(extendedRefused,
                "dbc: extended multiplexing is refused with its line number, never silently skipped");
            CanDatabase namespaceOnly = CanDatabase.Parse("NS_ :\n SG_MUL_VAL_\n"
                + "BO_ 1 Byte: 1 E\n SG_ Value : 0|8@1+ (1,0) [0|1] \"\" E\n");
            SelfTestHost.Check(namespaceOnly.MessageCount == 1,
                "dbc: declaring SG_MUL_VAL_ in NS_ alone is not mistaken for an extended-mux statement");
        }
        private static bool Rejects(string signal)
        {
            try
            {
                CanDatabase.Parse("BO_ 1 Byte: 1 E\n SG_ Value : " + signal
                    + " (1,0) [0|1] \"\" E\n");
                return false;
            }
            catch (ArgumentException) { return true; }
        }
    }
}
