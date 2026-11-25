using System;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Storage;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1 && args.Length != 2)
        {
            Console.Error.WriteLine("Usage: ApproximateRecordExport <ENFDEEP2 file> [new-output.csv]");
            return 2;
        }
        Console.Error.WriteLine("WARNING: every index and gap is estimated/uncertain; capture completeness is unverified. No physical alignment is established.");
        StreamWriter csv = null;
        try
        {
            if (args.Length == 2)
            {
                // CreateNew avoids overwriting a recording or any existing file.
                csv = new StreamWriter(new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
                csv.WriteLine("# ENFDEEP2: ALL indices/gaps estimated or unknown; capture completeness unverified");
                csv.WriteLine("channel,estimated_index,value");
            }
            long chunks = 0;
            long total = DeepRecordStream.ReadApproximateChunks(args[0], delegate(int channel, long index, double[] values, int count)
            {
                chunks++;
                if (csv == null) return;
                for (int i = 0; i < count; i++)
                {
                    csv.Write(channel.ToString(CultureInfo.InvariantCulture)); csv.Write(',');
                    csv.Write((index + i).ToString(CultureInfo.InvariantCulture)); csv.Write(',');
                    csv.WriteLine(values[i].ToString("R", CultureInfo.InvariantCulture));
                }
            });
            Console.WriteLine("Read {0} samples in {1} bounded slices. Close/physical completeness is NOT certified.", total, chunks);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Read/export failed: " + ex.Message + ". Any output may be partial.");
            return 1;
        }
        finally { if (csv != null) csv.Dispose(); }
    }
}
