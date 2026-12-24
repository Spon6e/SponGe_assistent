using System;
using System.Runtime.InteropServices;
using System.Text.Json;

static partial class Voice {
 [DllImport("libvosk")] static extern IntPtr vosk_recognizer_new_grm(IntPtr model,float rate,[MarshalAs(UnmanagedType.LPUTF8Str)] string grammar);
 [DllImport("libvosk")] static extern void vosk_recognizer_set_words(IntPtr rec,int value);
 [DllImport("libvosk")] static extern void vosk_set_log_level(int level);
 [DllImport("libvosk",EntryPoint="vosk_recognizer_accept_waveform_s")]static extern int Accept(IntPtr rec,short[] data,int samples);
 // The small Russian model has no спонж in its lexicon. Match its nearest
 // pronunciation only inside a dedicated grammar with competing hypotheses.
 const string Candidates="спанч,спонсор,спорт,спам,покажи,скажи,спать,как,сегодня,с,это,почему,можешь,спасибо,понедельника,слушай,строка,смотри,сможешь,стоп,сейчас,помощью,спроси,пожалуйста,помоги,сравни,стань,понял,потом,стоит,сорок,страница,справа,список,сделай,сначала,сколько,снова,спокойно,сильно,[unk]";
 static readonly string Grammar="[\""+Candidates.Replace(",","\",\"")+"\"]";
 static JsonElement Json(IntPtr p)=>JsonSerializer.Deserialize<JsonElement>(Marshal.PtrToStringUTF8(p)!);
 sealed class StreamDecoder:IDisposable {
  // The short pause only finalizes a Vosk fragment locally.
  const int Frame=320, Lead=6, Window=34, SegmentPause=22;
  const int FrameMs=1000*Frame/16000;
  // A soft final consonant may fall below the energy threshold before the
  // word is over. Confirm the trailing edge before counting the four seconds.
  const int TailGuard=8;
  readonly Action<int>? onSilence;
  long clock,edge=-1;
  int pitched,lastPitch,pairs,softRun,lastSoft;
  bool HasVoice=>pitched>=3&&pairs>=1;
  void TrackSilence(){
   if(edge<0)return;
   long elapsed=(clock-edge)*FrameMs;
   if(elapsed>=Commands.SendAfterMs){
    // At 3.98 s even a soft first consonant must get a chance to become
    // speech. A click can only defer the decision briefly, never restart it.
    bool possible=running&&HasVoice;
    bool onset=running?quiet<3:activity>0;
    if(possible||onset&&elapsed<Commands.SendAfterMs+240)return;
    edge=-1;onSilence?.Invoke(Commands.SendAfterMs);
   }else if(elapsed>0&&elapsed%100==0&&(!running||previous.Length==0)){
    onSilence?.Invoke((int)elapsed);
   }
  }
  // Look for a recurring glottal period over adjacent frames. The energy
  // gate alone admits rustling, mouse clicks and keyboard transients.
  readonly double[] signal=new double[Frame];
  double dc;
  bool HasPitch(short[] samples){
   Array.Copy(signal,Frame/2,signal,0,Frame/2);
   double power=0;
   for(int i=0;i<Frame;i+=2){
    double x=(samples[i]+samples[i+1])*.5;
    dc+=.09*(x-dc);
    double y=signal[(Frame+i)/2]=x-dc;
    power+=y*y;
   }
   if(power<160*30*30)return false;
   double prev=1;
   for(int lag=17;lag<=116;lag++){
    double cross=0,other=0;
    for(int j=Frame/2;j<Frame;j++){
     var delayed=signal[j-lag];cross+=signal[j]*delayed;other+=delayed*delayed;
    }
    double corr=2*cross/(power+other);
    if(corr>.61&&corr>prev)return true;
    prev=corr;
   }
   return false;
  }
  readonly short[] buf=new short[(Lead+Window)*Frame];
  readonly Action<string,bool> got;
  readonly Func<bool> active,teach,custom;
  readonly Func<string,bool>? isWake;
  IntPtr speech,keyword,technical,frequent;
  public bool Bilingual=>technical!=IntPtr.Zero;
  bool running,checkedWake,woke,bypass;
  int quiet,frames,loud,cut,after,activity;
  double floor=24,high;
  readonly double[] history=new double[70];
  int historyPos,seen;
  readonly double[] ordered=new double[70];
  void TrackNoise(double rms){
   history[historyPos]=rms;
   historyPos=(historyPos+1)%history.Length;
   seen=Math.Min(seen+1,history.Length);
   if(seen<25||historyPos%5!=0)return;
   Array.Copy(history,ordered,seen);
   Array.Sort(ordered,0,seen);
   double low=ordered[seen/10];
   if(low<floor||ordered[seen*8/10]<low*2.2||seen==history.Length&&!running)
    floor=Math.Clamp(low,12,1200);
  }
  string previous="";
  public StreamDecoder(Action<string,bool> got,Func<bool> active,Func<bool> teach,Func<bool> custom,Action<int>? silence=null,Func<string,bool>? isWake=null){
   this.isWake=isWake;
   onSilence=silence;
   this.got=got;this.active=active;this.teach=teach;this.custom=custom;
   speech=vosk_recognizer_new(loaded,16000);
   if(speech==IntPtr.Zero)throw new Exception("Не удалось запустить Vosk.");
   vosk_recognizer_set_words(speech,1);
   if(englishModel!=IntPtr.Zero){
    technical=vosk_recognizer_new_grm(englishModel,16000,englishGrammar);
    if(Bilingual){
     vosk_recognizer_set_words(technical,1);
     frequent=vosk_recognizer_new_grm(englishModel,16000,frequentGrammar);
     if(frequent!=IntPtr.Zero)vosk_recognizer_set_words(frequent,1);
    }
   }
  }
  void Dictate(short[] samples,int n){
   Push(speech,samples,n);
   if(Bilingual&&n>0&&Accept(technical,samples,n)<0){
    vosk_recognizer_free(technical);technical=IntPtr.Zero;
   }
   if(frequent!=IntPtr.Zero&&n>0&&Accept(frequent,samples,n)<0){
    vosk_recognizer_free(frequent);frequent=IntPtr.Zero;
   }
  }
  static void Push(IntPtr decoder,short[] samples,int n){
   if(n>0&&Accept(decoder,samples,n)<0)throw new Exception("Ошибка декодирования голоса.");
  }
  void Start(){
   running=true;quiet=loud=after=frames=0;high=0;previous="";
   pitched=lastPitch=pairs=softRun=lastSoft=0;dc=0;Array.Clear(signal);
   cut=0;checkedWake=woke=false;bypass=teach()||active();
   if(!bypass){
    keyword=vosk_recognizer_new_grm(loaded,16000,Grammar);
    if(keyword==IntPtr.Zero)throw new Exception("Не удалось загрузить словарь активации.");
    vosk_recognizer_set_words(keyword,1);
    Push(keyword,buf,Lead*Frame);
   }else Dictate(buf,Lead*Frame);
  }
  void Detect(){
   checkedWake=true;
   var result=Json(vosk_recognizer_final_result(keyword));
   vosk_recognizer_free(keyword);keyword=IntPtr.Zero;
   int size=(Lead+frames)*Frame;
   if(result.TryGetProperty("result",out var list)&&list.GetArrayLength()>0){
    var first=list[0];
    double start=first.GetProperty("start").GetDouble(),end=first.GetProperty("end").GetDouble();
    if(HasVoice&&first.GetProperty("word").GetString()=="спанч"&&end-start>=.2&&start<=.32&&first.GetProperty("conf").GetDouble()>=.55){
     woke=true;
     cut=(int)Math.Round(end*16000);
     got("спонж",true);
     // Keep the first consonant if the next word follows immediately.
     int split=Math.Clamp(cut-480,0,size);
     var tail=new short[1600+size-split];
     Array.Copy(buf,split,tail,1600,size-split);
     Dictate(tail,tail.Length);
     after=Math.Max(0,frames+Lead-quiet-cut/Frame);
    }
   }
   if(!woke&&custom()){bypass=true;Dictate(buf,size);}
  }
  void Finish(){
   if(keyword!=IntPtr.Zero){vosk_recognizer_free(keyword);keyword=IntPtr.Zero;}
   if(woke||bypass){
    var result=Json(vosk_recognizer_final_result(speech));
    var english=Bilingual?Json(vosk_recognizer_final_result(technical)):default;
    var core=frequent!=IntPtr.Zero?Json(vosk_recognizer_final_result(frequent)):default;
    var text=result.GetProperty("text").GetString()!.Trim();
    bool word=result.TryGetProperty("result",out var words)&&words.GetArrayLength()>0&&
      (words.GetArrayLength()>1||words[0].GetProperty("conf").GetDouble()>=.50);
    if(HasVoice&&Bilingual&&!teach()&&(woke||active()||isWake?.Invoke(text)==true)){
#if BENCH
     if(Environment.GetEnvironmentVariable("SPONGE_TRACE")=="1")Console.WriteLine("heard "+text+" | "+english.GetProperty("text").GetString()+" | "+(core.ValueKind==JsonValueKind.Object?core.GetProperty("text").GetString():""));
#endif
     var mixed=CodeTerms.Merge(result,english,core,text);
     if(mixed!=text){text=mixed;word=true;}
    }
    if(HasVoice&&word&&text.Length>0&&loud>=4&&(!woke||after>=9&&frames-quiet>=42&&(frames-quiet>=65||text.Contains(' ')||after>=22))){
     // Only an accepted transcript moves the deadline. Backdate to the
     // spoken tail, even when noise obscured the local end of segment.
     // Keep a longer unvoiced tail for consonant clusters at the end of
     // English names. The cap still prevents noise from moving the deadline.
     edge=clock-frames+Math.Max(lastSoft,Math.Min(frames-quiet,lastPitch+14))+TailGuard;
     got(text,true);
    }
   }
   running=false;activity=0;Array.Clear(buf);
  }
  public double Feed(short[] samples){
   clock++;
   double sum=0,squares=0;
   foreach(int x in samples){sum+=x;squares+=x*x;}
   double rms=Math.Sqrt(Math.Max(0,squares/Frame-Math.Pow(sum/Frame,2)));
   TrackNoise(rms);
   double meter=Math.Clamp(1+Math.Log10(Math.Max(1,rms)/32768)/3.3,0,1);
   if(!running){
    if(rms>Math.Max(55,floor*2.7))activity++;else{activity=0;floor=.96*floor+.04*Math.Clamp(rms,12,900);}
    if(activity<2){
     TrackSilence();
     Array.Copy(buf,Frame,buf,0,(Lead-1)*Frame);
     Array.Copy(samples,0,buf,(Lead-1)*Frame,Frame);return meter;
    }
    Start();
   }
   frames++;
   high=Math.Max(high*.995,rms);
   bool voiced=rms>Math.Max(Math.Max(40,floor*1.95),high*.042);
   if(HasPitch(samples)&&voiced){
    if(pitched>0&&frames-lastPitch<=2)pairs++;
    pitched++;lastPitch=frames;
   }
   if(voiced){quiet=0;loud++;if(woke)after++;}else quiet++;
   // A final voiceless consonant can be much quieter than its vowel.
   // Only count a sustained tail adjacent to a voiced syllable.
   if(HasVoice&&frames-lastPitch<=18&&rms>Math.Max(floor*2.7,Math.Max(55,high*.015))){
    if(++softRun>=3)lastSoft=frames;
   }else softRun=0;
   if(!bypass&&!checkedWake){
    Array.Copy(samples,0,buf,(Lead+frames-1)*Frame,Frame);
    Push(keyword,samples,Frame);
    if(frames==Window||quiet>=SegmentPause&&loud>=5)Detect();
   }else if(woke||bypass){
    Dictate(samples,Frame);
    if(HasVoice&&frames%5==0){
     string text=Json(vosk_recognizer_partial_result(speech)).GetProperty("partial").GetString()!;
     if(text.Length>0&&text!=previous){previous=text;got(text,false);}
    }
   }
   if(quiet>=SegmentPause||frames>=1500||frames-lastPitch>=38||(!woke&&!bypass&&checkedWake&&(frames>=120||quiet>=11)))Finish();
   TrackSilence();
   return meter;
  }
  public void Dispose(){
   if(keyword!=IntPtr.Zero)vosk_recognizer_free(keyword);
   if(speech!=IntPtr.Zero)vosk_recognizer_free(speech);
   if(technical!=IntPtr.Zero)vosk_recognizer_free(technical);
   if(frequent!=IntPtr.Zero)vosk_recognizer_free(frequent);
  }
 }
}
