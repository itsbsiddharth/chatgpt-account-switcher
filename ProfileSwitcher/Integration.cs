#if LIVE
using System;
using System.Diagnostics;
using System.Threading;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using System.Windows;
using System.Windows.Threading;
namespace AccountDesk {
partial class Desk {
 public static void CheckLive(){
  var s=new Service();var data=new Board();var t=Stopwatch.StartNew();
  var ids=Paths.Slots();var unique=new System.Collections.Generic.HashSet<string>();
  foreach(int i in ids){
    var start=Stopwatch.StartNew();
    var a=s.Read(i,CancellationToken.None,true,true);
    Console.WriteLine("Slot "+i+" read="+a.Loaded+" verified="+a.Ready+" stats="+(a.TokenReport.Length>0)+" elapsedMs="+start.ElapsedMilliseconds);
    if(!a.Ready||!unique.Add(a.Key))throw new Exception("identity or status issue");
    data.Accept(Board.Key(i),a,true,Board.Changed(i),Data.Now);
    data.For(a).Stats=a.TokenReport;data.For(a).LastStats=Data.Now;
  }
  Console.WriteLine("All profiles including stats ms="+t.ElapsedMilliseconds);
  foreach(int i in ids){
    var pi=IsolatedCli(s.Exe,i,Paths.Sandbox);pi.Arguments+=" login status";pi.RedirectStandardOutput=true;pi.RedirectStandardError=true;pi.CreateNoWindow=true;
    var start=Stopwatch.StartNew();
    using(var proc=Process.Start(pi)){
       proc.BeginErrorReadLine();proc.BeginOutputReadLine();
       Console.WriteLine("signed-in CLI probe "+i+" pass="+(proc.WaitForExit(7000)&&proc.ExitCode==0)+" ms="+start.ElapsedMilliseconds);
    }
  }
 }
}
static class LiveValidation {
 [STAThread] public static void Main(){
   try{Desk.CheckLive();}catch(Exception e){Console.WriteLine(Data.Note(e));Environment.ExitCode=1;}
 }
}
}
#endif
