using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using MinimizeToTrayClean;

internal static class Tests
{
    static int count;
    static void Check(bool b,string name) { if(!b) throw new Exception("FAIL: "+name); Console.WriteLine("PASS: "+name); count++; }
    static void Throws(Action action,string name) { try { action(); } catch(ArgumentException) { Check(true,name); return; } throw new Exception("FAIL: "+name); }
    [STAThread] static int Main(string[] args)
    {
        try
        {
            if(args.Length==2 && args[0]=="--target") { Application.Run(new Form {Text=args[1],ShowInTaskbar=false}); return 0; }
            string root=Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
            var s=new Settings(); s.Validate();
            Check(s.Hide.ToString()=="Alt+F1"&&s.Last.ToString()=="Alt+F2"&&s.All.ToString()=="F10","default shortcuts");
            Throws(delegate { new Hotkey(1,Keys.F4).Validate(); },"reserved Alt+F4 rejected");
            Throws(delegate { new Hotkey(0,Keys.A).Validate(); },"plain letters rejected");
            Throws(delegate { new Hotkey(2,Keys.Escape).Validate(); },"Escape rejected");
            s.All=s.Hide; Throws(delegate { s.Validate(); },"duplicate hotkeys rejected"); s=new Settings();
            string config=Path.Combine(root,"settings.json"); Storage.Save(config,s);
            Check(Storage.Load<Settings>(config,null).Hide.Key==(uint)Keys.F1,"settings persisted");
            s.RestoreOnExit=false; Storage.Save(config,s); Check(!Storage.Load<Settings>(config,null).RestoreOnExit,"atomic replace persisted");
            Check(Request.Parse(new string[0]).Action=="settings","second launch settings command");
            Check(Request.Parse(new[]{"-p","test.exe","-H"}).Action=="hide","CLI hide process");
            Check(Request.Parse(new[]{"-t","Example title","-S"}).Title=="Example title","CLI show title");
            Check(Request.Parse(new[]{"--restore-all"}).Action=="all","CLI restore all");
            Throws(delegate { Request.Parse(new[]{"-p","test.exe","-H","-S"}); },"CLI contradictory flags rejected");
            Throws(delegate { Request.Parse(new[]{"-p"}); },"CLI missing value rejected");
            Throws(delegate { Request.Parse(new[]{"-p","test.exe","-t","foo","-H"}); },"CLI ambiguous filter rejected");
            Throws(delegate { Request.Parse(new[]{"--unknown"}); },"CLI unknown option rejected");
            var t=new Translations("ru"); Check(t.Get("Tray_Exit")=="Выход","embedded Russian translation");
            Check(t.Codes.Length==6,"all six upstream languages embedded"); t.Language="unknown"; Check(t.Get("Tray_Exit")=="Exit","English fallback");
            using(var fixture=new WindowFixture())
            {
                var form=fixture.First; var second=fixture.Second;
                var h=form.Handle; var h2=second.Handle;
                string journal=Path.Combine(root,"windows.json");
                var tracker=new WindowTracker(journal);
                try
                {
                    Check(!Native.Safe(Native.GetDesktopWindow())&&!Native.Safe(Native.GetShellWindow()),"desktop and shell protected");
                    Check(!tracker.Hide(IntPtr.Zero),"invalid window rejected");
                    Check(tracker.Hide(h)&&!Native.IsWindowVisible(h),"real WinAPI hide");
                    Check(!tracker.Hide(h),"duplicate hide rejected");
                    Check(tracker.Records.Count==1,"hidden window journaled");
                    var recovered=new WindowTracker(journal);
                    Check(recovered.Records.Count==1,"journal reload recovers hidden window");
                    Check(recovered.Restore(recovered.Records[0],false)&&Native.IsWindowVisible(h),"journal recovery restores real window");
                    tracker=new WindowTracker(journal);
                    Check(tracker.Hide(h)&&tracker.Hide(h2),"two windows hidden");
                    var first=tracker.Records[0]; tracker.Restore(first,false);
                    Check(tracker.Records.Count==1&&tracker.Records.Last().Handle==h2.ToInt64(),"restore order remains correct");
                    tracker.RestoreAll(false);
                    Check(tracker.Records.Count==0&&Native.IsWindowVisible(h)&&Native.IsWindowVisible(h2),"restore all real windows");
                    tracker.Hide(h); var r=tracker.Records[0]; int realPid=r.Pid; r.Pid=Int32.MaxValue;
                    Check(!WindowTracker.Matches(r),"recycled or foreign PID rejected"); r.Pid=realPid;
                    long started=r.Started; r.Started=1; Check(!WindowTracker.Matches(r),"process creation time verified"); r.Started=started;
                    tracker.RestoreAll(false);
                    string appRoot=Path.Combine(root,"tray-integration");
                    var appSettings=new Settings {Hide=new Hotkey(7,Keys.F21),Last=new Hotkey(7,Keys.F22),All=new Hotkey(7,Keys.F23)};
                    Storage.Save(Path.Combine(appRoot,"settings.json"),appSettings);
                    TrayApplication app=null;
                    form.Invoke((Action)delegate { app=new TrayApplication(appRoot,false); });
                    try
                    {
                        string title="MTTClean.External."+Guid.NewGuid().ToString("N");
                        using(var target=Process.Start(new ProcessStartInfo {FileName=Application.ExecutablePath,Arguments="--target "+title,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))
                        {
                            try
                            {
                                IntPtr external=IntPtr.Zero;
                                for(int retry=0;retry<100 && external==IntPtr.Zero;retry++) { external=Native.FindWindow(null,title); if(external==IntPtr.Zero) Thread.Sleep(30); }
                                Check(external!=IntPtr.Zero,"separate target process created");
                                Check(Send(app.ControlHandle,new Request {Action="hide",Title=title})==0&&!Native.IsWindowVisible(external),"IPC title hide across processes");
                                Check(Send(app.ControlHandle,new Request {Action="show",Title=title})==0&&Native.IsWindowVisible(external),"IPC title restore across processes");
                                Check(Send(app.ControlHandle,new Request {Action="hide",ProcessName=target.ProcessName+".exe"})==0&&!Native.IsWindowVisible(external),"IPC process-name hide");
                                form.Invoke((Action)delegate { app.Dispose(); app=new TrayApplication(appRoot,false); });
                                Check(app.Tracker.Records.Count==1,"tray restart recovers external hidden window");
                                Check(Send(app.ControlHandle,new Request {Action="all"})==0&&Native.IsWindowVisible(external),"tray restart restores external window");
                            }
                            finally { if(!target.HasExited) { target.CloseMainWindow(); if(!target.WaitForExit(2000)) target.Kill(); } }
                        }
                        var request=new Request {Action="hide",Title="MTT clean isolated test"};
                        // The GUI deliberately excludes its own process. IPC must report no match,
                        // rather than hide settings or a control window in the tray process.
                        Check(Send(app.ControlHandle,request)==3,"IPC excludes tray's own windows");
                        Check(Send(app.ControlHandle,new Request {Action="all"})==0,"IPC restore-all round trip");
                        Check(Send(app.ControlHandle,new Request {Action="invalid"})==2,"IPC rejects unknown action");
                        form.Invoke((Action)delegate { app.OpenSettings(); });
                        Check(Application.OpenForms.Cast<Form>().Any(f=>f is SettingsForm),"real settings window opens");
                        form.Invoke((Action)delegate {
                            var settings=Application.OpenForms.Cast<Form>().First(f=>f is SettingsForm);
                            using(var bitmap=new System.Drawing.Bitmap(settings.Width,settings.Height))
                            { settings.DrawToBitmap(bitmap,settings.ClientRectangle); bitmap.Save(Path.Combine(root,"settings-preview.png")); }
                        });
                    }
                    finally { form.Invoke((Action)delegate { app.Dispose(); }); }
                    form.Invoke((Action)delegate { form.WindowState=FormWindowState.Maximized; }); tracker.Hide(h); tracker.RestoreAll(false);
                    Check(Native.IsZoomed(h),"maximized state preserved");
                    form.Invoke((Action)delegate {
                        Check(Native.RegisterHotKey(h,120,0x4000|1|2|4,(uint)Keys.F24),"real RegisterHotKey without hook");
                        Check(!Native.RegisterHotKey(h2,121,0x4000|1|2|4,(uint)Keys.F24),"hotkey collision detected");
                        Native.UnregisterHotKey(h,120);
                        Check(Native.RegisterHotKey(h2,121,0x4000|1|2|4,(uint)Keys.F24),"hotkey released and reusable"); Native.UnregisterHotKey(h2,121);
                    });
                    tracker.Hide(h2); second.Invoke((Action)delegate { second.Close(); }); tracker.Prune(); Check(tracker.Records.Count==0,"closed window pruned");
                }
                finally { Native.ShowWindowAsync(h,5); Native.ShowWindowAsync(h2,5); Native.UnregisterHotKey(h,120);Native.UnregisterHotKey(h2,121); }
            }
            Console.WriteLine("TOTAL: "+count+" checks passed"); return 0;
        }
        catch(Exception ex) { Console.WriteLine(ex); return 1; }
    }
    static int Send(IntPtr h,Request request)
    {
        string json=new JavaScriptSerializer().Serialize(request); IntPtr text=Marshal.StringToHGlobalUni(json);
        try
        {
            var data=new Native.CopyData {Tag=new IntPtr(0x4d545443),Bytes=(json.Length+1)*2,Text=text}; UIntPtr result;
            if(Native.SendMessageTimeout(h,0x4a,IntPtr.Zero,ref data,2,5000,out result)==IntPtr.Zero) throw new Exception("IPC timeout.");
            return (int)result.ToUInt64()-1;
        }
        finally { Marshal.FreeHGlobal(text); }
    }
    sealed class WindowFixture:IDisposable
    {
        internal Form First,Second;
        readonly Thread thread;
        internal WindowFixture()
        {
            var ready=new ManualResetEvent(false);
            thread=new Thread(delegate() {
                First=new Form {Text="MTT clean isolated test",ShowInTaskbar=false};
                Second=new Form {Text="MTT clean second test",ShowInTaskbar=false};
                First.Show(); Second.Show(); ready.Set(); Application.Run();
                First.Dispose(); Second.Dispose();
            });
            thread.SetApartmentState(ApartmentState.STA); thread.IsBackground=true; thread.Start();
            if(!ready.WaitOne(5000)) throw new Exception("Test windows failed to initialize."); ready.Dispose();
        }
        public void Dispose() { if(First!=null&&!First.IsDisposed) First.Invoke((Action)delegate { Application.ExitThread(); }); thread.Join(5000); }
    }
}
