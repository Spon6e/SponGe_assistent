using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
class Commands {
 public const int SendAfterMs=4000;
 public PersonalTerms Terms=new("");
 public string Spoken(string text)=>CodeTerms.Bypass(text)?text:CodeTerms.Correct(Terms.Apply(text));
 // Recognition can return several local segments while one question is being spoken.
 public string Draft {get;private set;}="";
 public void Discard(){Draft="";Armed=false;}
 public bool Collect(string segment){
  segment=segment.Trim();
  string rest=Strip(segment);
  if(rest==segment&&(!Armed||Draft.Length==0&&DateTime.UtcNow>Until))return false;
  Arm();
  if(rest.Length>0)Draft=Preview(rest);
  return true;
 }
 public string Preview(string next)=>Draft.Length==0?next:Draft+" "+next;
 public string? TakeAfterSilence(int ms){
  if(!Armed||Draft.Length==0||ms<SendAfterMs)return null;
  string text=Draft;
  Draft="";
  Arm();
  return text;
 }
 public volatile string Alias="";
 public string Strip(string s){
  var alias=Alias;
  if(alias!=""&&(s==alias||s.StartsWith(alias+" ",StringComparison.OrdinalIgnoreCase)))return s.Substring(alias.Length).Trim();
  return Wake.Replace(s,"");
 }
 public volatile bool Armed;
 public DateTime Until;
 public static readonly Regex Wake=new(@"^(?:эй\s+)?(?:спонж(?:ик|а|и)?|спонш|спонс|спанч|спондж|с понж|с понт|спон дж|sponge)\b[\s.,!?—-]*",RegexOptions.IgnoreCase);
 public static readonly Regex New=new(@"^(?:новая|новое|новые)\s+задач[ау]\b[\s.,!?—:-]*",RegexOptions.IgnoreCase);
 public void Arm(){Armed=true;Until=DateTime.UtcNow.AddSeconds(12);}
 public (bool reset,string question) Parse(string text,bool manual=false){
  text=text.Trim();
  string rest=Strip(text);
  if(rest!=text){Arm();text=rest;}
  if(!manual&&(!Armed||DateTime.UtcNow>Until)){Armed=false;return(false,"");}
  bool reset=New.IsMatch(text);
  text=New.Replace(text,"").Trim();
  if(text.Length==0&&!manual)Arm();else Armed=false;
  if(!manual){
   text=Spoken(text);
   text=Regex.Replace(text,@"\bвс[её]\s+плюс\s+плюс\b","в C++",RegexOptions.IgnoreCase);
  }
  return(reset,Regex.Replace(text,@"\b(?:си|с)\s+плюс\s+плюс\b","C++",RegexOptions.IgnoreCase));
 }
}
static partial class Voice {
 const string model="vosk-model-small-ru-0.22";
 static readonly string root=Path.Combine(Alice.Root,"Speech");
 static readonly HttpClient net=new(){Timeout=TimeSpan.FromMinutes(8)};
 static async Task Install(string url,string check,Action<string> info,CancellationToken ct){
  if(File.Exists(Path.Combine(root,check)))return;
  Directory.CreateDirectory(root);
  var tmp=Directory.CreateTempSubdirectory("SponGe");
  try{
   var zip=Path.Combine(tmp.FullName,"data.zip");
   using var r=await net.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct);
   r.EnsureSuccessStatusCode();
   using(var dest=File.Create(zip)){
    using var src=await r.Content.ReadAsStreamAsync(ct);
    var buf=new byte[131072];int n;long last=-1;
    while((n=await src.ReadAsync(buf,ct))>0){
     await dest.WriteAsync(buf.AsMemory(0,n),ct);
     long mb=dest.Length>>20;
     if(mb!=last)info((check.Contains("dll")?"Vosk":"Русская речь")+" · "+mb+" МБ");
     last=mb;
    }
   }
   if(!check.Contains("dll")){
    using var data=File.OpenRead(zip);
    if(!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).Equals("961d5ff98a17f4aa6de69864d0aa71fa5bac682301d2b5d17a3f24c5c99a46d4",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Проверка модели не пройдена.");
   }
   info("Распаковываю файлы…");
   ZipFile.ExtractToDirectory(zip,tmp.FullName);
   if(check.Contains("dll")){
    var dir=Path.GetDirectoryName(Directory.GetFiles(tmp.FullName,"libvosk.dll",SearchOption.AllDirectories).First())!;
    foreach(var f in Directory.GetFiles(dir,"*.dll").OrderBy(x=>x.EndsWith("libvosk.dll")))File.Copy(f,Path.Combine(root,Path.GetFileName(f)),true);
   }else{
    ZipFile.ExtractToDirectory(zip,root,true);
   }
  }finally{try{tmp.Delete(true);}catch{}}
 }
 [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
 [DllImport("libvosk")]static extern IntPtr vosk_model_new([MarshalAs(UnmanagedType.LPUTF8Str)]string path);
 [DllImport("libvosk")]static extern IntPtr vosk_recognizer_new(IntPtr model,float rate);
 [DllImport("libvosk")]static extern void vosk_recognizer_free(IntPtr rec);
 [DllImport("libvosk")]static extern int vosk_recognizer_accept_waveform(IntPtr rec,IntPtr data,int len);
 [DllImport("libvosk")]static extern IntPtr vosk_recognizer_result(IntPtr rec);
 [DllImport("libvosk")]static extern IntPtr vosk_recognizer_final_result(IntPtr rec);
 [DllImport("libvosk")]static extern IntPtr vosk_recognizer_partial_result(IntPtr rec);
 [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format{public ushort format,channels; public int rate,bytes;public ushort align,bits,extra;}
 [StructLayout(LayoutKind.Sequential)]struct Header{public IntPtr data;public int size,recorded;public IntPtr user;public int flags,loops;public IntPtr next,reserved;}
 [DllImport("winmm")]static extern int waveInOpen(out IntPtr h,uint device,ref Format f,IntPtr cb,IntPtr instance,uint flags);
 [DllImport("winmm")]static extern int waveInPrepareHeader(IntPtr h,IntPtr b,int size);
 [DllImport("winmm")]static extern int waveInUnprepareHeader(IntPtr h,IntPtr b,int size);
 [DllImport("winmm")]static extern int waveInAddBuffer(IntPtr h,IntPtr b,int size);
 [DllImport("winmm")]static extern int waveInStart(IntPtr h);
 [DllImport("winmm")]static extern int waveInReset(IntPtr h);
 [DllImport("winmm")]static extern int waveInClose(IntPtr h);
 static IntPtr loaded;
 static bool resolved;
 static void Check(int n){if(n!=0)throw new Exception("Микрофон недоступен ("+n+"). Проверьте доступ Windows.");}
 public static async Task Listen(Action<string> info,Action<string,bool> got,Action<double> level,Action<int> silence,Func<bool> active,Func<bool> teaching,Func<bool> custom,uint input,CancellationToken ct,Func<string,bool> isWake){
  await Install("https://github.com/alphacep/vosk-api/releases/download/v0.3.45/vosk-win64-0.3.45.zip","libvosk.dll",info,ct);
  if(!File.Exists(Path.Combine(root,model,"am","final.mdl"))){
   info("Загружаю русскую модель…");
   try{await Install("https://alphacephei.com/vosk/models/"+model+".zip",model+@"\am\final.mdl",info,ct);}
   catch(Exception) when(!ct.IsCancellationRequested){
    info("Загружаю модель с GitHub…");
    await Install("https://github.com/BartekReterski/VoskModels/releases/download/v1/"+model+".zip",model+@"\am\final.mdl",info,ct);
   }
  }
  info("Запускаю распознавание…");
  Load(root);
  await PrepareEnglish(root,info,ct);
  Capture(info,got,level,silence,active,teaching,custom,input,ct,isWake);
 }
 static void Load(string root){
  if(loaded==IntPtr.Zero){
   var native=LoadLibraryEx(Path.Combine(root,"libvosk.dll"),IntPtr.Zero,0x900);
   if(native==IntPtr.Zero)throw new Exception("Не загружается libvosk.dll");
   if(!resolved){
    NativeLibrary.SetDllImportResolver(typeof(Voice).Assembly,(name,asm,paths)=>name=="libvosk"?native:IntPtr.Zero);
    resolved=true;
   }
   var old=Environment.CurrentDirectory;
   try{Environment.CurrentDirectory=root;loaded=vosk_model_new(model);}finally{Environment.CurrentDirectory=old;}
   if(loaded==IntPtr.Zero)throw new Exception("Не удалось открыть модель Vosk.");
  }
 }
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 struct Caps {
  public ushort mid,pid; public uint version;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
  public uint formats; public ushort channels,reserved;
 }
 [DllImport("winmm")]static extern uint waveInGetNumDevs();
 [DllImport("winmm",CharSet=CharSet.Unicode)]static extern int waveInGetDevCapsW(UIntPtr id,out Caps caps,uint size);
 public static System.Collections.Generic.List<(uint id,string name)> Devices(){
  var d=new System.Collections.Generic.List<(uint,string)>{(uint.MaxValue,"По умолчанию")};
  for(uint i=0;i<waveInGetNumDevs();i++)
   if(waveInGetDevCapsW(i,out var c,(uint)Marshal.SizeOf<Caps>())==0)d.Add((i,c.name));
  return d;
 }
 static void Capture(Action<string> info,Action<string,bool> got,Action<double> level,Action<int> silence,Func<bool> active,Func<bool> teaching,Func<bool> custom,uint input,CancellationToken ct,Func<string,bool> isWake){
  ct.ThrowIfCancellationRequested();
  var f=new Format{format=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
  using var engine=new StreamDecoder(got,active,teaching,custom,silence,isWake);
  Check(waveInOpen(out var h,input,ref f,IntPtr.Zero,IntPtr.Zero,0));
  var slots=new IntPtr[60];int size=Marshal.SizeOf<Header>();
  try{
   for(int i=0;i<slots.Length;i++){
    var ptr=slots[i]=Marshal.AllocHGlobal(size);
    Marshal.StructureToPtr(new Header{data=Marshal.AllocHGlobal(640),size=640},ptr,false);
    Check(waveInPrepareHeader(h,ptr,size));Check(waveInAddBuffer(h,ptr,size));
   }
   Check(waveInStart(h));info(engine.Bilingual?"Жду «Спонж»  ·  RU + EN":"Жду «Спонж»  ·  RU + словарь C++");
   var samples=new short[320];int count=0;double peak=0;
   long last=Environment.TickCount64;
   for(int i=0;!ct.IsCancellationRequested;){
    var ptr=slots[i];var b=Marshal.PtrToStructure<Header>(ptr);
    if((b.flags&1)==0){
     if(Environment.TickCount64-last>3500)throw new Exception("Нет данных микрофона. Проверь устройство и подключи заново.");
     Thread.Sleep(4);continue;
    }
    last=Environment.TickCount64;
    if(b.recorded!=640)throw new Exception("Микрофон прервал передачу звука.");
    Marshal.Copy(b.data,samples,0,320);
    Check(waveInAddBuffer(h,ptr,size));i=(i+1)%slots.Length;
    peak=Math.Max(peak,engine.Feed(samples));
    if(++count==4){level(peak);count=0;peak*=0.6;}
   }
  }finally{
   waveInReset(h);
   foreach(var p in slots)if(p!=IntPtr.Zero){waveInUnprepareHeader(h,p,size);Marshal.FreeHGlobal(Marshal.ReadIntPtr(p));Marshal.FreeHGlobal(p);}
   waveInClose(h);
  }
 }
}
