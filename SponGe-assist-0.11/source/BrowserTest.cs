#if BENCH
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Diagnostics;
partial class Alice {
 public Alice(){}
 Alice(string testProfile){profile=Path.Combine(testProfile,"AliceWindow");Url="about:blank";}
 [DllImport("user32")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32")]static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 delegate bool EnumCallback(IntPtr hwnd,IntPtr data);
 [DllImport("user32")]static extern bool EnumWindows(EnumCallback cb,IntPtr data);
 public static async Task<int> Probe(){
  var a=new Alice(Path.GetFullPath("test-yandex-"+Guid.NewGuid().ToString("N")));
  var before=GetForegroundWindow();
  bool visible=false;
  try{
   var start=a.Start();
   var proc=a.browser!;
   Console.WriteLine("Pid "+proc.Id);
   for(int i=0;i<200;i++){
    EnumWindows((h,_)=>{if(IsWindowVisible(h)&&!IsIconic(h)){GetWindowThreadProcessId(h,out var pid);if(pid==proc.Id)visible=true;}return true;},IntPtr.Zero);
    await Task.Delay(25);
    if(start.IsCompleted&&i>90)break;
   }
   Console.WriteLine($"Visible: {visible}, focus unchanged: {before==GetForegroundWindow()}, exit: {(proc.HasExited?proc.ExitCode:-1)}, port file: {File.Exists(Path.Combine(a.profile,"DevToolsActivePort"))}");
   await start;
   Console.WriteLine(await a.Call("Runtime.evaluate",new{expression="document.title='SponGe test'; document.title+' '+innerWidth+' '+innerHeight",returnByValue=true},CancellationToken.None));
   return visible||before!=GetForegroundWindow()?1:0;
  }catch(Exception e){Console.WriteLine(e.Message);return 1;}
  finally{
   a.Dispose();
  }
 }
}
#endif
