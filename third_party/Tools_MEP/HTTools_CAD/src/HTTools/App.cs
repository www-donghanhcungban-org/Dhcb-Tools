using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.Runtime;
using HTTools.Core;

[assembly: ExtensionApplication(typeof(HTTools.App))]

namespace HTTools
{
    /// <summary>Điểm vào: AutoCAD tự nạp HTTools.dll khi khởi động (bundle trong ApplicationPlugins).</summary>
    public class App : IExtensionApplication
    {
        public void Initialize()
        {
            Log.Info("Nạp HTTools " + Env.Version + " - " + Env.Runtime + (Env.IsConsole ? " (accoreconsole)" : ""));
            if (Env.IsConsole) return;
            try { StartUi(); }
            catch (System.Exception ex) { Log.Error("Initialize", ex); }
        }

        // Tách riêng để accoreconsole không phải nạp phần giao diện (acmgd).
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void StartUi() => Ui.UiHooks.Start();

        public void Terminate() { }
    }
}
