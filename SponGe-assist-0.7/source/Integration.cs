#if INTEGRATION
using System;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

// Local browser protocol stub. No user account, browser or microphone.
partial class Alice {
 Alice(string dir,bool fake){profile=Path.Combine(dir,"AliceWindow");Directory.CreateDirectory(profile);}
 public Alice(){}
 public static async Task<int> TestConnection(){
  using var timer=new CancellationTokenSource(50000);
  var ct=timer.Token;
  var builder=WebApplication.CreateBuilder();
  builder.Logging.ClearProviders();
  builder.WebHost.ConfigureKestrel(k=>k.Listen(IPAddress.Loopback,0));
  await using var mock=builder.Build();
  string browserPath="/devtools/browser/sponge-test";
  int navigations=0,questions=0,reads=0,closes=0,pages=0,minimized=0,inserts=0,waiting=2;
  bool empty=true,login=false,pressed=false,focused=false,locked=false;
  string launchMarker="";
  string staged="";
  string mode="normal";
  mock.UseWebSockets();
  mock.MapGet("/json/version",(HttpContext h)=>Results.Json(new{webSocketDebuggerUrl="ws://"+h.Request.Host+browserPath}));
  mock.MapGet("/devtools/{type}/{id}",async (HttpContext h)=>{
   using var socket=await h.WebSockets.AcceptWebSocketAsync();
   var bytes=new byte[128*1024];
   string? page=null,sid=null;
   bool windowMinimized=false;
   try{while(!ct.IsCancellationRequested&&socket.State==WebSocketState.Open){
    var r=await socket.ReceiveAsync(bytes.AsMemory(),ct);
    if(r.MessageType!=WebSocketMessageType.Text)break;
    var packet=JsonSerializer.Deserialize<JsonElement>(bytes.AsSpan(0,r.Count));
    var method=packet.GetProperty("method").GetString();
    var args=packet.GetProperty("params");
    bool scoped=packet.TryGetProperty("sessionId",out var field);
    if(h.Request.Path!=browserPath)throw new Exception("wrong socket");
    if((method is "Runtime.evaluate" or "Page.navigate" or "Emulation.setFocusEmulationEnabled" or "Input.insertText" or "Input.dispatchMouseEvent")&&(!scoped||sid==null||field.GetString()!=sid))throw new Exception("not our session");
    object result=new{};
    if(method=="Target.getTargets"){
     page="marked";
     result=new{targetInfos=new[]{new{type="page",url="https://alice.yandex.ru/",targetId="not-ours"},new{type="page",url=launchMarker,targetId=page}}};
    }else if(method=="Target.createTarget"){
     if(scoped||args.GetProperty("url").GetString()!="about:blank"||!args.GetProperty("newWindow").GetBoolean()||!args.GetProperty("background").GetBoolean()||args.GetProperty("windowState").GetString()!="minimized")throw new Exception("tab activation");
     page="sponge-"+(++pages);result=new{targetId=page};
    }else if(method=="Browser.getWindowForTarget"){
     if(scoped||args.GetProperty("targetId").GetString()!=page)throw new Exception("wrong window");
     result=new{windowId=9,bounds=new{windowState=windowMinimized?"minimized":"normal"}};
    }else if(method=="Browser.setWindowBounds"){
     if(scoped||args.GetProperty("windowId").GetInt32()!=9||args.GetProperty("bounds").GetProperty("windowState").GetString()!="minimized")throw new Exception("unexpected action");
     minimized++;windowMinimized=true;
    }else if(method=="Target.attachToTarget"){
     if(page==null||scoped||args.GetProperty("targetId").GetString()!=page||!args.GetProperty("flatten").GetBoolean())throw new Exception("wrong tab");
     sid="session-"+page;result=new{sessionId=sid};
    }else if(method=="Emulation.setFocusEmulationEnabled"){
     if(!args.GetProperty("enabled").GetBoolean())throw new Exception("focus");
    }else if(method=="Input.insertText"){
     if(!focused)throw new Exception("missing focus");
     inserts++;staged=args.GetProperty("text").GetString()!;
     if(!staged.Contains("Вопрос: "))throw new Exception("prompt");
     if(inserts==1)staged=""; // a late re-render discarded our input
    }else if(method=="Input.dispatchMouseEvent"){
     if(staged==""||locked||args.GetProperty("x").GetDouble()!=27.5||args.GetProperty("y").GetDouble()!=4||args.GetProperty("button").GetString()!="left")throw new Exception("invalid click");
     if(!pressed&&args.GetProperty("type").GetString()=="mousePressed")pressed=true;
     else if(pressed&&args.GetProperty("type").GetString()=="mouseReleased"){
      pressed=false;staged="";questions++;reads=0;empty=false;focused=false;
     }else throw new Exception("duplicate");
    }else if(method=="Page.navigate"){
     if(args.GetProperty("url").GetString()!="https://alice.yandex.ru/")throw new Exception("URL");
     navigations++;empty=true;
    }else if(method=="Browser.close"){closes++;}
    else if(method=="Runtime.evaluate"){
     var expression=args.GetProperty("expression").GetString()!;
     string value;
     if(expression.Contains(")('ready',"))value=login?"login":waiting-->0?"wait":empty?"empty":"existing";
     else if(expression.Contains(")('prepare',")||expression.Contains(")('send',")){
      if(locked)value="draft";
      else if(waiting==-2){waiting--;value="disabled";}
      else if(staged==""){focused=true;value="insert";}
      else if(!expression.Contains(JsonSerializer.Serialize(staged))){focused=true;value="insert";}
      else value=expression.Contains(")('send',")?"go:2:27.5:4":"ready";
     }
     else if(expression.Contains(")('read',")){
      if(!expression.EndsWith(",2)"))throw new Exception("turn id");
      reads++;
      value=mode switch{
       "no-ack"=>"#pending","stalled"=>"#received","partial"=>"+Часть","idle"=>"=Готово",
       "problem"=>"failed","captcha"=>"verification","limit"=>"limit","mismatch"=>"#unmatched",
       _=>reads==1?"#working":reads==2?"+Часть":"!Полный ответ"
      };
     }
     else throw new Exception("action");
     result=new{result=new{value}};
    }else throw new Exception("method");
    object response=scoped?new{id=packet.GetProperty("id"),sessionId=sid,result}:new{id=packet.GetProperty("id"),result};
    await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(response).AsMemory(),WebSocketMessageType.Text,true,ct);
   }}catch(WebSocketException){}
  });
  await mock.StartAsync(ct);
  var dir=Directory.CreateTempSubdirectory("SponGe-loopback");
  try{
   var a=new Alice(dir.FullName,true);
   var options=a.Options(false);
   if(options.WindowStyle!=ProcessWindowStyle.Minimized||!options.ArgumentList.Contains("--start-minimized")||options.ArgumentList.Any(x=>x.StartsWith("--headless"))||options.ArgumentList.Last()!=a.marker)throw new Exception("minimized launch");
   if(a.Options(true).ArgumentList.Any(x=>x.StartsWith("--remote-debugging")))throw new Exception("login flags");
   var port=new Uri(mock.Urls.Single()).Port;
   var address="ws://127.0.0.1:"+port+browserPath;
   File.WriteAllText(a.PortFile,port+"\n/devtools/browser/wrong");
   if(await a.Endpoint()!=null)throw new Exception("stale port");
   // A previous dedicated process is still alive.
   File.WriteAllText(a.PortFile,port+"\n"+browserPath);
   await a.Start(ct);
   if(!a.Shared||pages!=1||minimized!=1||waiting>=0||questions!=0)throw new Exception("minimized window");
   string answers="";
   for(int i=1;i<=3;i++){
    if(i==2){await a.Start(ct);await a.Start(ct);}
    if(i==3)a.Reset();
    await a.Ask("Тест "+i,reply=>answers+=reply,ct);
    if(navigations!=(i==3?2:1)||questions!=i||pages!=1||answers!="ЧастьПолный ответ")throw new Exception("dialog "+i);
    answers="";
   }
   if(inserts!=4||pressed||questions!=3)throw new Exception("text retry caused duplicate submission");
   locked=true;
   try{await a.Ask("Тест",_=>{},ct);throw new Exception("foreign draft");}catch(Exception e)when(e.Message.Contains("черновик")){}
   locked=false;a.Dispose();
   Console.WriteLine("OK. Minimized Yandex, late render, 3 questions, follow-up, reset, streamed answer, unrelated draft preserved.");
   var b=new Alice(dir.FullName,true);
   login=true;
   try{await b.Start(ct);throw new Exception("login ignored");}catch(Exception ex)when(ex.Message.Contains("Войти")){}
   if(b.Connected||questions!=3)throw new Exception("false ready");
   login=false;b.Dispose();
   var own=new Alice(dir.FullName,true);
   launchMarker=own.marker;
   await own.OpenPage(address,true,ct);await own.Navigate(ct);await own.WaitForChat(ct);
   if(!own.Connected||pages!=2||minimized!=3||closes!=0)throw new Exception("fresh page");
   Console.WriteLine("OK. Login required, own launch marker, other chat untouched.");
   own.firstMs=1100;own.stallMs=530;own.stableMs=300;own.confirmMs=490;
   async Task Failure(string test,string expected,bool partial=false){
    mode=test;int before=questions;string received="";
    var duration=Stopwatch.StartNew();
    try{await own.Ask("Тест",x=>received=x,ct);throw new Exception("unexpected success: "+test);}
    catch(Exception ex) when(ex.Message.Contains(expected)){}
    if(duration.ElapsedMilliseconds>2600||questions!=before+1||received!=(partial?"Часть":""))throw new Exception("deadline, duplicate or wrong body: "+test);
    Console.WriteLine($"OK {test}, {duration.ElapsedMilliseconds} ms");
   }
   await Failure("no-ack","не появился");
   await Failure("mismatch","другой текст");
   await Failure("stalled","не удалось получить");
   await Failure("partial","перестал обновляться",true);
   await Failure("problem","показала ошибку");
   await Failure("captcha","проверку");
   await Failure("limit","лимите");
   mode="idle";answers="";
   await own.Ask("Тест",s=>answers+=s,ct);
   if(answers!="Готово")throw new Exception("stable text fallback");
   mode="stalled";
   using var cancel=new CancellationTokenSource(345);
   try{await own.Ask("Тест",s=>{},cancel.Token);throw new Exception("cancellation");}
   catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
   mode="normal";answers="";
   await own.Ask("Проверка после отмены",s=>answers+=s,ct);
   if(answers!="ЧастьПолный ответ")throw new Exception("request after cancellation");
   Console.WriteLine("OK. Stable answer without marker, cancellation, next question.");
   own.Dispose();
   int previous=questions;
   await Panel.CheckRequestWindow(new Alice(dir.FullName,true),ct);
   if(questions!=previous+1||closes!=0)throw new Exception("button resubmitted or closed another instance");
   Console.WriteLine("OK. Main button -> browser stub -> separate WPF answer -> voice close. Focus unchanged.");
   return 0;
  }finally{await mock.StopAsync();dir.Delete(true);}
 }
}
public partial class Panel {
 Panel(Alice mock):this(true){alice.Dispose();alice=mock;}
 internal static Task CheckRequestWindow(Alice mock,CancellationToken ct){
  var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var thread=new Thread(()=>{
   try{
    var before=GetForegroundWindow();
    var app=new System.Windows.Application();
    var panel=new Panel(mock);
    panel.ContentRendered+=async (_,_)=>{
     try{
      var actions=(System.Windows.Controls.StackPanel)panel.body.Children[2];
      var button=(System.Windows.Controls.Button)actions.Children[0];
      if(!Equals(button.Content,"Спросить у Алисы"))throw new Exception("live button label");
      button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
      for(int i=0;i<200&&panel.request!=null;i++)await Task.Delay(45,ct);
      if(panel.request!=null||panel.count!=1||panel.demo||panel.latest!="Полный ответ"||!panel.answerVisible||
       panel.viewer is not {IsVisible:true,ShowActivated:false,Topmost:true})throw new Exception("delivery to WPF: "+panel.status.Text);
      panel.Heard("закрыть",true);
      if(panel.viewer.IsVisible||!panel.IsVisible||before!=GetForegroundWindow())throw new Exception("foreground or close");
     }catch(Exception e){done.TrySetException(e);}
     finally{panel.Close();}
    };
    app.Run(panel);
    done.TrySetResult();
   }catch(Exception e){done.TrySetException(e);}
  }){IsBackground=true};
  thread.SetApartmentState(ApartmentState.STA);
  thread.Start();
  return done.Task.WaitAsync(ct);
 }
}
#endif
