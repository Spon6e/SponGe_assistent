#if BENCH
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
static partial class Voice {
 public static int CheckMixed(string path,string dir,string en){
  Load(path);vosk_set_log_level(-1);
  PrepareEnglish(en,Console.WriteLine,default).GetAwaiter().GetResult();
  if(englishModel==IntPtr.Zero)throw new Exception("No English model");
  return Panel.CheckDictation(path,dir);
 }
}
public partial class Panel {
 static short[] ReadPhrase(string dir,int id){
  var bytes=File.ReadAllBytes(Path.Combine(dir,id+".wav"));
  var data=new short[(bytes.Length-46)/2];
  Buffer.BlockCopy(bytes,46,data,0,data.Length*2);
  int first=Array.FindIndex(data,x=>Math.Abs((int)x)>=180);
  int last=Array.FindLastIndex(data,x=>Math.Abs((int)x)>=180);
  return data[first..(last+1)];
 }
 internal static int CheckDictation(string path,string dir){
  var app=new Application();
  var p=new Panel(true);p.Show();
  int ms=0,fail=0,success=0;
  string sent="";int count=0,time=0;
  p.onTestSubmit=q=>{sent=q;count++;time=ms;};
  var feed=Voice.CreateTestStream(path,(s,last)=>p.Heard(s,last),()=>p.cmd.Armed,()=>false,p.SilenceChanged,out var engine);
  void Push(short[] frame){ms+=20;feed(frame);}
  void Gap(int length){
   var zero=new short[320];
   for(int t=0;t<length;t+=20)Push(zero);
  }
  void Part(int id){
   var data=ReadPhrase(dir,id);
   for(int j=0;j<data.Length;j+=320){
    var block=new short[320];
    Array.Copy(data,j,block,0,Math.Min(320,data.Length-j));Push(block);
   }
  }
  void Test(int phrase,int term,string want,bool wake=false,int pause=60){
   sent="";count=0;p.cmd.Discard();Gap(700);
   if(!wake)p.cmd.Arm();
   Part(phrase);
   if(term>=0){Gap(pause);Part(term);}
   int last=ms;Gap(4900);
   bool hit=sent.Contains(want)&&count==1&&time-last>=4000&&time-last<=4370;
   if(want.StartsWith("покажи как работает "))hit&=sent==want;
   if(term>=0&&(phrase is 10 or 25 or 12 or 14 or 29))hit&=sent=="покажи как работает "+want;
   Console.WriteLine($"{(hit?"PASS":"FAIL")} {phrase} {term} -> {sent} ({time-last}ms) expected {want}");
   if(hit)success++;else fail++;
  }
  try{
   var file=Path.Combine(dir,"en.txt");
   if(File.Exists(file)){
    var lines=File.ReadAllLines(file);
    for(int i=0;i<lines.Length;i++){
     var term=CppCatalog.Phrases[lines[i]];
     Test(lines.Length+16,i,"покажи как работает "+term);
    }
    for(int i=0;i<16;i++){
     count=0;sent="";p.cmd.Discard();Gap(700);p.cmd.Arm();
     Part(lines.Length+i);Gap(4900);
     bool ok=count==1&&!sent.Any(c=>c is >= 'a' and <= 'z'||c is >= 'A' and <= 'Z');
     Console.WriteLine($"{(ok?"PASS":"FAIL")} RU {i} -> {sent}");
     if(ok)success++;else fail++;
    }
    Console.WriteLine($"Passed {success}, failures {fail}");return fail==0?0:1;
   }
   string[] terms={"std::unordered_map","std::unordered_set","push_back","std::lower_bound","std::shared_ptr","std::priority_queue","std::upper_bound","std::vector","std::map","std::unique_ptr","std::make_shared","std::binary_search","emplace_back","hash map"};
   for(int i=30;i<72;i++)Test(i%2==0?10:25,i,terms[(i-30)%terms.Length]);
   Test(12,30,terms[0]);Test(10,30,terms[0],false,1250);
   Test(29,30,terms[0],true);Test(13,30,terms[0]);
   foreach(int offset in new[]{0,15}){
    Test(offset+1,-1,terms[0]);Test(offset+3,-1,terms[2]);Test(offset+6,-1,terms[3]);
    Test(offset+8,-1,"обычная карта");Test(offset+9,-1,"мама");
   }
   Console.WriteLine($"Passed {success}, failures {fail}");return fail==0?0:1;
  }finally{engine.Dispose();p.Close();}
 }
}
#endif
