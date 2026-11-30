using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("MinimizeToTray Clean")]
[assembly: AssemblyDescription("Transparent C# reimplementation of MinimizeToTray; no AutoIt or embedded native code")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace MinimizeToTrayClean
{
    public sealed class Request
    {
        public string Action {get;set;}
        public string ProcessName {get;set;}
        public string Title {get;set;}
        public static Request Parse(string[] args)
        {
            var r=new Request {Action="settings"};
            if(args.Length==0) return r;
            if(args.Length==1 && args[0]=="--restore-all") return new Request {Action="all"};
            if(args.Length==1 && args[0]=="--exit") return new Request {Action="exit"};
            if(args.Length==1 && (args[0]=="--help" || args[0]=="-h")) return new Request {Action="help"};
            r.Action=null;
            for(int i=0;i<args.Length;i++)
            {
                string s=args[i];
                if(s=="-H" || s=="-S") { if(r.Action!=null) throw new ArgumentException("Choose exactly one of -H and -S."); r.Action=s=="-H"?"hide":"show"; }
                else if(s=="-p" || s=="-t")
                {
                    if(i+1>=args.Length || String.IsNullOrWhiteSpace(args[i+1])) throw new ArgumentException("Missing value for "+s);
                    if(r.ProcessName!=null || r.Title!=null) throw new ArgumentException("Choose exactly one of -p and -t.");
                    if(s=="-p") r.ProcessName=args[++i]; else r.Title=args[++i];
                }
                else throw new ArgumentException("Unknown argument: "+s);
            }
            if(r.Action==null || r.ProcessName==null && r.Title==null) throw new ArgumentException("Usage: MinimizeToTray.Clean.exe -p app.exe -H | -S\nOr: -t \"window title\" -H | -S");
            return r;
        }
    }
    internal static class Program
    {
        internal const string WindowTitle="MinimizeToTray.Clean.Control.1";
        internal static readonly string MutexName=@"Local\MinimizeToTray.Clean.1."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        internal static readonly string HelpText="Alt+F1: hide / скрыть\nAlt+F2: restore last / вернуть последнее\nF10: restore all / вернуть все\n\nRight-click tray icon: settings and window list.\nПКМ по значку в трее: настройки и список окон.\n\nCLI: -p app.exe -H | -S\nCLI: -t \"window title\" -H | -S\n--restore-all, --exit\n\nCLI uses the running tray instance, or starts one.\nКомандная строка использует экземпляр в трее или запускает его.\n\nElevated apps require the same privilege level.\nДля управления окнами администратора нужны такие же права.";
        [STAThread] static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) { Storage.Log(e.Exception); MessageBox.Show(e.Exception.Message,"MinimizeToTray Clean",MessageBoxButtons.OK,MessageBoxIcon.Error); };
            try
            {
                var req=Request.Parse(args);
                if(req.Action=="help") { MessageBox.Show(HelpText,"MinimizeToTray Clean"); return 0; }
                bool created;
                using(var mutex=new Mutex(true,MutexName,out created))
                {
                    if(!created) return Forward(req);
                    try
                    {
                        if(req.Action=="exit") return 0;
                        using(var app=new TrayApplication())
                        {
                            int result=args.Length==0?0:app.Execute(req);
                            if(result!=0) return result;
                            Application.Run(app);
                            return 0;
                        }
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            catch(Exception ex) { Storage.Log(ex); MessageBox.Show(ex.Message,"MinimizeToTray Clean",MessageBoxButtons.OK,MessageBoxIcon.Error); return 1; }
        }
        static int Forward(Request r)
        {
            IntPtr h=IntPtr.Zero;
            for(int i=0;i<60 && h==IntPtr.Zero;i++) { h=Native.FindWindow(null,WindowTitle); if(h==IntPtr.Zero) Thread.Sleep(50); }
            if(h==IntPtr.Zero) throw new IOException("Another instance is starting or unavailable. Try again / Повторите запуск.");
            string json=new JavaScriptSerializer().Serialize(r);
            IntPtr text=Marshal.StringToHGlobalUni(json);
            try
            {
                var data=new Native.CopyData {Tag=new IntPtr(0x4d545443),Bytes=(json.Length+1)*2,Text=text};
                UIntPtr result;
                if(Native.SendMessageTimeout(h,0x4a,IntPtr.Zero,ref data,2,5000,out result)==IntPtr.Zero) throw new IOException("Tray instance did not respond / Экземпляр в трее не отвечает.");
                return checked((int)result.ToUInt64())-1;
            }
            finally { Marshal.FreeHGlobal(text); }
        }
    }
    internal sealed class ControlWindow:NativeWindow,IDisposable
    {
        readonly TrayApplication app;
        internal ControlWindow(TrayApplication owner)
        {
            app=owner; CreateHandle(new CreateParams {Caption=Program.WindowTitle,Style=0x00800000,ExStyle=0x80});
        }
        protected override void WndProc(ref Message m)
        {
            try
            {
                if(m.Msg==0x312) { app.Hotkey(m.WParam.ToInt32()); return; }
                if(m.Msg==0x4a)
                {
                    var data=(Native.CopyData)Marshal.PtrToStructure(m.LParam,typeof(Native.CopyData));
                    if(data.Tag!=new IntPtr(0x4d545443)||data.Bytes<2||data.Bytes>32768||data.Bytes%2!=0) { m.Result=new IntPtr(2); return; }
                    var r=new JavaScriptSerializer().Deserialize<Request>(Marshal.PtrToStringUni(data.Text,data.Bytes/2-1));
                    m.Result=new IntPtr(app.Execute(r)+1); return;
                }
                if(m.Msg==0x11) { app.EndSession(); m.Result=new IntPtr(1); return; }
            }
            catch(Exception ex) { app.Error(ex); m.Result=new IntPtr(2); return; }
            base.WndProc(ref m);
        }
        public void Dispose() { DestroyHandle(); }
    }
    internal sealed class TrayApplication:ApplicationContext
    {
        internal Settings Settings;
        internal readonly WindowTracker Tracker;
        readonly ControlWindow window;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly System.Windows.Forms.Timer timer;
        internal readonly Translations Texts;
        SettingsForm settingsForm;
        bool disposed;
        readonly string settingsPath;
        internal IntPtr ControlHandle { get { return window.Handle; } }
        internal TrayApplication():this(Storage.Root,true) {}
        internal TrayApplication(string dataDirectory,bool showBalloon)
        {
            settingsPath=Path.Combine(dataDirectory,"settings.json");
            Settings=Storage.Load(settingsPath,new Settings())??new Settings(); Settings.Validate();
            Tracker=new WindowTracker(Path.Combine(dataDirectory,"windows.json"));
            window=new ControlWindow(this);
            menu=new ContextMenuStrip(); menu.ShowImageMargin=false;
            tray=new NotifyIcon {Text="MinimizeToTray Clean",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath),ContextMenuStrip=menu,Visible=true};
            Texts=new Translations(Settings.Language);
            tray.DoubleClick+=delegate { OpenSettings(); };
            menu.Opening+=delegate { BuildMenu(); };
            timer=new System.Windows.Forms.Timer {Interval=3000};
            timer.Tick+=delegate { try { Tracker.Prune(); } catch(Exception ex) { Storage.Log(ex); } }; timer.Start();
            try { Register(Settings); }
            catch(Exception ex) { Error(ex); OpenSettings(); }
            if(showBalloon)
            {
                if(Tracker.Records.Count>0) tray.ShowBalloonTip(5000,"MinimizeToTray Clean",L("Найдены сохранённые окна. Их можно вернуть через меню трея.","Saved windows are available in the tray menu."),ToolTipIcon.Info);
                else tray.ShowBalloonTip(3500,"MinimizeToTray Clean",Settings.Hide+" — "+Texts.Get("GUI_Hide_Active_Window")+"\n"+Settings.All+" — "+Texts.Get("GUI_Restore_All_Windows"),ToolTipIcon.Info);
            }
        }
        internal string L(string ru,string en) { return Settings.Language=="ru"?ru:en; }
        internal void Error(Exception ex) { Storage.Log(ex); MessageBox.Show(ex.Message,"MinimizeToTray Clean",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        internal void Unregister() { for(int i=1;i<=4;i++) Native.UnregisterHotKey(window.Handle,i); }
        internal void Register(Settings s)
        {
            s.Validate(); Unregister();
            var keys=new List<Hotkey> {s.Hide,s.Last,s.All}; if(s.ForceAltF4) keys.Add(new Hotkey(1,Keys.F4));
            for(int i=0;i<keys.Count;i++)
                if(!Native.RegisterHotKey(window.Handle,i+1,keys[i].Modifiers|0x4000,keys[i].Key))
                { Unregister(); throw new InvalidOperationException(L("Не удалось зарегистрировать клавишу: ","Cannot register hotkey: ")+keys[i]+L(". Она может быть занята другой программой.",". Another app may be using it.")); }
        }
        internal void Apply(Settings next,bool autoStart)
        {
            Settings old=Settings; bool oldAuto=AutoStart.Enabled();
            try { Register(next); Storage.Save(settingsPath,next); AutoStart.Set(autoStart); }
            catch
            {
                try { Storage.Save(settingsPath,old); AutoStart.Set(oldAuto); Register(old); } catch(Exception ex) { Storage.Log(ex); }
                throw;
            }
            Settings=next; Texts.Language=next.Language;
        }
        internal void Hotkey(int id)
        {
            if(settingsForm!=null) return;
            try
            {
                if(id==1)
                {
                    IntPtr h=Native.GetForegroundWindow(); if(Native.Pid(h)==(uint)Process.GetCurrentProcess().Id) return;
                    IntPtr next=Native.GetWindow(h,2);
                    if(Tracker.Hide(h) && Settings.SmoothFocus)
                        for(int n=0;n<100 && next!=IntPtr.Zero;n++,next=Native.GetWindow(next,2))
                            if(Native.Safe(next)&&Native.IsWindowVisible(next)&&!Native.IsIconic(next)) { Native.SetForegroundWindow(next); break; }
                }
                if(id==2) { Tracker.Prune(); if(Tracker.Records.Count>0) Tracker.Restore(Tracker.Records.Last(),Settings.RestoreFocus); }
                if(id==3) Tracker.RestoreAll(Settings.RestoreFocus);
                if(id==4 && Settings.ForceAltF4)
                {
                    IntPtr h=Native.GetForegroundWindow(); uint pid=Native.Pid(h);
                    if(Native.Safe(h)&&pid!=(uint)Process.GetCurrentProcess().Id)
                        using(var p=Process.GetProcessById((int)pid)) { if(p.ProcessName!="explorer") p.Kill(); }
                }
            }
            catch(Exception ex) { Error(ex); }
        }
        internal int Execute(Request r)
        {
            if(r==null) return 2;
            if(r.Action=="settings") { OpenSettings(); return 0; }
            if(r.Action=="exit") { ExitThread(); return 0; }
            if(r.Action=="all") { Tracker.RestoreAll(Settings.RestoreFocus); return 0; }
            if(r.Action!="hide" && r.Action!="show") return 2;
            if(String.IsNullOrWhiteSpace(r.ProcessName)==String.IsNullOrWhiteSpace(r.Title)) return 2;
            int matched=0;
            foreach(IntPtr h in Native.Windows())
            {
                if(!Native.Safe(h)||Native.Pid(h)==(uint)Process.GetCurrentProcess().Id) continue;
                bool match;
                if(r.ProcessName!=null)
                {
                    try { using(var p=Process.GetProcessById((int)Native.Pid(h))) match=String.Equals(p.ProcessName,Path.GetFileNameWithoutExtension(r.ProcessName),StringComparison.OrdinalIgnoreCase); }
                    catch { continue; }
                }
                else match=Native.Title(h).IndexOf(r.Title,StringComparison.OrdinalIgnoreCase)>=0;
                if(!match) continue;
                if(r.Action=="hide") { if(Tracker.Hide(h)) matched++; }
                else
                {
                    var item=Tracker.Records.FirstOrDefault(x=>x.Handle==h.ToInt64());
                    if(item!=null) { if(Tracker.Restore(item,Settings.RestoreFocus)) matched++; }
                    else if(!Native.IsWindowVisible(h) && Native.ShowWindowAsync(h,8)) matched++;
                }
            }
            return matched>0?0:3;
        }
        void BuildMenu()
        {
            Tracker.Prune();
            var old=menu.Items.Cast<ToolStripItem>().ToArray(); menu.Items.Clear(); foreach(var i in old) i.Dispose();
            foreach(var r in Tracker.Records.AsEnumerable().Reverse())
            {
                var copy=r; string title=String.IsNullOrEmpty(r.Title)?"[untitled]":r.Title;
                var item=new ToolStripMenuItem(title.Length>90?title.Substring(0,87)+"...":title) {ToolTipText=title};
                item.Click+=delegate { try { Tracker.Restore(copy,Settings.RestoreFocus); } catch(Exception ex) { Error(ex); } }; menu.Items.Add(item);
            }
            if(Tracker.Records.Count>0) menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Texts.Get("Tray_Restore_All_Windows")+" ("+Settings.All+")",null,delegate { Hotkey(3); });
            menu.Items.Add(Texts.Get("Tray_Edit_Hotkeys"),null,delegate { OpenSettings(); });
            menu.Items.Add(Texts.Get("Tray_Quick_Help"),null,delegate { MessageBox.Show(Program.HelpText,"MinimizeToTray Clean"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Texts.Get("Tray_Exit"),null,delegate { ExitThread(); });
        }
        internal void OpenSettings()
        {
            if(settingsForm!=null) { settingsForm.Activate(); return; }
            Unregister(); settingsForm=new SettingsForm(this);
            settingsForm.FormClosed+=delegate { settingsForm=null; if(disposed) return; try { Register(Settings); } catch(Exception ex) { Error(ex); } };
            settingsForm.Show();
        }
        internal void EndSession() { if(Settings.RestoreOnExit) Tracker.RestoreAll(false); }
        protected override void ExitThreadCore()
        {
            try { if(Settings.RestoreOnExit) { Tracker.RestoreAll(false); if(Tracker.Records.Count>0) throw new IOException(L("Не все окна удалось восстановить. Повторите выход.","Some windows could not be restored. Retry exiting.")); } }
            catch(Exception ex) { Error(ex); return; }
            Dispose(true); base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing&&!disposed)
            {
                disposed=true; timer.Stop(); timer.Dispose(); Unregister();
                if(settingsForm!=null) settingsForm.Dispose();
                tray.Visible=false; tray.Dispose(); menu.Dispose(); window.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
