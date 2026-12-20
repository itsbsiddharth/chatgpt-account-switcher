#if TEST
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
namespace AccountDesk {
partial class Desk {
    void CheckSessionButtons(FrameworkElement visual){
        cards[2].Short.Reset=null;
        Draw();
        var clicked=(Button)SessionButton(cards[1]);
        clicked.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(sessions==null||sessions.Bulk||sessions.Items.Length!=1||sessions.For(cards[1])==null)
            throw new Exception("Single button did not select its own row");
        working=true;
        SessionProgress(sessions.Items[0],SessionStep.Starting,null);
        stop.Visibility=Visibility.Visible;Status("Starting "+NameFor(cards[1])+"…");Draw();
        var other=SessionButton(cards[2]) as Button;
        if(!(SessionButton(cards[1]) is Border)||other==null||other.IsEnabled||!Equals(other.Tag,"paused")||
            !Equals(other.Content,"Start session")||startAll.IsEnabled)
            throw new Exception("Wrong row in progress or concurrent request enabled");
        other.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(sessions.For(cards[2])!=null)throw new Exception("Unexpected overlap");
        SavePreview(visual,Width-16,Height-40,@"..\switcher-starting.png");
        SessionProgress(sessions.Items[0],SessionStep.Completed,null);
        working=false;stop.Visibility=Visibility.Collapsed;Status("");Draw();
        if(CanStart(cards[1])||!CanStart(cards[2])||!Equals(startAll.Content,"Start all sessions (1)")||
            board.For(cards[1]).TurnCompleted==0||board.For(cards[2]).TurnCompleted!=0)
            throw new Exception("Completion affected an unrelated row");
        sessions=null;board.For(cards[1]).SessionStartAttempt=0;Draw();
        startAll.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(sessions==null||!sessions.Bulk||sessions.Items.Length!=2)
            throw new Exception("Bulk selection differs from the eligible count");
        sessions=null;Draw();
    }
    void MeasureRefresh(FrameworkElement visual){
        var previous=rows.ToArray();
        RenderAccount(1);visual.UpdateLayout();
        if(rows[1]==previous[1]||rows.Where((row,i)=>i!=1&&row!=previous[i]).Any())
            throw new Exception("A single meter update replaced unrelated dashboard rows");
        var timer=Stopwatch.StartNew();
        for(int i=0;i<10;i++){Draw();visual.UpdateLayout();}
        double full=timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        for(int i=0;i<10;i++){RenderAccount(1);visual.UpdateLayout();}
        Console.WriteLine("10 updates with seven accounts | full {0:N1} ms | one row {1:N1} ms",full,timer.Elapsed.TotalMilliseconds);
    }
    public void Measure(Account[] accounts,bool options=false){
        cards=accounts;board=new Board{LocalTimes=options,ShowResets=options};
        if(accounts.Length==4){
            accounts[1].Short=new Meter{Remaining=100};
            accounts[2].Short=new Meter{Remaining=100,Reset=Data.Now+4500};
        }
        foreach(var a in accounts)board.Accept(Board.Key(a.Slot),a,true,1,Data.Now);
        var timer=Stopwatch.StartNew();
        Status("");Draw();var visual=(FrameworkElement)Content;visual.Measure(new Size(Width-16,Height-40));
        visual.Arrange(new Rect(0,0,Width-16,Height-40));visual.UpdateLayout();
        double dashboard=timer.Elapsed.TotalMilliseconds;
        if(accounts.Length==4&&(!startAll.IsEnabled||!CanStart(accounts[1])||CanStart(accounts[2])
            ||!CanSwitch(accounts[1])||CanSwitch(accounts[0])))throw new Exception("Incorrect account actions");
        BuildQuick();timer.Restart();FillQuick();
        var popup=(FrameworkElement)quick.Content;popup.Measure(new Size(quick.Width,quick.Height));
        popup.Arrange(new Rect(0,0,quick.Width,quick.Height));popup.UpdateLayout();
        double panel=timer.Elapsed.TotalMilliseconds;
        if(accounts.Length<=4 && (FindViewer(dashboardList).ScrollableHeight>0||FindViewer(popupList).ScrollableHeight>0))
            throw new Exception("Unnecessary scrolling");
        if(accounts.Length==7){
            Status("Checking sign-in...");
            visual.Measure(new Size(Width-16,Height-40));
            visual.Arrange(new Rect(0,0,Width-16,Height-40));visual.UpdateLayout();
            if(FindViewer(dashboardList).ScrollableHeight>0)throw new Exception("Status obscures last account");
            Status("");
            MeasureRefresh(visual);
        }
        if(accounts.Length==4 && !board.LocalTimes){
            Status("");
            SavePreview(popup,quick.Width,quick.Height,@"..\switcher-quick.png");
            SavePreview(visual,Width-16,Height-40,@"..\switcher-dashboard.png");
            CheckSessionButtons(visual);
        }
        if(options)SavePreview(popup,quick.Width,quick.Height,@"..\switcher-options.png");
        if(quickRows.Count!=accounts.Length||rows.Count!=accounts.Length)throw new Exception("Rows missing");
        Console.WriteLine("{0,3} accounts | dashboard {1:N1} ms | quick view {2:N1} ms",accounts.Length,dashboard,panel);
    }
    static partial class Checks {
        public static bool Names(){
            var first=new Account{Key="1",Name="same@example.com"};
            var second=new Account{Key="2",Name="same@example.net"};
            return ShortAccountName(first,new[]{first},false,"")=="same"
                &&ShortAccountName(first,new[]{first,second},false,"")=="same@example.com"
                &&ShortAccountName(first,new[]{first},true,"")=="same@example.com"
                &&ShortAccountName(first,new[]{first},false,"Personal")=="Personal";
        }
    }
    public static bool NamesTest(){return Checks.Names();}
    public void Release(){if(quick!=null)quick.Close();}
}
static partial class Diagnostics {
    static void Extra(){
        long now=Data.Now;
        var b=new Board();var current=Sim(0);var saved=Sim(1);
        b.Accept(Board.Key(0),current,true,8,now);
        b.Accept(Board.Key(1),saved,true,9,now);
        var st=b.For(current);
        Ok(Board.Fresh(st,now),"fresh");
        Ok(!Board.Fresh(st,now+1000),"old");
        Board.RecheckIdentity(st,10);
        Ok(st.Last==current&&!st.Verified&&st.Next==0,"external auth change invalidates data");
        var updated=Sim(0);updated.Checked=now+3;updated.Short.Reset=now+12000;
        b.Accept(Board.Key(0),updated,true,10,now+3);
        Ok(Board.Fresh(st,now+3),"identity rechecked");
        Ok(Board.NextSuccess(updated,true,now+3)<=now+15,"focused active interval");
        Ok(Board.NextSuccess(updated,false,now+3)>now+15,"lower tray polling");
        b.Fail(st,"Network unavailable",now+4);
        Ok(!Board.Fresh(st,now+4)&&st.Last==updated&&st.Next==now+34,"outage and backoff");
        st.Stats="sample";
        b.Exchanged(1,9,10);
        Ok(b.State("codex.0").Last.Key==saved.Key&&b.State("codex.1").Stats=="sample","usage follows login");
        Ok(!b.State("codex.0").Verified&&!b.State("codex.1").Verified,"no fresh quota claim after file exchange");
        b.LocalTimes=b.ShowResets=true;b.Save();b.Save();File.WriteAllText(Board.FileName,"invalid");
        bool recovered;var repaired=Board.Load(out recovered);
        Ok(recovered&&repaired.Items.Count==2&&!repaired.State("codex.0").Verified,"protected backup recovery");
        Ok(repaired.LocalTimes&&repaired.ShowResets,"display settings survive recovery");
        Ok(!new Board().ShowResets&&!new Board().LocalTimes,"minimal display by default");
        Ok(Desk.NamesTest(),"short names, aliases and email collision");
        Ok(WindowCheck.Installed(@"C:\Program Files\WindowsApps\OpenAI.Codex_99.1.2.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe"),"official package");
        Ok(!WindowCheck.Installed(@"C:\Temp\ChatGPT.exe"),"unrelated executables rejected");
        Ok(Blockers.QuitLabel("Quit ChatGPT\tCtrl+Q")&&!Blockers.QuitLabel("Close"),"menu command");
        var cancelled=new CancellationToken(true);
        int checks=0;
        Ok(Blockers.ReadyForKeys(()=>true,()=>++checks==1,CancellationToken.None,500)&&checks==2,"modifier released after Quick view");
        Ok(!Blockers.ReadyForKeys(()=>false,()=>false,CancellationToken.None,0),"foreground denied");
        Ok(!Blockers.ReadyForKeys(()=>true,()=>true,CancellationToken.None,0),"modifier held");
        Ok(!Blockers.ReadyForKeys(()=>true,()=>false,cancelled,100),"cancel before input");
        int polls=0;
        Blockers.Wait(()=>new Blockers{Desktop=++polls<3},s=>{},CancellationToken.None,1);
        Ok(polls==3,"wait for actual exit");
        bool caught=false;try{Blockers.Wait(()=>new Blockers{Desktop=true},s=>{},cancelled,0);}catch(OperationCanceledException){caught=true;}
        Ok(caught,"cancel before modifying login");
        var source=new Board();
        var account=Sim(2);account.Key=Data.Fingerprint("mock");
        source.Labels[account.Key]="Work";source.Order[account.Key]=42;
        var layout=ProfileLayout.Export(source,new[]{account});
        Ok(!layout.Contains(account.Name)&&!layout.Contains("Token")&&!layout.Contains("Checked"),"layout excludes accounts and usage");
        var dest=new Board();
        Ok(ProfileLayout.Merge(dest,layout)==1&&dest.Label(account)=="Work"&&dest.Rank(account)==42,"layout round trip");
        dest.Labels[account.Key]="Home";ProfileLayout.Merge(dest,layout);
        Ok(dest.Label(account)=="Home"&&dest.Items.Count==0,"layout preserves local choices and cannot install sessions");
        Blocks(()=>ProfileLayout.Merge(dest,"{}"),"wrong file");
        Blocks(()=>ProfileLayout.Merge(dest,layout.Replace(account.Key,"bad")),"bad layout key");
        var another=Sim(3);another.Key=Data.Fingerprint("second");
        account.TokenReport="secret-test";account.AccountId="hidden-id";
        var json=AccountTransfer.Create(source,new[]{account,account,another}).Serialize();
        Ok(!json.Contains("secret-test")&&!json.Contains("hidden-id")&&!json.Contains("Checked"),"export field allowlist");
        var transfer=AccountTransfer.Parse(json);
        Ok(transfer.Emails.Count==2&&transfer.Emails[account.Key]==account.Name,"account list deduplicated");
        var target=new Board();
        transfer.Apply(target,new[]{account.Key});
        transfer.Apply(target,new[]{account.Key});
        Ok(target.ToConnect.Count==1&&target.ToConnect.ContainsKey(another.Key),"repeat import excludes connected identity");
        target.Save();
        target=Board.Load(out recovered);
        Ok(!recovered&&target.ToConnect.Count==1,"pending sign-in persists");
        target.Accept(Board.Key(2),account,true,1,Data.Now);
        Ok(target.ToConnect.Count==1,"different sign-in cannot complete transfer");
        target.Accept(Board.Key(3),another,true,1,Data.Now);
        Ok(target.ToConnect.Count==0&&target.Label(account)=="Work","verified sign-in completes transfer");
        Blocks(()=>AccountTransfer.Parse(json.Replace(account.Name,"broken")),"invalid email");
        Blocks(()=>AccountTransfer.Parse(json.Replace("switcher-accounts-v1","unknown")),"unknown transfer version");
        Blocks(()=>AccountTransfer.Parse("{\"tokens\":{}}"),"session file rejected");
        Blocks(()=>AccountTransfer.Create(target,new Account[0]),"nothing selected");
        var window=new Desk(true);
        foreach(int count in new[]{1,3,4,7,10,50,100})window.Measure(Enumerable.Range(0,count).Select(Sim).ToArray());
        window.Measure(Enumerable.Range(0,4).Select(Sim).ToArray(),true);
        window.Release();
    }
}
}
#endif
