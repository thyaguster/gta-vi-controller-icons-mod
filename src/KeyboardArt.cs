// MIT. Reads the Enhanced Larp controls.ini schema and generates Kenney
// key/mouse glyphs. It never writes input settings or executes an engine.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GtaKeyboard {
    public sealed class Profile {
        public string mode="Legacy",source="Compiled CNF/Larp fallback keys",controlsPath="",controlsSha256="",inputSchema="legacy";
        public bool enhanced;
        public Dictionary<string,string[]> icons=new Dictionary<string,string[]>();
        public Dictionary<string,string> rows=new Dictionary<string,string>();
    }
    public sealed class Art {public byte[] pack;public string face,controls,all;public string sha256;}
    public static class Keyboard {
        static readonly int[] Numbers=Enumerable.Range(4,36).Concat(new[]{58,59}).ToArray();
        static readonly Dictionary<int,string[]> Groups=new Dictionary<int,string[]>{
            {8,new[]{"4","5","6","7"}},{9,new[]{"4","5","6","7"}},{10,new[]{"4","5"}},{11,new[]{"6","7"}},
            {17,new[]{"12","14","13","15"}},{18,new[]{"12","13"}},{19,new[]{"14","15"}},{20,new[]{"12","14","13","15"}},
            {26,new[]{"21","23","22","24"}},{27,new[]{"21","22"}},{28,new[]{"23","24"}},{29,new[]{"21","23","22","24"}},
            {58,new[]{"12","14","13","15"}},{59,new[]{"21","23","22","24"}}};
        public static string Hash(byte[] b){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
        public static Profile Legacy(){
            var p=new Profile();int[] ids={4,5,6,7,12,13,14,15,16,21,22,23,24,25,30,31,32,33,34,35,36,37,38,39};
            string[] keys={"Up","Down","Left","Right","W","S","A","D","F","I","K","J","L","H","Enter","Backspace","X","Y","Q","Z","E","C","Esc","Tab"};
            for(int i=0;i<ids.Length;i++)p.icons[ids[i].ToString()]=new[]{keys[i]};Finish(p);return p;
        }
        public static Profile Read(string engine,string runtime,bool enhanced,string explicitPath){
            if(!enhanced)return Legacy();
            var paths=new List<string>();if(!String.IsNullOrWhiteSpace(explicitPath))paths.Add(explicitPath);
            string bin=Path.GetDirectoryName(engine),parent=Path.GetDirectoryName(bin);
            if(parent!=null){paths.Add(Path.Combine(parent,"controls.ini"));paths.Add(Path.Combine(parent,"data","7952987A","controls.ini"));}
            paths.Add(Path.Combine(bin,"controls.ini"));paths.Add(Path.Combine(runtime,"controls.ini"));
            return Pc(paths.FirstOrDefault(File.Exists)??"");
        }
        public static Profile Pc(string ini){
            var p=new Profile{mode="PC",enhanced=true,inputSchema="enhanced-controls",source="Enhanced Larp default keyboard/mouse bindings"};
            var config=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(!String.IsNullOrEmpty(ini)){
                var info=new FileInfo(ini);if(info.Length>262144)throw new IOException("controls.ini is too large.");
                var bytes=File.ReadAllBytes(ini);p.controlsPath=Path.GetFullPath(ini);p.controlsSha256=Hash(bytes);p.source=p.controlsPath;
                string text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
                foreach(string raw in text.Split('\n')){
                    string line=raw.Split(';','#')[0].Trim();if(line==""||line.StartsWith("["))continue;int eq=line.IndexOf('=');
                    if(eq>0&&line.Substring(eq+1).Trim()!="")config[line.Substring(0,eq).Trim().TrimStart('\ufeff')]=line.Substring(eq+1).Trim();
                }
            }
            Func<string[],string,string[]> get=(names,fallback)=>{
                foreach(string name in names){string value;if(!config.TryGetValue(name,out value))continue;
                    if(value.Equals("none",StringComparison.OrdinalIgnoreCase)||value.Equals("unbound",StringComparison.OrdinalIgnoreCase))return new string[0];
                    var parsed=value.Split(',').Select(Parse).Where(x=>x!=null).Distinct().ToArray();if(parsed.Length>0)return parsed;
                }return new[]{fallback};};
            Func<string[],string[]> uniq=x=>x.Where(k=>!String.IsNullOrEmpty(k)).Distinct().ToArray();
            Action<int,string[],string> set=(id,aliases,defaultKey)=>p.icons[id.ToString()]=get(aliases,defaultKey);
            set(30,new[]{"a","sprint"},"Shift");p.icons["30"]=uniq(p.icons["30"].Concat(get(new[]{"confirm"},"Enter")).ToArray());
            set(31,new[]{"b","reload"},"R");p.icons["31"]=uniq(p.icons["31"].Concat(get(new[]{"cancel"},"Backspace")).ToArray());
            set(32,new[]{"x","jump","melee"},"Space");set(33,new[]{"y","enter_vehicle"},"F");
            set(34,new[]{"lb","weapon_wheel"},"Tab");set(36,new[]{"rb","cover"},"Q");
            set(16,new[]{"ls","crouch"},"Ctrl");set(25,new[]{"rs","look_behind"},"C");
            set(38,new[]{"menu","start"},"Esc");p.icons["38"]=uniq(p.icons["38"].Concat(get(new[]{"pause"},"P")).Concat(get(new[]{"map"},"M")).ToArray());
            set(39,new[]{"view","back","select"},"V");
            set(4,new[]{"dpadup","dpad_up"},"Up");set(5,new[]{"dpaddown","dpad_down"},"Down");set(6,new[]{"dpadleft","dpad_left"},"Left");
            set(7,new[]{"dpadright","dpad_right"},"Right");p.icons["7"]=uniq(get(new[]{"interact"},"E").Concat(p.icons["7"]).ToArray());
            foreach(var pair in new[]{Tuple.Create(4,"1"),Tuple.Create(5,"2"),Tuple.Create(6,"3"),Tuple.Create(7,"4")})p.icons[pair.Item1.ToString()]=uniq(p.icons[pair.Item1.ToString()].Concat(new[]{pair.Item2}).ToArray());
            foreach(var pair in new[]{Tuple.Create(12,"moveup","move_up","W"),Tuple.Create(13,"movedown","move_down","S"),Tuple.Create(14,"moveleft","move_left","A"),Tuple.Create(15,"moveright","move_right","D")}){
                var values=get(new[]{pair.Item2,pair.Item3},pair.Item4);p.icons[pair.Item1.ToString()]=values.Take(1).ToArray();
            }
            // Mouse side-button defaults apply only if no action/trigger has claimed them.
            var lt=get(new[]{"lt","aim_key"},"Z").Take(1).ToArray();var rt=get(new[]{"rt","shoot_key"},"X").Take(1).ToArray();
            var claimed=new HashSet<string>(p.icons.Values.SelectMany(x=>x).Concat(get(new[]{"focus"},"CapsLock")).Concat(lt.Where(IsMouse)).Concat(rt.Where(IsMouse)));
            foreach(var pair in new[]{Tuple.Create(34,"Mouse4"),Tuple.Create(36,"Mouse5"),Tuple.Create(25,"Mouse3")})if(!claimed.Contains(pair.Item2))p.icons[pair.Item1.ToString()]=uniq(p.icons[pair.Item1.ToString()].Concat(new[]{pair.Item2}).ToArray());
            p.icons["35"]=lt.Any(IsMouse)?lt:uniq((claimed.Contains("Mouse2")?new string[0]:new[]{"Mouse2"}).Concat(lt).ToArray());
            p.icons["37"]=rt.Any(IsMouse)?rt:uniq((claimed.Contains("Mouse1")?new string[0]:new[]{"Mouse1"}).Concat(rt).ToArray());
            foreach(int n in new[]{21,22,23,24})p.icons[n.ToString()]=new[]{"MouseMove"};Finish(p);return p;
        }
        static bool IsMouse(string k){return k.StartsWith("Mouse",StringComparison.Ordinal);}
        public static Profile ReadNative(string engine,string runtime,string explicitPath){
            string ini=String.IsNullOrWhiteSpace(explicitPath)?Path.Combine(runtime,"bindings.ini"):explicitPath;
            if(!File.Exists(ini)){var fallback=Legacy();fallback.source="Native Larp needs bindings.ini in the runtime folder (or LARP_MNK_BINDINGS).";return fallback;}
            return Native(ini);
        }
        public static Profile Native(string ini){
            if(new FileInfo(ini).Length>262144)throw new IOException("bindings.ini is too large.");
            byte[] bytes=File.ReadAllBytes(ini);
            var p=new Profile{mode="PC",enhanced=true,inputSchema="native-bindings",controlsPath=Path.GetFullPath(ini),controlsSha256=Hash(bytes),source=Path.GetFullPath(ini)};
            var ids=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){
                {"A",30},{"B",31},{"X",32},{"Y",33},{"LB",34},{"RB",36},{"LT",35},{"RT",37},{"LS",16},{"RS",25},
                {"Menu",38},{"View",39},{"DpadUp",4},{"DpadDown",5},{"DpadLeft",6},{"DpadRight",7},
                {"MoveUp",12},{"MoveDown",13},{"MoveLeft",14},{"MoveRight",15},{"LookUp",21},{"LookDown",22},{"LookLeft",23},{"LookRight",24}};
            foreach(int id in ids.Values)p.icons[id.ToString()]=new string[0];
            var sprint=new List<string>();string sprintMode="click";
            int lineNumber=0;
            foreach(string raw in new UTF8Encoding(false,true).GetString(bytes).Split('\n')){
                lineNumber++;string line=raw.Split('#')[0].Trim();if(line.Length==0)continue;
                int eq=line.IndexOf('=');if(eq<0)throw new IOException("Invalid bindings.ini line "+lineNumber);
                string output=line.Substring(0,eq).Trim(),value=line.Substring(eq+1).Trim();
                if(output.Equals("Sensitivity",StringComparison.OrdinalIgnoreCase)||output.Equals("AimSensitivity",StringComparison.OrdinalIgnoreCase)){
                    float number;if(!Single.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number)||Single.IsInfinity(number)||Single.IsNaN(number)||number<=0)throw new IOException("Invalid bindings sensitivity.");continue;
                }
                if(new[]{"NativeAim","MenuMouse","InvertY"}.Contains(output,StringComparer.OrdinalIgnoreCase)){
                    if(!new[]{"1","on","true","yes","0","off","false","no"}.Contains(value,StringComparer.OrdinalIgnoreCase))throw new IOException("Invalid bindings flag: "+output);continue;
                }
                if(output.Equals("SprintMode",StringComparison.OrdinalIgnoreCase)){
                    if(!new[]{"click","hold","holdls","tap","tapa","holda"}.Contains(value,StringComparer.OrdinalIgnoreCase))throw new IOException("Invalid SprintMode.");sprintMode=value.ToLowerInvariant();if(sprintMode=="holdls")sprintMode="hold";if(sprintMode=="tapa")sprintMode="tap";continue;
                }
                var keys=value.Split(',').Select(NativeKey).ToArray();
                if(output.Equals("Sprint",StringComparison.OrdinalIgnoreCase)){sprint.AddRange(keys);continue;}
                int id;if(!ids.TryGetValue(output,out id))throw new IOException("Unknown native binding: "+output);
                p.icons[id.ToString()]=p.icons[id.ToString()].Concat(keys).Distinct().ToArray();
            }
            var crouch=p.icons["16"];
            if(sprintMode=="holda"||sprintMode=="tap")p.icons["30"]=p.icons["30"].Concat(sprint).Distinct().ToArray();
            else p.icons["16"]=p.icons["16"].Concat(sprint).Distinct().ToArray();
            foreach(int id in new[]{21,22,23,24})p.icons[id.ToString()]=new[]{"MouseMove"}.Concat(p.icons[id.ToString()]).Distinct().ToArray();
            Finish(p);
            p.rows.Remove("Sprint / Confirm");p.rows["Confirm"]=String.Join(" / ",p.icons["30"].Select(MouseName));
            p.rows["Crouch"]=String.Join(" / ",crouch.Select(MouseName));
            p.rows["Sprint (while moving)"]=String.Join(" / ",sprint.Select(MouseName))+" ("+sprintMode+")";
            return p;
        }
        static string NativeKey(string text){
            string key=text.Trim().ToUpperInvariant();
            if(key=="WHEELUP")return "WheelUp";if(key=="WHEELDOWN")return "WheelDown";
            int vk;
            if(key.StartsWith("0X")&&Int32.TryParse(key.Substring(2),System.Globalization.NumberStyles.HexNumber,null,out vk)&&vk>0&&vk<255){
                if(vk==14)return "WheelUp";if(vk==15)return "WheelDown";return Parse(key);
            }
            if(key.Length==1&&((key[0]>='A'&&key[0]<='Z')||(key[0]>='0'&&key[0]<='9'))||new[]{"MOUSE1","MOUSE2","MOUSE3","MOUSE4","MOUSE5","BACKSPACE","TAB","ENTER","SHIFT","CTRL","ALT","ESC","SPACE","LEFT","UP","RIGHT","DOWN"}.Contains(key))return Parse(key);
            throw new IOException("Invalid native bindings key: "+text);
        }
        public static Profile ReadDarner(string engine,string runtime,string explicitPath){
            if(!String.IsNullOrWhiteSpace(explicitPath)){
                if(!File.Exists(explicitPath)){var fallback=Legacy();fallback.source="Darner DARNER_MNK_BINDINGS file was not found: "+explicitPath;return fallback;}
                return Darner(explicitPath);
            }
            var paths=new List<string>();
            if(!String.IsNullOrWhiteSpace(runtime))paths.Add(Path.Combine(runtime,"bindings.ini"));
            string bin=String.IsNullOrWhiteSpace(engine)?null:Path.GetDirectoryName(engine);
            if(!String.IsNullOrWhiteSpace(bin))paths.Add(Path.Combine(bin,"bindings.ini"));
            string ini=paths.FirstOrDefault(File.Exists);
            if(String.IsNullOrEmpty(ini)){var fallback=Legacy();fallback.source="Darner needs bindings.ini in its runtime folder (or DARNER_MNK_BINDINGS).";return fallback;}
            return Darner(ini);
        }
        public static Profile Darner(string ini){
            if(new FileInfo(ini).Length>262144)throw new IOException("bindings.ini is too large.");
            byte[] bytes=File.ReadAllBytes(ini);
            var p=new Profile{mode="PC",enhanced=true,inputSchema="darner-bindings",controlsPath=Path.GetFullPath(ini),controlsSha256=Hash(bytes),source=Path.GetFullPath(ini)};
            var ids=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){
                {"A",30},{"B",31},{"X",32},{"Y",33},{"LB",34},{"RB",36},{"LT",35},{"RT",37},{"LS",16},{"RS",25},
                {"Menu",38},{"View",39},{"DpadUp",4},{"DpadDown",5},{"DpadLeft",6},{"DpadRight",7},
                {"MoveUp",12},{"MoveDown",13},{"MoveLeft",14},{"MoveRight",15},{"LookUp",21},{"LookDown",22},{"LookLeft",23},{"LookRight",24}};
            foreach(int id in ids.Values)p.icons[id.ToString()]=new string[0];
            string driverHandbrake=null;
            int lineNumber=0;
            foreach(string raw in new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff').Split('\n')){
                lineNumber++;string line=raw.Split('#')[0].Trim();if(line.Length==0)continue;
                int eq=line.IndexOf('=');if(eq<0)throw new IOException("Invalid Darner bindings.ini line "+lineNumber);
                string output=line.Substring(0,eq).Trim(),value=line.Substring(eq+1).Trim();
                if(output.Equals("Sensitivity",StringComparison.OrdinalIgnoreCase)){
                    float number;if(!Single.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number)||Single.IsInfinity(number)||Single.IsNaN(number)||number<=0)throw new IOException("Invalid Darner bindings sensitivity.");continue;
                }
                if(output.Equals("DriverHandbrake",StringComparison.OrdinalIgnoreCase)){
                    int vk;string label=DarnerKey(value,out vk);
                    if(vk<0x08||vk==0x0E||vk==0x0F||vk==0x10||vk==0xA0||vk==0xA1||vk==0x11||vk==0xA2||vk==0xA3)throw new IOException("Invalid Darner DriverHandbrake key: "+value);
                    driverHandbrake=label;continue;
                }
                int id;if(!ids.TryGetValue(output,out id))throw new IOException("Unknown Darner binding: "+output);
                var keys=value.Split(',').Select(k=>{int vk;return DarnerKey(k,out vk);}).ToArray();
                p.icons[id.ToString()]=p.icons[id.ToString()].Concat(keys).Distinct().ToArray();
            }
            foreach(int id in new[]{21,22,23,24})p.icons[id.ToString()]=new[]{"MouseMove"}.Concat(p.icons[id.ToString()]).Distinct().ToArray();
            Finish(p);
            if(driverHandbrake!=null)p.rows["Driver Handbrake"]=driverHandbrake;
            return p;
        }
        static string DarnerKey(string text,out int vk){
            string key=text.Trim().ToUpperInvariant();
            if(key=="WHEELUP"){vk=0x0E;return "WheelUp";}
            if(key=="WHEELDOWN"){vk=0x0F;return "WheelDown";}
            if(key.StartsWith("0X")&&Int32.TryParse(key.Substring(2),System.Globalization.NumberStyles.HexNumber,null,out vk)&&vk>0&&vk<255){
                if(vk==0x0E)return "WheelUp";if(vk==0x0F)return "WheelDown";return Parse(key);
            }
            if(key.Length==1&&((key[0]>='A'&&key[0]<='Z')||(key[0]>='0'&&key[0]<='9'))){vk=(int)key[0];return key;}
            var named=new Dictionary<string,int>{{"MOUSE1",1},{"MOUSE2",2},{"MOUSE3",4},{"MOUSE4",5},{"MOUSE5",6},{"BACKSPACE",8},{"TAB",9},{"ENTER",13},{"SHIFT",16},{"CTRL",17},{"ALT",18},{"ESC",27},{"SPACE",32},{"LEFT",37},{"UP",38},{"RIGHT",39},{"DOWN",40}};
            if(named.TryGetValue(key,out vk))return Parse(key);
            throw new IOException("Invalid Darner bindings key: "+text);
        }
        static void Finish(Profile p){
            foreach(var pair in Groups){p.icons[pair.Key.ToString()]=pair.Value.SelectMany(id=>p.icons[id].Take(1)).Distinct().ToArray();}
            foreach(var pair in new[]{Tuple.Create("Sprint / Confirm","30"),Tuple.Create("Reload / Back","31"),Tuple.Create("Jump / Handbrake","32"),Tuple.Create("Enter / Exit Vehicle","33"),Tuple.Create("Weapon Wheel","34"),Tuple.Create("Take Cover","36"),Tuple.Create("Aim / Brake","35"),Tuple.Create("Shoot / Accelerate","37"),Tuple.Create("Crouch","16"),Tuple.Create("Look Behind","25"),Tuple.Create("Pause / Map","38"),Tuple.Create("Camera Mode","39"),Tuple.Create("Move","17"),Tuple.Create("Look","26")})p.rows[pair.Item1]=String.Join(" / ",p.icons[pair.Item2].Select(MouseName));
        }
        static string MouseName(string key){switch(key){case "Mouse1":return "LMB";case "Mouse2":return "RMB";case "Mouse3":return "MMB (wheel click)";case "Mouse4":return "Mouse4 (Back)";case "Mouse5":return "Mouse5 (Forward)";case "MouseMove":return "Mouse movement";default:return key;}}
        static string[] DisplayKeys(Profile profile,int id){
            string[] children;
            if(Groups.TryGetValue(id,out children))return children.SelectMany(x=>DisplayKeys(profile,Int32.Parse(x))).Distinct().ToArray();
            var keys=profile.icons[id.ToString()];
            // A mouse button bound alongside a keyboard alternative must not
            // disappear behind Tab/Q/C. Prefer that button's graphic in PC mode.
            string mouse=profile.mode=="PC"?keys.FirstOrDefault(k=>k.Length==6&&k.StartsWith("Mouse",StringComparison.Ordinal)&&k[5]>='1'&&k[5]<='5'):null;
            return mouse==null?keys.Take(1).ToArray():new[]{mouse};
        }
        static string Parse(string key){
            key=key.Trim().ToUpperInvariant();
            var aliases=new Dictionary<string,string>{{"LEFTMOUSE","MOUSE1"},{"RIGHTMOUSE","MOUSE2"},{"XBUTTON1","MOUSE4"},{"XBUTTON2","MOUSE5"},{"LEFT_SHIFT","LSHIFT"},{"LEFTSHIFT","LSHIFT"},{"RIGHT_SHIFT","RSHIFT"},{"RIGHTSHIFT","RSHIFT"},{"LEFT_CTRL","LCTRL"},{"LEFTCTRL","LCTRL"},{"RIGHT_CTRL","RCTRL"},{"RIGHTCTRL","RCTRL"},{"LEFT_ALT","LALT"},{"LEFTALT","LALT"},{"RIGHT_ALT","RALT"},{"RIGHTALT","RALT"},{"MENU","ALT"},{"LMENU","LALT"},{"RMENU","RALT"},{"ARROW_UP","UP"},{"ARROW_DOWN","DOWN"},{"ARROW_LEFT","LEFT"},{"ARROW_RIGHT","RIGHT"},{"CAPS","CAPSLOCK"},{"INS","INSERT"},{"DEL","DELETE"},{"PGUP","PAGEUP"},{"PGDN","PAGEDOWN"},{"MINUS","-"},{"EQUALS","="},{"PLUS","="},{"COMMA",","},{"PERIOD","."},{"DOT","."},{"SLASH","/"},{"SEMICOLON",";"},{"LBRACKET","["},{"RBRACKET","]"},{"BACKSLASH","\\"},{"GRAVE","`"},{"TILDE","`"},{"QUOTE","'"}};
            string alias;if(aliases.TryGetValue(key,out alias))key=alias;
            if(key.Length==1&&((key[0]>='A'&&key[0]<='Z')||(key[0]>='0'&&key[0]<='9')||"-=,./;[]\\`'".Contains(key)))return key;
            foreach(var pair in new[]{Tuple.Create("INSERT","Insert"),Tuple.Create("DELETE","Delete"),Tuple.Create("HOME","Home"),Tuple.Create("END","End"),Tuple.Create("PAGEUP","PageUp"),Tuple.Create("PAGEDOWN","PageDown")})if(key==pair.Item1)return pair.Item2;
            int num;if((key.StartsWith("NUMPAD")&&Int32.TryParse(key.Substring(6),out num)||key.StartsWith("NUM")&&Int32.TryParse(key.Substring(3),out num))&&num>=0&&num<=9&&(key=="NUM"+num||key=="NUMPAD"+num))return "Num"+num;
            int f;if(key.StartsWith("F")&&Int32.TryParse(key.Substring(1),out f)&&f>=1&&f<=12&&key=="F"+f)return "F"+f;
            if(key.StartsWith("0X")){int vk;if(Int32.TryParse(key.Substring(2),System.Globalization.NumberStyles.HexNumber,null,out vk)){if(vk>=65&&vk<=90||vk>=48&&vk<=57)return ((char)vk).ToString();var lookup=new Dictionary<int,string>{{1,"Mouse1"},{2,"Mouse2"},{4,"Mouse3"},{5,"Mouse4"},{6,"Mouse5"},{8,"Backspace"},{9,"Tab"},{13,"Enter"},{16,"Shift"},{17,"Ctrl"},{18,"Alt"},{27,"Esc"},{32,"Space"},{37,"Left"},{38,"Up"},{39,"Right"},{40,"Down"}};string value;if(vk<0||vk>255)return null;if(lookup.TryGetValue(vk,out value))return value;if(vk>=112&&vk<=123)return "F"+(vk-111);if(vk>=96&&vk<=105)return "Num"+(vk-96);if(vk>=160&&vk<=161)return "Shift";if(vk>=162&&vk<=163)return "Ctrl";if(vk>=164&&vk<=165)return "Alt";return "0x"+vk.ToString("X2");}}
            switch(key){case "ENTER":case "RETURN":return "Enter";case "ESC":case "ESCAPE":return "Esc";case "BACK":case "BACKSPACE":return "Backspace";case "SHIFT":case "LSHIFT":case "RSHIFT":return "Shift";case "CTRL":case "CONTROL":case "LCTRL":case "RCTRL":case "LCONTROL":case "RCONTROL":return "Ctrl";case "ALT":case "LALT":case "RALT":return "Alt";case "SPACE":case "SPACEBAR":return "Space";case "TAB":return "Tab";case "UP":return "Up";case "DOWN":return "Down";case "LEFT":return "Left";case "RIGHT":return "Right";case "CAPSLOCK":return "CapsLock";case "MOUSE1":case "LMB":return "Mouse1";case "MOUSE2":case "RMB":return "Mouse2";case "MOUSE3":case "MMB":return "Mouse3";case "MOUSE4":return "Mouse4";case "MOUSE5":return "Mouse5";default:return null;}
        }
        static string Asset(string key,bool symbolIcons=false){
            if(key=="WheelUp")return "mouse_scroll_up";if(key=="WheelDown")return "mouse_scroll_down";
            if(symbolIcons){
                switch(key){
                    case "Enter":return "keyboard_return";
                    case "Tab":return "keyboard_tab_icon";
                    case "Shift":return "keyboard_shift_icon";
                    case "Space":return "keyboard_space_icon";
                    case "Backspace":return "keyboard_backspace_icon";
                }
            }
            // mouse_scroll highlights the wheel without arrows: wheel CLICK,
            // distinct from the separate mouse_scroll_up/down motion artwork.
            switch(key){case "Up":return "keyboard_arrow_up";case "Down":return "keyboard_arrow_down";case "Left":return "keyboard_arrow_left";case "Right":return "keyboard_arrow_right";case "Esc":return "keyboard_escape";case "Mouse1":return "mouse_left";case "Mouse2":return "mouse_right";case "Mouse3":return "mouse_scroll";case "Mouse4":return "mouse_side_back";case "Mouse5":return "mouse_side_forward";case "MouseMove":return "mouse_move";default:return "keyboard_"+key.ToLowerInvariant();}
        }
        // Uniform keycap colors: every key gets the same color, independent of
        // which controller slot it is bound to.
        public static bool IsValidColor(string color){
            Color cap,sym,mhl;return ResolveColor(color,out cap,out sym,out mhl);
        }
        static bool ResolveColor(string color,out Color cap,out Color sym,out Color mouseHl){
            Color dk=Color.FromArgb(255,24,22,32),wh=Color.FromArgb(255,248,248,252);
            cap=Color.Empty;sym=Color.Black;mouseHl=Color.Empty;
            string c=String.IsNullOrEmpty(color)?"white":color.ToLowerInvariant();
            switch(c){
                case "white":return true;
                case "pink":     cap=Color.FromArgb(255,236,114,208);sym=dk;return true;
                case "mint":     cap=Color.FromArgb(255,64,228,196); sym=dk;return true;
                case "coral":    cap=Color.FromArgb(255,244,102,128);sym=dk;mouseHl=dk;return true;
                case "gold":     cap=Color.FromArgb(255,248,196,84); sym=dk;return true;
                case "cyan":     cap=Color.FromArgb(255,56,198,244); sym=dk;return true;
                case "orange":   cap=Color.FromArgb(255,245,138,66); sym=dk;return true;
                case "lavender": cap=Color.FromArgb(255,172,130,248);sym=dk;return true;
                case "indigo":   cap=Color.FromArgb(255,93,120,230); sym=wh;return true;
                case "lime":     cap=Color.FromArgb(255,142,232,84); sym=dk;return true;
                case "peach":    cap=Color.FromArgb(255,248,178,138);sym=dk;return true;
                case "cream":    cap=Color.FromArgb(255,239,230,213);sym=dk;return true;
                case "crimson":  cap=Color.FromArgb(255,214,60,84);  sym=wh;mouseHl=dk;return true;
                case "teal":     cap=Color.FromArgb(255,28,128,120); sym=wh;return true;
                case "slate":    cap=Color.FromArgb(255,78,94,124);  sym=wh;return true;
                case "dark":     cap=Color.FromArgb(255,44,42,56);   sym=wh;return true;
                default:return false;
            }
        }
        static Bitmap RecolorSprite(Bitmap src,Color capColor,Color symColor,bool isMouse,Color mouseHighlight){
            int w=src.Width,h=src.Height;
            var outBmp=new Bitmap(w,h,PixelFormat.Format32bppArgb);
            if(isMouse){
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    var c=src.GetPixel(x,y);if(c.A<16)continue;
                    if(c.R>170&&c.G<110&&c.B<110)outBmp.SetPixel(x,y,mouseHighlight.IsEmpty?c:Color.FromArgb(c.A,mouseHighlight.R,mouseHighlight.G,mouseHighlight.B));
                    else outBmp.SetPixel(x,y,Color.FromArgb(c.A,capColor.R,capColor.G,capColor.B));
                }
                return outBmp;
            }
            bool[,] ext=new bool[h,w];
            var q=new Queue<Point>();
            for(int x=0;x<w;x++){
                if(src.GetPixel(x,0).A<40&&!ext[0,x]){ext[0,x]=true;q.Enqueue(new Point(x,0));}
                if(src.GetPixel(x,h-1).A<40&&!ext[h-1,x]){ext[h-1,x]=true;q.Enqueue(new Point(x,h-1));}
            }
            for(int y=0;y<h;y++){
                if(src.GetPixel(0,y).A<40&&!ext[y,0]){ext[y,0]=true;q.Enqueue(new Point(0,y));}
                if(src.GetPixel(w-1,y).A<40&&!ext[y,w-1]){ext[y,w-1]=true;q.Enqueue(new Point(w-1,y));}
            }
            while(q.Count>0){
                var pt=q.Dequeue();
                int[,] dirs={{1,0},{-1,0},{0,1},{0,-1}};
                for(int d=0;d<4;d++){
                    int nx=pt.X+dirs[d,0],ny=pt.Y+dirs[d,1];
                    if(nx>=0&&nx<w&&ny>=0&&ny<h&&!ext[ny,nx]&&src.GetPixel(nx,ny).A<40){ext[ny,nx]=true;q.Enqueue(new Point(nx,ny));}
                }
            }
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                if(ext[y,x])continue;
                var c=src.GetPixel(x,y);
                bool edge=false;
                if(x==0||x==w-1||y==0||y==h-1||ext[y,x-1]||ext[y,x+1]||ext[y-1,x]||ext[y+1,x])edge=true;
                if(edge){outBmp.SetPixel(x,y,Color.FromArgb(c.A,capColor.R,capColor.G,capColor.B));continue;}
                if(c.A<128){outBmp.SetPixel(x,y,Color.FromArgb(255,symColor.R,symColor.G,symColor.B));}
                else{
                    float t=c.A/255f;
                    int r=(int)(capColor.R*t+symColor.R*(1f-t));
                    int g2=(int)(capColor.G*t+symColor.G*(1f-t));
                    int b2=(int)(capColor.B*t+symColor.B*(1f-t));
                    outBmp.SetPixel(x,y,Color.FromArgb(255,r,g2,b2));
                }
            }
            return outBmp;
        }
        static Bitmap Icon(ZipArchive zip,string[] keys,int size=64,bool symbolIcons=false,string color="white",int controlId=0){
            var target=new Bitmap(size,size,PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(target)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.SmoothingMode=SmoothingMode.HighQuality;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int count=Math.Min(keys.Length,4);
                // Keep Kenney keycaps and mouse icons cleanly inside GTA VI's circular hold ring.
                // Wide/L-shaped keys (Space, Enter, Shift, Ctrl, Tab) have less corner overhang
                // and can stay larger for better in-game readability.
                float spacePad=size*3f/64f;
                float wideKeyPad=size*5.5f/64f;
                float squareKeyPad=size*10.5f/64f;
                float mousePad=size*10.5f/64f;
                float multiPad=size*10.5f/64f;
                float multiSize=size-multiPad*2f;
                Color themeCap,themeSym,mouseHl;
                if(!ResolveColor(color,out themeCap,out themeSym,out mouseHl)){themeCap=Color.Empty;themeSym=Color.Black;mouseHl=Color.Empty;}
                for(int i=0;i<count;i++){
                    string key=keys[i];
                    bool isMouse=key.StartsWith("Mouse",StringComparison.Ordinal)||key=="WheelUp"||key=="WheelDown";
                    bool isWideKey=key=="Shift"||key=="Ctrl"||key=="Backspace"||key=="Enter"||(key=="Tab"&&!symbolIcons);
                    bool isWideSpace=key=="Space"&&!symbolIcons;
                    RectangleF box;
                    if(count==1){
                        float pad=isMouse?mousePad:(isWideSpace?spacePad:(isWideKey?wideKeyPad:squareKeyPad));
                        box=new RectangleF(pad,pad,size-pad*2f,size-pad*2f);
                    }else if(count==2){
                        float gap=Math.Max(1.5f,size/32f);
                        float cell=(multiSize-gap)/2f;
                        box=new RectangleF(multiPad+i*(cell+gap),multiPad+(multiSize-cell)/2f,cell,cell);
                    }else{
                        float gap=Math.Max(1.5f,size/32f);
                        float cell=(multiSize-gap)/2f;
                        box=new RectangleF(multiPad+(i%2)*(cell+gap),multiPad+(i/2)*(cell+gap),cell,cell);
                    }
                    var e=zip.GetEntry("key/"+Asset(key,symbolIcons)+".png");
                    if(e!=null)using(var stream=e.Open())using(var raw=new Bitmap(stream)){
                        Bitmap b=raw;
                        bool ownsB=false;
                        if(!themeCap.IsEmpty){
                            b=RecolorSprite(raw,themeCap,themeSym,isMouse,mouseHl);ownsB=true;
                        }
                        try{
                            int l=b.Width,t=b.Height,r=0,bottom=0;for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++)if(b.GetPixel(x,y).A>15){l=Math.Min(l,x);r=Math.Max(r,x+1);t=Math.Min(t,y);bottom=Math.Max(bottom,y+1);}
                            if(r>l&&bottom>t){float scale=Math.Min(box.Width/(r-l),box.Height/(bottom-t));var dst=new RectangleF(box.X+(box.Width-(r-l)*scale)/2f,box.Y+(box.Height-(bottom-t)*scale)/2f,(r-l)*scale,(bottom-t)*scale);g.DrawImage(b,dst,new Rectangle(l,t,r-l,bottom-t),GraphicsUnit.Pixel);}
                        }finally{if(ownsB)b.Dispose();}
                    }else using(var font=new Font("Segoe UI",Math.Max(8,size/8),FontStyle.Bold))using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                        using(var capBrush=new SolidBrush(themeCap.IsEmpty?Color.White:themeCap))
                        using(var txtBrush=new SolidBrush(themeCap.IsEmpty?Color.Black:themeSym)){
                            g.FillRectangle(capBrush,box);g.DrawString(key,font,txtBrush,box,sf);
                        }
                    }
                }
            }return target;
        }
        public static Art Generate(Profile profile,string sourceZip){return Generate(profile,sourceZip,"text","white");}
        public static Art Generate(Profile profile,string sourceZip,bool symbolIcons){return Generate(profile,sourceZip,symbolIcons?"icons":"text","white");}
        public static Art Generate(Profile profile,string sourceZip,string theme){
            string raw=String.IsNullOrEmpty(theme)?"text":theme.ToLowerInvariant();
            int colon=raw.IndexOf(':');
            if(colon>0)return Generate(profile,sourceZip,raw.Substring(0,colon),raw.Substring(colon+1));
            if(raw=="text"||raw=="icons")return Generate(profile,sourceZip,raw,"white");
            return Generate(profile,sourceZip,"icons",raw);
        }
        public static Art Generate(Profile profile,string sourceZip,string mode,string color){
            bool symbolIcons=String.Equals(mode,"icons",StringComparison.OrdinalIgnoreCase);
            string colorName=String.IsNullOrEmpty(color)?"white":color.ToLowerInvariant();
            var previews=new Dictionary<int,Bitmap>();byte[] bytes;
            try{
                using(var zip=ZipFile.OpenRead(sourceZip))using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){
                    w.Write(Encoding.ASCII.GetBytes("GTAICN03"));w.Write(Numbers.Length);
                    // Show one readable input per control, preferring bound
                    // mouse buttons; keep keyboard alternatives in the drawer.
                    foreach(int n in Numbers){
                        var display=DisplayKeys(profile,n);
                        using(var image=Icon(zip,display,64,symbolIcons,colorName,n)){Bitmap drawn;WriteIcon(w,n,image,out drawn);drawn.Dispose();}
                        previews.Add(n,Icon(zip,display,128,symbolIcons,colorName,n));
                    }bytes=stream.ToArray();
                }
                var result=new Art{pack=bytes,sha256=Hash(bytes)};
                result.face=Strip(previews,new[]{30,31,32,33,34,36});result.controls=Strip(previews,new[]{35,37,16,25,38,39});
                using(var grid=new Bitmap(1152,800))using(var g=Graphics.FromImage(grid)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;for(int i=0;i<Numbers.Length;i++)g.DrawImageUnscaled(previews[Numbers[i]],(i%8)*144+8,(i/8)*160+16);result.all=Png(grid);}
                return result;
            }finally{foreach(var b in previews.Values)b.Dispose();}
        }
        static string Strip(Dictionary<int,Bitmap> images,int[] ids){using(var strip=new Bitmap(576,96))using(var g=Graphics.FromImage(strip)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.SmoothingMode=SmoothingMode.HighQuality;g.PixelOffsetMode=PixelOffsetMode.HighQuality;for(int i=0;i<ids.Length;i++)g.DrawImage(images[ids[i]],i*96+6,6,84,84);return Png(strip);}}
        static string Png(Bitmap b){using(var s=new MemoryStream()){b.Save(s,ImageFormat.Png);return Convert.ToBase64String(s.ToArray());}}
        struct Bucket{public int Count;public long SumR,SumG,SumB;}
        static int DistSq(Color a,Color b){int dr=a.R-b.R,dg=a.G-b.G,db=a.B-b.B;return dr*dr+dg*dg+db*db;}
        static Color SnapColor(Color c){return c.R>220&&c.G>220&&c.B>220?Color.White:(c.R<35&&c.G<35&&c.B<35?Color.Black:c);}
        static void WriteIcon(BinaryWriter w,int id,Bitmap image,out Bitmap drawn){
            var histogram=new Dictionary<int,Bucket>();int opaqueCount=0;
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                var c=image.GetPixel(x,y);if(c.A<128)continue;opaqueCount++;
                int key=(c.R/32<<16)|(c.G/32<<8)|(c.B/32);
                Bucket b;histogram.TryGetValue(key,out b);b.Count++;b.SumR+=c.R;b.SumG+=c.G;b.SumB+=c.B;histogram[key]=b;
            }
            var buckets=histogram.OrderByDescending(x=>x.Value.Count).ThenBy(x=>x.Key).Select(x=>new{Count=x.Value.Count,Color=SnapColor(Color.FromArgb((int)(x.Value.SumR/x.Value.Count),(int)(x.Value.SumG/x.Value.Count),(int)(x.Value.SumB/x.Value.Count)))}).ToList();
            var colors=new List<Color>();
            if(buckets.Count==0){colors.Add(Color.White);colors.Add(Color.Black);}
            else{
                Color c0=buckets[0].Color;colors.Add(c0);
                int minCount=Math.Max(2,opaqueCount/200);
                var second=buckets.Skip(1).Where(b=>b.Count>=minCount&&DistSq(b.Color,c0)>=2500).OrderByDescending(b=>(double)b.Count*DistSq(b.Color,c0)).FirstOrDefault()
                    ??buckets.Skip(1).Where(b=>DistSq(b.Color,c0)>=2500).OrderByDescending(b=>(double)b.Count*DistSq(b.Color,c0)).FirstOrDefault()
                    ??buckets.Skip(1).FirstOrDefault();
                colors.Add(second!=null?second.Color:(c0.R+c0.G+c0.B<384?Color.White:Color.Black));
            }
            int[,] labels=new int[64,64];drawn=new Bitmap(64,64);
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){var c=image.GetPixel(x,y);int label=-1;if(c.A>=128){label=DistSq(c,colors[0])<=DistSq(c,colors[1])?0:1;drawn.SetPixel(x,y,colors[label]);}labels[x,y]=label;}
            w.Write((ushort)id);w.Write((ushort)2);
            for(int layer=0;layer<2;layer++){
                var rects=new List<Rectangle>();var active=new Dictionary<string,Rectangle>();
                for(int y=0;y<64;y++){
                    var next=new Dictionary<string,Rectangle>();int x=0;while(x<64){if(labels[x,y]!=layer){x++;continue;}int left=x;while(x<64&&labels[x,y]==layer)x++;string key=left+":"+x;Rectangle old;if(active.TryGetValue(key,out old)){old.Height++;active.Remove(key);}else old=new Rectangle(left,y,x-left,1);next.Add(key,old);}rects.AddRange(active.Values);active=next;
                }rects.AddRange(active.Values);
                var color=colors[layer];w.Write(new[]{color.R,color.G,color.B,(byte)255});w.Write(rects.Count);
                foreach(var r in rects){w.Write((ushort)(r.Left*20));w.Write((ushort)(r.Top*20));w.Write((ushort)(r.Right*20));w.Write((ushort)(r.Bottom*20));}
            }
        }
    }
}
