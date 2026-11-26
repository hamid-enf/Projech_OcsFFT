using System;
using System.Net;
using System.Net.Sockets;
using Enf.OcsFFT.SyntheticPeer;

internal static class Program
{
    private static int Main(string[] args)
    {
        int port=50002;
        if(args.Length>1 || (args.Length==1 && (!int.TryParse(args[0],out port) || port<1 || port>65535)))
        {Console.Error.WriteLine("Usage: Enf2SyntheticPeer [loopback-port 1..65535]");return 2;}
        TcpListener listener=null;
        try
        {
            listener=new TcpListener(IPAddress.Loopback,port);listener.Start(1);
            Console.WriteLine("SYNTHETIC ONLY — listening on 127.0.0.1:"+port+"; one client, max 5 minutes; Ctrl+C to exit.");
            long sent=SyntheticTcpPeer.ServeOne(listener,300,Console.WriteLine);
            Console.WriteLine("Frames written: "+sent+"; no hardware, tail or throughput claim.");
            return 0;
        }
        catch(Exception ex) {Console.Error.WriteLine("Synthetic peer failed: "+ex.Message);return 1;}
        finally {if(listener!=null)listener.Stop();}
    }
}
