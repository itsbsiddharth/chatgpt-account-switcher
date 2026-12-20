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
  var s=new Service();var t=Stopwatch.StartNew();
  var ids=Paths.Slots();var unique=new System.Collections.Generic.HashSet<string>();
  int identity=0,usage=0,missing=0,unknown=0,expired=0;
  foreach(int i in ids){
    var a=s.Read(i,CancellationToken.None);
    if(a.IdentityReady&&unique.Add(a.Key))identity++;
    if(a.Ready&&a.Short.Remaining.HasValue&&a.Week.Remaining.HasValue)usage++;
    if(Client.ClientIssue(a.Problem))missing++;
    if(Client.LoginRequired(a.Problem))expired++;
    if(a.Ready&&!a.Allowed.HasValue)unknown++;
  }
  Console.WriteLine("Profiles {0}, unique verified {1}, both meters {2}, client issues {3}, sign-in required {4}, unknown allowance {5}, total {6} ms",
      ids.Length,identity,usage,missing,expired,unknown,t.ElapsedMilliseconds);
  if(identity!=ids.Length||usage!=ids.Length)throw new DeskError("Some profiles need attention.");
  if(Environment.GetCommandLineArgs().Contains("--meters-only"))return;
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
