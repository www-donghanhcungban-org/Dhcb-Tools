using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Storage;
namespace HT2.Issue {
public static class Pdf {
 static string Embedded(string name){
   using(var reader=new StreamReader(typeof(Pdf).Assembly.GetManifestResourceStream(name),Encoding.UTF8))return reader.ReadToEnd();
 }
 static string Runtime=>Embedded("runtime.txt").Trim();
 internal static bool Available=>Runtime.StartsWith(@"C:\Program Files\WindowsApps\OpenAI.CodexPrimaryRuntime.",StringComparison.OrdinalIgnoreCase)&&File.Exists(Runtime);
 internal static void Replace(string folder,string original,int[] indexes,string[] ids){
   File.WriteAllLines(Path.Combine(folder,"Replace.txt"),new[]{original,string.Join(",",indexes)}.Concat(ids),Encoding.UTF8);
   var si=new ProcessStartInfo(Runtime,"-I -B -X utf8 -"){
    RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
   si.EnvironmentVariables["TEMP"]=si.EnvironmentVariables["TMP"]=folder;
   using(var p=Process.Start(si)){
    try{p.PriorityClass=ProcessPriorityClass.Idle;}catch(InvalidOperationException){}
    var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
    p.StandardInput.Write(Embedded("patch.py"));p.StandardInput.Close();
    if(!p.WaitForExit(30000)){p.Kill();throw new TimeoutException("PDF");}
    File.WriteAllText(Path.Combine(folder,"PDFCheck.txt"),stdout.Result+stderr.Result);
    Rules.Require(p.ExitCode==0&&stdout.Result.StartsWith("OK "),"Không xác nhận được trang PDF. Xuất lại bằng Revit.");
   }
 }
 static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op){for(int i=0;op.Status==Windows.Foundation.AsyncStatus.Started;i++){if(i>3000) throw new TimeoutException();System.Threading.Thread.Sleep(10);}return op.GetResults();} public static void Verify(string path,int expected){
   Task.Run(()=>{
    var file=Wait(StorageFile.GetFileFromPathAsync(path));
    var doc=Wait(PdfDocument.LoadFromFileAsync(file));
    Rules.Require(doc.PageCount==expected&&expected>0,"Sai số trang PDF: "+doc.PageCount+"/"+expected);
    for(uint i=0;i<doc.PageCount;i++)using(var page=doc.GetPage(i)){
      Rules.Require(page.Size.Width>0&&page.Size.Height>0,"Trang lỗi "+(i+1));
    }
   }).GetAwaiter().GetResult();
 }
}
}

