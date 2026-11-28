# 抖音收藏音乐

Windows x64 桌面音乐播放器。下载 **DyFavoriteMusic.exe**，双击打开独立的音乐资料库。

首次使用点歌单右上角「登录 / 同步收藏」，在抖音官方页面登录，再点「重新读取收藏」。看到读取数量后点「导入并返回」。若页面还有下一页，可先在同步窗口滚动加载更多。导入后同步窗口会关闭。应用把曲目保存在当前 Windows 用户的本地目录，下次打开即可查看。

双击歌曲开始播放，可搜索歌名和作者，查看接下来播放的队列、拖动进度、切换顺序播放、随机播放或单曲循环。曲目由原生 Windows 音频组件在线播放，部分原声仅有片段。音源链接失效时需重新同步。同步以实际加载并导入的曲目替换本地列表。

## 构建与实现

Windows 下运行 build.cmd。主界面为 WPF，播放引擎为 System.Windows.Media.MediaPlayer。WebView2 仅用于登录和读取收藏响应；桌面版无需 Chrome 扩展。登录使用本应用的 WebView2 配置文件。项目保留早期可选浏览器扩展源码。

构建脚本使用固定版本 Microsoft.Web.WebView2 SDK 和 .NET Framework 64 位编译器。也可指定 WEBVIEW2_MANAGED 及 WEBVIEW2_NATIVE 目录。Windows 系统需要 WebView2 Runtime 和可播放对应音频格式的媒体组件。

