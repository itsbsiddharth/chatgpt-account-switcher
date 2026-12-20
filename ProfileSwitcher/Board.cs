using System;
using System.Linq;
using System.Threading;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Globalization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AccountDesk {
class PointSample {
 public long Time; public int? Five,Week;
}
class ProviderState {
 public Account Last;public string Issue="",Display="",Detail="",Stats=""; public long LastStats,Next,Stamp,Attempt,SessionStartAttempt;public int Failures;public bool Verified;
 public long TurnCompleted;
 public List<PointSample> Trend=new List<PointSample>();
}
class Board {
 public Dictionary<string,ProviderState> Items=new Dictionary<string,ProviderState>();
 public Dictionary<string,string> Labels=new Dictionary<string,string>();
 public Dictionary<string,string> ToConnect=new Dictionary<string,string>();
 public Dictionary<string,int> Order=new Dictionary<string,int>();
 public string Shortcut="U"; public bool ResetAlerts, Notifications=true,FullEmail=false,ShowResets=false,LocalTimes=false;
 public int Threshold=15;
 public string Pending="",Former="";
 public static string FileName{get{return Path.Combine(Paths.Root,"profiles-v4.bin");}}
 public static string Key(int slot){return "codex."+slot;}
 public ProviderState State(string k){ProviderState s;if(!Items.TryGetValue(k,out s))Items[k]=s=new ProviderState();return s;}
 public ProviderState For(Account a){return State(Key(a.Slot));}
 public string Label(Account a){string v;return a.Known && Labels.TryGetValue(a.Key,out v)&&!String.IsNullOrWhiteSpace(v)?v:a.Name;}
 public int Rank(Account a){int n;return a.Known&&Order.TryGetValue(a.Key,out n)?n:9999;}
 public static string ReadPrivate(string path){
  Paths.Plain(path);if(new FileInfo(path).Length>8000000)throw new IOException();
  return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
 }
 static JavaScriptSerializer JS(){return new JavaScriptSerializer{MaxJsonLength=8000000};}
 public static Board Load(out bool failed){
  failed=false;
  foreach(string path in new[]{FileName,FileName+".previous",Path.Combine(Paths.Root,"desk-v2.bin")}){
   if(!File.Exists(path))continue;
   try{
    var b=JS().Deserialize<Board>(ReadPrivate(path));
    if(b==null||b.Items==null||b.Order==null||b.Labels==null||b.Items.Values.Any(v=>v==null||v.Trend==null))throw new IOException();
    if(b.ToConnect==null)b.ToConnect=new Dictionary<string,string>();
    foreach(var key in b.Items.Keys.Where(k=>!k.StartsWith("codex.",StringComparison.Ordinal)).ToArray())b.Items.Remove(key);
    // Startup shows historical readings while the new client checks each
    // profile. Cached errors should never prompt someone to replace a login.
    foreach(var v in b.Items.Values){
        v.Verified=false;v.Next=0;v.Issue="";
        if(v.Last!=null){v.Last.Compatible=false;v.Last.Problem="";}
    }
    return b;
   }catch{failed=true;try{File.Move(path,path+"."+Guid.NewGuid().ToString("N")+".bad");}catch{}}
  }
  return new Board();
 }
 public void Save(){
  var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(JS().Serialize(this)),null,DataProtectionScope.CurrentUser);
  string tmp=FileName+".write";Paths.Plain(tmp);Paths.Plain(FileName);Paths.Plain(FileName+".previous");
  File.WriteAllBytes(tmp,bytes);if(File.Exists(FileName))File.Replace(tmp,FileName,FileName+".previous");else File.Move(tmp,FileName);
 }
 public void Exchanged(int i,long primary,long saved){
  var previous=State(Key(0));var selected=State(Key(i));
  Items[Key(0)]=selected;Items[Key(i)]=previous;
  previous.Stamp=saved;selected.Stamp=primary;
  if(previous.Last!=null)previous.Last.Slot=i;
  if(selected.Last!=null)selected.Last.Slot=0;
  previous.Verified=selected.Verified=false;
  previous.Next=selected.Next=0;
 }
 public static long Changed(int i){string path=Paths.Auth(i);return File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks:0;}
 public static string Bucket(string id, Map bucket){
  if(bucket==null)return id+"   ·   no reading";
  var parts=new List<string>();foreach(var m in new[]{bucket.M("primary"),bucket.M("secondary")}){
    if(m==null||m.N("usedPercent")==null||m.N("usedPercent")<0||m.N("usedPercent")>100)continue;
    long duration=m.N("windowDurationMins")??0;string d=duration==300?"5h":duration==10080?"Week":duration>0?duration+" min":"Window";
    long? stamp=m.N("resetsAt");parts.Add(d+"   "+(100-m.N("usedPercent").Value)+"% left"+(stamp>0&&stamp<253402214400L?"   ·   "+Data.Date(stamp):""));
  }
  return (bucket.S("limitName")!=""?bucket.S("limitName"):id)+"   "+String.Join("  /  ",parts);
 }
 public static long Delay(int failures){return Math.Min(3600,30L<<Math.Min(7,Math.Max(0,failures-1)));}
 public static bool Due(Meter m,long t){return m!=null&&m.Reset.HasValue&&m.Reset<=t;}
 public static bool Fresh(ProviderState s,long now){
  return s!=null&&s.Verified&&s.Last!=null&&s.Last.Loaded&&s.Issue==""&&s.Last.Checked<=now+10&&now-s.Last.Checked<=900&&!Due(s.Last.Short,now)&&!Due(s.Last.Week,now);
 }
 // A completed request and a quota change are separate observations.
 public static string TurnEvidence(ProviderState s,long now){
  if(s.TurnCompleted<=0||now<s.TurnCompleted||now-s.TurnCompleted>=120)return "";
  if(!Fresh(s,now)||s.Last.Checked<=s.TurnCompleted)return "Request completed. Waiting for fresh usage.";
  var m=s.Last.Short;
  if(m.Remaining<100&&m.Reset>now)return "Request completed. Usage recorded.";
  if(m.Remaining==100&&RunningReset(s.Last,now))
      return "Request completed. Codex reports a reset at "+Data.Date(m.Reset)+".";
  return "Request completed. No usage change reported yet.";
 }
 static bool RunningReset(Account a,long now){
  return a.Short.Reset>now&&a.Short.Reset-a.Checked<17999;
 }
 public void FocusReadings(IEnumerable<int> slots,long now,bool manual=false){
  foreach(int slot in slots){
   var state=State(Key(slot));
   if(state.Failures!=0)continue;
   // A manual refresh shortens the wait for parked profiles, but never
   // overrides a failed check's backoff or duplicates a recent reading.
   if(now-state.Attempt>=(slot==0?3:manual?10:60))state.Next=0;
   else if(state.Last!=null)state.Next=Math.Min(state.Next,NextSuccess(state.Last,true,state.Attempt));
  }
 }
 public IEnumerable<int> DueReadings(IEnumerable<int> slots,long now){
  // Keep one reader at a time. Refresh a just-used profile before routine
  // background work, then serve the oldest outstanding readings first.
  return slots.Where(i=>State(Key(i)).Next<=now)
    .OrderBy(i=>i==0?0:State(Key(i)).TurnCompleted>State(Key(i)).Attempt?1:2)
    .ThenBy(i=>State(Key(i)).Attempt).Take(3);
 }
 public static long NextSuccess(Account a,bool visible,long now){
  long delay=a.Slot==0?(visible?5:50):(visible?120:360);
  foreach(var m in new[]{a.Short,a.Week}){
    if(m.Remaining<=10)delay=Math.Min(delay,a.Slot==0?12:120);
    if(m.Reset.HasValue){
        long near=m.Reset.Value+2-now;
        delay=Math.Min(delay,near>0?near:(a.Slot==0?8:30));
    }
  }
  return now+delay;
 }
 public static string Transition(Meter before,Meter after,int threshold,bool lows,bool resets,long checkedAt){
  if(before.Remaining==null||after.Remaining==null)return "";
  if(lows && before.Remaining>threshold&&after.Remaining<=threshold)return after.Remaining+"% left";
  if(resets && before.Reset<=checkedAt&&after.Reset>before.Reset&&after.Remaining>before.Remaining)return "refill observed";
  return "";
 }
 public void Fail(ProviderState s,string error,long now){
  s.Issue=error;s.Verified=false;s.Attempt=now;s.Failures=Math.Min(9,s.Failures+1);s.Next=now+Delay(s.Failures);
 }
 public static void Clear(ProviderState s){
  s.TurnCompleted=s.SessionStartAttempt=0;
  s.Verified=false;s.Last=null;s.Failures=0;s.Next=0;s.Attempt=0;s.Trend.Clear();s.Issue="";s.Stats="";s.LastStats=0;
 }
 public static void RecheckIdentity(ProviderState s,long newStamp){
  s.Verified=false;s.Next=0;s.Attempt=0;s.Failures=0;s.Stamp=newStamp;
  s.Issue="Profile changed. Checking identity.";
  // Keep the last observation visibly historical until the RPC confirms
  // whether the sign-in belongs to the same owner.
 }
 public string Accept(string k,Account a,bool focused,long stamp,long now){
  var s=State(k);var old=s.Last;
  if(old!=null&&!a.Known&&a.Problem!=""&&stamp==s.Stamp){
   Fail(s,a.Problem,now);
   return "";
  }
  if(old!=null&&(old.Key!=a.Key || !a.Known)){Clear(s);old=null;}
  s.Stamp=stamp;
  if(!a.Loaded||!a.Known||a.Checked<=0||a.Checked>now+10){
   if(old==null)s.Last=a;
   Fail(s,String.IsNullOrEmpty(a.Problem)?"No verified reading":a.Problem,now);return "";
  }
  if(old!=null && a.Checked<old.Checked && old.Checked<=now+10)return "";
  string note="";
  if(old!=null&&old.Loaded&&old.Key==a.Key&&old.Checked<a.Checked&&now-old.Checked<86400){
   var x=Transition(old.Short,a.Short,Threshold,Notifications,ResetAlerts,a.Checked);
   var y=Transition(old.Week,a.Week,Threshold,Notifications,false,a.Checked);
   if(x!="")note="5-hour · "+x;
   if(y!="")note+=(note!=""?"   /   ":"")+"Weekly · "+y;
  }
  ToConnect.Remove(a.Key);
  s.Last=a;s.Next=NextSuccess(a,focused,now);s.Attempt=now;s.Verified=true;s.Issue="";s.Failures=0;
  // An initial read in the completion second can still be pre-turn data.
  // Allow one follow-up for a rounded 100% reading, never another prompt.
  if(s.TurnCompleted>0&&now>=s.TurnCompleted&&now-s.TurnCompleted<12&&
     (a.Checked<=s.TurnCompleted||(a.Short.Remaining==100&&!RunningReset(a,now))))
      s.Next=Math.Min(s.Next,s.TurnCompleted+12);
  var last=s.Trend.LastOrDefault();
  if(last==null||last.Time/900!=a.Checked/900||last.Five!=a.Short.Remaining||last.Week!=a.Week.Remaining)
   s.Trend.Add(new PointSample{Five=a.Short.Remaining,Week=a.Week.Remaining,Time=a.Checked});
  s.Trend.RemoveAll(x=>x.Time<now-7*86400);
  if(s.Trend.Count>280)s.Trend.RemoveRange(0,s.Trend.Count-280);
  return note;
 }
}
}
