using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

public partial class Panel:Window {
 [DllImport("user32")]static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32")]static extern int SetWindowLong(IntPtr h,int index,int style);
 [DllImport("user32")]static extern IntPtr GetForegroundWindow();
 [STAThread] public static int Main(string[] args){
#if INTEGRATION
  if(args.Length==1&&args[0]=="--integration")return Alice.TestConnection().GetAwaiter().GetResult();
#endif
#if BENCH
  if(args.Length==4&&args[0]=="--mixed")return Voice.CheckMixed(args[1],args[2],args[3]);
  if(args.Length==1&&args[0]=="--browser-test")return Alice.Probe().GetAwaiter().GetResult();
  if(args.Length==3&&args[0]=="--pauses")return CheckPauses(args[1],args[2]);
  if(args.Length==3&&args[0]=="--bench")return Voice.Bench(args[1],args[2]);
#endif
  if(args.Length>0&&args[0]=="--test")return Test();
  using var single=new Mutex(true,@"Local\SponGeAssistDesktop",out bool unique);
  if(!unique)return 0;
  return new Application().Run(new Panel());
 }
 readonly Commands cmd=new();
 readonly Alice alice=new();
 CancellationTokenSource? speech,request;
 volatile bool inFlight;
 readonly System.Diagnostics.Stopwatch waiting=new();
 Alice.Phase phase;
 Button? cancelButton;
 void UpdateWait(){
  if(request==null||cmd.Armed||training)return;
  string info=phase switch{
   Alice.Phase.Connecting=>"Подключаюсь к Алисе",
   Alice.Phase.Preparing=>"Проверяю чат",
   Alice.Phase.Typing=>"Ввожу вопрос в свёрнутом Яндексе",
   Alice.Phase.Sending=>"Отправляю вопрос",
   Alice.Phase.Sent=>"Проверяю отправку",
   Alice.Phase.Accepted=>"Алиса готовит ответ",
   _=>"Получаю ответ"
  };
  if(request.IsCancellationRequested)info="Останавливаю ожидание";
  badge.Text="●  Запрос";
  status.Text=info+"  ·  "+(int)waiting.Elapsed.TotalSeconds+" с";
 }
 void CancelWaiting(){
  if(request==null)return;
  cmd.Discard();
  if(cancelButton!=null)cancelButton.IsEnabled=false;
  request.Cancel();UpdateWait();
 }
 bool compact,connecting;
 int count;
 volatile bool training;
 bool ready;
 readonly System.Collections.Generic.List<(uint id,string name)> inputs=Voice.Devices();
 int selected;
 readonly string deviceFile=Path.Combine(Alice.Root,"input.txt");
 void RefreshDevice(){
  deviceName.Text=selected==0?"Микрофон · Авто  ›":inputs[selected].name+"  ›";
  device.ToolTip=inputs[selected].name+" · нажми, чтобы сменить микрофон";
 }
 void NextDevice(object sender,RoutedEventArgs e){
  if(speech!=null)return;
  inputs.Clear();inputs.AddRange(Voice.Devices());
  selected=(selected+1)%inputs.Count;RefreshDevice();
  try{Directory.CreateDirectory(Alice.Root);File.WriteAllText(deviceFile,inputs[selected].name);}catch{}
  status.Text=inputs.Count==1?"Windows не показывает доступных входов.":"Вход · "+inputs[selected].name;
 }
 void ArmNow(object s,RoutedEventArgs e){
  if(!ready||training||request!=null)return;
  cmd.Arm();status.Text="Слушаю…";badge.Text="●  Слушаю";
 }
 string sample="";
 readonly string aliasFile=Path.Combine(Alice.Root,"wake.txt");
 void Teach(object s,RoutedEventArgs e){
  if(!ready){status.Text="Сначала включи голос и дождись готовности.";return;}
  if(!training){
   training=true;cmd.Discard();sample="";teach.Content="Отмена";status.Text="Скажи только «Спонж» и сделай паузу.";badge.Text="●  Настройка";return;
  }
  training=false;bool save=Equals(teach.Content,"Сохранить");teach.Content="Настроить слово";
  if(save&&sample!=""){
   cmd.Alias=sample;
   try{File.WriteAllText(aliasFile,sample);}catch{status.Text="Настройка действует до перезапуска.";return;}
  }
  Idle();
 }
 internal readonly WindowPositions positions;
 public Panel(bool test=false,string? testPositions=null){
  InitializeComponent();
  positions=new WindowPositions(test?testPositions:Path.Combine(Alice.Root,"window-positions.json"));
  Left=SystemParameters.WorkArea.Right-Width-18;Top=SystemParameters.WorkArea.Top+28;
  Height=Math.Min(Height,SystemParameters.WorkArea.Height-45);
  if(positions.Panel is SavedPlace saved)SourceInitialized+=(_,_)=>{
   var area=DesktopArea.Find(this,saved.Device);
   Height=Math.Min(457,area.Work.Height);
   var point=area.Restore(saved,Width,Height);
   Left=point.X;Top=point.Y;
  };
  NoFocus(this);
  Closed+=(_,_)=>{speech?.Cancel();request?.Cancel();alice.Dispose();};
  Welcome();
  try{if(File.Exists(deviceFile))selected=Math.Max(0,inputs.FindIndex(d=>d.name==File.ReadAllText(deviceFile)));}catch{}
  RefreshDevice(); teach.IsEnabled=false;
  if(test)return;
  try{if(File.Exists(termsFile))cmd.Terms=new PersonalTerms(File.ReadAllText(termsFile));}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException or FormatException){terms.ToolTip="Не удалось прочитать личные замены. Встроенный словарь доступен.";}
  try{if(File.Exists(aliasFile))cmd.Alias=File.ReadAllText(aliasFile).Trim();}catch{}
  connection.Text="Алиса AI";
  connection.ToolTip="Подключусь в фоне при первом вопросе";
  var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
  tick.Tick+=(_,_)=>{
   if(cmd.Armed&&cmd.Draft.Length==0&&DateTime.UtcNow>cmd.Until){cmd.Discard();Idle();}
   UpdateWait();
  };
  tick.Start();
 }
 internal static void NoFocus(Window window){
  window.SourceInitialized+=(_,_)=>{
   var src=(HwndSource)PresentationSource.FromVisual(window);
   SetWindowLong(src.Handle,-20,GetWindowLong(src.Handle,-20)|0x08000000);
   src.AddHook(PreventActivation);
  };
 }
 static IntPtr PreventActivation(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
  if(msg==0x21){handled=true;return new IntPtr(3);}return IntPtr.Zero;
 }
 void MovePanel(object sender,MouseButtonEventArgs e){
  if(e.LeftButton!=MouseButtonState.Pressed)return;
  var start=new Point(Left,Top);
  DragMove();
  if(IsVisible&&start!=new Point(Left,Top))RememberPanelMove();
 }
 void RememberPanelMove(){
  var area=DesktopArea.Find(this);
  var point=area.Constrain(Left,Top,Width,Height);
  Left=point.X;Top=point.Y;
  positions.RememberPanel(area.Capture(this));
 }
 void Quit(object s,RoutedEventArgs e)=>Application.Current.Shutdown();
 void Fold(object s,RoutedEventArgs e){
  compact=!compact;
  main.Visibility=footer.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  var area=DesktopArea.Find(this);
  Height=compact?67:Math.Min(457,area.Work.Height);
  Top=area.Constrain(Left,Top,Width,Height).Y;
  fold.Content=compact?"＋":"━";
 }
 static Brush ColorOf(string c)=>(Brush)new BrushConverter().ConvertFromString(c)!;
 void Line(string str,double size=15,string color="#F1F0FC",bool bold=false){
  body.Children.Add(new TextBlock{Text=str,FontSize=size,Foreground=ColorOf(color),Margin=new Thickness(0,0,0,8),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap});
 }
 void Welcome(){
  body.Children.Clear();
  Line("Скажи «Спонж»",21,"#F5F3FF",true);
  const string sampleQuestion="Как сравнить два вектора в C++?";
  Line(sampleQuestion,16,"#C1B5FF");
  var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,14)};
  var live=new Button{Content="Спросить у Алисы",Padding=new Thickness(13,7,13,7),Margin=new Thickness(0,0,9,0),Foreground=ColorOf("#171625"),Background=ColorOf("#B6A8FF"),ToolTip="Отправить вопрос про два вектора в Алису через свёрнутый Яндекс Браузер"};
  live.Click+=(_,_)=>{
   if(request!=null||training||connecting||cmd.Armed){status.Text="Дождись завершения текущего действия.";return;}
   Submit(sampleQuestion);
  };
  var example=new Button{Content="Пример без сети",Padding=new Thickness(12,7,12,7),ToolTip="Проверить окно ответа и прокрутку без запроса в Алису"};
  example.Click+=(_,_)=>PreviewAnswer();
  actions.Children.Add(live);actions.Children.Add(example);body.Children.Add(actions);
  Line("После «Спонж» задай вопрос. Отправлю его через 4 секунды после последних слов.",14,"#B9BACE");
  Line("«Спонж, новая задача» начинает новый чат.",14,"#B9BACE");
  Line("«Закрыть» убирает только окно ответа.",13,"#9BE2D4");
 }
 bool demo;
 void PreviewAnswer(){
  if(request!=null||training||connecting||cmd.Armed)return;
  BeginQuestion("Как сравнить два вектора в C++?",true);
  ShowAnswer(DemoText);
 }
 const string DemoText="""
 Для сравнения двух std::vector в C++17 обычно хватает оператора ==. Он проверяет размер и сравнивает элементы на одинаковых позициях.
 ~~~C++
 #include <iostream>
 #include <vector>

 int main() {
     std::vector<int> a{1, 2, 3};
     std::vector<int> b{1, 2, 3};
     std::vector<int> c{3, 2, 1};

     std::cout << std::boolalpha;
     std::cout << (a == b) << '\n';  // true
     std::cout << (a == c) << '\n';  // false
 }
 ~~~
 Векторы a и c содержат одни и те же числа. Но на первой позиции в a стоит 1, а в c стоит 3. Этого уже достаточно, чтобы получить false.

 Если порядок не важен

 Используй std::is_permutation из заголовка <algorithm>. Функция проверяет, можно ли получить один диапазон перестановкой другого. Количество повторений каждого элемента имеет значение.
 ~~~C++
 #include <algorithm>
 #include <vector>

 bool sameValues(const std::vector<int>& a,
                 const std::vector<int>& b) {
     return std::is_permutation(a.begin(), a.end(),
                                b.begin(), b.end());
 }

 int main() {
     bool x = sameValues({1, 1, 2}, {2, 1, 1}); // true
     bool y = sameValues({1, 1, 2}, {1, 2, 2}); // false
 }
 ~~~
 Оба вектора остаются без изменений. Для больших наборов данных учти, что в худшем случае std::is_permutation выполняет квадратичное число сравнений.

 Если векторы большие

 Можно отсортировать копии векторов и сравнить результат через ==. Для целых чисел сортировка даёт O(n log n) сравнений при одинаковом размере n.
 ~~~C++
 #include <algorithm>
 #include <vector>

 bool sameSorted(std::vector<int> a, std::vector<int> b) {
     if (a.size() != b.size()) return false;
     std::sort(a.begin(), a.end());
     std::sort(b.begin(), b.end());
     return a == b;
 }
 ~~~
 Аргументы передаются по значению. Если передать два существующих вектора, функция отсортирует их копии, а исходный порядок сохранится.

 Если важно узнать место первого различия

 std::mismatch возвращает пару итераторов. Они указывают на первую несовпадающую пару элементов или на конец одного из диапазонов.
 ~~~C++
 #include <algorithm>
 #include <iostream>
 #include <vector>

 int main() {
     std::vector<int> a{1, 2, 3};
     std::vector<int> b{1, 7, 3};
     auto [i, j] = std::mismatch(a.begin(), a.end(),
                                 b.begin(), b.end());
     if (i != a.end() && j != b.end()) {
         std::cout << (i - a.begin()) << '\n'; // 1
         std::cout << *i << " != " << *j;      // 2 != 7
     }
 }
 ~~~
 Проверяй оба итератора перед разыменованием. Если один вектор оказался началом другого, один из итераторов уже указывает за последний элемент.
 """;
 AnswerWindow? viewer;
 volatile bool answerVisible;
 bool dismissed;
 string latest="";
 bool errorVisible;
 string? pendingQuestion;
 Button? answerButton;
 void ForgetAnswer(){
  answerVisible=false;dismissed=false;viewer?.Close();viewer=null;
  latest="";answerButton=null;
 }
 void BeginQuestion(string q,bool example=false){
  pendingQuestion=null;errorVisible=false;
  DismissAnswer();dismissed=false;demo=example;latest="";
  body.Children.Clear();scroll.ScrollToTop();
  Line(demo?"Пример без отправки в Алису":"Твой вопрос",13,"#B9ADFF",true);
  body.Children.Add(new TextBlock{Text=q,FontSize=17,LineHeight=24,MaxHeight=72,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=q,Margin=new Thickness(0,0,0,12)});
  answerButton=new Button{Content="Жду ответ…",IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,8,14,8),Margin=new Thickness(0,0,0,12)};
  answerButton.Click+=(_,_)=>{if(answerVisible)DismissAnswer();else{dismissed=false;ShowAnswer(latest);}};
  var actions=new StackPanel{Orientation=Orientation.Horizontal};
  actions.Children.Add(answerButton);
  cancelButton=new Button{Content="Отменить",Padding=new Thickness(14,8,14,8),Margin=new Thickness(8,0,0,12),Foreground=ColorOf("#FFBCB4"),Visibility=inFlight?Visibility.Visible:Visibility.Collapsed,ToolTip="Прекратить ожидание. Если вопрос уже отправлен, Алиса может закончить ответ."};
  cancelButton.Click+=(_,_)=>CancelWaiting();
  actions.Children.Add(cancelButton);body.Children.Add(actions);
  Line("«Вниз» — треть окна. «Вниз следующая страница» — страница. «Закрыть» убирает ответ.",13,"#B9BACE");
  Line("«Отмена» прерывает ожидание ответа.",13,"#9BE2D4");
 }
 void DismissAnswer(){
  answerVisible=false;dismissed=true;viewer?.Hide();
  if(answerButton!=null)answerButton.Content="Показать ответ";
 }
 void ShowAnswer(string answer){
  latest=answer;
  if(dismissed||string.IsNullOrWhiteSpace(answer))return;
  viewer??=new AnswerWindow(this,DismissAnswer);
  viewer.Present(answer,ready,demo);answerVisible=true;
  answerButton!.Content="Скрыть ответ";answerButton.IsEnabled=true;
 }
 void DisplayFailure(string message){
  errorVisible=true;body.Children.Clear();scroll.ScrollToTop();
  Line("Не удалось получить ответ",17,"#FFBCB4",true);
  Line(message,14);status.ToolTip=message;
  if(pendingQuestion is string saved){
   var retry=new Button{Content="Повторить отправку",Padding=new Thickness(14,8,14,8),HorizontalAlignment=HorizontalAlignment.Left,ToolTip=saved,Margin=new Thickness(0,2,0,9)};
   retry.Click+=(_,_)=>{if(request==null&&!connecting&&!training&&!cmd.Armed&&pendingQuestion==saved)Submit(saved);};
   body.Children.Add(retry);
   Line(saved,13,"#B9ADFF");
  }
  status.Text=pendingQuestion==null?"Повторной отправки не было":"Вопрос сохранён и ещё не отправлен";
  badge.Text="●  Ошибка";
 }
 void ConnectionReady(){
  connection.Text="●  Алиса AI";
  connection.ToolTip="Поле доступно в свёрнутом Яндекс Браузере";
  status.ToolTip=null;
  if(!cmd.Armed&&!training)Idle();
  if(!errorVisible)return;
  errorVisible=false;
  if(pendingQuestion is not string question){Welcome();return;}
  body.Children.Clear();scroll.ScrollToTop();
  Line("Алиса готова",17,"#9BE2D4",true);
  Line("Этот вопрос ещё не отправлен",13,"#B9ADFF");
  var send=new Button{Content="Отправить вопрос",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,10)};
  send.Click+=(_,_)=>{if(request==null&&!connecting&&!cmd.Armed&&pendingQuestion==question)Submit(question);};
  body.Children.Add(send);Line(question);
 }
 async void Connect(object? sender,RoutedEventArgs e){
  if(connecting||request!=null)return;
  connecting=true;login.IsEnabled=link.IsEnabled=false;connection.Text="Подключение…";
  try{
   await alice.Start();ConnectionReady();
  }
  catch(Exception ex){
   connection.Text="Нет связи";connection.ToolTip=ex.Message;
   if(!cmd.Armed){if(errorVisible)DisplayFailure(ex.Message);else status.Text=ex.Message;}
  }
  finally{connecting=false;login.IsEnabled=link.IsEnabled=true;}
 }
 async void Login(object sender,RoutedEventArgs e){
  if(connecting||request!=null)return;
  connecting=true;login.IsEnabled=link.IsEnabled=false;
  try{
   var pending=pendingQuestion;
   await alice.Login();ClearChat(this,new RoutedEventArgs());
   if(pending!=null){pendingQuestion=pending;errorVisible=true;body.Children.Clear();Line("Вопрос ждёт подключения",16,"#B9ADFF",true);Line(pending);}
   status.Text="После входа закрой только окно входа и нажми «Связать».";
   connection.Text="Вход в Яндекс";
  }catch(Exception ex){status.Text=ex.Message;connection.Text="Нет связи";}
  finally{connecting=false;login.IsEnabled=link.IsEnabled=true;}
 }
 void Idle(){
  if(request!=null){UpdateWait();return;}
  status.Text=speech==null?"Микрофон выключен":"Жду «Спонж»";
  badge.Text=speech==null?"●  Пауза":"●  Готов";
 }
 void ClearChat(object s,RoutedEventArgs e){
  lastHeard="";
  request?.Cancel();request=null;inFlight=false;waiting.Reset();cmd.Discard();alice.Reset();count=0;
  badge.Text=speech==null?"●  Пауза":"●  Готов";
  pendingQuestion=null;errorVisible=false;status.ToolTip=null;
  ForgetAnswer();Welcome();status.Text="Новый чат · задай вопрос";connection.Text="Новая задача";login.IsEnabled=link.IsEnabled=!connecting;
 }
 void Heard(string phrase,bool final,bool manual=false){
  if(training&&!manual){
   if(!final||Equals(teach.Content,"Сохранить"))return;
   if(phrase.Length>28||phrase.Split(' ').Length>3){status.Text="Слишком длинно. Повтори только «Спонж».";return;}
   if(sample==""){sample=phrase;status.Text="Слышу «"+sample+"». Повтори «Спонж» для проверки.";return;}
   if(sample!=phrase){sample="";status.Text="Звучит по-разному. Скажи «Спонж» дважды с паузой.";return;}
   teach.Content="Сохранить";status.Text="Вариант «"+sample+"» тоже включит прослушивание. Сохранить?";
   return;
  }
  // A local, standalone voice command. Never inspect partial words or
  // steal a word from a question being dictated or entered manually.
  if(final&&!manual&&request!=null&&cmd.Draft.Length==0&&phrase.Trim() is "отмена" or "отмени запрос" or "отменить запрос"){
   CancelWaiting();return;
  }
  if(final&&!manual&&answerVisible&&!cmd.Armed){
   var command=Regex.Replace(phrase.Trim().ToLowerInvariant(),@"[\s,.!?—]+"," ").Trim();
   switch(command){
    case "закрыть":case "закрой":DismissAnswer();return;
    case "вниз":case "в низ":viewer!.MoveBy(1.0/3);return;
    case "вверх":case "в верх":viewer!.MoveBy(-1.0/3);return;
    case "вниз следующая страница":case "вниз следующие страницы":case "вниз на страницу":
    case "следующая страница":case "следующие страницы":viewer!.MoveBy(1);return;
    case "вверх предыдущая страница":case "вверх предыдущие страницы":case "вверх на страницу":
    case "предыдущая страница":case "предыдущие страницы":viewer!.MoveBy(-1);return;
   }
  }
  if(!final){
   if(cmd.Armed||cmd.Strip(phrase)!=phrase){
    cmd.Until=DateTime.UtcNow.AddSeconds(12);status.Text=cmd.Preview(phrase);badge.Text="●  Слушаю";
   }
   return;
  }
  if(manual){
   cmd.Discard();ExecuteCommand(phrase,true);return;
  }
  if(!cmd.Collect(phrase))return;
  status.Text=cmd.Draft.Length>0?cmd.Spoken(cmd.Draft):"Слушаю…";
  badge.Text="●  Слушаю";
 }
 void SilenceChanged(int ms){
  if(!cmd.Armed||training)return;
  if(ms==0){
   cmd.Until=DateTime.UtcNow.AddSeconds(12);
   badge.Text="●  Слушаю";
   return;
  }
  if(cmd.Draft.Length==0)return;
  string? complete=cmd.TakeAfterSilence(ms);
  if(complete!=null){lastHeard=complete;ExecuteCommand(complete,false);return;}
  if(ms>=400){
   int seconds=(Commands.SendAfterMs-ms+999)/1000;
   badge.Text="Через "+seconds+" с";
  }
 }
 void ExecuteCommand(string phrase,bool manual){
  var (reset,q)=cmd.Parse(phrase,manual);
  if(reset){ClearChat(this,new RoutedEventArgs());if(q==""&&!manual)cmd.Arm();}
  if(cmd.Armed){status.Text=reset?"Новая задача · слушаю…":"Слушаю…";badge.Text="●  Слушаю";return;}
  if(q=="")return;
  if(request!=null){UpdateWait();return;}
  if(connecting){badge.Text="●  Связь";status.Text="Идёт подключение. Повтори вопрос после него.";return;}
  Submit(q);
 }
 async void Submit(string q){
#if BENCH
  if(onTestSubmit!=null){onTestSubmit(q);return;}
#endif
  using var job=new CancellationTokenSource();request=job;inFlight=true;waiting.Restart();
  login.IsEnabled=link.IsEnabled=false;
  BeginQuestion(q);status.ToolTip=null;
  phase=alice.Connected?Alice.Phase.Preparing:Alice.Phase.Connecting;UpdateWait();
  bool completed=false;
  try{
   if(!alice.Connected){
    connecting=true;connection.Text="Подключение…";
    try{await alice.Start(job.Token);}
    finally{connecting=false;if(request==null)login.IsEnabled=link.IsEnabled=true;}
    if(request!=job)return;
    connection.Text="●  Алиса AI";connection.ToolTip="Поле вопроса доступно";
   }
   await alice.Ask(q,a=>{if(request==job&&!job.IsCancellationRequested)ShowAnswer(a);},job.Token,
    next=>{if(request==job){phase=next;UpdateWait();}});
   job.Token.ThrowIfCancellationRequested();
   if(request!=job)return;
   connection.Text="●  Алиса AI   ·   "+(++count);completed=true;
  }catch(OperationCanceledException) when(job.IsCancellationRequested){
   if(request!=job)return;
   connection.Text=alice.Connected?"●  Алиса AI":"Алиса AI";
   if(latest==""){
    body.Children.Clear();Line("Ожидание остановлено",17,"#B9ADFF",true);
    Line(phase<Alice.Phase.Sending?"Вопрос не отправлен.":"Алиса может закончить уже отправленный запрос.",14);
    Line("Можно задать следующий вопрос.",14,"#9BE2D4");
   }
   completed=true;
  }catch(Exception ex){
   if(request!=job)return;
   if(!alice.Connected)connection.Text="Нет связи";
   status.Text=ex.Message;status.ToolTip=ex.Message;
   if(latest==""){if(phase<Alice.Phase.Sending)pendingQuestion=q;DisplayFailure(ex.Message);}
   badge.Text="●  Ошибка";
  }finally{
   if(request==job){
    request=null;inFlight=false;waiting.Reset();login.IsEnabled=link.IsEnabled=true;
    if(cancelButton!=null)cancelButton.Visibility=Visibility.Collapsed;
    if(completed&&!cmd.Armed&&!training)Idle();
   }
  }
 }
 async void ToggleVoice(object s,RoutedEventArgs e){
  if(speech!=null){speech.Cancel();mic.IsEnabled=false;return;}
  using var tok=new CancellationTokenSource();speech=tok;
  mic.Content="Отключить";status.Text="Загружаю Vosk…";badge.Text="●  Запуск";device.IsEnabled=false;
  uint input=inputs[selected].id;
  string? error=null;
  try{
   await Task.Run(()=>Voice.Listen(
    t=>Dispatcher.InvokeAsync(()=>{if(!tok.IsCancellationRequested){status.Text=t;if(t.StartsWith("Жду")){
     badge.Text="●  Готов";ready=listen.IsEnabled=teach.IsEnabled=true;viewer?.VoiceHint(true);
     terms.Content=t.Contains("RU + EN")?"RU + EN":"RU";
     terms.ToolTip=t.Contains("RU + EN")?"Русская речь и английские термины. Открыть личный словарь.":"Английская модель недоступна. Работает русский словарь C++. Нажми для настройки.";
    }}}),
    (p,f)=>Dispatcher.InvokeAsync(()=>{if(!tok.IsCancellationRequested)Heard(p,f);}),
    x=>Dispatcher.InvokeAsync(()=>{if(!tok.IsCancellationRequested)meter.Width=track.ActualWidth*x;}),
    ms=>Dispatcher.InvokeAsync(()=>{if(!tok.IsCancellationRequested)SilenceChanged(ms);}),
    ()=>cmd.Armed,()=>training,()=>inFlight||answerVisible||cmd.Alias.Length>0,input,tok.Token,s=>cmd.Strip(s)!=s));
  }catch(Exception ex){if(!tok.IsCancellationRequested)error=ex.Message;}
  finally{
   meter.Width=0;ready=listen.IsEnabled=teach.IsEnabled=false;device.IsEnabled=true;viewer?.VoiceHint(false);
   speech=null;cmd.Discard();training=false;teach.Content="Настроить слово";mic.IsEnabled=true;mic.Content="Вкл. голос";terms.Content="Словарь";terms.ToolTip="Личный словарь произношения";Idle();
   if(error!=null){status.Text="Голос недоступен · "+error;status.ToolTip=error;}
  }
 }
 void Type(object s,RoutedEventArgs e){
  var box=new TextBox{FontSize=16,Padding=new Thickness(10),AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var send=new Button{Content="Отправить  ·  Enter",Margin=new Thickness(0,10,0,0)};
  var dock=new DockPanel{Margin=new Thickness(14)};DockPanel.SetDock(send,Dock.Bottom);dock.Children.Add(send);dock.Children.Add(box);
  var dialog=new Window{Title="SponGe assist   •   Вопрос",Width=390,Height=210,Background=Background,Content=dock,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen};
  void Fire(){if(box.Text.Trim().Length>0){dialog.Close();Heard(box.Text,true,true);}}
  send.Click+=(_,_)=>Fire();dialog.Loaded+=(_,_)=>box.Focus();
  box.PreviewKeyDown+=(_,key)=>{if(key.Key==Key.Escape)dialog.Close();if(key.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){key.Handled=true;Fire();}};
  dialog.Show();
 }
 static int Test(){
  try{
   CheckTerms();
   var c=new Commands();
   if(c.Parse("просто речь").question!=""||c.Parse("Спонж, новая задача, переведи цикл")!=(true,"переведи цикл"))throw new Exception("command");
   if(c.Parse("спонж как сравнить два вектора все плюс плюс").question!="как сравнить два вектора в C++")throw new Exception("spoken C++");
   c.Parse("спонж");if(c.Parse("а в си плюс плюс")!=(false,"а в C++"))throw new Exception("followup");
   if(c.Parse("спонж новая задача")!=(true,"")||!c.Armed)throw new Exception("reset");
   c.Until=DateTime.MinValue;if(c.Parse("лишнее").question!="")throw new Exception("timeout");
   c.Alias="тест слово";
   if(c.Parse("тест слово переведи строка").question!="переведи строка")throw new Exception("alias");
   c.Parse("спонж");if(c.Parse("новые задача как сравнить два вектора")!=(true,"как сравнить два вектора"))throw new Exception("ASR variants");
   c.Discard();
   if(c.Collect("разговор")||!c.Collect("спонж")||c.TakeAfterSilence(4000)!=null)throw new Exception("wake guard");
   c.Collect("как сравнить");
   if(c.TakeAfterSilence(3999)!=null||!c.Collect("два вектора"))throw new Exception("early submit");
   if(c.TakeAfterSilence(3999)!=null||c.TakeAfterSilence(4000)!="как сравнить два вектора"||c.TakeAfterSilence(4100)!=null)throw new Exception("silence");
   c.Collect("отмена");c.Discard();if(c.TakeAfterSilence(4000)!=null)throw new Exception("cancellation");
   var app=new Application();var p=new Panel(true);var before=GetForegroundWindow();p.Show();
   static void Snapshot(Window w,string fileName){
    w.UpdateLayout();
    var h=new WindowInteropHelper(w).Handle;
    if((GetWindowLong(h,-20)&0x8000008)!=0x8000008||GetForegroundWindow()==h)throw new Exception("focus or topmost");
    var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.Width,(int)w.Height,96,96,PixelFormats.Pbgra32);bmp.Render(w);
    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
    using(var file=File.Create(fileName))png.Save(file);
   }
   p.ready=true;p.Idle();p.status.Text="Жду «Спонж»";p.badge.Text="●  Готов";p.connection.Text="●  Алиса AI   ·   1";p.mic.Content="Отключить";p.listen.IsEnabled=p.teach.IsEnabled=true;
   Snapshot(p,"welcome.png");
   var browser=new TermBrowser(p){ShowActivated=false};
   NoFocus(browser);browser.Show();
   browser.query.Text="unordered";
   if(browser.rows.Items.Count<4||browser.rows.SelectedItem==null)throw new Exception("catalog results");
   Snapshot(browser,"catalog.png");
   browser.query.Text="кью";
   var qtFilter=browser.filters.Children.OfType<Button>().First(b=>(string)b.Content=="Qt");
   qtFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(browser.rows.Items.Count<10||browser.rows.Items.Cast<CppCatalog.Entry>().Any(e=>e.Section!="Qt"))throw new Exception("section filter");
   Snapshot(browser,"catalog-qt.png");
   browser.query.Text="__missing__term__";
   if(browser.rows.Items.Count!=0||browser.copy.IsEnabled)throw new Exception("empty search");
   browser.Close();
   using(var pending=new CancellationTokenSource()){
    p.request=pending;p.inFlight=true;p.phase=Alice.Phase.Accepted;p.waiting.Restart();
    p.BeginQuestion("Как сравнить два вектора в C++?");
    p.Heard("спонж",true);p.Heard("как сравнить два вектора все плюс плюс",true);
    p.SilenceChanged(3800);
    if(p.badge.Text!="Через 1 с")throw new Exception("countdown not reproduced");
    p.SilenceChanged(4000);
    if(p.badge.Text!="●  Запрос"||p.request!=pending||p.cmd.Armed||!p.status.Text.StartsWith("Алиса готовит"))throw new Exception("countdown stuck");
    if(p.cancelButton?.Visibility!=Visibility.Visible)throw new Exception("cancel missing");
    Snapshot(p,"waiting.png");
    p.cancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(!pending.IsCancellationRequested||p.cancelButton.IsEnabled)throw new Exception("cancel button");
   }
   using(var pending=new CancellationTokenSource()){
    p.request=pending;p.Heard("отмена",true);
    if(!pending.IsCancellationRequested)throw new Exception("voice cancel");
    p.ClearChat(p,new RoutedEventArgs());
   }
   if(p.request!=null||p.inFlight||!p.link.IsEnabled||!p.login.IsEnabled)throw new Exception("cancel/clear");
   p.pendingQuestion="Как сравнить два вектора?";p.DisplayFailure("Ошибка подключения");
   p.ConnectionReady();p.ConnectionReady();
   if(p.errorVisible||p.pendingQuestion==null||p.body.Children[2] is not Button retry||!Equals(retry.Content,"Отправить вопрос")||p.alice.Connected)throw new Exception("pending question");
   Snapshot(p,"reconnected.png");
   p.ClearChat(p,new RoutedEventArgs());
   if(p.pendingQuestion!=null||p.errorVisible)throw new Exception("pending reset");
   p.PreviewAnswer();
   p.viewer!.UpdateLayout();
   if(p.alice.Connected||!p.demo||p.viewer.reader.ScrollableHeight<=0||p.viewer.blocks.Children.Count!=9)throw new Exception("local demo");
   p.Heard("вниз следующая страница",true);p.viewer.UpdateLayout();
   if(p.viewer.reader.VerticalOffset<=0)throw new Exception("demo page");
   p.Heard("закрыть",true);
   p.BeginQuestion("Как сравнить два вектора в C++?");
   const string sample="Используй оператор ==. Он сравнивает размеры векторов и соответствующие элементы по порядку.\n~~~cpp\n#include <vector>\n\nstd::vector<int> a{1, 2, 3};\nstd::vector<int> b{1, 2, 3};\n\nbool equal = (a == b);  // true\n~~~\nЕсли изменить порядок элементов в одном из векторов, результат будет false.";
   p.ShowAnswer(sample);
   var v=p.viewer!;
   Snapshot(p,"check.png");Snapshot(v,"answer.png");
   if(v.blocks.Children.Count!=3||v.ShowInTaskbar||!p.answerVisible||v.reader.ScrollableHeight>0&&v.Height<SystemParameters.WorkArea.Height-35)throw new Exception("answer layout");
   p.Heard("закрыть",false);p.Heard("как закрыть окно",true);
   if(!v.IsVisible)throw new Exception("partial closed");
   p.Heard("закрыть",true);p.ShowAnswer(sample+" Дальше.");
   if(!p.IsVisible||v.IsVisible||!p.latest.EndsWith("Дальше."))throw new Exception("stream resurrected answer");
   p.answerButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(!v.IsVisible)throw new Exception("reopen");
   p.Fold(p,new RoutedEventArgs());p.BeginQuestion("Короткий ответ");p.ShowAnswer("queue");v.UpdateLayout();
   if(!p.compact||v.Height>300)throw new Exception("compact");
   p.ShowAnswer(string.Concat(System.Linq.Enumerable.Repeat(sample+"\n",8)));v.UpdateLayout();
   if(v.reader.ScrollableHeight<=0||v.Height>SystemParameters.WorkArea.Height)throw new Exception("long answer");
   double page=v.reader.ViewportHeight;
   p.Heard("вниз",false);p.Heard("вниз по лестнице",true);v.UpdateLayout();
   if(v.reader.VerticalOffset!=0)throw new Exception("partial scroll");
   p.Heard("вниз",true);v.UpdateLayout();
   if(Math.Abs(v.reader.VerticalOffset-page/3)>1)throw new Exception("short scroll "+v.reader.VerticalOffset+" of "+page);
   p.Heard("вниз, следующая страница",true);v.UpdateLayout();
   if(Math.Abs(v.reader.VerticalOffset-4*page/3)>2)throw new Exception("page scroll");
   p.ShowAnswer(p.latest+"Продолжение");v.UpdateLayout();
   if(Math.Abs(v.reader.VerticalOffset-4*page/3)>2)throw new Exception("stream position");
   p.Heard("вверх предыдущая страница",true);p.Heard("вверх",true);v.UpdateLayout();
   if(v.reader.VerticalOffset>2)throw new Exception("scroll back");
   p.cmd.Arm();p.Heard("вниз",true);v.UpdateLayout();
   if(v.reader.VerticalOffset>2||p.cmd.Draft!="вниз")throw new Exception("dictation");
   p.cmd.Discard();
   Snapshot(v,"long-answer.png");
   v.bigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));v.UpdateLayout();
   p.ClearChat(p,new RoutedEventArgs());if(v.IsVisible||p.latest!=""||p.viewer!=null)throw new Exception("clear");
   CheckWindowPositions();
   if(GetForegroundWindow()!=before)throw new Exception("foreground changed");
   p.Close();File.WriteAllText("test.log","OK. Saved positions, reopen, new chat, restart, long answers, missing monitor. Foreground unchanged: "+(GetForegroundWindow()==before));return 0;
  }catch(Exception ex){File.WriteAllText("test.log",ex.ToString());return 1;}
 }
}
