using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Windows;
using System.Diagnostics;
using System.Security.Principal;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace AccountDesk {
partial class Desk {
    Board board=new Board();
    bool polling,stopping,initialized,working;
    CancellationTokenSource pollStop,operation;
    Service svc;
    long lastScan,nextService,focusAt,renderAt,lastSave,keepStatusUntil;
    int[] slots={0};
    int renderSerial;
    Action queued;
    bool Focused{get{return IsActive||(quick!=null&&quick.IsActive);}}
    static bool OldUtility(){
        Mutex previous;
        if(!Mutex.TryOpenExisting(@"Local\AccountDesk_1_"+WindowsIdentity.GetCurrent().User.Value,out previous))return false;
        previous.Dispose();return true;
    }
    void Boot(){
        try{
            Paths.Prepare();bool recovered;board=Board.Load(out recovered);
            initialized=true;Discover();Render();SetupTray();
            Activated+=delegate{OnFocus();};
            clock.Interval=TimeSpan.FromSeconds(1);
            clock.Tick+=delegate{try{Pulse();}catch(Exception ex){Status(Data.Note(ex),true);}};
            clock.Start();
            if(Environment.GetCommandLineArgs().Contains("--tray"))Hide();
            if(Environment.GetCommandLineArgs().Contains("--quick")){Hide();Dispatcher.BeginInvoke(new Action(BringQuick));}
            if(recovered)Status("Recovered saved profile settings.",true);
            Pulse();
        }catch(Exception e){Status(Data.Note(e),true);}
    }
    void OnFocus(){
        if(!initialized||working||stopping)return;
        long now=Data.Now;
        if(dashboardDirty&&IsVisible)Render();
        if(now-focusAt>=3){
            focusAt=now;
            board.FocusReadings(slots,now);
        }
        Pulse();
    }
    long refreshAgain;
    bool ManualReadPending(){
        return refreshAgain>0&&slots.Any(i=>board.State(Board.Key(i)).Next==0);
    }
    void RefreshNow(){
        long now=Data.Now;
        if(!initialized||working||queued!=null||stopping||now<refreshAgain||now<nextService||ManualReadPending())return;
        board.FocusReadings(slots,now,true);
        refreshAgain=now+10;
        UpdateRefreshButton();Refresh();
    }
    void UpdateRefreshButton(){
        bool busy=working||queued!=null;
        long now=Data.Now;
        bool pending=ManualReadPending()&&now>=nextService;
        if(!pending&&now>=refreshAgain)refreshAgain=0;
        refreshUsage.IsEnabled=!busy&&!pending&&now>=refreshAgain&&now>=nextService;
        refreshUsage.ToolTip=busy?"Another operation is running.":pending?"Refreshing usage…":
            now<nextService?"Waiting to retry the Codex client.":now<refreshAgain?"Please wait before refreshing again.":"Refresh usage (F5)";
    }
    void Discover(){
        long now=Data.Now;
        if(lastScan>now+10){
            focusAt=nextService=refreshAgain=0;
            foreach(var state in board.Items.Values){state.Verified=false;state.Next=0;state.Attempt=0;}
        }
        lastScan=now;
        var currentSlots=Paths.Slots();
        bool invalidate=!currentSlots.SequenceEqual(slots);
        foreach(int slot in currentSlots){
            var current=board.State(Board.Key(slot));
            long stamp=Board.Changed(slot);
            if(stamp==current.Stamp)continue;
            if(stamp==0)Board.Clear(current);else Board.RecheckIdentity(current,stamp);
            current.Stamp=stamp;invalidate=true;
        }
        // Also drop cached slots removed while the app was closed.
        foreach(string missing in board.Items.Keys.Except(currentSlots.Select(Board.Key)).ToArray())
            board.Items.Remove(missing);
        slots=currentSlots;
        if(invalidate)Render();
    }
    void Pulse(){
        if(!initialized||stopping)return;
        long now=Data.Now;
        bool busy=working||queued!=null;
        if(!busy){
            if(now-lastScan>=4||now<lastScan)Discover();
            if(sessions!=null&&sessions.HideAt<=now){
                sessions=null;Render();
                if(now>=keepStatusUntil)Status("");
            }
        }
        if(IsVisible||(quick!=null&&quick.IsVisible)){
            if(!busy&&board.Items.Values.Any(s=>Board.Fresh(s,renderAt)!=Board.Fresh(s,now)
                ||(s.SessionStartAttempt>0&&renderAt<s.SessionStartAttempt+120&&now>=s.SessionStartAttempt+120)))Render();
            if(!busy)renderAt=now;
            UpdateRefreshButton();
            if(IsVisible)TickMeters(timers,now);
            if(quick!=null&&quick.IsVisible)TickMeters(quickTimers,now);
        }
        Refresh();
    }
    void Render(){
        cards=slots.Select(i=>board.State(Board.Key(i)).Last??new Account{Slot=i,Present=Board.Changed(i)!=0}).ToArray();
        Draw();renderAt=Data.Now;
    }
    void Save(){
        try{board.Save();lastSave=Data.Now;}
        catch(Exception e){Status("Could not save settings. "+Data.Note(e),true);}
    }
    void Accept(int slot,Account account,long stamp){
        var key=Board.Key(slot);
        string note=board.Accept(key,account,Focused,stamp,Data.Now);
        if(note!=""&&Board.Fresh(board.State(key),Data.Now))Notify(NameFor(account),note);
    }
    async void Refresh(){
        if(polling||working||stopping||queued!=null||!initialized)return;
        var now=Data.Now;
        bool focused=Focused;
        bool releaseReader=!focused&&svc!=null&&svc.HasVisibleUsageReader;
        var due=now<nextService?new int[0]:board.DueReadings(slots,now).ToArray();
        if(!releaseReader&&due.Length==0)return;
        polling=true;pollStop=new CancellationTokenSource();var token=pollStop.Token;
        bool changed=false;
        try{
            if(releaseReader)await Task.Run(()=>svc.CloseVisibleUsageReader());
            token.ThrowIfCancellationRequested();
            if(due.Length==0)return;
            if(svc==null||!File.Exists(svc.Exe))svc=await Task.Run(()=>new Service(),token);
            foreach(int slot in due){
                // Do not let a stale background batch delay a newly focused account.
                if(slot!=0&&Focused&&due[0]!=0&&board.State(Board.Key(0)).Next<=Data.Now)break;
                token.ThrowIfCancellationRequested();
                var state=board.State(Board.Key(slot));
                long before=Board.Changed(slot);
                bool stats=state.LastStats<Data.Now-21600;
                // Re-evaluate focus after each asynchronous read.
                focused=Focused;
                var value=await Task.Run(()=>svc.Read(slot,token,true,stats,focused),token);
                token.ThrowIfCancellationRequested();
                long after=Board.Changed(slot);
                if(!slots.Contains(slot))continue;
                if(before!=after){
                    var proof=await Task.Run(()=>svc.Read(slot,token,false),token);
                    if(!proof.Known||proof.Key!=value.Key||Board.Changed(slot)!=after){
                        Board.RecheckIdentity(state,after);Render();continue;
                    }
                }
                var old=state.Last;
                bool oldCanSwitch=old!=null&&CanRecheck(old);
                int priorPending=board.ToConnect.Count;
                string priorTarget=board.Pending;
                Accept(slot,value,after);
                if(value.Loaded&&value.TokenReport!=""){state.Stats=value.TokenReport;state.LastStats=Data.Now;}
                if(slot==0&&board.Pending==value.Key&&value.IdentityReady&&WindowCheck.Find()!=IntPtr.Zero){
                    // A prior restart was interrupted. Leave a real mismatch
                    // visible when the newly opened window exposes it.
                    int evidence=await Task.Run(()=>WindowCheck.IdentityEvidence(value.Name,board.Former),token);
                    if(evidence>0){board.Pending="";board.Former="";}
                }
                changed=true;
                if(priorPending!=board.ToConnect.Count||priorTarget!=board.Pending||
                   (slot==0&&(old==null||old.Present!=value.Present||oldCanSwitch!=CanRecheck(value))))Render();
                else RenderAccount(slot);
                if(slot==0&&Data.Now>=keepStatusUntil)
                    Status(value.Loaded?"":board.State(Board.Key(0)).Issue,!value.Loaded);
            }
        }catch(OperationCanceledException){}
        catch(Exception e){nextService=Data.Now+60;Status(Data.Note(e),true);}
        finally{
            pollStop.Dispose();pollStop=null;polling=false;
            if(changed&&Data.Now-lastSave>=25)Save();
            if(queued!=null&&!stopping){var next=queued;queued=null;next();}
        }
    }
    void CancelSwitch(){
        if(operation!=null&&!inCommit)operation.Cancel();
        else if(queued!=null){queued=null;sessions=null;stop.Visibility=Visibility.Collapsed;Status("Cancelled");Render();}
    }
    async void Work(string label,Action<CancellationToken> action,string done,bool cancel=true,SessionBatch batch=null){
        if(working||stopping||queued!=null)return;
        if(OldUtility()){sessions=null;Status("Quit the older Account Desk before changing accounts.",true);Render();return;}
        sessions=batch;
        if(polling){
            queued=()=>Work(label,action,done,cancel,batch);
            stop.IsEnabled=cancel;stop.Visibility=Visibility.Visible;Status(label);Render();
            pollStop.Cancel();return;
        }
        working=true;inCommit=false;operation=new CancellationTokenSource();var token=operation.Token;
        stop.IsEnabled=cancel;stop.Visibility=cancel?Visibility.Visible:Visibility.Collapsed;
        Render();Status(label);
        try{
            if(svc==null||!File.Exists(svc.Exe))svc=await Task.Run(()=>new Service(),token);
            await Task.Run(()=>{svc.CloseVisibleUsageReader();action(token);},token);
            Status(batch==null?done:batch.Summary(),batch!=null&&batch.Items.Any(x=>x.Step==SessionStep.Failed));
            keepStatusUntil=Data.Now+(batch==null?30:15);
            if(batch!=null)batch.HideAt=keepStatusUntil;
        }catch(OperationCanceledException){
            int completed=batch==null?0:batch.Items.Count(x=>x.Step==SessionStep.Completed);
            Status(completed==0?"Cancelled":"Stopped · "+completed+" completed");
            keepStatusUntil=Data.Now+5;
        }
        catch(Exception e){Status(Data.Note(e),true);keepStatusUntil=Data.Now+30;}
        finally{
            if(batch!=null&&batch.HideAt==0)sessions=null;
            working=false;inCommit=false;operation.Dispose();operation=null;stop.Visibility=Visibility.Collapsed;
            Discover();Render();Refresh();
        }
    }
    void Progress(string value){Dispatcher.BeginInvoke(new Action(()=>{if(working)Status(value);}));}
    public static string StatsText(Map data){
        var summary=data.M("summary");
        long? tokens=summary.N("lifetimeTokens");
        return tokens.HasValue?tokens.Value.ToString("N0")+" lifetime tokens reported":"";
    }
}
}
