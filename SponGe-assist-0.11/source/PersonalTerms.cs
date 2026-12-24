using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class PersonalTerms {
 readonly Dictionary<string,string> words=new(StringComparer.OrdinalIgnoreCase);
 readonly Regex? match;
 public string Text{get;}
 public PersonalTerms(string value){
  Text=value.Trim();
  int number=0;
  foreach(var row in Text.ReplaceLineEndings("\n").Split('\n')){
   number++;
   if(string.IsNullOrWhiteSpace(row))continue;
   var parts=row.Split('=',StringSplitOptions.TrimEntries);
   if(parts.Length!=2||parts[0].Length is 0 or >100||parts[1].Length is 0 or >100||
    !Regex.IsMatch(parts[1],@"^[\p{L}_][\p{L}\d_:<>.+#-]*$"))
    throw new FormatException($"Строка {number}. Укажи фразу и имя через знак =");
   var key=Regex.Replace(parts[0],@"\s+"," ");
   if(!words.TryAdd(key,parts[1]))throw new FormatException($"Строка {number} повторяет уже заданную фразу.");
  }
  if(words.Count>0)match=new Regex(@"(?<!\w)(?:"+string.Join("|",words.Keys.OrderByDescending(x=>x.Length).Select(Regex.Escape))+@")(?!\w)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 }
 public string Apply(string question)=>match?.Replace(question,m=>words[m.Value])??question;
}

public partial class Panel {
 readonly string termsFile=Path.Combine(Alice.Root,"cpp-terms.txt");
 Window? dictionary;
 string lastHeard="";
 void EditTerms(object s,RoutedEventArgs e){
  if(dictionary!=null){dictionary.Activate();return;}
  var win=dictionary=new Window{Title="SponGe assist   •   Словарь",Owner=this,Width=496,Height=512,MinWidth=430,MinHeight=436,
    Topmost=true,Background=ColorOf("#191925"),Foreground=ColorOf("#F5F3FF"),FontFamily=new FontFamily("Segoe UI"),
    WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
  win.Resources[typeof(Button)]=Resources[typeof(Button)];
  var main=new DockPanel{Margin=new Thickness(22)};
  win.Content=main;
  void Label(string str,double size,string color){
   var t=new TextBlock{Text=str,Foreground=ColorOf(color),FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,9)};
   DockPanel.SetDock(t,Dock.Top);main.Children.Add(t);
  }
  var browse=new Button{Content="Термины C++   ·   "+CppCatalog.Entries.Count.ToString("#,0",System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))+"     ›", 
   Foreground=ColorOf("#BFB3FF"),Background=ColorOf("#302D49"),FontSize=15,Padding=new Thickness(10,11,10,11),
   Margin=new Thickness(0,0,0,16),ToolTip="Найти термин и узнать, как его произнести"};
  DockPanel.SetDock(browse,Dock.Top);main.Children.Add(browse);
  browse.Click+=(_,_)=>new TermBrowser(win).ShowDialog();
  Label("Личные замены",21,"#F5F3FF");
  Label("Запиши, что услышал SponGe, и точное имя из кода. Каждую замену начинай с новой строки.",14,"#C5C6DF");
  Label("Например     моя функция = myFunction",14,"#9BE2D4");
  if(lastHeard!=""){
   var preview=new TextBox{Text=lastHeard,IsReadOnly=true,FontSize=13,Background=Brushes.Transparent,Foreground=ColorOf("#C1B5FF"),
    BorderThickness=new Thickness(0),Margin=new Thickness(0,0,0,8),ToolTip="Последняя диктовка до текстовых замен. Можно выделить фрагмент и скопировать."};
   DockPanel.SetDock(preview,Dock.Top);main.Children.Add(preview);
  }
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  DockPanel.SetDock(actions,Dock.Bottom);main.Children.Add(actions);
  var cancel=new Button{Content="Отмена",Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,0,10,0)};
  var save=new Button{Content="Сохранить",Background=ColorOf("#B9ACFF"),Foreground=ColorOf("#18132C"),Padding=new Thickness(16,8,16,8)};
  actions.Children.Add(cancel);actions.Children.Add(save);
  var hint=new TextBlock{Text="Применяется к голосовым вопросам. Ввод с клавиатуры не меняется.",FontSize=12,Foreground=ColorOf("#B9BACE"),Margin=new Thickness(0,8,0,12),TextWrapping=TextWrapping.Wrap};
  DockPanel.SetDock(hint,Dock.Bottom);main.Children.Add(hint);
  var box=new TextBox{Text=cmd.Terms.Text,Foreground=ColorOf("#EAEAF8"),Background=ColorOf("#10101B"),BorderBrush=ColorOf("#49465D"),
   FontFamily=new FontFamily("Consolas"),FontSize=15,Padding=new Thickness(10),AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
  main.Children.Add(box);
  win.Loaded+=(_,_)=>box.Focus();
  win.Closed+=(_,_)=>dictionary=null;
  cancel.Click+=(_,_)=>win.Close();
  win.PreviewKeyDown+=(_,key)=>{if(key.Key==Key.Escape)win.Close();};
  save.Click+=(_,_)=>{
   try{
    var next=new PersonalTerms(box.Text);
    Directory.CreateDirectory(Alice.Root);
    File.WriteAllText(termsFile+".tmp",next.Text);
    File.Move(termsFile+".tmp",termsFile,true);
    cmd.Terms=next;win.Close();
   }catch(Exception err)when(err is FormatException or IOException or UnauthorizedAccessException){
    hint.Text=err is FormatException?err.Message:"Не удалось сохранить словарь. Проверь доступ к папке SponGe.";
    hint.Foreground=ColorOf("#FFBCB4");
   }
  };
  win.Show();
 }
 static void CheckTerms(){
  var c=new Commands();
  void TestTerm(string raw,string expected){
   var parsed=c.Parse("спонж "+raw);
   if(parsed.question!=expected)throw new Exception($"term {raw} -> {parsed.question}, expected {expected}");
  }
  TestTerm("покажи как работает она ртр мам","покажи как работает std::unordered_map");
  TestTerm("что такое ан ордеред мэп","что такое std::unordered_map");
  TestTerm("покажи unordered map и unordered set","покажи std::unordered_map и std::unordered_set");
  TestTerm("как работает пуш бэк","как работает push_back");
  TestTerm("чем отличается она ртр мам от мэп","чем отличается std::unordered_map от std::map");
  TestTerm("покажи пример анордерд сет","покажи пример std::unordered_set");
  TestTerm("покажи как работает мама","покажи как работает мама");
  TestTerm("переведи слово сет","переведи слово сет");
  TestTerm("покажи как работает обычная карта","покажи как работает обычная карта");
  TestTerm("как работает файнд иф нот","как работает std::find_if_not");
  TestTerm("пример рейнджес сорт","пример std::ranges::sort");
  TestTerm("объясни чем отличается лок гард от юник лок","объясни чем отличается std::lock_guard от std::unique_lock");
  TestTerm("что такое мьютекс и кондишн вэриабл","что такое std::mutex и std::condition_variable");
  TestTerm("покажи пример статик каст и динамик каст","покажи пример static_cast и dynamic_cast");
  TestTerm("как работает стринг вью","как работает std::string_view");
  TestTerm("сравни мейк шэрд и мейк юник","сравни std::make_shared и std::make_unique");
  TestTerm("покажи push front и push back","покажи push_front и push_back");
  TestTerm("покажи std::ranges::sort и std::sort","покажи std::ranges::sort и std::sort");
  TestTerm("переведи слово стринг","переведи слово стринг");
  TestTerm("покажи в питоне стринг вью","покажи в питоне стринг вью");
  TestTerm("объясни как работает лист бумаги","объясни как работает лист бумаги");
  TestTerm("покажи как работает ирейз иф","покажи как работает std::erase_if");
  TestTerm("чем отличается кью стринг от стринг вью","чем отличается QString от std::string_view");
  TestTerm("объясни кью пуш баттон","объясни QPushButton");
  TestTerm("как работает файнд пэкэдж","как работает find_package");
  TestTerm("объясни ресайз энд оверрайт","объясни resize_and_overwrite");
  TestTerm("как работает рейнджес файнд иф","как работает std::ranges::find_if");
  TestTerm("сравни кью мьютекс и мьютекс","сравни QMutex и std::mutex");
  TestTerm("переведи слова кью стринг","переведи слова кью стринг");
  TestTerm("почему не компилируется std::erase_if","почему не компилируется std::erase_if");
  foreach(var entry in CppCatalog.Entries){
   foreach(string phrase in entry.Local)
    if(CppCatalog.Rewrite("покажи "+phrase,true)!="покажи "+entry.Code)throw new Exception("alias: "+phrase);
  }
  if(CppCatalog.Entries.Count<6700||CppCatalog.Search("unordered map").First().Code!="std::unordered_map"||
    CppCatalog.Search("unordered").First().Group!="Контейнеры"||
    CppCatalog.Search("Q_OBJECT").First().Code!="Q_OBJECT"||
    CppCatalog.Search("resize_and_overwrite","C++").First().Code!="resize_and_overwrite"||
    CppCatalog.Search("erase_if","C++").First().Code!="std::erase_if"||
    CppCatalog.Search("QMutex","C++").Any()||
    CppCatalog.Search("мьютекс","Qt").First().Code!="QMutex"||
    CppCatalog.Search("мьютекс").First().Code!="std::mutex")throw new Exception("C++ catalog search");
  c.Collect("спонж новая задача покажи как работает она");c.Collect("ртр мам");
  if(c.Parse(c.TakeAfterSilence(4000)!)!=(true,"покажи как работает std::unordered_map"))throw new Exception("split code phrase");
  c.Terms=new PersonalTerms("моя функция = myFunction\nмоя = mine");
  TestTerm("как работает моя функция","как работает myFunction");
  TestTerm("переведи моя функция","переведи моя функция");
  if(c.Parse("моя функция она ртр мам",true).question!="моя функция она ртр мам")throw new Exception("manual changed");
 }
}
