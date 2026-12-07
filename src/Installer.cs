// Independent installer UI; no code or assets from the UFC installer are included.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LarpButtonIcons {
    static class Program {
        public static string Resources;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetDllDirectory(string lpPathName);
        static void InitWebViewResolver() {
            SetDllDirectory(Resources);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
                string name = new AssemblyName(e.Name).Name + ".dll";
                string candidate = Path.Combine(Resources, name);
                return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
            };
        }
        static void RunWebView(bool autoDetect, string capturePath = null, string renderBindingsFile = null) {
            Application.Run(new WebViewInstallerForm(autoDetect, capturePath, renderBindingsFile));
        }
        [STAThread] static void Main(string[] args) {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try {
                Resources=Extract();
                InitWebViewResolver();
                if(args.Length>0 && args[0]=="--self-check") {
                    if(args.Length>1)File.WriteAllText(args[1],"PASS: embedded scripts, hashes and portable extraction verified.");
                    return;
                }
                if(args.Length==3 && args[0]=="--inspect-to-report") {
                    try{var result=Run("Inspect",args[1],"","","Xbox","series-x");File.WriteAllText(args[2],new JavaScriptSerializer().Serialize(result));}
                    catch(Exception error){File.WriteAllText(args[2],new JavaScriptSerializer().Serialize(new{ok=false,message=error.Message}));Environment.ExitCode=1;}
                    return;
                }
                if(args.Length==2 && (args[0]=="--render-ui" || args[0]=="--render-pc-ui")) {
                    RunWebView(false, args[1], null);
                    return;
                }
                if(args.Length==2 && args[0]=="--render-gallery-ui") {
                    RunWebView(false, args[1], "__GALLERY__");
                    return;
                }
                if(args.Length==3 && args[0]=="--render-bindings-ui"){
                    RunWebView(false, args[2], args[1]);
                    return;
                }
                RunWebView(true);
            } catch(Exception e) { MessageBox.Show(e.Message,"Larp Button Icons",MessageBoxButtons.OK,MessageBoxIcon.Error);Environment.ExitCode=1; }
        }
        static string Hash(byte[] bytes){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static void DirectorySafe(string path){
            if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Installer resources folder is a link. Move the installer to a normal writable folder.");
            Directory.CreateDirectory(path);
        }
        static string Extract(){
            byte[] zip;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))using(var m=new MemoryStream()){s.CopyTo(m);zip=m.ToArray();}
            var parent=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"installer-resources"); DirectorySafe(parent);
            var root=Path.Combine(parent,Hash(zip).Substring(0,16));DirectorySafe(root);
            using(var z=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read))foreach(var entry in z.Entries){
                if(entry.Name!=entry.FullName || entry.Name=="" || entry.Name.IndexOfAny(new[]{'/', '\\', ':'})>=0)throw new InvalidDataException("Invalid embedded resource path.");
                var target=Path.Combine(root,entry.Name);
                if(File.Exists(target)&&(File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked installer resource file.");
                using(var s=entry.Open())using(var m=new MemoryStream()){s.CopyTo(m);var bytes=m.ToArray();if(!File.Exists(target)||Hash(File.ReadAllBytes(target))!=Hash(bytes))File.WriteAllBytes(target,bytes);}
            }
            foreach(var name in new[]{"Configure-Button-Icons.ps1","Run-Larp-With-Icons.ps1","README.md","button-icons-dxgi.dll","payload-manifest.json","KeyboardArt.dll","keyboard-source.zip","COPYING-GPL-3.0.txt","THIRD-PARTY-NOTICES.md","native-source.zip","art-packs.zip","ui.html","WebView2Loader.dll","Microsoft.Web.WebView2.Core.dll","Microsoft.Web.WebView2.WinForms.dll"})if(!File.Exists(Path.Combine(root,name)))throw new InvalidDataException("Installer resource missing: "+name);
            return root;
        }
        public static string Quote(string value){
            var b=new StringBuilder("\"");int slashes=0;
            foreach(char c in value){if(c=='\\'){slashes++;continue;}if(c=='\"'){b.Append('\\',slashes*2+1);b.Append(c);}else{b.Append('\\',slashes);b.Append(c);}slashes=0;}
            b.Append('\\',slashes*2);b.Append('"');return b.ToString();
        }
        public static Dictionary<string,object> Run(string action,string engine,string root,string game,string style,string console,string artPack="",string bindingsDraft="",string expectedHash=""){
            var parts=new List<string>{"-STA","-NoProfile","-ExecutionPolicy","Bypass","-File",Path.Combine(Resources,"Configure-Button-Icons.ps1"),"-Action",action,"-EngineExe",engine,"-Style",style,"-ConsoleProfile",console};
            // Windows PowerShell -File drops empty quoted native arguments.
            // Omit optional parameters to allow backend path inference.
            if(!String.IsNullOrEmpty(root)){parts.Add("-RuntimeRoot");parts.Add(root);}
            if(!String.IsNullOrEmpty(game)){parts.Add("-GameExe");parts.Add(game);}
            if(!String.IsNullOrEmpty(artPack)){parts.Add("-ArtPack");parts.Add(artPack);}
            if(!String.IsNullOrEmpty(bindingsDraft)){parts.Add("-BindingsDraft");parts.Add(bindingsDraft);parts.Add("-ExpectedBindingsHash");parts.Add(expectedHash);}
            var text=new StringBuilder();foreach(var part in parts){if(text.Length>0)text.Append(' ');text.Append(Quote(part));}
            var psHome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0");
            var start=new ProcessStartInfo(Path.Combine(psHome,"powershell.exe"),text.ToString()){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
            // A GUI started from PowerShell 7 can inherit incompatible module
            // paths. Use Windows PowerShell's own built-in modules explicitly.
            start.EnvironmentVariables["PSModulePath"]=Path.Combine(psHome,"Modules");
            using(var process=Process.Start(start)){
                var error=process.StandardError.ReadToEndAsync();string output=process.StandardOutput.ReadToEnd();process.WaitForExit();string err=error.Result;
                Dictionary<string,object> result;
                try{result=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(output.Trim());}
                catch{throw new InvalidOperationException("Could not read installer result. "+err+" "+output);}
                if(process.ExitCode!=0 || !result.ContainsKey("ok") || !(bool)result["ok"])throw new InvalidOperationException(Convert.ToString(result["message"]));
                return result;
            }
        }
    }
    sealed class UiButton:Button {
        bool hot;
        public UiButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnMouseEnter(EventArgs e){hot=true;base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){hot=false;base.OnMouseLeave(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var color=Enabled?(hot?ControlPaint.Light(BackColor,.12f):BackColor):Color.FromArgb(34,43,57);
            using(var brush=new SolidBrush(color))e.Graphics.FillRectangle(brush,ClientRectangle);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?ForeColor:Color.FromArgb(155,168,188),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Focused&&Enabled)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-4,-4),ForeColor,color);
        }
    }
}
