using System;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace AccountDesk {
class Service {
    public string Exe;
    Client visibleUsage;
    long visibleUsageStamp;
    public bool HasVisibleUsageReader{get{return visibleUsage!=null;}}
    public void CloseVisibleUsageReader(){
        var prior=visibleUsage;visibleUsage=null;
        if(prior!=null)prior.Dispose();
    }
#if LAB
    public Service(){Exe="mock";}
#else
    public Service(){Exe=Paths.Resolve();}
#endif
    Client OpenClient(int slot,CancellationToken token){
        try{return new Client(Exe,slot,token);}
        catch(Win32Exception e){
            // Windows may deny direct execution from the Store package.
            // Never fall back after a protocol, network or sign-in failure.
            if(e.NativeErrorCode!=5||Exe.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0)throw;
            token.ThrowIfCancellationRequested();
            var fallback=Paths.CachedClient();
            var client=new Client(fallback,slot,token);
            Exe=fallback;
            return client;
        }
    }
    static void Identity(Account a, Client c){
        a.Identify(c.Call("account/read",new {refreshToken=false}));
        if(!a.Known)return;
        try {
            var s=c.Call("accountSession/list",new {refreshWorkspaceMetadata=false});
            a.Compatible=s.B("supportsChatgptAccountSwitching")==false && s.Rows("sessions").Count()==1 && s.Rows("sessions").First().B("isActive")==true;
        }catch(DeskError){a.Compatible=false;}
    }
    public Account Read(int i,CancellationToken ct,bool meter=true,bool stats=false,bool reuseVisibleReader=false) {
#if LAB
        return Lab.Profile(i);
#else
        var a=new Account{Slot=i};
        Client c=null;
        bool reuse=i==0&&meter&&reuseVisibleReader;
        try {
            Paths.Plain(Paths.Dir(i));Paths.Plain(Paths.Auth(i));
            a.Present=File.Exists(Paths.Auth(i));
            if(i!=0 && !a.Present)return a;
            if(reuse){
                long stamp=Board.Changed(0);
                if(visibleUsage!=null&&stamp!=visibleUsageStamp)CloseVisibleUsageReader();
                if(visibleUsage==null){visibleUsage=OpenClient(i,ct);visibleUsageStamp=stamp;}
                c=visibleUsage;c.SetCancellation(ct);
            }else c=OpenClient(i,ct);
            {
                Identity(a,c);
                if(!a.Known){a.Problem=Client.SignedOut;return a;}
                if(meter)a.Limits(c.Call("account/rateLimits/read",new {}));
                if(meter && stats && a.Loaded){
                    try{a.TokenReport=Desk.StatsText(c.Call("account/usage/read",new {}));}
                    catch(OperationCanceledException){throw;}catch{}
                }
                if(!a.Compatible || !a.Present)a.Problem=Client.Unsupported;
            }
        }catch(OperationCanceledException){throw;}
        catch(Exception e){a.Problem=Data.Note(e);}
        finally{
            if(!reuse&&c!=null)c.Dispose();
            if(reuse&&(!a.Loaded||ct.IsCancellationRequested||visibleUsageStamp!=Board.Changed(0)))CloseVisibleUsageReader();
        }
        return a;
#endif
    }
    public static bool CanStartSession(Account a,long now){
        return a!=null&&a.Ready&&a.Allowed==true&&a.Short.Remaining==100&&
            a.Week.Remaining.HasValue&&a.Week.Remaining.Value>0&&
            (!a.Short.Reset.HasValue||a.Short.Reset.Value<=now||
             (a.Checked>0 && a.Short.Reset.Value-a.Checked>=17999 && a.Short.Reset.Value-a.Checked<=18001));
    }
    public bool StartSession(Account expected,CancellationToken token){
        Paths.Plain(Paths.Dir(expected.Slot));Paths.Plain(Paths.Auth(expected.Slot));
        using(var client=OpenClient(expected.Slot,token)){
            var fresh=new Account{Slot=expected.Slot,Present=File.Exists(Paths.Auth(expected.Slot))};
            Identity(fresh,client);
            Data.Check(fresh.IdentityReady&&fresh.Key==expected.Key,"The account changed. Refresh first.");
            fresh.Limits(client.Call("account/rateLimits/read",new {}));
            if(!CanStartSession(fresh,Data.Now))return false;
            client.StartSessionTurn();
            return true;
        }
    }
    public void Connect(int slot,bool replace,CancellationToken token,Action<string> progress){
        Data.Check(slot>0,"Add accounts only in separate profiles.");
        Paths.Plain(Paths.Dir(slot));Directory.CreateDirectory(Paths.Dir(slot));Paths.Plain(Paths.Auth(slot));
        Data.Check(replace==File.Exists(Paths.Auth(slot)),"The profile changed. Refresh before signing in.");
        using(var c=OpenClient(slot,token)){
            if(!replace){
                var who=c.Call("account/read",new {refreshToken=false});
                Data.Check(who.V("account")==null,"That profile already has a sign-in. Refresh first.");
            }
            c.Login(progress);
        }
    }
    public void Remove(Account a,CancellationToken token) {
        Data.Check(a.Slot>0 && a.Known && a.Compatible && a.Present,"Cannot confirm this profile. Sign in again first.");
        using(var c=OpenClient(a.Slot,token)){
            var now=new Account();Identity(now,c);
            Data.Check(now.Key==a.Key && now.Compatible,"Profile changed. Refresh before signing out.");
            c.Call("account/logout",new {});
        }
    }
    public Map Stats(Account a,CancellationToken token){
        using(var c=OpenClient(a.Slot,token)){
            var fresh=new Account();fresh.Identify(c.Call("account/read",new {refreshToken=false}));
            Data.Check(fresh.Known && fresh.Key==a.Key,"Login changed. Refresh to see the current account.");
            return c.Call("account/usage/read",new {});
        }
    }
    public static void CheckFiles(int i){
        Data.Check(i>0,"Invalid account slot.");
        foreach(int k in new[]{0,i}){
            Paths.Plain(Paths.Dir(k));Paths.Plain(Paths.Auth(k));
            Data.Check(File.Exists(Paths.Auth(k)) && new FileInfo(Paths.Auth(k)).Length>0,"A sign-in file is missing. No change was made.");
            var cfg=Path.Combine(Paths.Dir(k),"config.toml");
            if(File.Exists(cfg)){
                foreach(string line in File.ReadLines(cfg)){
                    if(Regex.IsMatch(line,@"^\s*cli_auth_credentials_store\s*="))
                        Data.Check(Regex.IsMatch(line.Replace((char)34,(char)39),@"^\s*cli_auth_credentials_store\s*=\s*'file'\s*(#.*)?$"),"This login store is not file-based. Switching is disabled.");
                }
            }
        }
        Data.Check(!File.Exists(Paths.Pending(i)),"Incomplete previous change. Restart ChatGPT Account Switcher for recovery.");
        Data.Check(String.Equals(Path.GetPathRoot(Paths.Default),Path.GetPathRoot(Paths.Root),StringComparison.OrdinalIgnoreCase),"Both profiles must be on the same Windows drive.");
    }
    // Never parse or copy a credential. Windows ReplaceFile retains the old login in a private directory.
    public static void Exchange(int i) {
        CheckFiles(i);
        string b=Paths.Auth(i),a=Paths.Auth(0),saved=Paths.Pending(i);
        File.Replace(b,a,saved);
        try{File.Move(saved,b);}
        catch{
            if(!File.Exists(b) && File.Exists(saved))File.Replace(saved,a,b);
            throw new DeskError("Windows could not finish the file exchange. Close ChatGPT and reopen ChatGPT Account Switcher to check the profiles.");
        }
    }
    public static void VerifiedExchange(int i,Func<bool> verify,Func<bool> idle) {
        Data.Check(idle(),"A Codex client is still running. No switch made.");
        Exchange(i);
        try{if(verify())return;}catch{}
        Data.Check(idle(),"A client started during verification. No further files were moved. Check the active email before using the app.");
        try{Exchange(i);}
        catch{throw new DeskError("Verification and rollback could not finish. Keep both profile folders and check the active email. See recovery in the guide.");}
        throw new DeskError("The login did not verify. The original files were restored. Reopen ChatGPT and check your email.");
    }
    Account ReadForSwitch(int slot,string expected,CancellationToken token,bool meter,out long stamp){
        var before=Board.Changed(slot);
        var account=Read(slot,token,meter);
        stamp=Board.Changed(slot);
        Data.Check(account.IdentityReady&&account.Key==expected&&(!meter||account.Loaded),
            !String.IsNullOrEmpty(account.Problem)?account.Problem:
            "Could not match the selected profile. Your account is unchanged.");
        if(before!=stamp){
            var identity=Read(slot,token,false);
            Data.Check(identity.IdentityReady&&identity.Key==expected&&Board.Changed(slot)==stamp,
                "A login changed during verification. Try the selection again.");
        }
        return account;
    }
    public void Switch(Account current,Account other,CancellationToken token,Action<string> progress,Action committing,Action installed,long currentMark,long targetMark,bool targetFresh=true,bool currentFresh=true) {
        int i=other.Slot;
        Data.Check(i>0 && current.Slot==0 && current.Known && other.Known && current.Present && other.Present && current.Key!=other.Key,"Select a different known account.");
        CheckFiles(i);
        progress("Checking sign-in…");
        bool refreshTarget=!targetFresh||targetMark!=Board.Changed(i)||Data.Now-other.Checked>120;
        // A fresh selected account already has a server login check tied to
        // its profile stamp. Otherwise revalidate it before closing the desktop.
        if(refreshTarget)ReadForSwitch(i,other.Key,token,true,out targetMark);
        if(!currentFresh||currentMark!=Board.Changed(0))ReadForSwitch(0,current.Key,token,false,out currentMark);
        Data.Check(currentMark==Board.Changed(0) && targetMark==Board.Changed(i),"A sign-in changed during verification. Try the selection again.");
        var clients=Blockers.Inspect();
        // Terminal sessions and editor integrations are independent clients.
        // Handle them before requesting a desktop quit whenever possible.
        if(!clients.Desktop&&clients.Other.Count>0)
            throw new DeskError("Close Codex in your terminal or editor before switching.");
        if(clients.Desktop){
            progress("Closing ChatGPT…");
            WindowCheck.WakeForQuit(token);
            bool sent;
            using(var quitWindow=CancellationTokenSource.CreateLinkedTokenSource(token)){
                var attempt=quitWindow.Token;
                quitWindow.CancelAfter(2500);
                var request=System.Threading.Tasks.Task.Run(()=>Blockers.RequestQuit(attempt));
                sent=request.Wait(2600,token)&&request.Result;
                quitWindow.Cancel();
            }
            token.ThrowIfCancellationRequested();
            // A blocked or unavailable command cannot benefit from a long exit wait.
            if(!sent&&Blockers.Inspect().Desktop)
                throw new DeskError("Couldn't send Quit to ChatGPT. Check for an open dialog. Your account is unchanged.");
            Blockers.Wait(Blockers.Inspect,progress,token,120);
        }
        Data.Check(!Blockers.Inspect().Busy,"ChatGPT or a Codex session is still running. No switch made.");
        // If both stamps still match, the preflight and cached authenticated
        // reads already covered exactly these two files.
        if(currentMark!=Board.Changed(0))ReadForSwitch(0,current.Key,token,false,out currentMark);
        if(targetMark!=Board.Changed(i))ReadForSwitch(i,other.Key,token,false,out targetMark);
        Data.Check(currentMark==Board.Changed(0)&&targetMark==Board.Changed(i),"A sign-in changed during the final check.");
        token.ThrowIfCancellationRequested();
        committing();token.ThrowIfCancellationRequested();
        progress("Switching account…");
        VerifiedExchange(i,delegate{
            var after=Read(0,CancellationToken.None,false);var back=Read(i,CancellationToken.None,false);
            return after.IdentityReady && back.IdentityReady && after.Key==other.Key && back.Key==current.Key;
        },()=>!Blockers.Inspect().Busy);
        installed();progress("Opening ChatGPT…");
        try{
            Data.LaunchDesk();
            var watch=Stopwatch.StartNew();
            while(watch.Elapsed.TotalSeconds<15) {
                if(WindowCheck.Find()!=IntPtr.Zero)return;
                Thread.Sleep(120);
            }
        }catch{}
        throw new DeskError("Account changed. ChatGPT did not reopen. Open it from Start.");
    }
    public static bool DesktopDetected(){
#if LAB
        return Lab.Alive;
#else
        foreach(string name in new[]{"ChatGPT","Codex"}){
            bool found=false;
            foreach(var p in Process.GetProcessesByName(name))using(p){
                try{
                    string path=p.MainModule.FileName;
                    if(WindowCheck.Installed(path))found=true;
                }catch{}
            }
            if(found)return true;
        }
        return false;
#endif
    }
}
}
