using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

partial class Alice {
 public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SponGeAssist");
 readonly string Url="https://alice.yandex.ru/";
 readonly string profile=Path.Combine(Root,"AliceWindow");
 readonly string marker="about:blank#sponge-"+Guid.NewGuid().ToString("N");
 string? pageId,pageEndpoint;
 bool resumed;
 readonly HttpClient http=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,AutomaticDecompression=System.Net.DecompressionMethods.All}){Timeout=TimeSpan.FromSeconds(3)};
 readonly string script=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("SponGe.alice.js")!).ReadToEnd();
 ClientWebSocket ws=new();
 int seq;
 bool fresh=true,resetRequested;
 string? session;
 bool disposed,ready;
 string? ownedEndpoint;
 Process? browser,loginWindow;
 string PortFile=>Path.Combine(profile,"DevToolsActivePort");
 public bool Connected=>ready&&ws.State==WebSocketState.Open;
 public bool Shared=>Connected&&ownedEndpoint==null;
 public void Reset(){fresh=true;resetRequested=true;}
 void Disconnect(){
  ready=false;session=null;ws.Dispose();
 }
 public void Dispose(){
  disposed=true;
  Disconnect();
  if(ownedEndpoint!=null)try{Task.Run(StopOwned).Wait(2400);}catch{}
  http.Dispose();browser?.Dispose();loginWindow?.Dispose();
 }
 // Read only SponGe's own profiles and check the complete live browser ID.
 string? RecordedEndpoint(){
  try{
   var lines=File.ReadAllLines(PortFile);
   if(lines.Length<2||!int.TryParse(lines[0],out int p)||p is <=0 or >65535||
    !System.Text.RegularExpressions.Regex.IsMatch(lines[1],@"^/devtools/browser/[A-Za-z0-9_-]+$"))return null;
   return $"ws://127.0.0.1:{p}"+lines[1];
  }catch{return null;}
 }
 async Task<string?> Endpoint(CancellationToken ct=default){
  try{
   var address=RecordedEndpoint();
   if(address==null)return null;
   int p=new Uri(address).Port;
   var version=JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync($"http://127.0.0.1:{p}/json/version",ct).ConfigureAwait(false));
   return version.GetProperty("webSocketDebuggerUrl").GetString()==address?address:null;
  }catch{return null;}
 }
 async Task StopOwned(){
  string? endpoint=ownedEndpoint;
  if(endpoint==null||browser is not {HasExited:false} proc||await Endpoint().ConfigureAwait(false)!=endpoint)return;
  using var timer=new CancellationTokenSource(1800);
  using var close=new ClientWebSocket();close.Options.Proxy=null;
  try{
   await close.ConnectAsync(new Uri(endpoint),timer.Token).ConfigureAwait(false);
   var data=JsonSerializer.SerializeToUtf8Bytes(new{id=1,method="Browser.close",@params=new{}});
   await close.SendAsync(data.AsMemory(),WebSocketMessageType.Text,true,timer.Token).ConfigureAwait(false);
   await close.ReceiveAsync(new byte[512].AsMemory(),timer.Token).ConfigureAwait(false);
  }catch{}
  if(!proc.HasExited)try{await proc.WaitForExitAsync(timer.Token).ConfigureAwait(false);}catch{}
  if(proc.HasExited)ownedEndpoint=null;
 }
 public async Task Login(){
  if(loginWindow is {HasExited:false})throw new Exception("Окно входа уже открыто. Заверши вход в Алису.");
  Disconnect();
  await StopOwned();
  if(disposed)return;
  if(browser is {HasExited:false})throw new Exception("Фоновый браузер ещё завершает работу. Повтори вход через пару секунд.");
  browser?.Dispose();browser=null;ownedEndpoint=null;loginWindow?.Dispose();
  loginWindow=Launch(true);Reset();
  pageId=pageEndpoint=null;
 }

 // Only our dedicated window may be minimized. Never enumerate the
 // user's desktop or select a pre-existing chat by title or by URL.
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
 bool MinimizeStartup(){
  try{
   if(browser is not {HasExited:false} p)return false;
   p.Refresh();
   var h=p.MainWindowHandle;
   if(h==IntPtr.Zero)return false;
   if(IsIconic(h))return true;
   ShowWindowAsync(h,7); // SW_SHOWMINNOACTIVE
  }catch(InvalidOperationException){}
  return false;
 }
 async Task OpenPage(string endpoint,bool launched,CancellationToken ct){
  Disconnect();
  ct.ThrowIfCancellationRequested();
  if(disposed)throw new ObjectDisposedException(nameof(Alice));
  ws=new ClientWebSocket();ws.Options.Proxy=null;
  using var timer=CancellationTokenSource.CreateLinkedTokenSource(ct);
  timer.CancelAfter(7500);
  var token=timer.Token;
  await ws.ConnectAsync(new Uri(endpoint),token);
  string? target=null;
  if(launched||pageEndpoint==endpoint){
   for(int i=0;i<(launched?15:1)&&target==null;i++){
    var list=await Call("Target.getTargets",new{},token);
    foreach(var tab in list.GetProperty("targetInfos").EnumerateArray()){
     if(tab.GetProperty("type").GetString()!="page")continue;
     var id=tab.GetProperty("targetId").GetString();
     if(launched?tab.GetProperty("url").GetString()==marker:pageId==id){target=id;break;}
    }
    if(target==null&&launched){MinimizeStartup();await Task.Delay(100,token);}
   }
  }
  bool startupWindow=launched&&target!=null&&ownedEndpoint==endpoint;
  if(target==null){
   // An interrupted previous session can leave the dedicated browser
   // open. Never take control of any of its existing tabs.
   var page=await Call("Target.createTarget",new{url="about:blank",newWindow=true,background=true,windowState="minimized"},token);
   target=page.GetProperty("targetId").GetString()??throw new IOException("Яндекс не создал окно Алисы.");
  }
  // The target may be exposed before its native window is created.
  for(int attempt=0;;attempt++){
   try{
    var win=await Call("Browser.getWindowForTarget",new{targetId=target},token);
    int windowId=win.GetProperty("windowId").GetInt32();
    if(win.GetProperty("bounds").GetProperty("windowState").GetString()=="minimized")break;
    await Call("Browser.setWindowBounds",new{windowId,bounds=new{windowState="minimized"}},token);
   }catch(IOException) when(attempt<6&&ws.State==WebSocketState.Open){}
   if(startupWindow&&MinimizeStartup())break;
   if(attempt>=6)throw new IOException("Яндекс не свернул окно. Отправка остановлена.");
   await Task.Delay(130,token);
  }
  resumed=pageEndpoint==endpoint&&pageId==target;
  pageId=target;pageEndpoint=endpoint;
  var attached=await Call("Target.attachToTarget",new{targetId=target,flatten=true},token);
  session=attached.GetProperty("sessionId").GetString()??throw new IOException("Не удалось открыть страницу Алисы.");
  // Keep the renderer responsive while the real OS focus stays in the editor.
  await Call("Emulation.setFocusEmulationEnabled",new{enabled=true},token);
 }
 async Task Navigate(CancellationToken ct){
  var result=await Call("Page.navigate",new{url=Url},ct);
  if(result.TryGetProperty("errorText",out var error)&&error.GetString() is {Length:>0} reason)
   throw new IOException("Яндекс не загрузил Алису. "+reason);
 }
 async Task WaitForChat(CancellationToken ct){
  // A socket alone does not mean that the chat input is ready.
  for(int i=0;i<80;i++){
   ct.ThrowIfCancellationRequested();
   string state;
   try{state=await Run("ready","",ct);}
   catch(IOException) when(i<6&&ws.State==WebSocketState.Open){state="wait";}
   if(state=="existing"||state=="empty"){ready=true;return;}
   await Task.Delay(180,ct);
  }
  throw new IOException("Страница открылась, но поле вопроса не появилось. Проверь доступ к Алисе через «Войти».");
 }
 ProcessStartInfo Options(bool login){
  var exe=new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.ProgramFilesX86}
   .Select(d=>Path.Combine(Environment.GetFolderPath(d),@"Yandex\YandexBrowser\Application\browser.exe")).FirstOrDefault(File.Exists);
  if(exe==null)throw new Exception("Установите Яндекс Браузер.");
  var start=new ProcessStartInfo(exe){UseShellExecute=false,WindowStyle=login?ProcessWindowStyle.Normal:ProcessWindowStyle.Minimized};
  foreach(var arg in new[]{"--user-data-dir="+profile,"--no-first-run","--no-default-browser-check","--disable-background-mode","--mute-audio"})start.ArgumentList.Add(arg);
  if(!login)foreach(var arg in new[]{"--start-minimized","--new-window","--remote-debugging-address=127.0.0.1","--remote-debugging-port=0","--disable-background-timer-throttling","--disable-renderer-backgrounding","--disable-backgrounding-occluded-windows","--window-size=1280,920"})start.ArgumentList.Add(arg);
  start.ArgumentList.Add(login?Url:marker);
  return start;
 }
 Process Launch(bool login){
  Directory.CreateDirectory(profile);
  var start=Options(login);
  return Process.Start(start)??throw new Exception("Не удалось запустить Яндекс Браузер.");
 }
 async Task StartLocal(CancellationToken ct){
  if(loginWindow is {HasExited:false})throw new InvalidOperationException("Заверши вход в отдельном окне SponGe и закрой только его. Обычный Яндекс оставь открытым.");
  var prior=RecordedEndpoint();
  if(browser is not {HasExited:false}){
   browser?.Dispose();ownedEndpoint=null;browser=Launch(false);
  }
  for(int i=0;i<160;i++){
   await Task.Delay(100,ct);
   MinimizeStartup();
   if(disposed)throw new ObjectDisposedException(nameof(Alice));
   string? endpoint=await Endpoint(ct);
   if(endpoint!=null){
    if(!browser.HasExited&&prior!=endpoint)ownedEndpoint=endpoint;
    await OpenPage(endpoint,true,ct);
    return;
   }
   if(browser.HasExited&&i>23)break;
  }
  if(browser.HasExited)throw new IOException("Не запустился Яндекс Браузер. Код "+browser.ExitCode+". Проверь установку Яндекс Браузера.");
  throw new IOException("Фоновый Яндекс не ответил за 16 секунд. Нажми «Связать», чтобы повторить.");
 }
 public async Task Start(CancellationToken ct=default){
  using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
  limit.CancelAfter(32000);
  try{await StartCore(limit.Token);}
  catch(OperationCanceledException) when(!ct.IsCancellationRequested){
   throw new TimeoutException("Яндекс не ответил при подключении. Проверь сеть и нажми «Связать».");
  }
 }
 async Task StartCore(CancellationToken ct){
  ct.ThrowIfCancellationRequested();
  if(Connected){
   try{await WaitForChat(ct);return;}
   catch(Exception ex) when(!ct.IsCancellationRequested&&(ex is IOException||ws.State!=WebSocketState.Open)){Disconnect();}
   catch{Disconnect();throw;}
  }
  try{
   var endpoint=await Endpoint(ct);
   ct.ThrowIfCancellationRequested();
   if(disposed)throw new ObjectDisposedException(nameof(Alice));
   if(endpoint==null)await StartLocal(ct);
   else await OpenPage(endpoint,false,ct);
   if(fresh||!resumed)await Navigate(ct);
   resetRequested=false;
   if(Url=="about:blank"){ready=true;return;}
   await WaitForChat(ct);
   if(ownedEndpoint!=null&&!resumed)MinimizeStartup();
  }catch{Disconnect();throw;}
 }
 async Task<JsonElement> Call(string method,object args,CancellationToken cancel){
  using var timer=CancellationTokenSource.CreateLinkedTokenSource(cancel);
  timer.CancelAfter(12000);
  int callId=++seq;
  object packet=session==null?new{id=callId,method,@params=args}:new{id=callId,sessionId=session,method,@params=args};
  var data=JsonSerializer.SerializeToUtf8Bytes(packet);
  await ws.SendAsync(data.AsMemory(),WebSocketMessageType.Text,true,timer.Token);
  var buf=new byte[32768];
  while(true){
   using var stream=new MemoryStream();
   while(true){
    var part=await ws.ReceiveAsync(buf.AsMemory(),timer.Token);
    if(part.MessageType==WebSocketMessageType.Close)throw new IOException("Связь с Алисой потеряна. Нажми «Связать».");
    stream.Write(buf,0,part.Count);if(part.EndOfMessage)break;
   }
   var msg=JsonSerializer.Deserialize<JsonElement>(stream.ToArray());
   if(!msg.TryGetProperty("id",out var id)||id.GetInt32()!=callId)continue;
   if(!msg.TryGetProperty("result",out var result))throw new IOException("Яндекс не выполнил "+method+". Нажми «Связать».");
   if(session!=null&&(!msg.TryGetProperty("sessionId",out var sid)||sid.GetString()!=session))continue;
   return result;
  }
 }
 async Task<string> Run(string action,string prompt,CancellationToken ct,int before=0){
  var expression="("+script+")('"+action+"',"+JsonSerializer.Serialize(prompt)+","+before+")";
  var r=await Call("Runtime.evaluate",new{expression,returnByValue=true},ct);
  if(!r.GetProperty("result").TryGetProperty("value",out var v))throw new Exception("Не удалось прочитать страницу Алисы.");
  var s=v.GetString()!;
  if(s=="login")throw new Exception("Нажми «Войти», чтобы проверить доступ к Алисе.");
  if(s=="failed")throw new IOException("Алиса показала ошибку. Повтори вопрос позже.");
  if(s=="limit")throw new IOException("Алиса сообщила о лимите запросов.");
  if(s=="verification")throw new IOException("Яндекс запрашивает проверку. Нажми «Войти».");
  return s;
 }
 // Native text input is addressed to our attached page only, never to the
 // Windows keyboard or clipboard. Replacing the whole selection is idempotent.
 async Task<(int count,double x,double y)> Prepare(string prompt,CancellationToken ct){
  var time=Stopwatch.StartNew();
  string state="";
  bool prepared=false,refresh=false;
  int inserts=0;
  while(time.ElapsedMilliseconds<8500){
   ct.ThrowIfCancellationRequested();
   state=await Run(prepared?"send":refresh?"refresh":"prepare",prompt,ct);
   refresh=false;
   if(state.StartsWith("go:",StringComparison.Ordinal)){
    var parts=state.Split(':');
    var culture=System.Globalization.CultureInfo.InvariantCulture;
    if(parts.Length==4&&int.TryParse(parts[1],out int count)&&count>=0&&
       double.TryParse(parts[2],culture,out var x)&&double.TryParse(parts[3],culture,out var y)&&
       double.IsFinite(x)&&double.IsFinite(y)&&x>=0&&y>=0)return(count,x,y);
    throw new IOException("Яндекс не показал кнопку отправки.");
   }
   prepared=state=="ready";
   if(state=="draft")throw new IOException("В служебном окне есть другой черновик. Сохрани или убери его в свёрнутом Яндексе.");
   if(state=="insert"){
    if(++inserts>4)break;
    await Call("Input.insertText",new{text=prompt},ct);
   }
   if(state=="button"&&time.ElapsedMilliseconds>1100&&inserts<2)refresh=true;
   // Allow the chat to finish hydration and recheck the full text before clicking.
   await Task.Delay(state=="insert"?300:120,ct);
  }
  throw new IOException(state switch{
   "missing"=>"Поле ввода Алисы не появилось. Проверь страницу в свёрнутом окне Яндекса.",
   "disabled"=>"Алиса пока не принимает вопросы. Дождись завершения ответа.",
   "blocked"=>"Кнопка отправки перекрыта. Проверь уведомление в свёрнутом Яндексе.",
   "unfocused" or "insert"=>"Яндекс не принял текст вопроса. Вопрос сохранён в SponGe.",
   _=>"Текст введён, но Яндекс не включил кнопку отправки. Проверь доступ к Алисе."
  });
 }
 public enum Phase { Connecting, Preparing, Typing, Sending, Sent, Accepted, Writing }
 int firstMs=30000,stallMs=15000,confirmMs=9000,stableMs=2000;
 public async Task Ask(string question,Action<string> display,CancellationToken ct,Action<Phase>? progress=null){
  using var work=CancellationTokenSource.CreateLinkedTokenSource(ct);
  var phase=Phase.Preparing;
  void Report(Phase p){phase=p;progress?.Invoke(p);}
  try{
   if(!Connected)await Start(work.Token);
   work.CancelAfter(20000);
   Report(Phase.Preparing);
   string state=resetRequested?"wait":await Run("ready","",work.Token);
   if(fresh&&(resetRequested||state!="empty")){
    await Navigate(work.Token);
    resetRequested=false;
    state="wait";
   }
   for(int i=0;state!=(fresh?"empty":"existing")&&i<80;i++){
    await Task.Delay(i<14?75:150,work.Token);
    try{state=await Run("ready","",work.Token);}
    catch(IOException) when(fresh&&i<8&&!work.IsCancellationRequested&&ws.State==WebSocketState.Open){state="wait";}
   }
   if(state!=(fresh?"empty":"existing"))throw new Exception(fresh?"Не удалось открыть чат. Проверь сеть или нажми «Войти».":"Предыдущий чат недоступен. Нажми «Новая задача».");
   var prompt="Отвечай кратко на русском. Для перевода дай только перевод, по умолчанию на английский. Для программирования укажи функцию или команду, короткий пример в блоке кода и пояснение. Если язык не указан и не ясен из контекста, используй C++17. Вопрос: "+question;
   prompt=prompt.ReplaceLineEndings("\n");
   Report(Phase.Typing);
   var (before,x,y)=await Prepare(prompt,work.Token);
   work.Token.ThrowIfCancellationRequested();
   Report(Phase.Sending);
   await Call("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},work.Token);
   await Call("Input.dispatchMouseEvent",new{type="mouseReleased",x,y,button="left",buttons=0,clickCount=1},work.Token);
   Report(Phase.Sent);
   var elapsed=Stopwatch.StartNew();
   long changed=0,stable=-1;
   string previous="";
   bool acknowledged=false;
   work.CancelAfter(firstMs);
   while(true){
    await Task.Delay(elapsed.ElapsedMilliseconds<2500?130:240,work.Token);
    var reply=await Run("read",prompt,work.Token,before);
    long now=elapsed.ElapsedMilliseconds;
    bool text=reply.Length>1&&reply[0] is '!' or '+' or '=';
    if(!acknowledged&&(text||reply is "#received" or "#working")){
     acknowledged=true;fresh=false;Report(Phase.Accepted);
    }
    if(!acknowledged&&now>=confirmMs){
     throw new IOException(reply=="#unmatched"?"В чате появился другой текст. Ответ не привязан к вопросу.":"За 9 с вопрос не появился в чате. Проверь связь и вход в Алису.");
    }
    if(text){
     var body=reply[1..];
     if(previous!=body){
      if(previous.Length==0)Report(Phase.Writing);
      previous=body;changed=now;stable=-1;
      display(body);
      work.CancelAfter(stallMs);
     }
     if(reply[0]=='!')return;
     if(reply[0]=='='){
      if(stable<0)stable=now;
      else if(now-stable>=stableMs)return;
     }else stable=-1;
    }else stable=-1;
    if(now>=90000||previous.Length>0&&now-changed>=stallMs)throw new IOException("Получена только часть ответа. Автоматического повтора не будет.");
   }
  }catch(OperationCanceledException) when(!ct.IsCancellationRequested&&work.IsCancellationRequested){
   throw new TimeoutException(phase switch{
    Phase.Accepted or Phase.Sent=>"За 30 с не удалось получить текст ответа. Проверь доступ к Алисе.",
    Phase.Writing=>"Ответ перестал обновляться. Полученная часть сохранена.",
    _=>"Не удалось подготовить вопрос вовремя. Нажми «Связать»."
   });
  }catch(OperationCanceledException) when(!ct.IsCancellationRequested){
   throw new TimeoutException("Яндекс Браузер перестал отвечать. Нажми «Связать».");
  }
 }
}
