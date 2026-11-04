using System;
using System.IO;
using System.Threading;
using InfiniteWorld.Admin.Core;
class Program
{
 static int assertions;
 static void Check(bool condition,string label){assertions++;if(!condition)throw new Exception(label);}
 static void Reject(Action action,string label){bool rejected=false;try{action();}catch{rejected=true;}Check(rejected,label);}
 static Command Request(string instance){long now=AdminSecurity.NowMs;return new Command{Id=Guid.NewGuid().ToString("N"),Instance=instance,IssuedUtcMs=now,ExpiresUtcMs=now+15000,Actor="admin",Action="set_permission",Target="Steam_76561198000000000",PermissionLevel=0,Confirmed=true};}
 static int Main()
 {
  string root=Path.Combine(Path.GetTempPath(),"iwe-admin-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try
  {
   byte[] key=AdminSecurity.Key(root);string instance=Guid.NewGuid().ToString("N");var c=Request(instance);
   AdminPolicy.Validate(c,instance,AdminSecurity.NowMs);Check(true,"valid native request");
   var copy=AdminSecurity.Verify<Command>(AdminSecurity.Sign(c,key),key);Check(copy.Target==c.Target,"JSON/HMAC roundtrip");
   byte[] wrong=(byte[])key.Clone();wrong[0]^=1;Reject(()=>AdminSecurity.Verify<Command>(AdminSecurity.Sign(c,key),wrong),"HMAC mismatch");
   Reject(()=>AdminPolicy.Validate(c,"wrong",AdminSecurity.NowMs),"restart replay");
   c.Confirmed=false;Reject(()=>AdminPolicy.Validate(c,instance,AdminSecurity.NowMs),"confirmation");c.Confirmed=true;
   c.Target="Steam_123;shutdown";Reject(()=>AdminPolicy.Validate(c,instance,AdminSecurity.NowMs),"injection");c.Target="Steam_76561198000000000";
   c.PermissionLevel=-1;Reject(()=>AdminPolicy.Validate(c,instance,AdminSecurity.NowMs),"negative permissions");c.PermissionLevel=1001;Reject(()=>AdminPolicy.Validate(c,instance,AdminSecurity.NowMs),"permission range");c.PermissionLevel=1000;
   c.ExpiresUtcMs=0;Reject(()=>AdminPolicy.Validate(c,instance,AdminSecurity.NowMs),"expired request");c=Request(instance);
   var player=new Player{GlobalX=long.MaxValue.ToString(),GlobalZ=long.MinValue.ToString()};var round=AdminJson.Decode<Player>(AdminJson.Encode(player));Check(round.GlobalX==player.GlobalX&&round.GlobalZ==player.GlobalZ,"exact Int64 strings");
   string xml=Path.Combine(root,"serveradmin.xml");File.WriteAllText(xml,"<adminTools><users><user platform=\"Steam\" userid=\"123\" permission_level=\"0\"/></users></adminTools>");
   Check(SavedPermissionVerifier.Check(xml,new[]{new PermissionExpectation{Platform="Steam",UserId="123",Level=0}}),"saved native entry");
   Check(!SavedPermissionVerifier.Check(xml,new[]{new PermissionExpectation{Platform="Steam",UserId="123",Level=null}}),"revoke not yet persisted");
   File.WriteAllText(xml,"<adminTools><users/></adminTools>");Check(SavedPermissionVerifier.Check(xml,new[]{new PermissionExpectation{Platform="Steam",UserId="123",Level=null}}),"entry removed");
   File.WriteAllText(xml,"<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><adminTools>&x;</adminTools>");Reject(()=>SavedPermissionVerifier.Check(xml,new PermissionExpectation[0]),"DTD prohibited");
   using(var mailbox=new AdminMailbox(root,instance))
   {
    mailbox.Publish(new Snapshot{Schema=1,Instance=instance,UtcMs=AdminSecurity.NowMs,Online=true});
    AdminSecurity.AtomicWrite(Path.Combine(root,"request-"+c.Id+".json"),AdminSecurity.Sign(c,key));
    DateTime until=DateTime.UtcNow.AddSeconds(4);while(mailbox.Pending==0&&DateTime.UtcNow<until)Thread.Sleep(20);
    Check(mailbox.Pending==1,"worker queued command");int thread=Thread.CurrentThread.ManagedThreadId,executed=0;
    Check(mailbox.Pump(command=>{Check(Thread.CurrentThread.ManagedThreadId==thread,"main-thread dispatcher");executed++;return new CommandResult{Success=true,Status="simulated"};})==1,"one dispatch");
    Check(executed==1,"exactly one action");
    string result=Path.Combine(root,"result-"+c.Id+".json");until=DateTime.UtcNow.AddSeconds(4);while(!File.Exists(result)&&DateTime.UtcNow<until)Thread.Sleep(20);
    Check(AdminSecurity.Verify<CommandResult>(File.ReadAllBytes(result),key).Success,"signed reply");
    AdminSecurity.AtomicWrite(Path.Combine(root,"request-"+c.Id+".json"),AdminSecurity.Sign(c,key));Thread.Sleep(300);Check(mailbox.Pending==0,"replay blocked");Check(mailbox.InvalidCommands>0,"invalid counted");
    var snapshot=AdminSecurity.Verify<Snapshot>(File.ReadAllBytes(Path.Combine(root,"snapshot.json")),key);Check(snapshot.Instance==instance,"atomic snapshot");
    for(int i=0;i<36;i++){var pending=Request(instance);AdminSecurity.AtomicWrite(Path.Combine(root,"request-"+pending.Id+".json"),AdminSecurity.Sign(pending,key));}
    until=DateTime.UtcNow.AddSeconds(4);while(mailbox.Pending<32&&DateTime.UtcNow<until)Thread.Sleep(20);
    Check(mailbox.Pending==32,"bounded incoming queue");
    Check(mailbox.Pump(command=>new CommandResult{Success=true,Status="simulated"})==2,"bounded main-thread work");
   }
   Console.WriteLine("Admin protocol: "+assertions+" assertions passed (simulated transport, no native permissions).");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{Directory.Delete(root,true);}
 }
}
