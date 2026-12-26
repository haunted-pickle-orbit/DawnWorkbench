using System.IO.Compression;
using System.IO;
using System.Security.Cryptography;
using DawnSetup;
class SetupCheck
{
 [STAThread] public static void Main()
 {
   static void Check(bool pass,string label){if(!pass)throw new Exception(label); Console.WriteLine("OK: "+label);}
   Directory.CreateDirectory(Path.GetDirectoryName(Package.Shortcut)!);
   using(var stream=new MemoryStream()) {
     using(var write=new ZipArchive(stream,ZipArchiveMode.Create,true)){using var a=write.CreateEntry("../wrong.exe").Open();a.WriteByte(1);}
     stream.Position=0;using var bad=new ZipArchive(stream,ZipArchiveMode.Read);
     try{Package.VerifyZip(bad);throw new Exception();}catch(InvalidDataException){Check(true,"Zip traversal blocked");}
   }
   var app=new System.Windows.Application(); var holder=new SetupWindow(false); var ui=(System.Windows.FrameworkElement)holder.Content; holder.Content=null;
   ui.Measure(new System.Windows.Size(554,440));ui.Arrange(new System.Windows.Rect(0,0,554,440));ui.UpdateLayout();
   var img=new System.Windows.Media.Imaging.RenderTargetBitmap(554,440,96,96,System.Windows.Media.PixelFormats.Pbgra32);img.Render(ui);
   var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));using(var file=File.Create(Path.Combine(AppContext.BaseDirectory,"ui.png")))encoder.Save(file);
   var extra=Path.Combine(Package.Target,"other.txt");
   Directory.CreateDirectory(Package.Target);File.WriteAllText(extra,"keep");
   try{Package.Install();throw new Exception();}catch(IOException){Check(File.ReadAllText(extra)=="keep","Preserves foreign folder");}
   File.Delete(extra);
   Package.Install();Package.Install();
   Check(File.Exists(Package.Executable)&&File.Exists(Package.Shortcut)&&Package.IsRegistered(),"Install, repeat, shortcut");
   File.WriteAllText(extra,"mine");Check(Package.Remove()==1,"One unrelated file");
   Check(!File.Exists(Package.Shortcut)&&!File.Exists(Package.Executable)&&File.ReadAllText(extra)=="mine"&&!Package.IsRegistered(),"Uninstall preserves unrelated file");
   File.Delete(extra);Package.Install();Package.Remove();Check(!Directory.Exists(Package.Target),"Empty folder removed");
   Directory.CreateDirectory(Package.Target); var self=Path.Combine(Package.Target,"Setup.exe");
   File.WriteAllText(self,"temporary helper test");
   var h=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(self)));
   using var helper=Package.StartCleanup(new(){["Setup.exe"]=h});
   helper.StandardInput.WriteLine("finish");helper.StandardInput.Close();helper.WaitForExit(8000);
   Check(helper.HasExited&&helper.ExitCode==0&&!Directory.Exists(Package.Target),"Verified cleanup on exit");
 }
}
