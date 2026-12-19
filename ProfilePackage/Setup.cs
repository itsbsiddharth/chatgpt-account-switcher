using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup {
    const string App="ChatGPT Account Switcher";
    static readonly string ProgramName=App+".exe";
    static void CheckPath(string path){
        if((Directory.Exists(path)||File.Exists(path))&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Linked install paths are unsupported.");
    }
    static void Unpack(string installFolder){
        CheckPath(installFolder);Directory.CreateDirectory(installFolder);
        using(var content=Assembly.GetExecutingAssembly().GetManifestResourceStream("release"))
        using(var archive=new ZipArchive(content,ZipArchiveMode.Read)){
            foreach(var entry in archive.Entries){
                if(entry.FullName!=ProgramName&&entry.FullName!="README.md"&&entry.FullName!="NOTICES.txt")
                    throw new IOException("The install package is invalid.");
                var target=Path.Combine(installFolder,entry.FullName);
                CheckPath(target);
                var temp=Path.Combine(installFolder,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    using(var input=entry.Open())using(var output=File.Create(temp))input.CopyTo(output);
                    if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
        if(!File.Exists(Path.Combine(installFolder,ProgramName)))throw new IOException("The executable is missing.");
    }
    [STAThread]static int Main(string[] args){
        bool test=args.Length==1&&args[0]=="--check";
        try{
            if(test){
                string sandbox=Path.Combine(Environment.CurrentDirectory,"setup-check-"+Guid.NewGuid().ToString("N"));
                Unpack(sandbox);Unpack(sandbox);return 0;
            }
            Application.EnableVisualStyles();
            if(MessageBox.Show("Install ChatGPT Account Switcher for this Windows user?","ChatGPT Account Switcher Setup",MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information)!=DialogResult.OK)return 0;
            Mutex existing;
            foreach(string revision in new[]{"1","2"}){
                if(!Mutex.TryOpenExisting(@"Local\AccountDesk_"+revision+"_"+WindowsIdentity.GetCurrent().User.Value,out existing))continue;
                existing.Dispose();
                throw new IOException("Quit ChatGPT Account Switcher or Orbitlane from the tray, then run Setup again.");
            }
            string localPrograms=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs");
            string installFolder=Path.Combine(localPrograms,App);
            Unpack(installFolder);
            string exe=Path.Combine(installFolder,ProgramName);
            string programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=shell.CreateShortcut(Path.Combine(programs,App+".lnk"));
            link.TargetPath=exe;link.WorkingDirectory=installFolder;link.IconLocation=exe+",0";link.Description="Switch ChatGPT and Codex accounts";link.Save();
            string oldFolder=Path.Combine(localPrograms,"Account Desk");
            foreach(string legacy in new[]{"Orbitlane","Profile Switcher"}){
                string oldLink=Path.Combine(programs,legacy+".lnk");
                if(File.Exists(oldLink)&&String.Equals((string)shell.CreateShortcut(oldLink).TargetPath,
                    Path.Combine(oldFolder,legacy+".exe"),StringComparison.OrdinalIgnoreCase))File.Delete(oldLink);
            }
            using(var run=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)){
                if(run!=null){
                    var value=run.GetValue("Account Desk") as string;
                    foreach(string legacy in new[]{"Orbitlane","Profile Switcher"}){
                        if(String.Equals(value,"\""+Path.Combine(oldFolder,legacy+".exe")+"\" --tray",StringComparison.OrdinalIgnoreCase))
                            run.SetValue("Account Desk","\""+exe+"\" --tray");
                    }
                }
            }
            Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=installFolder});return 0;
        }catch(Exception ex){if(!test)MessageBox.Show(ex.Message,"ChatGPT Account Switcher Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 1;}
    }
}
