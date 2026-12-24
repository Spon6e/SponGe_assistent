using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class TermBrowser : Window {
 string section="Все";
 readonly string[] sections={"Все","C++","Алгоритмы","Потоки","Qt","CMake","GoogleTest"};
 void Choose(string value){
  section=value;
  foreach(Button b in filters.Children){
   bool active=(string)b.Content==section;
   b.Background=new SolidColorBrush(active?Color.FromRgb(64,57,99):Color.FromRgb(40,41,57));
   b.Foreground=new SolidColorBrush(active?Color.FromRgb(231,223,255):Color.FromRgb(186,187,209));
   b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
  }
  Refresh();
 }
 internal TermBrowser(Window owner){
  InitializeComponent();
  Owner=owner;
  Resources[typeof(Button)]=owner.FindResource(typeof(Button));
  Height=Math.Min(Height,SystemParameters.WorkArea.Height-20);
  Width=Math.Min(Width,SystemParameters.WorkArea.Width-20);
  query.TextChanged+=(_,_)=>Refresh();
  rows.SelectionChanged+=(_,_)=>{
   copy.IsEnabled=rows.SelectedItem!=null;
   status.Text=copy.IsEnabled?"Ctrl+C   ·   Копировать имя":"";
  };
  copy.Click+=(_,_)=>CopyCode();
  rows.MouseDoubleClick+=(_,e)=>{
   if(ItemsControl.ContainerFromElement(rows,e.OriginalSource as DependencyObject) is ListBoxItem)CopyCode();
  };
  PreviewKeyDown+=(_,e)=>{
   if(e.Key==Key.C&&Keyboard.Modifiers==ModifierKeys.Control&&(!query.IsKeyboardFocusWithin||query.SelectionLength==0)){
    CopyCode();e.Handled=true;
   }
   if(e.Key==Key.Down&&query.IsKeyboardFocusWithin&&rows.Items.Count>0){
    rows.Focus();e.Handled=true;
   }
  };
  Loaded+=(_,_)=>{if(ShowActivated)query.Focus();};
  foreach(string name in sections){
   int n=CppCatalog.Search("",name).Count();
   var filter=new Button{Content=name,Margin=new Thickness(0,0,6,5),Padding=new Thickness(11,6,11,6),
    ToolTip="Записей в разделе — "+n,Focusable=true};
   filter.Click+=(_,_)=>Choose(name);
   filters.Children.Add(filter);
  }
  Choose("Все");
 }
 void Refresh(){
  var found=CppCatalog.Search(query.Text.Trim(),section).ToArray();
  rows.ItemsSource=found;
  count.Text=found.Length.ToString("#,0",System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))+" из "+
    CppCatalog.Entries.Count.ToString("#,0",System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
  empty.Visibility=found.Length==0?Visibility.Visible:Visibility.Collapsed;
  placeholder.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
  if(found.Length>0){rows.SelectedIndex=0;rows.ScrollIntoView(found[0]);}
 }
 void CopyCode(){
  if(rows.SelectedItem is not CppCatalog.Entry term)return;
  try{Clipboard.SetDataObject(term.Code,true);status.Text="Имя скопировано";}
  catch(System.Runtime.InteropServices.ExternalException){status.Text="Буфер обмена занят";}
 }
}
