#if BENCH
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
static partial class Voice {
 [DllImport("libvosk")] static extern int vosk_model_find_word(IntPtr model,[MarshalAs(UnmanagedType.LPUTF8Str)]string word);
 static string Decode(IntPtr rec,bool end) {
   var raw=Marshal.PtrToStringUTF8(end?vosk_recognizer_result(rec):vosk_recognizer_partial_result(rec));
   return JsonSerializer.Deserialize<JsonElement>(raw!).GetProperty(end?"text":"partial").GetString()!;
 }
 public static int Bench(string path,string dir) {
  Load(path);vosk_set_log_level(-1);
  if(Environment.GetEnvironmentVariable("LEGACY")==null)return TestStream(dir);
  int after=2800;
  Console.WriteLine();
  foreach(var name in Directory.GetFiles(dir,"*.wav").Order()){
   var data=File.ReadAllBytes(name)[46..];
   var last=data.Length-2;
   while(last>0&&Math.Abs((int)BitConverter.ToInt16(data,last))<180)last-=2;
   var first=0;while(first<last&&Math.Abs((int)BitConverter.ToInt16(data,first))<180)first+=2;
   Console.Write(Path.GetFileName(name)+" "+first/32+"-"+last/32+"ms ");
   Array.Resize(ref data,data.Length+96000);
   var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
   var g=Environment.GetEnvironmentVariable("GRAM");
   var rec=g==null?vosk_recognizer_new(loaded,16000):vosk_recognizer_new_grm(loaded,16000,"[\""+g.Replace(",","\",\"")+"\",\"[unk]\"]");
   try{
    string prev="";int step=3200;
    for(int j=0;j+step<=data.Length;j+=step){
     bool end=vosk_recognizer_accept_waveform(rec,pin.AddrOfPinnedObject()+j,step)>0;
     bool forced=j+step>=(after<0?first-after*32:last+after*32);
     var phrase=forced?JsonSerializer.Deserialize<JsonElement>(Marshal.PtrToStringUTF8(vosk_recognizer_final_result(rec))!).GetProperty("text").GetString()!:Decode(rec,end);
     if(forced)end=true;
     if(phrase!=""&&(phrase!=prev||end))Console.Write(((j+step)/32)+(end?"!":":")+phrase+" ");
     if(forced||end&&phrase!="")break;
     prev=phrase;
    }
    Console.WriteLine();
   }finally{pin.Free();vosk_recognizer_free(rec);}
  }
  return 0;
 }
 static int TestStream(string dir){
  Console.WriteLine("Inputs: "+string.Join(" / ", Devices().Select(d=>d.name)));
  bool armed=false;
  int ms=0;
  using var engine=new StreamDecoder((s,final)=>{if(final){Console.Write(ms+"!"+s+" ");armed=s=="спонж";}},()=>armed,()=>false,()=>false);
  foreach(var name in Directory.GetFiles(dir,"*.wav").Order()){
   var data=File.ReadAllBytes(name)[46..];
   var last=data.Length-2;
   while(last>0&&Math.Abs((int)BitConverter.ToInt16(data,last))<180)last-=2;
   int id=int.Parse(Path.GetFileNameWithoutExtension(name));
   Console.Write(id+" "+last/32+"ms ");
   armed=(id<20||id>=60)&&(id%10==2||id%10==4||id%10==6);
   Array.Resize(ref data,data.Length+32000);
   if(Environment.GetEnvironmentVariable("NOISE")!=null){
    var speech=data;
    data=new byte[speech.Length+32000];
    Buffer.BlockCopy(speech,0,data,32000,speech.Length);
    var rng=new Random(id);
    for(int k=0;k<data.Length;k+=2){
     short v=(short)Math.Clamp(BitConverter.ToInt16(data,k)*.6+rng.Next(-145,146),-32768,32767);
     BitConverter.TryWriteBytes(data.AsSpan(k,2),v);
    }
   }
   var samples=new short[320];
   for(int j=0;j+640<=data.Length;j+=640){
    Buffer.BlockCopy(data,j,samples,0,640);
    ms=(j+640)/32;
    engine.Feed(samples);
   }
   Console.WriteLine();
  }
  return 0;
 }
}
#endif
