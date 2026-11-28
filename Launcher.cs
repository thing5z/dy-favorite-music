using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

class Launcher {
    const string Page = "https://www.douyin.com/user/self?from_tab_name=main&showSubTab=music&showTab=favorite_collection#dy-favorite-music";
    [STAThread]
    static void Main() {
        foreach (RegistryKey hive in new[] {Registry.CurrentUser, Registry.LocalMachine}) {
            using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe")) {
                var path = key == null ? null : key.GetValue(null) as string;
                if (StartChrome(path)) return;
            }
        }
        foreach (var folder in new[] {Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData}) {
            if (StartChrome(Path.Combine(Environment.GetFolderPath(folder), @"Google\Chrome\Application\chrome.exe"))) return;
        }
        MessageBox.Show("请用已登录抖音的 Chrome 加载配套扩展，再点击扩展图标打开播放器。", "抖音收藏音乐");
    }
    static bool StartChrome(string path) {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        Process.Start(path, "--app=\"" + Page + "\"");
        return true;
    }
}
