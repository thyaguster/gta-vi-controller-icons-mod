// MIT. Four preview cards and the keyboard drawer follow the user's UFC
// Controller Icons Mod interface. All installation logic targets GTA/Larp/Darner.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LarpButtonIcons {
    sealed class ArtChoice {public string id{get;set;}public string family{get;set;}public string label{get;set;}public string sha256{get;set;}public int iconCount{get;set;}}
    static class Artwork {
        static List<ArtChoice> choices;
        public static List<ArtChoice> Choices {get{if(choices==null){using(var zip=ZipFile.OpenRead(Path.Combine(Program.Resources,"art-packs.zip")))using(var stream=new StreamReader(zip.GetEntry("catalog.json").Open()))choices=new JavaScriptSerializer().Deserialize<List<ArtChoice>>(stream.ReadToEnd()).Where(x=>x.family!="Keyboard"||x.id=="keyboard-pc"||x.id=="keyboard-icons"||x.id=="keyboard-pink"||x.id=="keyboard-mint").ToList();}return choices;}}
        public static Bitmap Image(string id,string strip){using(var zip=ZipFile.OpenRead(Path.Combine(Program.Resources,"art-packs.zip")))using(var stream=zip.GetEntry(id+"-"+strip+".png").Open())using(var bitmap=new Bitmap(stream))return new Bitmap(bitmap);}
    }
    sealed class PackCard:Panel {
        public readonly string Family;public string Selected;
        public readonly UiButton Install=new UiButton();
        readonly string defaultInstallText;
        readonly PictureBox face=new PictureBox(),controls=new PictureBox();
        readonly Label controlCaption;
        Dictionary<string,object> keyboardProfile;
        bool busy,supported,enhanced;
        readonly Dictionary<string,Button> variants=new Dictionary<string,Button>();
        readonly Color accent;
        public PackCard(string family,Color accent){
            Family=family;this.accent=accent;BackColor=InstallerForm.Card;Dock=DockStyle.Fill;Margin=new Padding(5,0,5,0);Padding=new Padding(10);
            var column=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7};
            foreach(int h in new[]{28,32,14,42,14,42,47})column.RowStyles.Add(new RowStyle(SizeType.Absolute,h));Controls.Add(column);
            column.Controls.Add(InstallerForm.Label(family=="Switch"?"Switch (Kenney)":family=="Keyboard"?"Keyboard + Mouse":family,12,true),0,0);
            var row=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};column.Controls.Add(row,0,1);
            foreach(var pack in Artwork.Choices.Where(x=>x.family==family)){
                var button=new UiButton{Text=pack.label=="Outline"?"Outl":pack.label=="Color ring"?"Ring":pack.label=="PS color"?"Color":pack.label,Font=new Font("Segoe UI",8),Width=(family=="Xbox"||family=="PlayStation"||family=="Keyboard")?49:62,Height=27,Margin=new Padding(0,0,3,0),BackColor=InstallerForm.Tile,ForeColor=InstallerForm.Muted,Cursor=Cursors.Hand};
                string id=pack.id;button.Click+=delegate{Select(id);};variants.Add(id,button);row.Controls.Add(button);
            }
            column.Controls.Add(InstallerForm.Label("FACE BUTTONS / SHOULDERS",7,false,true),0,2);column.Controls.Add(face,0,3);
            controlCaption=InstallerForm.Label(family=="Keyboard"?"KEYS USED BY ENGINE":"TRIGGERS / STICKS / MENU",7,false,true);column.Controls.Add(controlCaption,0,4);column.Controls.Add(controls,0,5);
            foreach(var box in new[]{face,controls}){box.Dock=DockStyle.Fill;box.SizeMode=PictureBoxSizeMode.Zoom;box.Margin=Padding.Empty;}
            defaultInstallText=family=="Keyboard"?"Install KB + Mouse Icons":"Install "+family+" Icons";
            InstallerForm.Style(Install,defaultInstallText,accent);Install.Dock=DockStyle.Fill;Install.Margin=new Padding(0,7,0,0);Install.Enabled=false;column.Controls.Add(Install,0,6);
            foreach(Control item in column.Controls)if(item is Label)item.Margin=Padding.Empty;
            Select(Artwork.Choices.First(x=>x.family==family).id);
        }
        public void Select(string id){Selected=id;foreach(var pair in variants){pair.Value.BackColor=pair.Key==id?accent:InstallerForm.Tile;pair.Value.ForeColor=pair.Key==id?Color.White:InstallerForm.Muted;}
            foreach(var pair in new[]{Tuple.Create(face,"face"),Tuple.Create(controls,"controls")}){var old=pair.Item1.Image;Bitmap picture=null;
                string dynKey=id=="keyboard-auto"||(id=="keyboard-pc"&&enhanced)?pair.Item2:(enhanced&&id=="keyboard-icons"?pair.Item2+"Icons":(enhanced&&id=="keyboard-pink"?pair.Item2+"Pink":(enhanced&&id=="keyboard-mint"?pair.Item2+"Mint":null)));
                if(keyboardProfile!=null&&dynKey!=null){object encoded;if(keyboardProfile.TryGetValue(dynKey,out encoded))using(var stream=new MemoryStream(Convert.FromBase64String(Convert.ToString(encoded))))using(var bitmap=new Bitmap(stream))picture=new Bitmap(bitmap);}
                pair.Item1.Image=picture??Artwork.Image(id,pair.Item2);if(old!=null)old.Dispose();}SetBusy(busy,supported);}
        public void SetProfile(Dictionary<string,object> profile){keyboardProfile=profile;enhanced=profile.ContainsKey("enhanced")&&(bool)profile["enhanced"];Select(Selected);}
        public void SetBusy(bool value,bool compatible,bool needsReinstall=false){busy=value;supported=compatible;
            bool matches=Family!="Keyboard"||enhanced;
            Install.Enabled=!busy&&supported&&matches;foreach(var button in variants.Values)button.Enabled=!busy;
            Install.Text=needsReinstall?(Family=="Keyboard"?"Re-install KB + Mouse Icons":"Re-install "+Family+" Icons"):defaultInstallText;
            Install.BackColor=needsReinstall?Color.FromArgb(217,130,43):accent;
            if(Family=="Keyboard"){controlCaption.Text=matches?"PC KEYS / MOUSE · MATCHES BINDINGS":"PC NEEDS COMPATIBLE ENGINE";controlCaption.ForeColor=matches?InstallerForm.Muted:Color.FromArgb(242,186,116);}
        }
    }
    sealed class InstallerForm:Form {
        public static readonly Color Bg=Color.FromArgb(18,18,29),Card=Color.FromArgb(29,28,44),Tile=Color.FromArgb(43,41,60),Fg=Color.FromArgb(245,240,249),Muted=Color.FromArgb(160,153,177),Pink=Color.FromArgb(179,75,157),Mint=Color.FromArgb(43,139,122);
        readonly ComboBox engines=new ComboBox();readonly TextBox folder=new TextBox(),status=new TextBox();
        readonly Label detected=Label("Choose your GTA VI folder or existing Larp / Darner installation.",9,false,true),badge=Label("Not installed",9,true,true);
        readonly UiButton browse=new UiButton(),chooseExe=new UiButton(),restore=new UiButton(),check=new UiButton(),keys=new UiButton(),launch=new UiButton(),editBindings=new UiButton();
        readonly List<PackCard> cards=new List<PackCard>();readonly Panel keyDrawer=new Panel();readonly ProgressBar progress=new ProgressBar();
        string runtime="",game="",launcher="",installedStyle="";bool busy,supported,installed,dxgiChanged,changing,keysVisible;
        Dictionary<string,object> keyboardDetails;
        readonly TableLayoutPanel layout=new TableLayoutPanel();
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
        public InstallerForm(bool autoDetect=true){
            Text="GTA VI Controller Icons Mod — v"+typeof(InstallerForm).Assembly.GetName().Version.ToString(3);ClientSize=new Size(1040,710);MinimumSize=new Size(1000,720);StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;BackColor=Bg;ForeColor=Fg;Font=new Font("Segoe UI",9);DoubleBuffered=true;
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};Controls.Add(scroll);
            layout.ColumnCount=1;layout.RowCount=8;layout.Dock=DockStyle.Top;layout.AutoSize=true;layout.Padding=new Padding(16,12,16,12);scroll.Controls.Add(layout);
            for(int i=0;i<8;i++)layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var head=new TableLayoutPanel{ColumnCount=2,RowCount=2,AutoSize=true,Dock=DockStyle.Top,Margin=new Padding(4,0,4,10)};head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.Controls.Add(Label("GTA VI Controller Icons Mod",20,true),0,0);
            var links=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Anchor=AnchorStyles.Right};
            foreach(string name in new[]{"All Icons","Help","Credits"}){var button=new UiButton();Style(button,name,Tile);button.AutoSize=true;button.Height=30;button.MinimumSize=new Size(66,30);button.Font=new Font("Segoe UI",8);links.Controls.Add(button);if(name=="All Icons")button.Click+=delegate{ShowGallery();};else if(name=="Help")button.Click+=delegate{Info("Install your icon pack","1. Choose your GTA VI folder or Larp / Darner installation.\r\n2. Select an icon style on any card and click Install.\r\n3. Restart the game using your usual launcher.\r\n\r\nRestore Original removes the mod and restores your original DXGI / Menyoo DLL exactly.\r\n\r\nThe mod replaces static in-game button artwork. Animated prompts and Menyoo's own glyphs are separate. Keyboard + Mouse reads Darner bindings.ini, native Larp bindings.ini or Enhanced Larp controls.ini and shows PC key/mouse icons. It requires a compatible engine; installing artwork does not add missing mouse input. Use Launch Game to start in keyboard/mouse mode. Reapply the pack after editing bindings.\r\n\r\nGame archives, saves and shader caches remain in their existing locations. Close the game before installing or restoring.");};else button.Click+=delegate{Info("Credits","Interface follows the UFC Controller Icons Mod.\r\n\r\nArtwork: Kenney Input Prompts, CC0 (kenney.nl/assets/input-prompts).\r\n\r\nGFx replacement renderer adapted from gamingwithhomie/larp and Darner (GPL-3.0-or-later).\r\n\r\nInstaller source and full mod source are included in the portable folder/source package.");};}
            head.Controls.Add(links,1,0);head.Controls.Add(Label("Choose an icon pack, preview the buttons, and install it for your existing game.",9,false,true),0,1);head.SetColumnSpan(head.GetControlFromPosition(0,1),2);layout.Controls.Add(head,0,0);
            var pathCard=new TableLayoutPanel{BackColor=Card,Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(12),ColumnCount=3,RowCount=3,Margin=new Padding(4,0,4,12)};
            pathCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));pathCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));pathCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathCard.Controls.Add(Label("GAME   GTA VI — Xbox Series 1.0.2.1",10,true),0,0);Style(browse,"Browse Folder…",Tile);Style(chooseExe,"Select engine…",Tile);pathCard.Controls.Add(chooseExe,1,0);pathCard.Controls.Add(browse,2,0);
            folder.ReadOnly=true;folder.BorderStyle=BorderStyle.None;folder.BackColor=Card;folder.ForeColor=Muted;folder.Dock=DockStyle.Fill;folder.Margin=new Padding(0,4,6,6);pathCard.Controls.Add(folder,0,1);pathCard.SetColumnSpan(folder,2);pathCard.Controls.Add(badge,2,1);
            engines.DropDownStyle=ComboBoxStyle.DropDownList;engines.DrawMode=DrawMode.OwnerDrawFixed;engines.ItemHeight=23;engines.BackColor=Tile;engines.ForeColor=Fg;engines.Dock=DockStyle.Fill;engines.Margin=new Padding(0,2,8,2);engines.DrawItem+=delegate(object sender,DrawItemEventArgs e){if(e.Index<0)return;using(var brush=new SolidBrush(Tile))e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,Convert.ToString(engines.Items[e.Index]),engines.Font,e.Bounds,Fg,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);};
            pathCard.Controls.Add(engines,0,2);detected.Dock=DockStyle.Fill;detected.MaximumSize=new Size(340,0);pathCard.Controls.Add(detected,1,2);pathCard.SetColumnSpan(detected,2);layout.Controls.Add(pathCard,0,1);
            var grid=new TableLayoutPanel{ColumnCount=4,RowCount=1,Dock=DockStyle.Top,Height=253,Margin=new Padding(0,0,0,10)};
            for(int i=0;i<4;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            int column=0;foreach(string family in new[]{"Xbox","PlayStation","Switch","Keyboard"}){var card=new PackCard(family,family=="Xbox"?Mint:family=="PlayStation"?Color.FromArgb(78,100,173):family=="Switch"?Color.FromArgb(174,65,87):Pink);cards.Add(card);grid.Controls.Add(card,column++,0);var captured=card;card.Install.Click+=delegate{Run("Apply",captured.Family,captured.Selected);};}layout.Controls.Add(grid,0,2);
            Style(keys,"▸  Detected keyboard / mouse bindings",Card);keys.Dock=DockStyle.Top;keys.TextAlign=ContentAlignment.MiddleLeft;keys.Height=35;keys.Margin=new Padding(4,0,4,6);layout.Controls.Add(keys,0,3);
            BuildKeys();keyDrawer.Visible=false;layout.Controls.Add(keyDrawer,0,4);
            var actions=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Top,Margin=new Padding(4,2,4,4)};Style(check,"Check Installation",Tile);Style(restore,"Restore Original",Color.FromArgb(128,58,77));Style(launch,"Launch Game",Mint);restore.Enabled=launch.Enabled=false;actions.Controls.Add(check);actions.Controls.Add(restore);actions.Controls.Add(launch);actions.Controls.Add(Label("Backups are automatic · Restart after installing",8,false,true));layout.Controls.Add(actions,0,5);
            Style(editBindings,"Edit Bindings…",Pink);editBindings.Enabled=false;actions.Controls.Add(editBindings);editBindings.Click+=delegate{EditBindings();};
            progress.Style=ProgressBarStyle.Marquee;progress.Dock=DockStyle.Top;progress.Height=5;progress.Visible=false;layout.Controls.Add(progress,0,6);
            status.ReadOnly=true;status.Multiline=true;status.WordWrap=true;status.ScrollBars=ScrollBars.Vertical;status.BorderStyle=BorderStyle.None;status.BackColor=Color.FromArgb(14,14,23);status.ForeColor=Muted;status.Font=new Font("Segoe UI",9);status.Height=58;status.Dock=DockStyle.Top;status.Margin=new Padding(4,4,4,0);status.Text="Choose your GTA VI folder to detect existing Larp / Darner installations.";layout.Controls.Add(status,0,7);
            browse.Click+=delegate{using(var dialog=new FolderBrowserDialog{Description="Choose your GTA VI game folder or Larp / Darner installation folder",ShowNewFolderButton=false})if(dialog.ShowDialog(this)==DialogResult.OK)SetFolder(dialog.SelectedPath);};
            chooseExe.Click+=delegate{using(var dialog=new OpenFileDialog{Title="Choose the existing Larp or Darner engine",Filter="Larp / Darner engine|larp*.exe;darner*.exe|Windows executable|*.exe",CheckFileExists=true})if(dialog.ShowDialog(this)==DialogResult.OK){changing=true;engines.Items.Clear();engines.Items.Add(dialog.FileName);engines.SelectedIndex=0;changing=false;runtime=game="";Run("Inspect","Xbox","");}};
            engines.SelectedIndexChanged+=delegate{if(!changing&&!busy){runtime=game="";Run("Inspect","Xbox","");}};
            check.Click+=delegate{Run("Inspect","Xbox","");};restore.Click+=delegate{if(MessageBox.Show(this,"Restore the original game icons and your original DXGI / Menyoo DLL?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)Run("Remove","Xbox","");};
            launch.Click+=delegate{try{if(File.Exists(launcher))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(launcher){UseShellExecute=true});}catch(Exception error){status.Text=error.Message;}};
            keys.Click+=delegate{keysVisible=!keysVisible;keyDrawer.Visible=keysVisible;keys.Text=(keysVisible?"▾":"▸")+"  Detected keyboard / mouse bindings";ClientSize=new Size(ClientSize.Width,keysVisible?Math.Min(850,Screen.FromControl(this).WorkingArea.Height-80):710);};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
            Shown+=delegate{int dark=1;try{DwmSetWindowAttribute(Handle,20,ref dark,4);}catch{}if(autoDetect)AutoDetect();};
        }
        public static Label Label(string value,int size,bool bold,bool muted=false){return new Label{Text=value,AutoSize=true,ForeColor=muted?Muted:Fg,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),BackColor=Color.Transparent,Margin=new Padding(0,3,4,4)};}
        public static void Style(Button b,string text,Color color){b.Text=text;b.BackColor=color;b.ForeColor=Fg;b.Cursor=Cursors.Hand;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.AutoSize=true;b.MinimumSize=new Size(110,32);b.Margin=new Padding(0,0,7,0);b.Padding=new Padding(8,3,8,3);}
        void BuildKeys(){
            while(keyDrawer.Controls.Count>0)keyDrawer.Controls[0].Dispose();
            keyDrawer.BackColor=Card;keyDrawer.AutoSize=true;keyDrawer.Dock=DockStyle.Top;keyDrawer.Margin=new Padding(4,0,4,8);keyDrawer.Padding=new Padding(10);
            var flow=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,MaximumSize=new Size(980,0)};keyDrawer.Controls.Add(flow);
            if(keyboardDetails!=null){
                if(!(bool)keyboardDetails["enhanced"]){var note=Label("This engine does not support PC keyboard/mouse input (or bindings.ini is missing). Select a compatible Larp or Darner engine to use this pack.",10,false,true);note.MaximumSize=new Size(930,0);flow.Controls.Add(note);return;}
                var source=Label(Convert.ToString(keyboardDetails["mode"])+" profile · "+Convert.ToString(keyboardDetails["source"]),9,false,true);source.MaximumSize=new Size(940,0);flow.Controls.Add(source);flow.SetFlowBreak(source,true);
                var rows=(Dictionary<string,object>)keyboardDetails["rows"];
                foreach(var pair in rows){var tile=new Panel{BackColor=Tile,Size=new Size(224,51),Margin=new Padding(3)};var a=Label(pair.Key,8,false,true);a.Location=new Point(8,3);var b=Label(Convert.ToString(pair.Value),9,true);b.AutoSize=false;b.Size=new Size(208,23);b.AutoEllipsis=true;b.Location=new Point(8,24);tile.Controls.Add(a);tile.Controls.Add(b);flow.Controls.Add(tile);}return;
            }
            flow.Controls.Add(Label("Select a compatible Larp or Darner engine to read its keyboard/mouse bindings.",9,false,true));
        }
        void AutoDetect(){
            string prefs=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"gta-icons-selection.json");
            try{if(File.Exists(prefs)){var obj=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(prefs));if(obj.ContainsKey("folder")&&Directory.Exists(obj["folder"]))if(SetFolder(obj["folder"]))return;}}catch{}
            var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);for(int i=0;i<5&&dir!=null;i++,dir=dir.Parent)if(SetFolder(dir.FullName,false))return;
        }
        bool SetFolder(string path,bool feedback=true){
            var candidates=new List<string>();
            Action<string> add=file=>{string full=Path.GetFullPath(file);if(File.Exists(full)&&!candidates.Any(c=>String.Equals(c,full,StringComparison.OrdinalIgnoreCase)))candidates.Add(full);};
            foreach(string suffix in new[]{"","bin","menyoo\\bin","Runtime\\menyoo\\bin","Runtime\\bin","CNF\\Runtime\\menyoo\\bin","CNF\\Runtime\\bin"}){
                string dir=Path.Combine(path,suffix);if(!Directory.Exists(dir))continue;
                try{foreach(string file in Directory.GetFiles(dir,"*.exe")){string n=Path.GetFileName(file).ToLowerInvariant();if(n=="larp.exe"||n=="larp-menyoo.exe"||n=="darner.exe"||(n.StartsWith("darner-")&&n.EndsWith(".exe")))add(file);}}catch{}
            }
            foreach(string suffix in new[]{"Engine","Darner-Mirror\\Engine","VIctory-NVIDIA\\Engine"}){
                string manifest=Path.Combine(path,suffix,"current.json");if(!File.Exists(manifest))continue;
                try{
                    var obj=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest));
                    object rel;if(obj!=null&&obj.TryGetValue("executable",out rel)){string exe=Convert.ToString(rel);if(!String.IsNullOrWhiteSpace(exe))add(Path.Combine(Path.GetDirectoryName(manifest),exe));}
                }catch{}
            }
            if(candidates.Count==0){if(feedback)status.Text="No Larp or Darner engine found in that folder. Choose its installation folder or use Select engine…";return false;}
            candidates=candidates.OrderBy(p=>Path.GetFileName(p).Equals("larp-menyoo.exe",StringComparison.OrdinalIgnoreCase)?0:Path.GetFileName(p).Equals("darner.exe",StringComparison.OrdinalIgnoreCase)?1:2).ToList();
            changing=true;engines.Items.Clear();engines.Items.AddRange(candidates.ToArray());engines.SelectedIndex=0;changing=false;folder.Text=path;runtime="";game=File.Exists(Path.Combine(path,"game_scarlett_master.exe"))?Path.Combine(path,"game_scarlett_master.exe"):"";
            Run("Inspect","Xbox","");return true;
        }
        static string Str(Dictionary<string,object> d,string key){object value;return d.TryGetValue(key,out value)?Convert.ToString(value):"";}
        static bool Bool(Dictionary<string,object> d,string key){object value;return d.TryGetValue(key,out value)&&value is bool&&(bool)value;}
        void SetBusy(bool value){busy=value;foreach(var c in new Control[]{engines,browse,chooseExe,check,restore,keys})c.Enabled=!value;foreach(var card in cards)card.SetBusy(value,supported,installed&&dxgiChanged&&card.Family==installedStyle);restore.Enabled=!value&&installed;launch.Enabled=!value&&installed&&File.Exists(launcher);string schema=keyboardDetails!=null?Str(keyboardDetails,"inputSchema"):"";editBindings.Enabled=!value&&supported&&(schema=="native-bindings"||schema=="darner-bindings");progress.Visible=value;}
        void EditBindings(){
            try{
                string path=Str(keyboardDetails,"controlsPath");
                string schema=Str(keyboardDetails,"inputSchema");
                using(var editor=new BindingsEditor(path,Convert.ToString(engines.SelectedItem),runtime,game,schema)){
                    if(editor.ShowDialog(this)==DialogResult.OK)Run("Inspect","Xbox","");
                }
            }catch(Exception error){Info("Edit bindings",error.Message);}
        }
        void Run(string action,string style,string pack){
            if(busy)return;if(engines.SelectedItem==null){status.Text="Choose your GTA VI folder or existing Larp / Darner engine first.";return;}
            string engine=Convert.ToString(engines.SelectedItem),rt=runtime,g=game;if(action=="Inspect")supported=false;SetBusy(true);status.Text=action=="Inspect"?"Checking your existing game and icon installation…":action=="Remove"?"Restoring original icons and DXGI / Menyoo…":"Installing "+style+" icons…";
            var worker=new BackgroundWorker();worker.DoWork+=delegate(object sender,DoWorkEventArgs e){var result=Program.Run(action,engine,rt,g,style,"series-x",pack);if(action!="Inspect"){var inspection=Program.Run("Inspect",engine,rt,g,"Xbox","series-x");inspection["message"]=Str(result,"message");e.Result=inspection;}else e.Result=result;};
            worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
                if(e.Error!=null){
                    status.Text=e.Error.Message;detected.Text="Check the message below";
                    if(action=="Remove" && MessageBox.Show(this,
                        "The current dxgi.dll cannot be verified as the original icon chain. It may belong to Menyoo or another mod.\r\n\r\nForce removal will preserve copies in the icon-mod backup folder, remove the icon layer, and may require reinstalling that other mod. Continue?",
                        "Force restore",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes){
                        SetBusy(false);worker.Dispose();Run("ForceRemove","Xbox","");return;
                    }
                }
                else{var d=(Dictionary<string,object>)e.Result;runtime=Str(d,"runtimeRoot");game=Str(d,"gameExe");supported=Bool(d,"supported");installed=Bool(d,"installed");dxgiChanged=Bool(d,"dxgiChanged");installedStyle=Str(d,"installedStyle");string kind=Str(d,"engineKind")=="darner"?"Darner":"Larp";detected.Text=supported?kind+" · Supported game verified ✓":"Unsupported or missing game build";detected.ForeColor=supported?Color.FromArgb(114,216,180):Color.FromArgb(240,189,117);badge.Text=!installed?"Original icons":(dxgiChanged?"Re-install needed":"Icons installed");badge.ForeColor=!installed?Muted:(dxgiChanged?Color.FromArgb(242,186,116):Color.FromArgb(114,216,180));status.Text=Str(d,"message");
                    launcher=Str(d,"launcher");object profile;if(d.TryGetValue("keyboardProfile",out profile)){keyboardDetails=(Dictionary<string,object>)profile;foreach(var card in cards)if(card.Family=="Keyboard")card.SetProfile(keyboardDetails);BuildKeys();}
                    if(folder.Text=="")folder.Text=Path.GetDirectoryName(engine);
                    try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"gta-icons-selection.json"),new JavaScriptSerializer().Serialize(new Dictionary<string,string>{{"folder",folder.Text}}));}catch{}
                }
                SetBusy(false);worker.Dispose();
            };worker.RunWorkerAsync();
        }
        void Info(string title,string text){using(var dialog=new Form{Text=title,ClientSize=new Size(620,380),StartPosition=FormStartPosition.CenterParent,BackColor=Bg,ForeColor=Fg,Font=Font,MinimizeBox=false,MaximizeBox=false}){var box=new TextBox{ReadOnly=true,Multiline=true,WordWrap=true,Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,BackColor=Card,ForeColor=Fg,Text=text,ScrollBars=ScrollBars.Vertical,Font=new Font("Segoe UI",11)};dialog.Padding=new Padding(18);dialog.Controls.Add(box);dialog.ShowDialog(this);}}
        public void PreviewPc(){foreach(var card in cards)if(card.Family=="Keyboard")card.Select("keyboard-pc");}
        void ShowGallery(){using(var dialog=new Form{Text="All Available GTA VI Button Icons",ClientSize=new Size(640,500),MinimumSize=new Size(640,500),StartPosition=FormStartPosition.CenterParent,BackColor=Bg,ForeColor=Fg}){
            var select=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList,Font=new Font("Segoe UI",11)};foreach(var c in Artwork.Choices)select.Items.Add(c.family+" — "+c.label);
            var panel=new Panel{Dock=DockStyle.Fill,AutoScroll=true};var picture=new PictureBox{Location=new Point(12,12),SizeMode=PictureBoxSizeMode.AutoSize};panel.Controls.Add(picture);dialog.Controls.Add(panel);dialog.Controls.Add(select);
            select.SelectedIndexChanged+=delegate{var old=picture.Image;var choice=Artwork.Choices[select.SelectedIndex];Bitmap current=null;
                bool enh=keyboardDetails!=null&&(bool)keyboardDetails["enhanced"];
                string allKey=keyboardDetails!=null?(choice.id=="keyboard-auto"||(choice.id=="keyboard-pc"&&enh)?"all":(enh&&choice.id=="keyboard-icons"?"allIcons":(enh&&choice.id=="keyboard-pink"?"allPink":(enh&&choice.id=="keyboard-mint"?"allMint":null)))):null;
                if(allKey!=null&&keyboardDetails.ContainsKey(allKey))using(var stream=new MemoryStream(Convert.FromBase64String(Convert.ToString(keyboardDetails[allKey]))))using(var image=new Bitmap(stream))current=new Bitmap(image);
                picture.Image=current??Artwork.Image(choice.id,"all");if(old!=null)old.Dispose();};select.SelectedIndex=0;dialog.ShowDialog(this);if(picture.Image!=null)picture.Image.Dispose();}}
    }
}
