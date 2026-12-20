using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccountDesk {
enum SessionStep { Queued, Starting, Completed, Skipped, Failed, Cancelled }

sealed class SessionItem {
    public readonly Account Account;
    public readonly string Label;
    public SessionStep Step;
    public string Error;
    public SessionItem(Account account,string label){Account=account;Label=label;}
}

// Snapshot the selection once. Only the dispatcher changes the displayed state.
// The worker never enumerates the live dashboard or expands a single row to all.
sealed class SessionBatch {
    public readonly SessionItem[] Items;
    public readonly bool Bulk;
    public long HideAt;
    readonly Dictionary<int,SessionItem> bySlot;

    public SessionBatch(Account single,IEnumerable<Account> all,Func<Account,bool> eligible,Func<Account,string> label){
        Bulk=single==null;
        Items=(Bulk?all:new[]{single}).Where(eligible).GroupBy(a=>a.Key)
            .Select(g=>new SessionItem(g.First(),label(g.First()))).ToArray();
        bySlot=Items.ToDictionary(item=>item.Account.Slot);
    }
    public SessionItem For(Account a){
        SessionItem item;
        return bySlot.TryGetValue(a.Slot,out item)&&item.Account.Key==a.Key?item:null;
    }
    public void Run(Func<Account,CancellationToken,bool> request,CancellationToken token,
                    Action<SessionItem,SessionStep,string> report){
        foreach(var item in Items){
            token.ThrowIfCancellationRequested();
            report(item,SessionStep.Starting,null);
            bool sent;
            try{
                token.ThrowIfCancellationRequested();
                sent=request(item.Account,token);
            }catch(OperationCanceledException){
                report(item,SessionStep.Cancelled,null);
                throw;
            }catch(Exception e){
                report(item,SessionStep.Failed,Data.Note(e));
                continue;
            }
            report(item,sent?SessionStep.Completed:SessionStep.Skipped,null);
        }
    }
    public string Summary(){
        if(!Bulk){
            var item=Items[0];
            if(item.Step==SessionStep.Failed)return item.Label+" · "+item.Error;
            return item.Label+(item.Step==SessionStep.Completed?" · Request completed":" · Skipped after checking usage");
        }
        var parts=new List<string>();
        foreach(var step in new[]{SessionStep.Completed,SessionStep.Skipped,SessionStep.Failed}){
            int count=Items.Count(x=>x.Step==step);
            if(count>0)parts.Add(count+" "+step.ToString().ToLowerInvariant());
        }
        return String.Join(" · ",parts);
    }
}

partial class Desk {
    SessionBatch sessions;
    bool SessionEligible(Account a){
        var state=board.For(a);
        long now=Data.Now;
        return board.Pending==""&&state.Last==a&&Board.Fresh(state,now)
            &&now-state.SessionStartAttempt>=120&&Service.CanStartSession(a,now);
    }
    bool CanStart(Account a){return !working&&queued==null&&SessionEligible(a);}
    string SessionStartStatus(Account a){
        var state=board.For(a);
        if(board.Pending!="")return "Waiting for the desktop account check.";
        if(state.Issue!="")return state.Issue;
        if(!Board.Fresh(state,Data.Now))return "Waiting for a fresh usage reading.";
        if(!a.IdentityReady)return Client.Unsupported;
        if(Data.Now-state.SessionStartAttempt<120)return "Recently checked. Please wait before trying again.";
        if(a.Allowed==null||a.Week.Remaining==null)return "Waiting for confirmed ordinary allowance.";
        if(a.Allowed==false||a.Week.Remaining<=0)return "No ordinary weekly allowance available.";
        return "The five-hour window is already running or unavailable.";
    }
    void UpdateSessionTotal(){
        int ready=cards.Where(SessionEligible).Select(a=>a.Key).Distinct().Count();
        bool busy=working||queued!=null;
        startAll.IsEnabled=!busy&&ready>0;
        startAll.Content=busy&&sessions!=null&&sessions.Bulk?"Starting sessions…":
            ready>0?"Start all sessions ("+ready+")":"Start all sessions";
        startAll.ToolTip=busy?"Another operation is running.":ready>0?
            "One short Codex request per eligible account. Uses regular allowance.":
            "No eligible accounts right now. Hover over Start session for details.";
    }
    FrameworkElement SessionButton(Account a){
        var item=sessions==null?null:sessions.For(a);
        if(item!=null&&item.Step!=SessionStep.Cancelled){
            var step=item.Step;
            bool complete=step==SessionStep.Completed;
            string label=step==SessionStep.Starting?"Starting…":step.ToString();
            var text=Text(label,12,complete?Confirmed:step==SessionStep.Failed?Warning:Quiet,true);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            var result=new Border{Child=text,MinHeight=32,Margin=new Thickness(0,0,5,0),CornerRadius=new CornerRadius(6),
                Background=Color(step==SessionStep.Starting?"#343B32":Surface)};
            AutomationProperties.SetName(result,item.Label+" · "+label);
            result.ToolTip=complete?Board.TurnEvidence(board.For(a),Data.Now):
                item.Error??(step==SessionStep.Skipped?"Usage changed before the request.":label);
            return result;
        }
        bool eligible=SessionEligible(a);
        var start=Button("Start session",()=>StartSessions(a),false,!eligible);
        start.Margin=new Thickness(0,0,5,0);
        start.FontSize=12;start.Padding=new Thickness(7,6,7,6);
        AutomationProperties.SetName(start,"Start session for "+NameFor(a));
        start.IsEnabled=!working&&queued==null&&eligible;
        if(eligible&&!start.IsEnabled){
            // Keep untouched rows recognizable while preventing overlapping requests.
            start.Tag="paused";start.Cursor=Cursors.Arrow;
            start.ToolTip="Available when the current operation finishes.";
        }else start.ToolTip=eligible?"Uses one short Codex request on this account.":SessionStartStatus(a);
        ToolTipService.SetShowOnDisabled(start,true);
        return start;
    }
    void StartSessions(Account single){
        if(working||queued!=null||stopping)return;
        var batch=new SessionBatch(single,cards,CanStart,NameFor);
        if(batch.Items.Length==0){Status("No eligible accounts. Waiting for fresh usage.");return;}
#if TEST
        // Synthetic WPF clicks must never reach the real client.
        sessions=batch;
        return;
#else
        string label=batch.Bulk?"Starting sessions…":"Starting "+batch.Items[0].Label+"…";
        Work(label,ct=>batch.Run(svc.StartSession,ct,(item,step,error)=>
            Dispatcher.Invoke(new Action(()=>SessionProgress(item,step,error)))),"",true,batch);
#endif
    }
    void SessionProgress(SessionItem item,SessionStep step,string error){
        item.Step=step;item.Error=error;
        var account=item.Account;
        var state=board.For(account);
        if(step==SessionStep.Starting){
            // A second local profile for the same identity shares the cooldown.
            long now=Data.Now;
            foreach(var other in cards.Where(a=>a.Key==account.Key))board.For(other).SessionStartAttempt=now;
            Save();
            Status("Starting "+item.Label+"…");
        }else{
            if(step==SessionStep.Completed)state.TurnCompleted=Data.Now;
            state.Next=0;
        }
        RenderAccount(account.Slot);
    }
}
}
