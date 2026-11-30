using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MinimizeToTrayClean
{
    public sealed class Hotkey
    {
        public uint Modifiers {get;set;}
        public uint Key {get;set;}
        public Hotkey() {}
        public Hotkey(uint modifiers, Keys key) { Modifiers=modifiers; Key=(uint)key; }
        public override string ToString()
        {
            return ((Modifiers&2)!=0?"Ctrl+":"")+((Modifiers&1)!=0?"Alt+":"")+((Modifiers&4)!=0?"Shift+":"")+((Keys)Key).ToString();
        }
        public void Validate()
        {
            if((Modifiers&~7u)!=0 || Key<8 || Key>254 || Key==27 || Key==115 && Modifiers==1 || Key>=16 && Key<=18 || Key>=91 && Key<=93 || Key>=160 && Key<=165)
                throw new ArgumentException("Invalid hotkey / Недопустимая клавиша.");
            if(Modifiers==0 && !(Key>=112 && Key<=135)) throw new ArgumentException("Use a modifier or an F-key / Используйте Ctrl, Alt, Shift или F-клавишу.");
        }
    }
    public sealed class Settings
    {
        public Hotkey Hide {get;set;}
        public Hotkey Last {get;set;}
        public Hotkey All {get;set;}
        public bool RestoreOnExit {get;set;}
        public bool RestoreFocus {get;set;}
        public bool SmoothFocus {get;set;}
        public bool ForceAltF4 {get;set;}
        public string Language {get;set;}
        public Settings()
        {
            Hide=new Hotkey(1,Keys.F1); Last=new Hotkey(1,Keys.F2); All=new Hotkey(0,Keys.F10);
            RestoreOnExit=true; RestoreFocus=true; SmoothFocus=true;
            Language=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        }
        public void Validate()
        {
            if(Hide==null || Last==null || All==null) throw new ArgumentException("Missing hotkey.");
            Hide.Validate(); Last.Validate(); All.Validate();
            var keys=new[]{Hide,Last,All}.Select(k=>k.Modifiers+":"+k.Key).ToArray();
            if(keys.Distinct().Count()!=3) throw new ArgumentException("Hotkeys must differ / Горячие клавиши должны различаться.");
        }
    }
    public static class Storage
    {
        public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MinimizeToTrayClean");
        public static void Save<T>(string path,T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp=path+".new";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(value),new UTF8Encoding(false));
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        public static T Load<T>(string path,T fallback)
        {
            if(!File.Exists(path)) return fallback;
            if(new FileInfo(path).Length>1024*1024) throw new InvalidDataException("Configuration too large.");
            return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path,Encoding.UTF8));
        }
        public static void Log(Exception ex)
        {
            try { Directory.CreateDirectory(Root); string p=Path.Combine(Root,"errors.log");
                if(File.Exists(p)&&new FileInfo(p).Length>512*1024) File.Delete(p);
                File.AppendAllText(p,DateTime.Now.ToString("s")+" "+ex+Environment.NewLine); } catch {}
        }
    }
    public sealed class WindowRecord
    {
        public long Handle {get;set;}
        public int Pid {get;set;}
        public long Started {get;set;}
        public string ClassName {get;set;}
        public string Title {get;set;}
        public int ShowCommand {get;set;}
    }
    public sealed class WindowTracker
    {
        public readonly List<WindowRecord> Records;
        readonly string path;
        public WindowTracker(string statePath)
        {
            path=statePath; Records=Storage.Load(path,new List<WindowRecord>())??new List<WindowRecord>();
            Records.RemoveAll(r=>!Matches(r));
        }
        public static bool Matches(WindowRecord r)
        {
            if(r==null) return false;
            var h=new IntPtr(r.Handle);
            if(!Native.Safe(h) || Native.Pid(h)!=(uint)r.Pid || Native.Class(h)!=r.ClassName) return false;
            try { using(var p=Process.GetProcessById(r.Pid)) return p.StartTime.ToUniversalTime().Ticks==r.Started; } catch { return false; }
        }
        public void Save() { Storage.Save(path,Records); }
        public bool Hide(IntPtr h)
        {
            if(!Native.Safe(h) || !Native.IsWindowVisible(h) || Records.Any(item=>item.Handle==h.ToInt64())) return false;
            var r=new WindowRecord {Handle=h.ToInt64(),Pid=(int)Native.Pid(h),ClassName=Native.Class(h),Title=Native.Title(h),
                ShowCommand=Native.IsIconic(h)?2:Native.IsZoomed(h)?3:1};
            using(var p=Process.GetProcessById(r.Pid)) r.Started=p.StartTime.ToUniversalTime().Ticks;
            Records.Add(r);
            try { Save(); } catch { Records.Remove(r); throw; }
            if(!Native.ShowWindowAsync(h,0)) { Records.Remove(r); Save(); return false; }
            return WaitVisible(h,false);
        }
        internal static bool WaitVisible(IntPtr h,bool visible)
        {
            for(int i=0;i<40;i++)
            {
                if(!Native.IsWindow(h)) return true;
                if(Native.IsWindowVisible(h)==visible) return true;
                System.Threading.Thread.Sleep(10);
            }
            return false;
        }
        public bool Restore(WindowRecord r,bool focus)
        {
            if(!Matches(r)) { Records.Remove(r); Save(); return true; }
            var h=new IntPtr(r.Handle);
            int cmd=r.ShowCommand==3?3:r.ShowCommand==2?2:focus?5:8;
            if(!Native.ShowWindowAsync(h,cmd) || !WaitVisible(h,true)) return false;
            if(focus) Native.SetForegroundWindow(h);
            Records.Remove(r); Save(); return true;
        }
        public void RestoreAll(bool focus)
        {
            foreach(var r in Records.ToArray().Reverse()) Restore(r,focus);
        }
        public void Prune() { int n=Records.RemoveAll(r=>!Matches(r)); if(n>0) Save(); }
    }
    internal static class AutoStart
    {
        const string PathName=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName="MinimizeToTrayClean";
        internal static bool Enabled()
        {
            using(var k=Registry.CurrentUser.OpenSubKey(PathName)) return k!=null && k.GetValue(ValueName)!=null;
        }
        internal static void Set(bool enable)
        {
            using(var k=Registry.CurrentUser.CreateSubKey(PathName))
                if(enable) k.SetValue(ValueName,"\""+Application.ExecutablePath+"\""); else k.DeleteValue(ValueName,false);
        }
    }
}
