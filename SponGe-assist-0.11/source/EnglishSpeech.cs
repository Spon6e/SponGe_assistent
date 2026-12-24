using System;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

static partial class Voice {
 [DllImport("libvosk")] static extern int vosk_model_find_word(IntPtr model,[MarshalAs(UnmanagedType.LPUTF8Str)]string word);
 const string EnglishName="vosk-model-small-en-us-0.15";
 const string EnglishHash="30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498";
 static IntPtr englishModel;
 static string englishGrammar="",frequentGrammar="";
 static bool EnglishReady(string path){
  foreach(var name in new[]{"am/final.mdl","graph/HCLr.fst","graph/Gr.fst","conf/mfcc.conf","ivector/final.ie"})
   if(!File.Exists(Path.Combine(path,EnglishName,name)))return false;
  return true;
 }
 static bool ImportEnglish(string zip,string path){
  if(!File.Exists(zip))return false;
  using var data=File.OpenRead(zip);
  if(data.Length!=41205931||!Convert.ToHexString(SHA256.HashData(data)).Equals(EnglishHash,StringComparison.OrdinalIgnoreCase))return false;
  data.Position=0;
  ZipFile.ExtractToDirectory(data,path,true);
  return EnglishReady(path);
 }
 static async Task PrepareEnglish(string path,Action<string> info,CancellationToken ct){
  if(englishModel!=IntPtr.Zero)return;
  try{
   const string file=EnglishName+".zip";
   if(!EnglishReady(path)){
    info("Подключаю английские термины…");
    // A verified local archive can be reused without network access.
    foreach(var dir in new[]{AppContext.BaseDirectory,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")}){
     if(ImportEnglish(Path.Combine(dir,file),path))break;
    }
   }
   if(!EnglishReady(path)){
    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(55));
    var tmp=Directory.CreateTempSubdirectory("SponGe-English");
    try{
     var local=Path.Combine(tmp.FullName,file);
     using var r=await net.GetAsync("https://alphacephei.com/vosk/models/"+file,System.Net.Http.HttpCompletionOption.ResponseHeadersRead,timeout.Token);
     r.EnsureSuccessStatusCode();
     using(var dest=File.Create(local)){
      using var src=await r.Content.ReadAsStreamAsync(timeout.Token);
      var buffer=new byte[131072];int last=-1,n;
      while((n=await src.ReadAsync(buffer,timeout.Token))>0){
       if(dest.Length+n>41205931)throw new InvalidDataException();
       await dest.WriteAsync(buffer.AsMemory(0,n),timeout.Token);
       int percent=(int)(dest.Length*100/41205931);
       if(last!=percent){info("Английские термины  ·  "+percent+"%");last=percent;}
      }
     }
     if(!ImportEnglish(local,path))throw new InvalidDataException();
    }finally{try{tmp.Delete(true);}catch(IOException){}}
   }
   ct.ThrowIfCancellationRequested();
   var old=Environment.CurrentDirectory;
   try{Environment.CurrentDirectory=path;englishModel=vosk_model_new(EnglishName);}
   finally{Environment.CurrentDirectory=old;}
   if(englishModel!=IntPtr.Zero){
    bool Known(string word)=>vosk_model_find_word(englishModel,word)>=0;
    englishGrammar=CodeTerms.Grammar(Known);
    frequentGrammar=CodeTerms.Frequent(Known);
   }
#if BENCH
   if(englishModel!=IntPtr.Zero){
    var missing=CppCatalog.Entries.Where(e=>!e.Forms.Any(f=>f.Split(' ').All(w=>vosk_model_find_word(englishModel,w)>=0))).ToArray();
    Console.WriteLine($"Terms {CppCatalog.Entries.Count}, in grammar {CppCatalog.Entries.Count-missing.Length}");
    if(missing.Length!=0)throw new Exception("No pronunciation in Vosk: "+string.Join(", ",missing.Select(e=>e.Code)));
   }
#endif
  }catch(Exception e)when(!ct.IsCancellationRequested&&e is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException or OperationCanceledException or InvalidDataException){
   // The Russian recognizer and built-in terminology still work offline.
  }
 }
}
