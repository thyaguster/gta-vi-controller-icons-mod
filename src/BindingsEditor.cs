using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace LarpButtonIcons {
    sealed class BindingsEditor:Form {
        readonly DataGridView grid=new DataGridView();
        readonly TextBox message=new TextBox();
        readonly UiButton save=new UiButton(),cancel=new UiButton();
        readonly string[] lines;
        readonly string expectedHash,engine,runtime,game,schema;
        bool busy;
        public BindingsEditor(string file,string engine,string runtime,string game,string schema="native-bindings"){
            this.engine=engine;this.runtime=runtime;this.game=game;this.schema=String.IsNullOrEmpty(schema)?"native-bindings":schema;
            byte[] original=File.ReadAllBytes(file);
            using(var sha=SHA256.Create())expectedHash=BitConverter.ToString(sha.ComputeHash(original)).Replace("-","");
            lines=new UTF8Encoding(false,true).GetString(original).TrimStart('\ufeff').Replace("\r\n","\n").Split('\n');
            Text="Edit keyboard / mouse bindings";ClientSize=new Size(780,700);MinimumSize=new Size(680,550);StartPosition=FormStartPosition.CenterParent;
            BackColor=InstallerForm.Bg;ForeColor=InstallerForm.Fg;Font=new Font("Segoe UI",10);Padding=new Padding(16);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4};
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,64));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));Controls.Add(layout);
            var help=InstallerForm.Label("Edit Keys / Value, then save to update the config AND its icons.\nMouse1/2 = left/right; Mouse3 = wheel click; Mouse4/5 = side buttons.\nUse commas for alternatives, e.g. Tab, Mouse4. Controls name virtual controller outputs; game actions vary by context.\n"+file,9,false,true);help.MaximumSize=new Size(720,0);help.Margin=new Padding(0,0,0,12);layout.Controls.Add(help,0,0);
            grid.Dock=DockStyle.Fill;grid.BackgroundColor=InstallerForm.Card;grid.BorderStyle=BorderStyle.None;
            grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=grid.AllowUserToResizeRows=false;grid.RowHeadersVisible=false;
            grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;grid.EnableHeadersVisualStyles=false;
            grid.ColumnHeadersDefaultCellStyle.BackColor=InstallerForm.Tile;grid.ColumnHeadersDefaultCellStyle.ForeColor=InstallerForm.Fg;
            grid.DefaultCellStyle.BackColor=InstallerForm.Card;grid.DefaultCellStyle.ForeColor=InstallerForm.Fg;
            grid.DefaultCellStyle.SelectionBackColor=InstallerForm.Mint;grid.DefaultCellStyle.SelectionForeColor=Color.White;
            grid.GridColor=InstallerForm.Tile;grid.RowTemplate.Height=29;
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Control",HeaderText="Control / Setting",ReadOnly=true,FillWeight=45});
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Value",HeaderText="Keys / Value",FillWeight=55});
            for(int i=0;i<lines.Length;i++){
                string text=lines[i].Split('#')[0];int eq=text.IndexOf('=');if(eq<0)continue;
                int row=grid.Rows.Add(text.Substring(0,eq).Trim(),text.Substring(eq+1).Trim());grid.Rows[row].Tag=i;
            }
            grid.EditingControlShowing+=delegate(object sender,DataGridViewEditingControlShowingEventArgs e){e.Control.BackColor=InstallerForm.Tile;e.Control.ForeColor=InstallerForm.Fg;};
            layout.Controls.Add(grid,0,1);
            message.ReadOnly=true;message.Multiline=true;message.BorderStyle=BorderStyle.None;message.BackColor=InstallerForm.Bg;message.ForeColor=InstallerForm.Muted;message.Dock=DockStyle.Fill;message.Text="The game must be closed before saving. Your original bindings are backed up. Saving installs the keyboard/mouse icon pack.";layout.Controls.Add(message,0,2);
            var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            InstallerForm.Style(save,"Save + Update Icons",InstallerForm.Mint);InstallerForm.Style(cancel,"Cancel",InstallerForm.Tile);buttons.Controls.Add(save);buttons.Controls.Add(cancel);layout.Controls.Add(buttons,0,3);
            cancel.Click+=delegate{Close();};save.Click+=delegate{Save();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
        }
        void Save(){
            grid.EndEdit();var edited=(string[])lines.Clone();
            foreach(DataGridViewRow row in grid.Rows){
                int i=(int)row.Tag;string original=lines[i];int eq=original.IndexOf('=');int comment=original.IndexOf('#',eq+1);
                edited[i]=original.Substring(0,eq+1)+" "+Convert.ToString(row.Cells["Value"].Value).Trim()+(comment>=0?" "+original.Substring(comment):"");
            }
            string draft=Path.Combine(Program.Resources,"bindings-draft-"+Guid.NewGuid().ToString("N")+".ini");
            try{
                File.WriteAllText(draft,String.Join("\n",edited),new UTF8Encoding(false));
                var assembly=Assembly.Load(File.ReadAllBytes(Path.Combine(Program.Resources,"KeyboardArt.dll")));
                assembly.GetType("GtaKeyboard.Keyboard",true).GetMethod(schema=="darner-bindings"?"Darner":"Native").Invoke(null,new object[]{draft});
            }catch(Exception error){if(File.Exists(draft))File.Delete(draft);message.ForeColor=Color.FromArgb(245,158,158);message.Text=(error.InnerException??error).Message;return;}
            busy=true;save.Enabled=cancel.Enabled=grid.Enabled=false;message.Text="Saving bindings and generating matching icons…";
            var worker=new BackgroundWorker();worker.DoWork+=delegate{Program.Run("SaveBindings",engine,runtime,game,"Keyboard","series-x","keyboard-pc",draft,expectedHash);};
            worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
                busy=false;save.Enabled=cancel.Enabled=grid.Enabled=true;
                try{File.Delete(draft);}catch(IOException){}
                if(e.Error!=null){message.ForeColor=Color.FromArgb(245,158,158);message.Text=e.Error.Message;}
                else{DialogResult=DialogResult.OK;Close();}
                worker.Dispose();
            };worker.RunWorkerAsync();
        }
    }
}
