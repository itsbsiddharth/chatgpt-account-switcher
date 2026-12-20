#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace AccountDesk {
static partial class Diagnostics {
    static int n;
    static void Ok(bool v,string test){if(!v)throw new Exception("FAIL "+test);n++;}
    static void Blocks(Action action,string label){try{action();}catch(DeskError){n++;return;}throw new Exception("FAIL "+label);}
    static Account Sim(int i) {return new Account{Slot=i,Name="profile"+(i+1)+"@example.com",Key="a"+i,Plan="plus",Present=true,Compatible=true,Allowed=true,Loaded=true,
      Short=new Meter{Remaining=Math.Max(0,73-i*26),Reset=Data.Now+15740-i%3*5000},Week=new Meter{Remaining=45-i*15%44,Reset=Data.Now+364930-i%3*80000},Passes=i.ToString(),Credit="0",Checked=Data.Now};}
    static void ClientCompatibility(string tmp){
        var bundled=Path.Combine(tmp,"bundled.exe");var cache=Path.Combine(tmp,"cached.exe");
        File.WriteAllText(bundled,"fixture");File.WriteAllText(cache,"fixture");
        Func<string> fallback=()=>cache;
        Ok(Paths.SelectClient(null,bundled,()=>{throw new Exception("cache unexpectedly inspected");})==bundled,
            "bundled CLI wins without inspecting cache");
        Ok(Paths.SelectClient("missing",bundled,fallback)==bundled,"invalid override ignored");
        Ok(Paths.SelectClient(cache,bundled,fallback)==cache,"explicit CLI setting");
        Ok(Paths.SelectClient(null,Path.Combine(tmp,"missing"),fallback)==cache,"unavailable package fallback");
        var partial=new Map{{"account",new Map{{"type","chatgpt"},{"email","fixture@example.com"}}},
            {"workspaceRouting",new Map{{"chatgptAccountId","workspace"}}}};
        var a=new Account();
        Blocks(()=>a.Identify(partial),"old client omits user ID");
        Ok(!a.Known,"email alone never identifies profile");
        Blocks(()=>a.Identify(new Map()),"missing account field isn't signed out");
        var empty=new Account();empty.Identify(new Map{{"account",null}});
        Ok(!empty.Known,"explicitly signed out");
        partial["userId"]="demo";
        a.Identify(partial);
        Ok(a.Known&&a.Key==Data.Fingerprint("demo|workspace"),"bundled identity format");
        var state=new ProviderState{Last=a,Issue=Client.Incomplete};
        Ok(Desk.StateFor(a,state,Data.Now,"")=="Client issue"&&!Client.LoginRequired(state.Issue),
            "incomplete reply is a client issue");
        state.Issue="Codex timed out.";
        Ok(Desk.StateFor(a,state,Data.Now,"")=="Check failed"&&!Client.LoginRequired(state.Issue),"timeout does not ask for login");
        state.Issue=Client.ExpiredMessage;
        Ok(Desk.StateFor(a,state,Data.Now,"")=="Sign-in needed"&&Client.LoginRequired(Client.SignedOut),"actual login errors");
        var board=new Board();var saved=Sim(1);
        board.Accept(Board.Key(1),saved,true,23,Data.Now);
        board.Accept(Board.Key(1),new Account{Slot=1,Problem=Client.Incomplete},true,23,Data.Now);
        Ok(board.For(saved).Last==saved&&!board.For(saved).Verified,"missing fields preserve prior reading as historical");
        board.Accept(Board.Key(1),saved,true,23,Data.Now);
        Ok(Board.Fresh(board.For(saved),Data.Now)&&board.For(saved).Issue=="","fresh reply clears the client error");
    }
    static void Fixture(){
        string tmp=Path.GetFullPath(Path.Combine("..","fixture-"+Guid.NewGuid().ToString("N")));
        Paths.Root=Path.Combine(tmp,"profiles");Paths.Default=Path.Combine(tmp,"default");
        Directory.CreateDirectory(Paths.Default);Paths.Prepare();
        ClientCompatibility(tmp);
        for(int k=0;k<3;k++){Directory.CreateDirectory(Paths.Dir(k));File.WriteAllText(Paths.Auth(k),"test-"+k);}
        Func<int,string> read=i=>File.ReadAllText(Paths.Auth(i));
        Service.VerifiedExchange(1,()=>read(0)=="test-1" && read(1)=="test-0",()=>true);
        Ok(read(0)=="test-1" && read(2)=="test-2","exchange 1");
        Service.VerifiedExchange(2,()=>read(0)=="test-2" && read(2)=="test-1",()=>true);
        Ok(read(0)=="test-2" && read(1)=="test-0","exchange 2");
        Blocks(()=>Service.VerifiedExchange(1,()=>false,()=>true),"rollback");
        Ok(read(0)=="test-2" && read(1)=="test-0","rollback file check");
        Blocks(()=>Service.VerifiedExchange(1,()=>true,()=>false),"running");
        Ok(read(0)=="test-2","no change while running");
        File.Replace(Paths.Auth(1),Paths.Auth(0),Paths.Pending(1));Paths.Prepare();
        Ok(read(1)=="test-2" && read(0)=="test-0","interrupted swap");
        File.WriteAllText(Path.Combine(Paths.Default,"config.toml"),"cli_auth_credentials_store = 'keyring'");
        Blocks(()=>Service.CheckFiles(1),"credential backend");
        Blocks(()=>Service.CheckFiles(-1),"unknown slot");
        for(int k=3;k<=50;k++){int next=Paths.Next();Ok(next==k,"dynamic allocation");Directory.CreateDirectory(Paths.Dir(k));File.WriteAllText(Paths.Auth(k),"test-"+k);}
        Ok(Paths.Slots().Length==51 && Paths.Next()==51,"enumerate 51 profiles");
        File.Move(Paths.Auth(15),Path.Combine(tmp,"removed-15"));
        Ok(Paths.Slots().Length==50 && Paths.Next()==15,"sparse profiles");
        File.Delete(Path.Combine(Paths.Default,"config.toml"));
        Service.VerifiedExchange(50,()=>read(0)=="test-50" && read(50)=="test-0",()=>true);
        Ok(read(0)=="test-50","profile 50 switch");
        Ok(Client.ValidLogin(new Uri("https://auth.openai.com/login")) && !Client.ValidLogin(new Uri("https://auth.openai.com.invalid/login"))&&!Client.ValidLogin(new Uri("http://chatgpt.com/")),"browser origins");
        Map test=new JavaScriptSerializer().Deserialize<Map>(@"{ 'accountId':'demo','ordinaryUsageAllowed':false,'rateLimitsByLimitId':{'codex':{'primary':{'usedPercent':17,'windowDurationMins':10080},'secondary':{'usedPercent':130,'windowDurationMins':300}}},'rateLimitResetCredits':{'availableCount':4,'credits':[{'title':'Reset pass','status':'available'}]}}".Replace((char)39,(char)34));
        var sample=new Account{AccountId="demo"};sample.Limits(test);
        Ok(sample.Allowed==false && sample.Passes=="4" && sample.PassDetails.Contains("Reset pass") && sample.Credit=="—" && sample.Short.Remaining==null && sample.Week.Remaining==83 && sample.Week.Reset==null,"usage dimensions");
        Blocks(()=>new Account{AccountId="unknown"}.Limits(test),"identity mismatch");
        Ok(Meter.From(null,300).Remaining==null,"missing window");
        Ok(Client.Expired(new Map{{"message","HTTP 401"}}),"HTTP code standalone");
        Ok(Client.Expired(new Map{{"code",401}})&&!Client.Expired(new Map{{"message","HTTP 4010"}}),"auth codes");
        Blocks(()=>sample.Limits(new Map{{"accountId","demo"},{"rateLimits",new Map{{"limitId","codex"}}}}),"empty windows");
        Ok(Data.Date(long.MaxValue)=="Not reported","malformed timestamp");
        var ready=Sim(0);ready.Short.Remaining=100;ready.Short.Reset=null;
        Ok(Service.CanStartSession(ready,Data.Now),"ready session can start");
        ready.Short.Reset=ready.Checked+18000;
        Ok(Service.CanStartSession(ready,Data.Now),"full five hour placeholder window can start");
        ready.Short.Reset=Data.Now+60;
        Ok(!Service.CanStartSession(ready,Data.Now),"running session is skipped");
        ready.Short.Reset=null;ready.Week.Remaining=0;
        Ok(!Service.CanStartSession(ready,Data.Now),"exhausted weekly allowance skipped");
        ready.Week.Remaining=100;ready.Allowed=false;
        Ok(!Service.CanStartSession(ready,Data.Now),"disallowed ordinary usage skipped");
        ready.Allowed=null;
        Ok(!Service.CanStartSession(ready,Data.Now),"unknown ordinary allowance skipped");
        var t=Data.Now;
        var observed=new ProviderState{Last=ready,Verified=true,TurnCompleted=t};
        ready.Checked=t;
        Ok(Board.TurnEvidence(observed,t)=="Checking usage","no pre-turn proof");
        ready.Checked=t+1;
        Ok(Board.TurnEvidence(observed,t+1)=="Window unconfirmed","unchanged meter");
        ready.Short.Remaining=99;ready.Short.Reset=t+17990;
        Ok(Board.TurnEvidence(observed,t+1)=="Usage observed","usage confirmed");
        Ok(Board.TurnEvidence(observed,t+120)=="","temporary evidence expires");
        Board.Clear(observed);
        Ok(observed.TurnCompleted==0,"identity clears evidence");
        Ok(Board.Delay(9)==3600,"backoff cap");
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var samples=Enumerable.Range(0,100).Select(Sim).ToArray();
        int alerts=0;
        var schedule=new Board{ResetAlerts=true};
        foreach(var a in samples){
            a.Short.Reset=t+40;a.Checked=t;
            schedule.Accept(Board.Key(a.Slot),a,false,1,t);
            var next=Sim(a.Slot);next.Checked=t+43;next.Short.Remaining=100;next.Short.Reset=t+18043;
            if(schedule.Accept(Board.Key(a.Slot),next,false,1,t+43)!="")alerts++;
            Ok(schedule.Accept(Board.Key(a.Slot),next,false,1,t+43)=="","no duplicate reset alert");
        }
        Ok(alerts==100,"all profiles observed");
        Console.WriteLine("300 synthetic meter readings including reset alerts: {0:N2} ms",timer.Elapsed.TotalMilliseconds);
    }
    [STAThread]public static int Main(string[] args){
        if(args.Length==1&&args[0]=="--wait-probe"){Thread.Sleep(30000);return 0;}
        try{
            var process=System.Diagnostics.Process.GetCurrentProcess();
            var start=process.TotalProcessorTime;
            Fixture();Extra();
            process.Refresh();
            Console.WriteLine("Diagnostics CPU {0:N0} ms, peak working set {1:N1} MiB",
                (process.TotalProcessorTime-start).TotalMilliseconds,process.PeakWorkingSet64/1048576.0);
            Console.WriteLine("Passed "+n+" local checks.");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
}
#endif




