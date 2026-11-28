# 抖音收藏音乐

Windows x64 独立桌面播放器。下载仓库中的 **DyFavoriteMusic.exe**，双击即可启动。界面、播放器逻辑和 WebView2 加载组件均嵌入 EXE。运行依赖 Microsoft Edge WebView2 Runtime。

## 听收藏

首次打开时点击顶部「登录 / 收藏原页」，在抖音官方页面完成登录，再点「我的音乐」。登录状态保存在本机当前 Windows 用户的播放器目录里，以后可直接打开。应用的登录与 Chrome 分开保存。

点选歌曲开始播放。支持搜索、暂停、上一首、下一首、进度拖动、顺序播放、随机播放和单曲循环。收藏列表取自网页实际加载的曲目，原声音源可能是片段。需要加载更多时点播放器内的「打开收藏原页」，滚动加载后点「返回播放器」。

## 构建

在 Windows 上运行 build.cmd，从 NuGet 获取固定版本的 Microsoft.Web.WebView2 SDK 并用 .NET Framework 编译器生成 x64 EXE。也可以设置 WEBVIEW2_MANAGED 与 WEBVIEW2_NATIVE 指向同版本 SDK 的托管 DLL 和 x64 加载组件目录。Microsoft WebView2 组件遵循其 SDK 许可。

仓库里的 manifest.json 和 open.js 供可选的 Chrome 扩展入口使用。桌面版直接运行 EXE。
