using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace AccountDesk {
// The portable format deliberately has no session, usage or login fields.
sealed class ProfileLayout {
    public string Format = "switcher-layout-v1";
    public Dictionary<string,string> Names = new Dictionary<string,string>();
    public Dictionary<string,int> Positions = new Dictionary<string,int>();

    public static string Export(Board board, IEnumerable<Account> accounts) {
        var result = new ProfileLayout();
        foreach(var a in accounts.Where(a => a.Known)) {
            string name;
            if(board.Labels.TryGetValue(a.Key,out name) && !String.IsNullOrWhiteSpace(name))
                result.Names[a.Key] = name;
            result.Positions[a.Key] = board.Rank(a);
        }
        return new JavaScriptSerializer().Serialize(result);
    }

    public static int Merge(Board board,string json) {
        const string invalid = "Choose a profile layout exported by this app.";
        ProfileLayout layout;
        try {
            var serializer = new JavaScriptSerializer { RecursionLimit=6 };
            var fields = serializer.Deserialize<Dictionary<string,object>>(json);
            Data.Check(fields!=null && fields.Count==3 && fields.ContainsKey("Format") &&
                fields.ContainsKey("Names") && fields.ContainsKey("Positions"),invalid);
            layout = serializer.Deserialize<ProfileLayout>(json);
        } catch { throw new DeskError(invalid); }
        Data.Check(layout.Format=="switcher-layout-v1" && layout.Names!=null && layout.Positions!=null,invalid);
        foreach(var item in layout.Positions)
            Data.Check(Regex.IsMatch(item.Key,@"\A[A-F0-9]{64}\z") && item.Value>=0 && item.Value<=999999,invalid);
        foreach(var item in layout.Names)
            Data.Check(layout.Positions.ContainsKey(item.Key) && item.Value!=null &&
                item.Value.Length<=60 && !item.Value.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),invalid);
        // Only fill empty settings. Existing choices on this PC take priority.
        foreach(var item in layout.Names)
            if(!board.Labels.ContainsKey(item.Key))board.Labels.Add(item.Key,item.Value);
        foreach(var item in layout.Positions)
            if(!board.Order.ContainsKey(item.Key))board.Order.Add(item.Key,item.Value);
        return layout.Positions.Count;
    }
}

sealed class AccountTransfer {
    public string Format {get;set;}
    public Dictionary<string,string> Emails {get;set;}
    public ProfileLayout Layout {get;set;}

    public static AccountTransfer Create(Board board,IEnumerable<Account> selected) {
        var accounts=selected.Where(a=>a.Known).GroupBy(a=>a.Key).Select(g=>g.First()).ToArray();
        Data.Check(accounts.Length>0,"Select at least one account.");
        return new AccountTransfer {
            Format="switcher-accounts-v1",
            Emails=accounts.ToDictionary(a=>a.Key,a=>a.Name),
            Layout=new JavaScriptSerializer().Deserialize<ProfileLayout>(ProfileLayout.Export(board,accounts))
        };
    }

    public string Serialize() { return new JavaScriptSerializer().Serialize(this); }

    public static AccountTransfer Parse(string json) {
        const string invalid="Choose an account file exported by this app.";
        try {
            var js=new JavaScriptSerializer { RecursionLimit=8 };
            var fields=js.Deserialize<Dictionary<string,object>>(json);
            Data.Check(fields!=null && fields.Count==3 && fields.ContainsKey("Format") &&
                fields.ContainsKey("Layout") && fields.ContainsKey("Emails"),invalid);
            var result=js.Deserialize<AccountTransfer>(json);
            Data.Check(result.Format=="switcher-accounts-v1" && result.Emails!=null &&
                result.Layout!=null && result.Emails.Count>0,invalid);
            var count=ProfileLayout.Merge(new Board(),js.Serialize(result.Layout));
            Data.Check(count==result.Emails.Count,invalid);
            foreach(var item in result.Emails) {
                string email=item.Value;
                Data.Check(result.Layout.Positions.ContainsKey(item.Key) && email!=null &&
                    email.Length<=254 && Regex.IsMatch(email,@"\A[^\s@]+@[^\s@]+\z") &&
                    !email.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),invalid);
            }
            return result;
        } catch { throw new DeskError(invalid); }
    }

    public void Apply(Board dest,IEnumerable<string> connected) {
        ProfileLayout.Merge(dest,new JavaScriptSerializer().Serialize(Layout));
        var existing=new HashSet<string>(connected);
        foreach(var entry in Emails)
            if(!existing.Contains(entry.Key) && !dest.ToConnect.ContainsKey(entry.Key))
                dest.ToConnect.Add(entry.Key,entry.Value);
    }
}

