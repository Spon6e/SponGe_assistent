using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;

// Coordinates are offsets from the chosen monitor's usable top-left corner,
// in the same WPF units as Window.Left and Window.Top.
internal sealed record SavedPlace(string Device,double X,double Y,double Width){
 internal bool Valid=>!string.IsNullOrEmpty(Device)&&double.IsFinite(X)&&double.IsFinite(Y)
  &&X>=0&&Y>=0&&Width>0&&double.IsFinite(Width);
}

internal sealed class WindowPositions {
 sealed record Settings(SavedPlace? Panel,SavedPlace? Answer);
 readonly string? file;
 public SavedPlace? Panel{get;private set;}
 public SavedPlace? Answer{get;private set;}

 public WindowPositions(string? path){
  file=path;
  if(file==null||!File.Exists(file))return;
  try{
   var saved=JsonSerializer.Deserialize<Settings>(File.ReadAllText(file));
   if(saved?.Panel is {Valid:true} p)Panel=p;
   if(saved?.Answer is {Valid:true} a)Answer=a;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){}
 }
 public void RememberPanel(SavedPlace place){Panel=place;Save();}
 public void RememberAnswer(SavedPlace place){Answer=place;Save();}
 void Save(){
  if(file==null)return;
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(file)!);
   File.WriteAllText(file+".tmp",JsonSerializer.Serialize(new Settings(Panel,Answer)));
   File.Move(file+".tmp",file,true);
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException){
   // The in-memory positions still survive new chats if the folder is read-only.
  }
 }
}

internal readonly record struct DesktopArea(string Device,Rect Work){
 [StructLayout(LayoutKind.Sequential)]struct Bounds{public int left,top,right,bottom;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct MonitorInfo{
  public int size;public Bounds monitor,area;public int flags;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string device;
 }
 delegate bool MonitorCallback(IntPtr monitor,IntPtr dc,IntPtr bounds,IntPtr data);
 [DllImport("user32")]static extern IntPtr MonitorFromWindow(IntPtr hwnd,int flags);
 [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
 [DllImport("user32")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorCallback callback,IntPtr data);

 public static DesktopArea Find(Window reference,string? preferred=null){
  if(PresentationSource.FromVisual(reference) is not HwndSource src)return new("primary",SystemParameters.WorkArea);
  var transform=src.CompositionTarget.TransformFromDevice;
  DesktopArea? Read(IntPtr handle){
   var info=new MonitorInfo{size=Marshal.SizeOf<MonitorInfo>()};
   if(!GetMonitorInfoW(handle,ref info))return null;
   var r=info.area;
   if(r.right<=r.left||r.bottom<=r.top)return null;
   return new(info.device,Rect.Transform(new Rect(r.left,r.top,r.right-r.left,r.bottom-r.top),transform));
  }
  var current=Read(MonitorFromWindow(src.Handle,2))??new DesktopArea("primary",SystemParameters.WorkArea);
  if(preferred==null||preferred==current.Device)return current;
  // A disconnected display must never strand a window off screen.
  var result=current;
  EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(handle,_,_,_)=>{
   if(Read(handle) is not DesktopArea candidate||candidate.Device!=preferred)return true;
   result=candidate;return false;
  },IntPtr.Zero);
  return result;
 }
 public SavedPlace Capture(Window window)=>new(Device,Math.Max(0,window.Left-Work.Left),Math.Max(0,window.Top-Work.Top),window.Width);
 public Point Constrain(double x,double y,double width,double height)=>new(
  Math.Clamp(x,Work.Left,Math.Max(Work.Left,Work.Right-width)),
  Math.Clamp(y,Work.Top,Math.Max(Work.Top,Work.Bottom-height)));
 public Point Restore(SavedPlace place,double width,double height)=>Constrain(Work.Left+place.X,Work.Top+place.Y,width,height);
}
