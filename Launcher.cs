using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Launcher {
    internal const string Product = "抖音收藏音乐";
    internal static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DyFavoriteMusic");
    internal static Stream Resource(string name) {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null) throw new FileNotFoundException(name);
        return stream;
    }
    internal static string Script(string name) {
        using (var reader = new StreamReader(Resource(name))) return reader.ReadToEnd();
    }
    static Assembly Resolve(object sender, ResolveEventArgs args) {
        var name = new AssemblyName(args.Name).Name;
        if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
        using (var stream = Resource(name + ".dll"))
        using (var buffer = new MemoryStream()) {
            stream.CopyTo(buffer);
            return Assembly.Load(buffer.ToArray());
        }
    }
    internal static string PrepareLoader() {
        byte[] bytes;
        using (var input = Resource("WebView2Loader.dll"))
        using (var buffer = new MemoryStream()) { input.CopyTo(buffer); bytes = buffer.ToArray(); }
        using (var hash = SHA256.Create()) {
            var folder = Path.Combine(Data, "Runtime", BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", ""));
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "WebView2Loader.dll");
            if (!File.Exists(file)) {
                var temp = file + "." + Guid.NewGuid().ToString("N");
                try { File.WriteAllBytes(temp, bytes); File.Move(temp, file); }
                catch (IOException) { if (!File.Exists(file)) throw; }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            using (var saved = File.OpenRead(file))
                if (!BitConverter.ToString(hash.ComputeHash(saved)).Equals(BitConverter.ToString(hash.ComputeHash(bytes)))) throw new IOException("播放器组件校验失败。");
            return folder;
        }
    }
    [STAThread]
    static void Main() {
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool owner;
        using(var guard=new System.Threading.Mutex(true,@"Local\DyFavoriteMusic.Preview02",out owner)){
            if(!owner){MessageBox.Show("播放器已打开。",Product);return;}
            try{Application.Run(new PlayerWindow());}finally{guard.ReleaseMutex();}
        }
    }
}


