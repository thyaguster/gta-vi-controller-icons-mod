// Synthetic title fixture only: no game code, assets or process injection.
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
class NativeSmoke {
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibrary(string p);
    [DllImport("kernel32",SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr m,string n);
    [DllImport("kernel32")] static extern bool VirtualProtect(IntPtr p,UIntPtr n,uint value,out uint previous);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void Movie(IntPtr self,IntPtr output,IntPtr location);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void Assign(IntPtr output,IntPtr text);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate uint Marker();
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate int Factory(ref Guid iid,out IntPtr value);
    static List<IntPtr> allocations=new List<IntPtr>();
    static IntPtr Alloc(byte[] bytes){var p=Marshal.AllocHGlobal(bytes.Length);Marshal.Copy(bytes,0,p,bytes.Length);allocations.Add(p);return p;}
    static IntPtr Ui(string text){var b=Encoding.UTF8.GetBytes(text+"\0");var all=new byte[12+b.Length];b.CopyTo(all,12);return Alloc(all);}
    static void SetString(IntPtr output,IntPtr text){Marshal.WriteIntPtr(output,Ui(Marshal.PtrToStringAnsi(text)));}
    static Assign assign=SetString;
    static void W16(byte[] b,int at,ushort n){BitConverter.GetBytes(n).CopyTo(b,at);}
    static void W32(byte[] b,int at,uint n){BitConverter.GetBytes(n).CopyTo(b,at);}
    static byte[] FakeTitle(){
        var b=new byte[0x2200];W16(b,0,0x5a4d);W32(b,60,0x80);W32(b,0x80,0x4550);
        W16(b,0x84,0x8664);W16(b,0x86,3);W32(b,0x88,1794606036);W16(b,0x94,240);W16(b,0x96,0x2023);
        int o=0x98;W16(b,o,0x20b);W32(b,o+4,4096);W32(b,o+8,4096);W32(b,o+20,0xebb000);BitConverter.GetBytes(0x190000000L).CopyTo(b,o+24);
        W32(b,o+32,4096);W32(b,o+36,512);W16(b,o+40,6);W16(b,o+48,6);
        W32(b,o+56,0xb06d000);W32(b,o+60,512);W16(b,o+68,3);W16(b,o+70,0x100);
        BitConverter.GetBytes(0x100000L).CopyTo(b,o+72);BitConverter.GetBytes(0x1000L).CopyTo(b,o+80);
        BitConverter.GetBytes(0x100000L).CopyTo(b,o+88);BitConverter.GetBytes(0x1000L).CopyTo(b,o+96);W32(b,o+108,16);
        int s=o+240;Encoding.ASCII.GetBytes(".pad").CopyTo(b,s);W32(b,s+8,0xeba000);W32(b,s+12,0x1000);W32(b,s+36,0xc0000040);s+=40;Encoding.ASCII.GetBytes(".text").CopyTo(b,s);W32(b,s+8,0x5438000);W32(b,s+12,0xebb000);W32(b,s+16,4096);W32(b,s+20,512);W32(b,s+36,0x60000020);
        s+=40;Encoding.ASCII.GetBytes(".data").CopyTo(b,s);W32(b,s+8,0x4d7a000);W32(b,s+12,0x62f3000);W32(b,s+16,4096);W32(b,s+20,0x1200);W32(b,s+36,0xc0000040);
        b[512+0xa80]=0xc3; // original builder returns without changing fixture's answer
        return b;
    }
    static byte[] Tag(ushort code,byte[] body){using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write((ushort)((code<<6)|63));w.Write(body.Length);w.Write(body);return s.ToArray();}}
    static byte[] Body(Action<BinaryWriter> f){using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){f(w);return s.ToArray();}}
    static byte[] IconMovie(){
        var icons=new List<int>();for(int n=4;n<=39;n++)icons.Add(n);icons.Add(58);icons.Add(59);
        return Body(w=>{
            w.Write(new byte[]{71,70,88,11,0,0,0,0,0,0,30,1,0});
            foreach(int n in icons)for(int j=0;j<3;j++)w.Write(Tag(32,Body(x=>{x.Write((ushort)(n*100+j));x.Write((ushort)0xcdab);})));
            for(int i=0;i<icons.Count;i++)w.Write(Tag(39,Body(x=>{x.Write((ushort)(60000+i));x.Write((ushort)0);for(int j=0;j<3;j++)x.Write(Tag(26,Body(y=>{y.Write((byte)6);y.Write((ushort)(j+1));y.Write((ushort)(icons[i]*100+j));})));x.Write(Tag(0,new byte[0]));})));
            w.Write(Tag(76,Body(x=>{x.Write((ushort)icons.Count);for(int i=0;i<icons.Count;i++){x.Write((ushort)(60000+i));x.Write(Encoding.ASCII.GetBytes("icon_"+icons[i]+"\0"));}})));w.Write(Tag(0,new byte[0]));
        });
    }
    static int Main(string[] args){try{
        string folder=Path.GetFullPath(args[0]),style=args[1];Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"larp-button-icons.ini"),"style="+style+"\r\n");
        string image=Path.Combine(folder,"synthetic-title.dll");File.WriteAllBytes(image,FakeTitle());
        IntPtr title=LoadLibrary(image);if(title==IntPtr.Zero)throw new Exception("Synthetic title load failed: "+Marshal.GetLastWin32Error());
        IntPtr assignCode=IntPtr.Add(title,0xebba60);uint old;VirtualProtect(assignCode,(UIntPtr)16,0x40,out old);
        byte[] jump=new byte[12];jump[0]=0x48;jump[1]=0xb8;BitConverter.GetBytes(Marshal.GetFunctionPointerForDelegate(assign).ToInt64()).CopyTo(jump,2);jump[10]=0xff;jump[11]=0xe0;Marshal.Copy(jump,0,assignCode,12);VirtualProtect(assignCode,(UIntPtr)16,old,out old);
        IntPtr slot=IntPtr.Add(title,0x62f3388),original=IntPtr.Add(title,0xebba80);Marshal.WriteIntPtr(slot,original);
        IntPtr mod=LoadLibrary(Path.Combine(folder,"dxgi.dll"));if(mod==IntPtr.Zero)throw new Exception("Mod load failed");
        foreach(string name in new[]{"CreateDXGIFactory","CreateDXGIFactory1","CreateDXGIFactory2","DXGIGetDebugInterface1","MenyooDX12CaptureInputV1","LarpButtonIconsMarker"})if(GetProcAddress(mod,name)==IntPtr.Zero)throw new Exception("Missing export "+name);
        var marker=(Marker)Marshal.GetDelegateForFunctionPointer(GetProcAddress(mod,"LarpButtonIconsMarker"),typeof(Marker));if(marker()!=0x20000)throw new Exception("Wrong marker");
        bool chained=File.Exists(Path.Combine(folder,"button-icons-chain.dll"));
        var capture=(Marker)Marshal.GetDelegateForFunctionPointer(GetProcAddress(mod,"MenyooDX12CaptureInputV1"),typeof(Marker));if(capture()!=(chained?3u:0u))throw new Exception("Menyoo input-capture forwarding failed");
        var factory=(Factory)Marshal.GetDelegateForFunctionPointer(GetProcAddress(mod,"CreateDXGIFactory1"),typeof(Factory));Guid iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");IntPtr value;int hr=factory(ref iid,out value);if(hr<0||value==IntPtr.Zero)throw new Exception("DXGI forwarding failed: "+hr);Marshal.Release(value);
        if(chained){IntPtr chain=LoadLibrary(Path.Combine(folder,"button-icons-chain.dll"));var count=(Marker)Marshal.GetDelegateForFunctionPointer(GetProcAddress(chain,"FixtureCallCount"),typeof(Marker));if(count()!=1)throw new Exception("Factory did not pass through original chain");}
        if(style=="Xbox"){Thread.Sleep(300);if(Marshal.ReadIntPtr(slot)!=original)throw new Exception("Xbox should leave movie slot unchanged");Console.WriteLine("PASS Xbox: original artwork and DXGI forwarding");return 0;}
        for(int i=0;i<500&&Marshal.ReadIntPtr(slot)==original;i++)Thread.Sleep(10);
        if(Marshal.ReadIntPtr(slot)==original)throw new Exception("Mod did not hook recognized synthetic title");
        var callback=(Movie)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(slot),typeof(Movie));
        byte[] movie=File.ReadAllBytes(args[2]);IntPtr moviePtr=Alloc(movie);
        string memory="memory:$"+moviePtr.ToInt64().ToString("X16")+","+movie.Length+",0:fixture";
        IntPtr output=Alloc(new byte[8]),location=Alloc(new byte[16]);Marshal.WriteIntPtr(location,8,Ui("icons"));Marshal.WriteIntPtr(output,Ui(memory));Marshal.WriteInt32(location,0);callback(IntPtr.Zero,output,location);
        Marshal.WriteInt32(location,3);Marshal.WriteIntPtr(output,Ui(memory));callback(IntPtr.Zero,output,location);
        string answer=Marshal.PtrToStringAnsi(IntPtr.Add(Marshal.ReadIntPtr(output),12));
        if(answer==memory||!answer.Contains(":darner:icons"))throw new Exception("Icon movie was not replaced: "+answer);
        int comma=answer.IndexOf(',');long address=Convert.ToInt64(answer.Substring(8,comma-8),16);int len=int.Parse(answer.Substring(comma+1).Split(',')[0]);byte[] redrawn=new byte[len];Marshal.Copy((IntPtr)address,redrawn,0,len);
        if(len<=movie.Length||redrawn[0]!=71||redrawn[1]!=70||redrawn[2]!=88)throw new Exception("Replacement is not a redrawn GFX movie");
        Console.WriteLine("PASS "+style+": DLL loaded, DXGI forwarded, title hooked, actual icon movie replaced ("+movie.Length+" -> "+len+" bytes)");return 0;
    }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
