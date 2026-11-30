using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MinimizeToTrayClean
{
    internal sealed class Translations
    {
        internal string Language;
        readonly Dictionary<string,Dictionary<string,string>> languages=new Dictionary<string,Dictionary<string,string>>();
        internal string[] Codes { get { return languages.Keys.OrderBy(k=>k).ToArray(); } }
        internal Translations(string language)
        {
            Language=language;
            foreach(string name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
            {
                if(!name.StartsWith("lang.") || !name.EndsWith(".json")) continue;
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using(var reader=new StreamReader(stream))
                    languages[name.Split('.')[1]]=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(reader.ReadToEnd());
            }
        }
        internal string Get(string key)
        {
            string value; Dictionary<string,string> dict;
            if(languages.TryGetValue(Language??"en",out dict)&&dict.TryGetValue("TextId_"+key,out value)) return value;
            if(languages.TryGetValue("en",out dict)&&dict.TryGetValue("TextId_"+key,out value)) return value;
            return key;
        }
    }
    internal sealed class HotkeyBox:TextBox
    {
        internal Hotkey Value;
        internal HotkeyBox(Hotkey value) { ReadOnly=true; Set(value); }
        internal void Set(Hotkey value) { Value=new Hotkey {Modifiers=value.Modifiers,Key=value.Key}; Text=Value.ToString(); }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            Keys key=keyData&Keys.KeyCode;
            if(key==Keys.Tab) return base.ProcessCmdKey(ref msg,keyData);
            if(key==Keys.ControlKey||key==Keys.Menu||key==Keys.ShiftKey||key==Keys.LWin||key==Keys.RWin) return true;
            uint mods=0; if((keyData&Keys.Control)!=0) mods|=2; if((keyData&Keys.Alt)!=0) mods|=1; if((keyData&Keys.Shift)!=0) mods|=4;
            Set(new Hotkey(mods,key)); return true;
        }
    }
    internal sealed class SettingsForm:Form
    {
        readonly TrayApplication app;
        readonly HotkeyBox hide,last,all;
        readonly CheckBox restore,focus,smooth,force,startup;
        readonly ComboBox language;
        internal SettingsForm(TrayApplication owner)
        {
            app=owner; var s=app.Settings; var t=app.Texts;
            Text="MinimizeToTray Clean — "+t.Get("Tray_Edit_Hotkeys");
            Font=new Font("Segoe UI",10); AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(620,595); FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=2,RowCount=12};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
            for(int i=0;i<11;i++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute,i<3?42:i==9?72:35));
            Controls.Add(grid);
            hide=new HotkeyBox(s.Hide); last=new HotkeyBox(s.Last); all=new HotkeyBox(s.All);
            AddKey(grid,t.Get("GUI_Hide_Active_Window"),hide,0); AddKey(grid,t.Get("GUI_Restore_Last_Window"),last,1); AddKey(grid,t.Get("GUI_Restore_All_Windows"),all,2);
            restore=Check(grid,t.Get("Tray_Opt_Restore_On_Exit_Desc"),s.RestoreOnExit,3);
            focus=Check(grid,t.Get("Tray_Opt_Restore_Focus"),s.RestoreFocus,4);
            smooth=Check(grid,t.Get("Tray_Opt_Alt_Esc_Focus_Change_Desc"),s.SmoothFocus,5);
            startup=Check(grid,t.Get("Tray_Opt_Auto_Start_Desc"),AutoStart.Enabled(),6);
            force=Check(grid,t.Get("Tray_Opt_AltF4_Force_Exit_Desc"),s.ForceAltF4,7);
            grid.Controls.Add(new Label {Text=t.Get("GUI_Language"),AutoSize=true,Anchor=AnchorStyles.Left},0,8);
            language=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
            language.Items.AddRange(t.Codes); language.SelectedItem=t.Codes.Contains(s.Language)?s.Language:"en"; grid.Controls.Add(language,1,8);
            var note=new Label {Text=app.L("Нажмите сочетание в поле. F10 возвращает все окна.\nПринудительный Alt+F4 завершает процесс без сохранения данных.\nНастройки языка применятся после закрытия этого окна.","Press a shortcut in a field. F10 restores all windows.\nForce Alt+F4 kills the process without saving your work.\nThe new language applies after closing this window."),Dock=DockStyle.Fill,ForeColor=Color.DimGray};
            grid.Controls.Add(note,0,9); grid.SetColumnSpan(note,2);
            var buttons=new FlowLayoutPanel {FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill,WrapContents=false};
            var save=new Button {Text=t.Get("GUI_OK"),Width=95,Height=32}; save.Click+=Save;
            var cancel=new Button {Text=app.L("Отмена","Cancel"),Width=95,Height=32,DialogResult=DialogResult.Cancel};
            var defaults=new Button {Text=t.Get("GUI_Default"),Width=145,Height=32}; defaults.Click+=delegate {var d=new Settings(); hide.Set(d.Hide);last.Set(d.Last);all.Set(d.All);};
            buttons.Controls.Add(save); buttons.Controls.Add(cancel); buttons.Controls.Add(defaults);
            grid.Controls.Add(buttons,0,10); grid.SetColumnSpan(buttons,2); CancelButton=cancel;
        }
        static void AddKey(TableLayoutPanel g,string text,HotkeyBox box,int row)
        {
            g.Controls.Add(new Label {Text=text,AutoSize=true,Anchor=AnchorStyles.Left},0,row); box.Dock=DockStyle.Fill; g.Controls.Add(box,1,row);
        }
        static CheckBox Check(TableLayoutPanel g,string text,bool value,int row)
        {
            var c=new CheckBox {Text=text,Checked=value,AutoSize=true,Dock=DockStyle.Fill}; g.Controls.Add(c,0,row);g.SetColumnSpan(c,2); return c;
        }
        void Save(object sender,EventArgs e)
        {
            try
            {
                if(force.Checked&&!app.Settings.ForceAltF4 && MessageBox.Show(this,app.L("Alt+F4 будет принудительно завершать весь процесс активного окна, включая другие его окна. Несохранённые данные будут потеряны. Включить?","Alt+F4 will kill the entire process of the active window, including its other windows. Unsaved work will be lost. Enable?"),"MinimizeToTray Clean",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes) return;
                var s=new Settings {Hide=hide.Value,Last=last.Value,All=all.Value,RestoreOnExit=restore.Checked,RestoreFocus=focus.Checked,SmoothFocus=smooth.Checked,ForceAltF4=force.Checked,Language=(string)language.SelectedItem};
                app.Apply(s,startup.Checked); Close();
            }
            catch(Exception ex) { app.Unregister(); app.Error(ex); }
        }
    }
}
