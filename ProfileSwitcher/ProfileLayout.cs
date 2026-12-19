using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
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
                item.Value.Length<=60 && !item.Value.Any(Char.IsControl),invalid);
        // Only fill empty settings. Existing choices on this PC take priority.
        foreach(var item in layout.Names)
            if(!board.Labels.ContainsKey(item.Key))board.Labels.Add(item.Key,item.Value);
        foreach(var item in layout.Positions)
            if(!board.Order.ContainsKey(item.Key))board.Order.Add(item.Key,item.Value);
        return layout.Positions.Count;
    }
}

partial class Desk {
    int ApplyLayout(string path) {
        var names=new Dictionary<string,string>(board.Labels);
        var order=new Dictionary<string,int>(board.Order);
        int count=ProfileLayout.Merge(board,File.ReadAllText(path));
        try { board.Save(); }
        catch { board.Labels=names;board.Order=order;throw; }
        Render();
        return count;
    }

    void TransferLayout(bool export,TextBlock message) {
        FileDialog picker = export ? (FileDialog)new SaveFileDialog { FileName="accounts.layout.json" }
                                   : new OpenFileDialog();
        picker.Filter="Account layout (*.layout.json)|*.layout.json";
        picker.DefaultExt=".layout.json";
        if(picker.ShowDialog()!=true)return;
        try {
            string path=picker.FileName;
            Data.Check(path.EndsWith(".layout.json",StringComparison.OrdinalIgnoreCase),"Select a .layout.json file.");
            Paths.Plain(path);
            if(export) {
                string json=ProfileLayout.Export(board,cards);
                using(var output=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
                    output.Write(json);
                message.Text="Layout saved. Keep your display names private.";
            } else {
                Data.Check(new FileInfo(path).Length<=2097152,"Layout file is too large.");
                int count=ApplyLayout(path);
                message.Text="Read "+count+" profiles. Sign in to missing accounts with Add account.";
            }
        } catch(DeskError e) { message.Text=e.Message; }
          catch { message.Text=export?"Choose a new filename in a writable folder.":"Could not load or save the layout."; }
    }
}
}
