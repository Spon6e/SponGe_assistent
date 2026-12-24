using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

public partial class Panel {
 // Run only from --test. The actual user layout is never read or overwritten.
 static void CheckWindowPositions(){
  var temp=Directory.CreateTempSubdirectory("SponGeLayout-");
  var path=Path.Combine(temp.FullName,"layout.json");
  static void At(Window w,Point expected,string step){
   w.UpdateLayout();
   if(!w.IsVisible||Math.Abs(w.Left-expected.X)>1||Math.Abs(w.Top-expected.Y)>1)
    throw new Exception($"{step}: expected {expected.X},{expected.Y}, got {w.Left},{w.Top}");
  }
  Panel? p=null;
  try{
   File.WriteAllText(path,"{broken");
   p=new Panel(true,path);p.Show();p.UpdateLayout();
   var area=DesktopArea.Find(p);
   var work=area.Work;
   if(p.positions.Panel!=null||p.positions.Answer!=null)throw new Exception("invalid settings");
   p.BeginQuestion("Первый вопрос");p.ShowAnswer("Короткий ответ");
   var v=p.viewer!;
   if(p.positions.Answer!=null)throw new Exception("automatic placement saved");
   // As after DragMove, commit the two new positions independently.
   p.Left=work.Left+9;p.Top=work.Top+16;p.RememberPanelMove();
   var panelPoint=new Point(p.Left,p.Top);
   v.Left=work.Left+19;v.Top=work.Top+Math.Floor(work.Height*0.42);v.RememberMove();
   var answerPoint=new Point(v.Left,v.Top);
   double width=v.Width;
   if(!File.Exists(path)||v.Top<=work.Top+2)throw new Exception("move was not recorded");
   p.ShowAnswer(DemoText);At(v,answerPoint,"answer growth");
   if(v.reader.ScrollableHeight<=0||v.Top+v.Height>work.Bottom+1)throw new Exception("answer overflow");
   v.bigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));At(v,answerPoint,"zoom");
   p.Heard("закрыть",true);
   p.answerButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));At(v,answerPoint,"reopen");
   p.ClearChat(p,new RoutedEventArgs());
   p.BeginQuestion("Новая задача");p.ShowAnswer("queue");
   At(p.viewer!,answerPoint,"new task");At(p,panelPoint,"independent panel");
   p.Fold(p,new RoutedEventArgs());p.Fold(p,new RoutedEventArgs());At(p,panelPoint,"unfold");
   p.Left=work.Left+30;p.RememberPanelMove();panelPoint=new Point(p.Left,p.Top);
   p.BeginQuestion("Уточнение");p.ShowAnswer("Очередь");
   At(p.viewer!,answerPoint,"follow-up after panel move");
   p.Close();p=new Panel(true,path);p.Show();At(p,panelPoint,"panel restart");
   p.PreviewAnswer();At(p.viewer!,answerPoint,"answer restart");
   if(Math.Abs(p.viewer!.Width-width)>1)throw new Exception("answer width");
   var other=new DesktopArea("left",new Rect(-1600,-30,1600,900));
   if(other.Restore(new SavedPlace("left",20,42,760),760,200)!=new Point(-1580,12))throw new Exception("negative monitor origin");
   var missing=new SavedPlace("unplugged",50000,50000,760);
   p.positions.RememberPanel(missing);p.positions.RememberAnswer(missing);
   p.Close();p=new Panel(true,path);p.Show();p.PreviewAnswer();
   foreach(Window w in new Window[]{p,p.viewer!}){
    if(w.Left<work.Left-1||w.Top<work.Top-1||w.Left+w.Width>work.Right+1||w.Top+w.Height>work.Bottom+1)
     throw new Exception("off-screen after monitor change");
   }
  }finally{
   p?.Close();
   File.Delete(path);File.Delete(path+".tmp");temp.Delete();
  }
 }
}
