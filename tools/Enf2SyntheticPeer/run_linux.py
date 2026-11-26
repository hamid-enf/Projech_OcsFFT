#!/usr/bin/env python3
"""Compile/run the actual peer on a supplied CoreCLR and test its TCP wire.
This is a host portability check, not a .NET 10, Windows or hardware test.
"""
import argparse, json, socket, struct, subprocess, tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
for name in ('dotnet','csc','runtime-dir'): p.add_argument('--'+name,required=True,type=Path)
a=p.parse_args()
refs=sorted(a.runtime_dir.glob('*.dll'))
if not refs: p.error('runtime not found')
mask64=(1<<64)-1
def expected(g,ch,width):
    x=(g+0x9e3779b97f4a7c15*(ch+1))&mask64
    x^=x>>30; x=(x*0xbf58476d1ce4e5b9)&mask64
    x^=x>>27; x=(x*0x94d049bb133111eb)&mask64; x^=x>>31
    bits=width*8; n=x&((1<<bits)-1)
    return n-(1<<bits) if n&(1<<(bits-1)) else n
def recv_exact(sock,n):
    data=b''
    while len(data)<n:
        block=sock.recv(n-len(data))
        if not block: raise EOFError('truncated peer stream')
        data+=block
    return data
def available_port():
    with socket.socket() as s:
        s.bind(('127.0.0.1',0));return s.getsockname()[1]
with tempfile.TemporaryDirectory(prefix='enf2-peer-') as d:
    d=Path(d);exe=d/'peer.dll'
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-unsafe','-langversion:7.3','-target:exe','-out:'+str(exe)]
    cmd += ['-r:'+str(r) for r in refs if r.name!='mscorlib.dll']
    cmd += [str(x) for x in sorted((root/'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/V2').glob('*.cs'))]
    cmd += [str(root/x) for x in ('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/SimdEnvelopePyramid.cs','OcsFFT_Solution/src/OcsFFT.Core/Fft/FftEngine.cs','tools/FrameV2Probe/NativeMemoryNet31Shim.cs.txt','tools/FrameV2Probe/PyramidDependenciesNet31Shim.cs.txt','tools/Enf2SyntheticPeer/SyntheticTcpPeer.cs','tools/Enf2SyntheticPeer/Program.cs')]
    subprocess.run(cmd,check=True)
    (d/'peer.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    def start():
        port=available_port();proc=subprocess.Popen([str(a.dotnet),str(exe),str(port)],stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,bufsize=1)
        line=proc.stdout.readline()
        if 'SYNTHETIC ONLY' not in line: raise RuntimeError('peer failed to start: '+line+proc.stderr.read())
        return port,proc
    for width in (1,2):
        port,proc=start()
        try:
            with socket.create_connection(('127.0.0.1',port),timeout=5) as conn:
                request=bytearray(40);request[:8]=b'EN2N'+bytes([2,1,40,width]);struct.pack_into('<IIQQ',request,8,3,65608,100000,1)
                # Exercise fragmented negotiation.
                conn.sendall(request[:9]);conn.sendall(request[9:]);response=recv_exact(conn,72)
                assert response[:8]==b'EN2N'+bytes([2,2,72,width]) and response[8:32]==request[8:32]
                stream,seq,g,epoch=struct.unpack_from('<QQQQ',response,32)
                assert stream and (seq,g,epoch)==(0,0,0)
                header=recv_exact(conn,72)
                assert header[:8]==b'ENF2'+bytes([2,0,width,72])
                sid,seq,g,count,mask,num,den,epoch,payload_size=struct.unpack_from('<QQQIIQQQI',header,8)
                assert (sid,seq,g,mask,num,den,epoch)==(stream,0,0,3,100000,1,0) and count==4096 and payload_size==count*2*width
                payload=recv_exact(conn,payload_size)
                for ch in range(2):
                    for i in range(128):
                        off=(ch*count+i)*width
                        value=struct.unpack_from('<b' if width==1 else '<h',payload,off)[0]
                        assert value==expected(g+i,ch,width)
            stdout,stderr=proc.communicate(timeout=8)
            assert proc.returncode==0,stdout+stderr
        finally:
            if proc.poll() is None: proc.kill();proc.wait()
        print('PASS peer subprocess EN2N/ENF2 int%d fragmented handshake and G/channel codes (loopback)'%(8*width))
    port,proc=start()
    try:
        with socket.create_connection(('127.0.0.1',port),timeout=5) as conn:
            request=bytearray(40);request[:8]=b'EN2N'+bytes([2,1,40,1]);struct.pack_into('<IIQQ',request,8,3,65608,1000001,1)
            conn.sendall(request)
            assert conn.recv(1)==b''
        stdout,stderr=proc.communicate(timeout=8)
        assert proc.returncode!=0 and 'Synthetic peer accepts only' in stderr
    finally:
        if proc.poll() is None: proc.kill();proc.wait()
    print('PASS peer refuses rates outside its bounded test capacity')