partial class Desk {
    static ScrollViewer TransferList(StackPanel panel) {
        return new ScrollViewer { Content=panel,MaxHeight=Math.Min(290,SystemParameters.WorkArea.Height*.40),
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
    }

    void PendingAccounts(Window owner) {
        var list=Stack();
        var panel=Stack(Text("Finish sign-in",18,TextColor,true),Space(8),
            Para("Choose the matching account on the OpenAI sign-in page. Skip removes only the reminder.",12),
            Space(12),TransferList(list));
        var dialog=Dialog(owner,"Imported accounts",panel,470);
        foreach(var item in board.ToConnect.ToArray()) {
            var entry=item;
            var actions=Row(Button("Skip",()=>{
                board.ToConnect.Remove(entry.Key);Save();Render();dialog.Close();
            },false,true),Button("Sign in",()=>{
                dialog.Close();
                if(!board.ToConnect.ContainsKey(entry.Key))return;
                int slot=Paths.Next();
                Work("Waiting for sign-in...",ct=>{
                    svc.Connect(slot,false,ct,Progress);
                    var actual=svc.Read(slot,ct,false);
                    Data.Check(actual.Known,"Could not verify the new sign-in. The reminder is still available.");
                    Data.Check(actual.Key==entry.Key,"A different account signed in. Use Finish sign-in for the intended account.");
                },"Sign-in matched. Checking usage...");
            }));
            var label=Text(entry.Value,13);label.ToolTip=entry.Value;
            list.Children.Add(Stack(Pair(label,actions),Space(5)));
        }
        dialog.ShowDialog();
    }

    IEnumerable<string> ConnectedKeys() {
        return cards.Where(a=>a.Known && board.For(a).Verified).Select(a=>a.Key);
    }

    void ImportConfirmed(string json,bool legacy) {
        var names=new Dictionary<string,string>(board.Labels);
        var order=new Dictionary<string,int>(board.Order);
        var pending=new Dictionary<string,string>(board.ToConnect);
        try {
            if(legacy)ProfileLayout.Merge(board,json);
            else AccountTransfer.Parse(json).Apply(board,ConnectedKeys());
            board.Save();
        } catch {board.Labels=names;board.Order=order;board.ToConnect=pending;throw;}
        Render();
    }

    void TransferAccounts(bool export,TextBlock message) {
        var owner=Window.GetWindow(message);
        try {
            var list=Stack();
            if(export) {
                var choices=new Dictionary<CheckBox,Account>();
                foreach(var a in cards.Where(a=>a.Known).GroupBy(a=>a.Key).Select(g=>g.First())) {
                    var box=Check(a.Name,true);choices.Add(box,a);list.Children.Add(box);
                }
                Data.Check(choices.Count>0,"Wait for an account to load.");
                var error=Para("",12,Warning);
                var panel=Stack(Text("Export accounts",18,TextColor,true),Space(8),
                    Para("The file contains email addresses, profile IDs, names and order. Keep it private. Sign-in credentials stay on this PC.",12),
                    Space(12),TransferList(list),error,Space(8));
                var dialog=Dialog(owner,"Export accounts",panel,440);
                panel.Children.Add(Pair(Button("Cancel",()=>dialog.Close(),false,true),Button("Save file",()=>{
                    try {
                        var transfer=AccountTransfer.Create(board,choices.Where(p=>p.Key.IsChecked==true).Select(p=>p.Value));
                        string json=transfer.Serialize();
                        AccountTransfer.Parse(json);
                        var picker=new SaveFileDialog { FileName="profiles.accounts.json",DefaultExt=".accounts.json",
                            Filter="Account list (*.accounts.json)|*.accounts.json",OverwritePrompt=false };
                        if(picker.ShowDialog(dialog)!=true)return;
                        string path=picker.FileName;
                        Data.Check(path.EndsWith(".accounts.json",StringComparison.OrdinalIgnoreCase),"Use a .accounts.json filename.");
                        Paths.Plain(path);
                        using(var writer=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
                            writer.Write(json);
                        message.Text="Exported "+transfer.Emails.Count+" account(s).";
                        dialog.Close();
                    } catch(DeskError e) {error.Text=e.Message;}
                      catch {error.Text="Choose a new filename in a writable folder.";}
                },true)));
                dialog.ShowDialog();return;
            }
            var open=new OpenFileDialog { Filter="Account lists and layouts|*.accounts.json;*.layout.json" };
            if(open.ShowDialog(owner)!=true)return;
            bool legacy=open.FileName.EndsWith(".layout.json",StringComparison.OrdinalIgnoreCase);
            Data.Check(legacy||open.FileName.EndsWith(".accounts.json",StringComparison.OrdinalIgnoreCase),"Select an exported account list.");
            Paths.Plain(open.FileName);
            Data.Check(new FileInfo(open.FileName).Length<=2097152,"File is too large.");
            string input=File.ReadAllText(open.FileName);
            if(legacy) {
                int n=ProfileLayout.Merge(new Board(),input);
                list.Children.Add(Text(n+" saved layout entries",13));
            } else {
                var transfer=AccountTransfer.Parse(input);
                var connected=new HashSet<string>(ConnectedKeys());
                foreach(var item in transfer.Emails) {
                    string alias;
                    transfer.Layout.Names.TryGetValue(item.Key,out alias);
                    var label=Text(item.Value,13);label.ToolTip=item.Value;
                    if(!String.IsNullOrEmpty(alias))list.Children.Add(Text(alias,12,Quiet));
                    list.Children.Add(Stack(Pair(label,Text(connected.Contains(item.Key)?"Connected":"Sign in",12,Quiet)),Space(8)));
                }
            }
            var preview=Stack(Text(legacy?"Import layout":"Import accounts",18,TextColor,true),Space(8),
                Para("Only import your own file. Existing names and order take priority. Import saves immediately.",12),
                Space(14),TransferList(list),Space(8));
            var confirm=Dialog(owner,"Review import",preview,460);
            preview.Children.Add(Pair(Button("Cancel",()=>confirm.Close(),false,true),
                Button("Import",()=>confirm.DialogResult=true,true)));
            if(confirm.ShowDialog()!=true)return;
            ImportConfirmed(input,legacy);
            message.Text=board.ToConnect.Count==0?"Import complete.":"Choose Finish sign-in on the dashboard to connect missing accounts.";
        } catch(DeskError e) {message.Text=e.Message;}
          catch {message.Text="Could not read or save account settings.";}
    }
}
}
