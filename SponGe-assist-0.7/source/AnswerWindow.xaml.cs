using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

public partial class AnswerWindow : Window {
 readonly Panel panel;
 readonly Action dismiss;
 int textSize=18;
 string answer="";
 Rect work;
 bool positioned;
 public AnswerWindow(Panel owner,Action close){
  InitializeComponent();
  panel=owner;Owner=owner;dismiss=close;
  Resources[typeof(Button)]=panel.Resources[typeof(Button)];
  reader.ScrollChanged+=(_,e)=>{if(e.ExtentHeightChange!=0||e.ViewportHeightChange!=0)VoiceHint(voiceOn);};
  Panel.NoFocus(this);
 }
 [StructLayout(LayoutKind.Sequential)]struct Bounds{public int left,top,right,bottom;}
 [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public int size;public Bounds monitor,area;public int flags;}
 [DllImport("user32")]static extern IntPtr MonitorFromWindow(IntPtr hwnd,int flags);
 [DllImport("user32")]static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
 static Rect WorkArea(Window window){
  var src=(HwndSource)PresentationSource.FromVisual(window);
  var info=new MonitorInfo{size=Marshal.SizeOf<MonitorInfo>()};
  if(src==null||!GetMonitorInfoW(MonitorFromWindow(src.Handle,2),ref info))return SystemParameters.WorkArea;
  var r=info.area;
  return Rect.Transform(new Rect(r.left,r.top,r.right-r.left,r.bottom-r.top),src.CompositionTarget.TransformFromDevice);
 }
 void MoveWindow(object s,MouseButtonEventArgs e){
  if(e.LeftButton!=MouseButtonState.Pressed)return;
  DragMove();positioned=true;work=WorkArea(this);Fit();
 }
 void Dismiss(object s,RoutedEventArgs e)=>dismiss();
 bool voiceOn;
 internal void VoiceHint(bool listening){
  voiceOn=listening;
  hint.Text=!listening?"Голос выключен":reader.ScrollableHeight>0?
    "«Вниз»   ·   «Вниз следующая страница»   ·   «Закрыть»":"Скажи «закрыть», чтобы убрать ответ";
  hint.ToolTip=listening?"Без «Спонж». «Вниз» и «вверх» — треть экрана. «Вниз следующая страница» и «вверх предыдущая страница» — целый экран. «Закрыть» — убрать ответ.":null;
 }
 internal void MoveBy(double pages){
  reader.UpdateLayout();
  double y=Math.Clamp(reader.VerticalOffset+pages*reader.ViewportHeight,0,reader.ScrollableHeight);
  reader.ScrollToVerticalOffset(y);
  reader.UpdateLayout();
 }
 internal void Present(string text,bool listening,bool demo){
  titleText.Text=demo?"Пример ответа":"Ответ Алисы";
  answer=text;VoiceHint(listening);
  if(!IsVisible){
   work=WorkArea(panel);
   double leftSpace=panel.Left-work.Left-30,rightSpace=work.Right-panel.Left-panel.Width-30;
   double side=Math.Max(leftSpace,rightSpace);
   Width=Math.Min(760,side>=530?side:work.Width-32);
   Left=leftSpace>=rightSpace?panel.Left-Width-14:panel.Left+panel.Width+14;
   Top=panel.Top;
   positioned=false;
  }
  RenderText();
  if(!IsVisible){reader.ScrollToTop();Show();}
 }
 void Fit(){
  // Measure wrapped paragraphs and code before showing the window. Only
  // answers longer than the available work area need a scroll bar.
  content.Measure(new Size(Width-20,double.PositiveInfinity));
  double limit=work.Height-32;
  if(!positioned&&work.Width<Width+panel.Width+30){
   double above=panel.Top-work.Top-30,below=work.Bottom-panel.Top-panel.Height-30;
   if(Math.Max(above,below)>340){
    limit=Math.Max(above,below);
    Top=below>=above?panel.Top+panel.Height+14:work.Top+16;
   }
  }
  Height=Math.Min(limit,Math.Max(200,Math.Ceiling(content.DesiredSize.Height)+118));
  Left=Math.Clamp(Left,work.Left+14,Math.Max(work.Left+14,work.Right-Width-14));
  Top=Math.Clamp(Top,work.Top+14,Math.Max(work.Top+14,work.Bottom-Height-14));
 }
 void ScaleText(object sender,RoutedEventArgs e){
  textSize=Math.Clamp(textSize+(sender==bigger?2:-2),14,28);
  smaller.IsEnabled=textSize>14;bigger.IsEnabled=textSize<28;
  RenderText();
 }
 static async void Copy(Button button,string text){
  if(!button.IsEnabled)return;
  var caption=button.Content;
  button.IsEnabled=false;
  try{Clipboard.SetText(text);button.Content="Скопировано";}catch{button.Content="Буфер занят";}
  await Task.Delay(1200);button.Content=caption;button.IsEnabled=true;
 }
 void CopyAnswer(object s,RoutedEventArgs e)=>Copy(copyAll,Regex.Replace(answer,@"(?m)^~~~[^\n]*\n?","").Trim());
 static Brush ColorOf(string c)=>(Brush)new BrushConverter().ConvertFromString(c)!;
 void RenderText(){
  blocks.Children.Clear();
  var parts=Regex.Split(answer,@"(?m)^~~~([^\n]*)\n?");
  for(int i=0;i<parts.Length;i+=2){
   string text=parts[i].Trim('\r','\n');
   if(text.Length==0)continue;
   if(i%4==0){
    blocks.Children.Add(new TextBlock{Text=text,FontSize=textSize,LineHeight=Math.Round(textSize*1.48),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,13)});
    continue;
   }
   string lang=parts[i-1].Trim();
   var copy=new Button{Content="Копировать код",FontSize=12,Padding=new Thickness(9,4,9,4)};
   copy.Click+=(_,_)=>Copy(copy,text);
   var row=new DockPanel{Margin=new Thickness(0,0,0,10)};
   DockPanel.SetDock(copy,Dock.Right);row.Children.Add(copy);
   row.Children.Add(new TextBlock{Text=lang==""?"Код":lang,FontFamily=new FontFamily("Consolas"),FontSize=14,VerticalAlignment=VerticalAlignment.Center,Foreground=ColorOf("#B6B2D3"),TextTrimming=TextTrimming.CharacterEllipsis});
   var stack=new StackPanel();
   stack.Children.Add(row);
   stack.Children.Add(new TextBlock{Text=text,FontFamily=new FontFamily("Consolas"),Foreground=ColorOf("#A1EBD6"),FontSize=textSize-1,LineHeight=Math.Round((textSize-1)*1.42),TextWrapping=TextWrapping.Wrap});
   blocks.Children.Add(new Border{Background=ColorOf("#0D111C"),BorderBrush=ColorOf("#303347"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(16,12,16,15),Margin=new Thickness(0,0,0,14),Child=stack});
  }
  Fit();
 }
}

