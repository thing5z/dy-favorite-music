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
        Application.Run(new PlayerWindow());
    }
}

internal sealed class PlayerWindow : Form {
    const string Favorites = "https://www.douyin.com/user/self?from_tab_name=main&showSubTab=music&showTab=favorite_collection";
    const string Player = Favorites + "#dy-favorite-music";
    readonly WebView2 browser = new WebView2();
    readonly Label status = new Label();
    readonly ToolStrip toolbar = new ToolStrip();
    public PlayerWindow() {
        Text = Launcher.Product;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1040, 740);
        MinimumSize = new Size(600, 460);
        BackColor = Color.FromArgb(31, 27, 39);
        browser.Dock = DockStyle.Fill;
        Controls.Add(browser);
        status.ForeColor = Color.White;
        status.AutoSize = true; status.Text = "正在打开播放器…"; status.Location = new Point(22, 75);
        Controls.Add(status); status.BringToFront();
        toolbar.GripStyle = ToolStripGripStyle.Hidden;
        toolbar.Items.Add("我的音乐", null, delegate { Navigate(Player); });
        toolbar.Items.Add("登录 / 收藏原页", null, delegate { Navigate(Favorites); });
        toolbar.Items.Add("刷新", null, delegate { if (browser.CoreWebView2 != null) browser.Reload(); });
        toolbar.Enabled = false;
        Controls.Add(toolbar);
        Shown += Initialize;
    }
    void Navigate(string url) {
        if (browser.CoreWebView2 == null) return;
        // A full document load also reloads the favorite list after account changes.
        var target = new UriBuilder(url);
        target.Query = target.Query.TrimStart('?') + "&dyfm_open=" + Guid.NewGuid().ToString("N");
        browser.CoreWebView2.Navigate(target.Uri.AbsoluteUri);
    }
    async void Initialize(object sender, EventArgs args) {
        try {
            CoreWebView2Environment.SetLoaderDllFolderPath(Launcher.PrepareLoader());
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Launcher.Data,"Profile"));
            await browser.EnsureCoreWebView2Async(environment);
            var web = browser.CoreWebView2;
            web.Settings.AreHostObjectsAllowed = false;
            string scripts = Launcher.Script("collection.js") + "\n" +
                "document.addEventListener('DOMContentLoaded', () => {\n" + Launcher.Script("player.js") + "\n}, {once:true});";
            await web.AddScriptToExecuteOnDocumentCreatedAsync(
                "if (window === top && location.origin === 'https://www.douyin.com' && location.pathname.startsWith('/user/')) {\n" + scripts + "\n}");
            web.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e) {
                if (e.IsSuccess) status.Hide();
                else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) {
                    status.Text = "抖音页面未加载，请检查网络后点击刷新。"; status.Show(); status.BringToFront();
                }
            };
            toolbar.Enabled = true;
            web.Navigate(Player);
        } catch (Exception ex) {
            status.Text = "播放器启动失败"; status.Show();
            MessageBox.Show(this, "请确认电脑已安装 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message, Launcher.Product);
        }
    }
}


