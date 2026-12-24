#if BENCH
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
static partial class Voice {
 public static Func<short[],double> CreateTestStream(string path,Action<string,bool> got,Func<bool> active,Func<bool> extra,Action<int> silence,out IDisposable disposable){
  Load(path);vosk_set_log_level(-1);
  if(Environment.GetEnvironmentVariable("SPONGE_TEST_EN") is string en){
   PrepareEnglish(en,Console.WriteLine,default).GetAwaiter().GetResult();
   if(englishModel==IntPtr.Zero)throw new Exception("No test model");
  }
  var stream=new StreamDecoder(got,active,()=>false,extra,silence);
  disposable=stream;
  return stream.Feed;
 }
}
public partial class Panel {
 Action<string>? onTestSubmit;
 // Test the production speech path with silent PCM playback and a local
 // submission sink. Files are SAPI 16 kHz, 16 bit, mono, 46 byte WAV header.
 static int CheckPauses(string path,string dir){
  var app=new Application();
  var p=new Panel(true);
  p.Show();
  int clock=0,fail=0,stop=0;
  bool seenWake=false;
  var sends=new List<(int ms,string text)>();
  p.onTestSubmit=q=>{sends.Add((clock,q));Console.WriteLine($"send {clock} ms, from last word +{clock-stop} ms: {q}");};
  var feed=Voice.CreateTestStream(path,(s,final)=>{p.Heard(s,final);if(final){Console.WriteLine($"local {clock} ms: {s}");seenWake|=s=="спонж";}},()=>p.cmd.Armed,()=>p.answerVisible||p.cmd.Alias.Length>0,p.SilenceChanged,out var decoder);
  void Check(bool ok,string name){if(!ok){fail++;Console.WriteLine("FAIL "+name);}}
  void Push(short[] frame){clock+=20;feed(frame);}
  void Gap(int ms){
   var zero=new short[320];
   for(int t=0;t<ms;t+=20)Push(zero);
  }
  void Part(int id,double gain=1){
   var bytes=File.ReadAllBytes(Path.Combine(dir,id+".wav"));
   short[] data=new short[(bytes.Length-46)/2];
   Buffer.BlockCopy(bytes,46,data,0,data.Length*2);
   int begin=Array.FindIndex(data,x=>Math.Abs((int)x)>=180);
   int end=Array.FindLastIndex(data,x=>Math.Abs((int)x)>=180);
   if(begin<0)throw new Exception("silent sample");
   for(int j=begin;j<=end;j+=320){
    var block=new short[320];
    Array.Copy(data,j,block,0,Math.Min(320,end+1-j));
    if(gain!=1)for(int k=0;k<block.Length;k++)block[k]=(short)(block[k]*gain);
    Push(block);
   }
   stop=clock;
  }
  void Reset(){p.cmd.Discard();sends.Clear();seenWake=false;Gap(800);}
  void Noise(int kind,int ms){
   var rnd=new Random(404+kind);
   double low=0;
   for(int t=0;t<ms;t+=20){
    var block=new short[320];
    for(int k=0;k<320;k++){
     double x=(t+k/16.0)/1000,white=rnd.NextDouble()*2-1;
     low+=.07*(white-low);
     double v=kind switch{
      0=>low*14500*(.6+.4*Math.Cos(x*19)), // fabric
      1=>Math.Exp(-48*(x%.21))*(9500*white+3800*Math.Sin(x*6470)), // keys
      2=>Math.Exp(-16*(x%.66))*(14000*Math.Sin(x*313)+11000*low), // bumps
      _=>white*950
     };
     block[k]=(short)v;
    }
    Push(block);
   }
  }
  void Completion(){
   Gap(3980);Check(sends.Count==0,"early");
   Gap(240);Check(sends.Count==1&&sends[0].ms-stop>=4000&&sends[0].ms-stop<=4160,"deadline");
   Gap(1200);Check(sends.Count==1,"duplicate");
  }
  try{
   Reset();Part(0);Gap(2500);Check(seenWake&&sends.Count==0,"wake and wait");
   p.UpdateLayout();
   var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(408,457,96,96,System.Windows.Media.PixelFormats.Pbgra32);
   bmp.Render(p);
   var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
   using(var file=File.Create("countdown.png"))png.Save(file);
   Gap(1300);Part(1);Gap(3000);Part(2);Completion();
   Check(sends.Count==1&&sends[0].text.Contains("сравни")&&sends[0].text.Contains("вектор")&&sends[0].text.Contains("порядок"),"joined question");
   Reset();p.cmd.Arm();Part(4);Gap(3980);Part(6);Completion();
   Check(sends.Count==1&&sends[0].text.Contains("вектор")&&sends[0].text.Contains("работает"),"restart near deadline");
   Reset();Part(3);Gap(2000);p.count=7;Part(4);Completion();
   Check(p.count==0&&sends.Count==1&&!sends[0].text.Contains("задач"),"new task");
   Reset();Part(5);Gap(5000);Check(sends.Count==0&&p.cmd.Armed,"wake only");
   Part(7);Gap(2200);p.ClearChat(p,new RoutedEventArgs());Gap(3500);
   Check(sends.Count==0,"discard");
   Reset();p.cmd.Arm();Part(4);Gap(1500);p.Heard("вручную",true,true);Gap(4400);
   Check(sends.Count==1&&sends[0].text=="вручную","manual");
   Reset();p.cmd.Arm();for(int i=0;i<8;i++){Part(4);Gap(2400);}
   Check(clock>30000&&sends.Count==0,"long question");Gap(2200);
   Check(sends.Count==1&&sends[0].text.Split("вектор").Length==9,"long joined");
   for(int n=0;n<4;n++){
    Console.WriteLine("Noise test "+n);
    Reset();p.cmd.Arm();Part(4);Gap(1300);
    string draft=p.cmd.Draft;
    Noise(n,1200);Check(p.badge.Text=="Через 2 с"&&p.cmd.Draft==draft,"noise changed timer "+n);
    Gap(540);Noise(n,900);Check(sends.Count==0&&p.badge.Text=="Через 1 с","noise premature "+n);
    Gap(400);
    Check(sends.Count==1&&sends[0].text==draft&&sends[0].ms-stop>=4000&&sends[0].ms-stop<=4300,"noise deadline "+n);
    Gap(1000);Check(!p.cmd.Armed&&sends.Count==1,"false wake "+n);
   }
   for(int n=0;n<4;n++){
    Console.WriteLine("Continuous noise test "+n);
    Reset();p.cmd.Arm();Part(4);Gap(750);Noise(n,4500);
    Check(sends.Count==1&&sends[0].text=="как сравнить два вектора"&&sends[0].ms-stop>=4000&&sends[0].ms-stop<=4500,"continuous noise "+n);
    Gap(1000);
   }
   Reset();p.cmd.Arm();Part(4);Gap(3980);Part(6,.08);Completion();
   Check(sends.Count==1&&sends[0].text.Contains("работает"),"quiet continuation");
   Reset();p.count=6;p.BeginQuestion("Как сравнить два вектора?");
   for(int n=8;n<32;n++){
    bool close=(n-8)%12 is 0 or 4 or 5 or 8;
    Console.WriteLine("Command test "+n);p.dismissed=false;p.ShowAnswer("Пример ответа");
    Part(n);Gap(850);
    Check(p.answerVisible==!close&&!p.cmd.Armed&&p.count==6&&sends.Count==0&&p.IsVisible,"local close "+n);
    if(close){p.ShowAnswer("Продолжение");Check(!p.answerVisible,"reappeared");}
   }
   Reset();p.cmd.Alias="вспомнишь";p.dismissed=false;p.ShowAnswer("Код");
   for(int n=0;n<4;n++){Noise(n,1300);Gap(1100);}
   Check(p.answerVisible&&!p.cmd.Armed&&sends.Count==0,"noise closed or woke");
   p.ShowAnswer(string.Concat(Enumerable.Repeat("строка\n",350)));p.viewer!.UpdateLayout();
   var reader=p.viewer.reader;
   for(int n=32;n<64;n++){
    Console.WriteLine("Scroll "+n);
    reader.ScrollToVerticalOffset(reader.ViewportHeight*2);p.viewer.UpdateLayout();
    double before=reader.VerticalOffset;
    int thirds=(n%16) switch{0 or 6 or 8=>1,1 or 4 or 7 or 9 or 14 or 15=>3,2=>-1,3 or 5=>-3,_=>0};
    Part(n);Gap(900);p.viewer.UpdateLayout();
    double actual=(reader.VerticalOffset-before)*3/reader.ViewportHeight;
    Check(Math.Abs(thirds-actual)<.02&&p.answerVisible&&!p.cmd.Armed&&sends.Count==0,"scroll "+n+" expected "+thirds+" actual "+actual);
   }
   Part(0);Gap(2000);Part(1);Completion();
   Check(sends.Count==1&&sends[0].text.Contains("вектор"),"follow-up with answer visible");
   Console.WriteLine("Failures: "+fail);return fail==0?0:1;
  }finally{decoder.Dispose();p.Close();}
 }
}
#endif
