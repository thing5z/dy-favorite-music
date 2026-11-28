using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

public sealed class Song {
    public string Id {get;set;} public string Title {get;set;} public string Artist {get;set;}
    public int Seconds {get;set;} public string[] Urls {get;set;}
    public string Length {get{return Format(Seconds);}}
    public static string Format(double n){return ((int)n/60)+":"+((int)n%60).ToString("00");}
}
internal sealed class SyncWindow : Form {
    const string Page="https://www.douyin.com/user/self?from_tab_name=main&showSubTab=music&showTab=favorite_collection";
    readonly WebView2 browser=new WebView2();
    readonly Label note=new Label();
    readonly Button done=new Button();
    readonly Button refresh=new Button();
    readonly Dictionary<string,Song> songs=new Dictionary<string,Song>();
    readonly List<string> order=new List<string>();
    readonly Action<List<Song>> apply;
    bool received;
    public SyncWindow(Action<List<Song>> apply){
        this.apply=apply; Text="同步抖音收藏"; Width=900;Height=710; StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=42,Padding=new Padding(5)};
        done.Text="导入并返回";done.AutoSize=true;done.Enabled=false;
        refresh.Text="重新读取收藏";refresh.AutoSize=true;refresh.Enabled=false;
        note.AutoSize=true;note.Padding=new Padding(4,7,0,0);note.Text="请在抖音登录，登录后点「重新读取收藏」。";
        bar.Controls.Add(done);bar.Controls.Add(refresh);bar.Controls.Add(note);
        browser.Dock=DockStyle.Fill;Controls.Add(browser);Controls.Add(bar);
        done.Click+=delegate{if(received){apply(order.Select(id=>songs[id]).ToList());Close();}};
        refresh.Click+=delegate{generation++;received=false;done.Enabled=false;order.Clear();songs.Clear();note.Text="正在读取收藏…";browser.CoreWebView2.Navigate(Page+"&sync="+Guid.NewGuid().ToString("N"));};
        Shown+=Start;
    }
    async void Start(object sender,EventArgs e){
        try{
            CoreWebView2Environment.SetLoaderDllFolderPath(Launcher.PrepareLoader());
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Launcher.Data,"Profile"));
            if(IsDisposed)return;
            await browser.EnsureCoreWebView2Async(env); if(IsDisposed)return;
            var web=browser.CoreWebView2;web.IsMuted=true;web.Settings.AreHostObjectsAllowed=false;
            web.WebResourceResponseReceived+=Response; refresh.Enabled=true;web.Navigate(Page);
        }catch(Exception ex){if(!IsDisposed)note.Text="同步窗口未能启动："+ex.Message;}
    }
    static string Field(Dictionary<string,object> obj,string key){
        object v;return obj.TryGetValue(key,out v)&&v!=null?Convert.ToString(v):"";
    }
    internal static bool Decode(string json,out List<Song> tracks,out bool more){
        tracks=new List<Song>();more=false;
        var root=new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.DeserializeObject(json) as Dictionary<string,object>;
        if(root==null || (root.ContainsKey("status_code") && Field(root,"status_code")!="0"))return false;
        var page=root;object nested;
        if(root.TryGetValue("data",out nested) && nested is Dictionary<string,object>)page=(Dictionary<string,object>)nested;
        object list=null;
        foreach(var key in new[]{"mc_list","music_list","music_infos","collect_music_list","items","list"})if(page.TryGetValue(key,out list)&&list is object[])break;
        if(!(list is object[]))return false;
        more=Field(page,"has_more")=="1" || Field(page,"has_more")=="True";
        foreach(var entry in (object[])list){
            var song=entry as Dictionary<string,object>;if(song==null)continue;
            foreach(var key in new[]{"music","music_info"})if(song.TryGetValue(key,out nested)&&nested is Dictionary<string,object>)song=(Dictionary<string,object>)nested;
            var title=Field(song,"title");if(title=="")continue;
            string[] urls=new string[0];
            if(song.TryGetValue("play_url",out nested)&&nested is Dictionary<string,object>){
                var media=(Dictionary<string,object>)nested;object values;
                if(media.TryGetValue("url_list",out values)&&values is object[])urls=((object[])values).OfType<string>().Where(u=>u.StartsWith("https://",StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            var id=new[]{"id_str","mid","id"}.Select(k=>Field(song,k)).FirstOrDefault(x=>x.Length>0);
            int seconds;int.TryParse(Field(song,"duration"),out seconds);
            tracks.Add(new Song{Id=id??(title+"|"+Field(song,"author")+"|"+seconds),Title=title,Artist=Field(song,"author"),Seconds=seconds,Urls=urls});
        }
        return ((object[])list).Length==0 || tracks.Count>0;
    }
    int generation;
    async void Response(object sender,CoreWebView2WebResourceResponseReceivedEventArgs e){
        Uri uri;if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out uri)||uri.Host!="www.douyin.com")return;
        string path=uri.AbsolutePath.ToLowerInvariant();
        if(!path.Contains("music")||!(path.Contains("collect")||path.Contains("favorite"))||e.Response.StatusCode!=200)return;
        int token=generation;
        try{
            using(var body=await e.Response.GetContentAsync()){
                if(IsDisposed||body==null)return;
                using(var reader=new StreamReader(body)){
                    List<Song> page;bool more;
                    if(!Decode(await reader.ReadToEndAsync(),out page,out more)||IsDisposed||token!=generation)return;
                    foreach(var song in page){if(!songs.ContainsKey(song.Id))order.Add(song.Id);songs[song.Id]=song;}
                    received=true;done.Enabled=true;note.Text="已读取 "+songs.Count+" 首。"+(more?"向下滚动加载更多，再导入。":"点击「导入并返回」进入资料库。");
                }
            }
        }catch(Exception){if(!IsDisposed)note.Text="收藏数据未能读取，可以重新同步。";}
    }
}
