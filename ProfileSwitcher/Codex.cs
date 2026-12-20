using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace AccountDesk {
class DeskError : Exception { public DeskError(string text) : base(text) {} }
static class Data {
    public static object V(this Map m,string k) {object v;return m!=null && m.TryGetValue(k,out v)?v:null;}
    public static Map M(this Map m,string k) {return m.V(k) as Map;}
    public static string S(this Map m,string k) {return m.V(k) as string ?? "";}
    public static bool? B(this Map m,string k) {return m.V(k) as bool?;}
    public static long? N(this Map m,string k) {
        long l;return long.TryParse(Convert.ToString(m.V(k),CultureInfo.InvariantCulture),out l)?(long?)l:null;
    }
    public static IEnumerable<Map> Rows(this Map m,string k) {
        return (m.V(k) as System.Collections.IEnumerable ?? new object[0]).OfType<Map>();
    }
    public static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
    public static DateTime Local(long t){return DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime;}
    public static string Date(long? t) {return t==null||t<=0||t>=253402214400L?"Not reported":Local(t.Value).ToString("dd MMM · h:mm tt",CultureInfo.InvariantCulture);}
    public static string Left(long? t) {
        if(t==null)return "Time unavailable";
        long s=t.Value-Now;
        if(s<=0)return "Reset due";
        long m=(s+59)/60;
        return (m>=1440?(m/1440)+"d ":"")+(m>=60?(m/60%24)+"h ":"")+(m%60)+"m";
    }
    public static string Note(Exception e) {
        if(e is OperationCanceledException)return "Cancelled.";
        if(e is DeskError)return e.Message;
        if(e is UnauthorizedAccessException)return "Windows denied access. Check folder permissions.";
        if(e is IOException)return "File or connection busy. Retry after the app settles.";
        return "Could not complete the operation ("+e.GetType().Name+"). Check ChatGPT and refresh.";
    }
    public static string Fingerprint(string raw) {
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(raw))).Replace("-","");
    }
    public static void Check(bool ok,string message){if(!ok)throw new DeskError(message);}
    public static void Visit(string url) {Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
    public static void LaunchDesk() {
#if LAB
        Lab.Launch();
#else
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
            @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App"){UseShellExecute=false,CreateNoWindow=true});
#endif
    }
}
static class Paths {
    public static string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Root=Path.Combine(Local,"AccountDesk");
    public static string Default=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    public static string Dir(int slot){return slot==0?Default:Path.Combine(Root,"Profile"+slot);}
    public static string Auth(int i){return Path.Combine(Dir(i),"auth.json");}
    public static string Pending(int i){return Path.Combine(Dir(i),"return.pending");}
    public static string Sandbox {get{return Path.Combine(Root,"Client");}}
    public static bool Same(string a,string b) {
        if(string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))return false;
        if(a.StartsWith(@"\\?\"))a=a.Substring(4);
        return String.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
    }
    public static void Plain(string path) {
        if(Directory.Exists(path)||File.Exists(path))
            Data.Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Linked folders or credentials are unsupported. No switch made.");
    }
    public static IEnumerable<int> Profiles(){
        foreach(var dir in Directory.EnumerateDirectories(Root,"Profile*")){
            int id;
            if(!int.TryParse(Path.GetFileName(dir).Substring(7),NumberStyles.None,CultureInfo.InvariantCulture,out id)||id<=0||!Same(Dir(id),dir))continue;
            Plain(dir);
            yield return id;
        }
    }
    public static int[] Slots(){
        var result=new List<int>{0};
        result.AddRange(Profiles().Where(i=>File.Exists(Auth(i))).OrderBy(i=>i));return result.ToArray();
    }
    public static int Next(){
        int i=1;
        while(File.Exists(Auth(i))||File.Exists(Pending(i)))i=checked(i+1);
        Plain(Dir(i));return i;
    }
    public static void Prepare(){
        Plain(Root);
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        foreach(var sid in new[]{WindowsIdentity.GetCurrent().User,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null)})
            acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        if(!Directory.Exists(Root))Directory.CreateDirectory(Root,acl);
        else Directory.SetAccessControl(Root,acl);
        Plain(Sandbox);Directory.CreateDirectory(Sandbox);
        foreach(int i in Profiles()){
            Plain(Pending(i));Plain(Auth(i));
            if(File.Exists(Pending(i))) {
                Data.Check(!File.Exists(Auth(i)) && File.Exists(Auth(0)),"A previous switch needs recovery. Both saved files were preserved. See the guide.");
                File.Move(Pending(i),Auth(i));
            }
        }
    }
    public static string Resolve(){
        string ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        const string query="(Get-AppxPackage -Name OpenAI.Codex | Where-Object PackageFamilyName -eq 'OpenAI.Codex_2p2nqsd0c76g0' | Sort-Object Version -Descending | Select-Object -First 1).InstallLocation";
        var pi=new ProcessStartInfo(ps,"-NoLogo -NoProfile -NonInteractive -Command \""+query+"\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Sandbox};
        using(var p=Process.Start(pi)){
            var output=p.StandardOutput.ReadToEndAsync();p.BeginErrorReadLine();
            if(!p.WaitForExit(15000)){try{p.Kill();}catch{}throw new DeskError("Windows took too long to find ChatGPT. Try Refresh.");}
            string dir=output.Result.Trim();
            Data.Check(Path.IsPathRooted(dir) && Regex.IsMatch(dir,@"(?i)^[a-z]:\\Program Files\\WindowsApps\\OpenAI\.Codex_[0-9.]+_(x64|arm64)__2p2nqsd0c76g0$"),"Could not confirm the Microsoft Store package. Check the ChatGPT app and refresh.");
            return SelectClient(Environment.GetEnvironmentVariable("ACCOUNTDESK_CODEX_CLI"),
                Path.Combine(dir,@"app\resources\codex.exe"),CachedClient);
        }
    }

    // The desktop package and its CLI ship together. A newer file timestamp
    // in the per-user cache does not imply a compatible account/read schema.
    internal static string SelectClient(string configured,string bundled,Func<string> fallback){
        if(!String.IsNullOrEmpty(configured)&&Path.IsPathRooted(configured)&&File.Exists(configured))return configured;
        if(File.Exists(bundled))return bundled;
        return fallback();
    }
    internal static string CachedClient(){
        var bin=Path.Combine(Local,"OpenAI","Codex","bin");
        if(Directory.Exists(bin)){
            var cached=Directory.EnumerateDirectories(bin).Select(x=>Path.Combine(x,"codex.exe"))
                .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if(cached!=null)return cached;
        }
        throw new DeskError("Can't open the bundled Codex client. Check the desktop installation.");
    }
}

// All account data comes from Codex's own JSON-RPC methods. No browser cookies, JWT decoding or HTTP client.
sealed class Client : IDisposable {
    internal const string ExpiredMessage="Authentication expired. Sign in again.";
    internal const string SignedOut="Sign in to this account to see usage.";
    internal const string Incomplete="Codex returned incomplete account details. Check the client version.";
    internal const string Unsupported="Codex could not confirm a single compatible desktop profile.";
    internal static bool LoginRequired(string issue){
        return issue==ExpiredMessage||issue==SignedOut;
    }
    internal static bool ClientIssue(string issue){
        return issue==Incomplete||issue==Unsupported||issue=="Incomplete identity. Profile changes are disabled.";
    }
    Process p; int seq; JavaScriptSerializer json=new JavaScriptSerializer(){MaxJsonLength=4194304};
    CancellationToken cancel;
    Map earlyCompletedTurn;
    internal void SetCancellation(CancellationToken token){cancel=token;}
    public Client(string exe,int slot,CancellationToken token) {
        cancel=token;cancel.ThrowIfCancellationRequested();
        // Based on the isolatedArguments pattern in liuzhao1225/codex-account-switcher (MIT).
        // These flags apply to each short-lived meter process only. Leave desktop settings alone.
        string flags="app-server --stdio -c features.plugins=false -c features.remote_plugin=false -c features.apps=false -c features.shell_snapshot=false";
        if(slot>0)flags+=" -c cli_auth_credentials_store=file";
        var pi=new ProcessStartInfo(exe,flags){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=new UTF8Encoding(false),WorkingDirectory=Paths.Sandbox};
        foreach(string k in pi.EnvironmentVariables.Keys.Cast<string>().Where(x=>x.StartsWith("CODEX_",StringComparison.OrdinalIgnoreCase)||x.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase)).ToArray())pi.EnvironmentVariables.Remove(k);
        pi.EnvironmentVariables["CODEX_HOME"]=Paths.Dir(slot);
        try {
            p=Process.Start(pi);p.BeginErrorReadLine();
            Map hello=Call("initialize",new {clientInfo=new {name="account_desk",version="4.0.0",title="ChatGPT Account Switcher"},capabilities=new {experimentalApi=true}});
            Data.Check(Paths.Same(hello.S("codexHome"),Paths.Dir(slot)),"Codex selected a different profile folder. Stopped.");
            Send(new {method="initialized", @params=new {}});
        }catch{Dispose();throw;}
    }
    void Send(object o){
        byte[] b=Encoding.UTF8.GetBytes(json.Serialize(o)+"\n");
        p.StandardInput.BaseStream.Write(b,0,b.Length);p.StandardInput.BaseStream.Flush();
    }
    Map Next(Stopwatch watch,int seconds) {
        cancel.ThrowIfCancellationRequested();
        var read=p.StandardOutput.ReadLineAsync();
        int ms=seconds*1000-(int)watch.ElapsedMilliseconds;
        if(ms<1 || !read.Wait(ms,cancel))throw new DeskError("Codex timed out. Check your connection and refresh.");
        string line=read.Result;
        Data.Check(line!=null && line.Length<4194304,"Codex closed the connection. Check for an app update.");
        return json.Deserialize<Map>(line);
    }
    public Map Call(string method,object args) {
        int id=++seq;
        Send(new {id,method,@params=args});
        var watch=Stopwatch.StartNew();
        while(true){
            var msg=Next(watch,22);
            if(method=="turn/start"&&msg.S("method")=="turn/completed")earlyCompletedTurn=msg.M("params");
            if(msg.N("id")!=id || msg.S("method")!="")continue;
            if(msg.V("error")!=null && Expired(msg.M("error")))throw new DeskError(ExpiredMessage);
            if(msg.V("error")!=null)throw new DeskError("Codex could not complete "+method+". Check the connection and try again.");
            return msg.M("result")??new Map();
        }
    }
    // One ephemeral, read-only turn. This never installs or exchanges a login.
    public void StartSessionTurn() {
        var models=Call("model/list",new {limit=100,includeHidden=false}).Rows("data")
            .Where(m=>!m.S("model").Equals("")&&m.B("hidden")!=true).ToArray();
        var model=models.FirstOrDefault(m=>m.S("model").IndexOf("luna",StringComparison.OrdinalIgnoreCase)>=0)
            ??models.FirstOrDefault(m=>m.S("model").IndexOf("mini",StringComparison.OrdinalIgnoreCase)>=0)
            ??models.FirstOrDefault(m=>m.B("isDefault")==true);
        Data.Check(model!=null,"No eligible Codex model was advertised.");
        var efforts=model.Rows("supportedReasoningEfforts").Select(m=>m.S("reasoningEffort")).ToArray();
        string effort=new[]{"none","minimal","low","medium"}.FirstOrDefault(e=>efforts.Contains(e))??model.S("defaultReasoningEffort");
        Data.Check(effort!="","The model did not advertise a reasoning effort.");
        string tier=model.Rows("serviceTiers").Select(t=>t.S("id")).FirstOrDefault(t=>t=="standard"||t=="default");
        var thread=Call("thread/start",new {model=model.S("model"),ephemeral=true,cwd=Paths.Sandbox,
            approvalPolicy="never",sandbox="read-only",serviceTier=tier,
            baseInstructions="Reply with OK only. Do not use tools."}).M("thread");
        string threadId=thread.S("id");
        Data.Check(threadId!="","Codex did not create an ephemeral thread.");
        earlyCompletedTurn=null;
        var turn=Call("turn/start",new {threadId,effort,serviceTier=tier,
            input=new[]{new {type="text",text="OK",text_elements=new object[0]}}}).M("turn");
        string turnId=turn.S("id");
        Data.Check(turnId!="","Codex did not return a turn ID.");
        if(earlyCompletedTurn.S("threadId")==threadId&&earlyCompletedTurn.M("turn").S("id")==turnId)turn=earlyCompletedTurn.M("turn");
        string status=turn.S("status");
        if(status=="completed")return;
        Data.Check(status!="failed"&&status!="interrupted","The session request did not complete.");
        var watch=Stopwatch.StartNew();
        while(true){
            var message=Next(watch,60);
            var args=message.M("params");
            if(message.S("method")!="turn/completed"||args.S("threadId")!=threadId)continue;
            var finished=args.M("turn");
            if(finished.S("id")!=turnId)continue;
            Data.Check(finished.S("status")=="completed","The session request did not complete.");
            return;
        }
    }
    public static bool Expired(Map e) {
        return e.N("code")==401 || Regex.IsMatch(e.S("message"),@"(?i)unauthorized|sign in again|invalid_grant|\b401\b|expired token|session expired");
    }
    public void Login(Action<string> progress){
        Map start=Call("account/login/start",new {type="chatgpt"});
        string id=start.S("loginId");Uri u;
        Data.Check(id.Length>0 && Uri.TryCreate(start.S("authUrl"),UriKind.Absolute,out u) && ValidLogin(u),"Unexpected sign-in destination. Browser was not opened.");
        try{
            progress("Choose the intended account in the OpenAI browser window. Waiting for sign-in…");
            Data.Visit(start.S("authUrl"));
            var sw=Stopwatch.StartNew();
            while(true){
                var m=Next(sw,300);var arg=m.M("params");
                if(m.S("method")!="account/login/completed"||arg.S("loginId")!=id)continue;
                Data.Check(arg.B("success")==true,"Sign-in did not finish. Try again from the account card.");
                break;
            }
        }catch{try{Send(new {id=++seq,method="account/login/cancel",@params=new {loginId=id}});}catch{}throw;}
    }
    public static bool ValidLogin(Uri u) {
        return u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
            new[]{"auth.openai.com","chatgpt.com","auth.chatgpt.com","accounts.openai.com"}.Contains(u.Host);
    }
    public void Dispose(){
        if(p==null)return;
        try{p.StandardInput.Close();}catch{}
        try{if(!p.WaitForExit(2500))p.Kill();}catch{}
        p.Dispose();p=null;
    }
}
class Meter {
    public int? Remaining; public long? Reset;
    public static Meter From(Map bucket,int minutes){
        foreach(var w in new[]{bucket.M("primary"),bucket.M("secondary")})
            if(w!=null && w.N("windowDurationMins")==minutes) {
                var spent=w.N("usedPercent"); long? t=w.N("resetsAt");
                return new Meter {Remaining=spent>=0 && spent<=100?(int?)(100-spent.Value):null,
                    Reset=t>0 && t<253402214400L?t:null};
            }
        return new Meter();
    }
}
class Account {
    public int Slot;public string Name="", Plan="", Key="", Problem="", Credit="—",Passes="—",PassDetails="", Other="";
    public Meter Short=new Meter(), Week=new Meter();
    public bool? Allowed;public bool Compatible,Present,Loaded;
    [ScriptIgnore]public string AccountId="";[ScriptIgnore]public string TokenReport="";
    public long Checked;
    public bool Known {get{return Key!="" && Name!="";}}
    public bool IdentityReady {get{return Known && Compatible && Present;}}
    public bool Ready {get{return IdentityReady && Loaded;}}
    public void Identify(Map read){
        var who=read.M("account");
        // Only an explicit null account means signed out. A missing field
        // or partial reply must not invite replacing a saved profile.
        if(who==null){
            Data.Check(read!=null&&read.ContainsKey("account")&&read["account"]==null,Client.Incomplete);
            return;
        }
        Data.Check(who.S("type")=="chatgpt","Only ChatGPT sign-ins are supported.");
        Name=who.S("email");Plan=who.S("planType");
        string uid=read.S("userId");AccountId=read.M("workspaceRouting").S("chatgptAccountId");
        if(Name!="" && uid!="" && AccountId!="")Key=Data.Fingerprint(uid+"|"+AccountId);
        Data.Check(Known,Client.Incomplete);
    }
    public void Limits(Map r){
        Data.Check(r.S("accountId")!="" && r.S("accountId")==AccountId,"Usage identity changed. Refresh before switching.");
        var by=r.M("rateLimitsByLimitId");var b=by.M("codex")??r.M("rateLimits");
        Data.Check(b!=null && (b.S("limitId")=="codex" || b.S("limitId")=="") ,"This plan has no supported usage meter.");
        Short=Meter.From(b,300);Week=Meter.From(b,10080);
        Data.Check(Short.Remaining.HasValue||Week.Remaining.HasValue,"The expected usage windows are missing. Previous reading is historical.");
        Allowed=r.B("ordinaryUsageAllowed");
        var c=b.M("credits");Credit=c.B("unlimited")==true?"Unlimited":(c.S("balance")==""?"—":c.S("balance"));
        var resets=r.M("rateLimitResetCredits");
        Passes=resets.N("availableCount").HasValue?resets.N("availableCount").Value.ToString():"—";
        PassDetails=String.Join("\n",resets.Rows("credits").Select(x=>(x.S("title")==""?"Reset":x.S("title"))+"  ·  "+x.S("status")+(x.N("expiresAt").HasValue?"  ·  expires "+Data.Date(x.N("expiresAt")):"")));
        if(b.S("planType")!="")Plan=b.S("planType");
        if(by!=null)Other=String.Join("\n",by.Where(x=>x.Key!="codex").Select(x=>Board.Bucket(x.Key,x.Value as Map)));
        Loaded=true;Checked=Data.Now;
    }
}
}

