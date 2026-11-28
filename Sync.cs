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
    public Dictionary<string,string> CloudLists {get;set;}
    public Dictionary<string,int> CloudOrder {get;set;}
    public string Provider {get;set;}
    public string SourceName {get{return Provider=="netease"?"网易云音乐":"抖音";}}
    public string Length {get{return Format(Seconds);}}
    public static string Format(double n){return ((int)n/60)+":"+((int)n%60).ToString("00");}
}
internal sealed class SyncWindow : Form {
    const string Page="https://www.douyin.com/user/self?from_tab_name=main&showSubTab=music&showTab=favorite_collection";
    readonly WebView2 browser=new WebView2();
    readonly Label note=new Label();
    bool finishing, authenticated;
    public HashSet<string> UpdatedLists {get;private set;}
    string completion;
    readonly Dictionary<string,Song> songs=new Dictionary<string,Song>();
    readonly List<string> order=new List<string>();
    readonly Action<List<Song>> apply;
    bool awaitingPage, scrolling;
    readonly Timer pageTimer=new Timer{Interval=1200};
    async void ScrollNext(object sender,EventArgs args){
        if(!awaitingPage||scrolling||IsDisposed||browser.CoreWebView2==null)return;
        scrolling=true;
        try{await browser.CoreWebView2.ExecuteScriptAsync("(()=>{for(const e of [document.scrollingElement,...document.querySelectorAll('main,section,div')]){if(e&&e.clientHeight>100&&e.scrollHeight>e.clientHeight+20&&(/auto|scroll/.test(getComputedStyle(e).overflowY)||e===document.scrollingElement))e.scrollTop=e.scrollHeight;}})()");}
        catch(Exception){}finally{scrolling=false;}
    }
    readonly bool silent, netease;
    readonly Timer deadline=new Timer{Interval=60000};
    public string Result {get;private set;}
    const string CloudPage="https://music.163.com/#/my/";
    string Address {get{return netease?CloudPage:Page;}}
    internal void StartHidden(){
        ShowInTaskbar=false;
        var host=Handle;var child=browser.Handle;
        Start(this,EventArgs.Empty);
    }
    protected override void Dispose(bool disposing){if(disposing){deadline.Dispose();pageTimer.Dispose();}base.Dispose(disposing);}
    void End(string status){
        if(finishing||IsDisposed)return;
        finishing=true;Result=status;Dispose();
    }
    void Background(){
        if(authenticated)return;
        authenticated=true;
        if(Visible)Hide();
        deadline.Interval=180000;deadline.Start();
    }
    void Accept(){
        if(finishing||IsDisposed)return;
        var items=order.Select(id=>songs[id]).ToList();
        apply(items);
        End(completion??("已同步 "+items.Count+" 首"+(netease?"网易云音乐":"抖音收藏")));
    }
    public SyncWindow(Action<List<Song>> apply,bool silent=false,bool netease=false){
        this.silent=silent;this.netease=netease;this.apply=apply;
        Text=netease?"网易云音乐 · 登录":"抖音 · 登录";
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width=900;Height=710;StartPosition=FormStartPosition.CenterParent;
        note.Dock=DockStyle.Top;note.Height=42;note.Padding=new Padding(16,10,0,0);
        note.BackColor=System.Drawing.Color.FromArgb(248,239,245);
        note.ForeColor=System.Drawing.Color.FromArgb(108,49,77);
        note.Text="请在官方页面登录，登录后将自动返回播放器并导入歌曲。";
        browser.Dock=DockStyle.Fill;Controls.Add(browser);Controls.Add(note);
        deadline.Tick+=delegate{End("同步超时，已保留本地歌单");};
        pageTimer.Tick+=ScrollNext;
        Shown+=Start;
    }
    static bool loaderConfigured;
    internal static System.Threading.Tasks.Task<CoreWebView2Environment> ProfileEnvironment(){
            if(!loaderConfigured){CoreWebView2Environment.SetLoaderDllFolderPath(Launcher.PrepareLoader());loaderConfigured=true;}
            return CoreWebView2Environment.CreateAsync(null,Path.Combine(Launcher.Data,"Profile"));
    }
    async void Start(object sender,EventArgs e){
        try{
            var env=await ProfileEnvironment();
            if(IsDisposed)return;
            await browser.EnsureCoreWebView2Async(env); if(IsDisposed)return;
            var web=browser.CoreWebView2;web.IsMuted=true;web.Settings.AreHostObjectsAllowed=false;
            if(silent){
                web.Settings.AreDefaultScriptDialogsEnabled=false;
                web.NewWindowRequested+=(o,args)=>{args.Handled=true;};
                web.PermissionRequested+=(o,args)=>{args.State=CoreWebView2PermissionState.Deny;};
                web.DownloadStarting+=(o,args)=>{args.Cancel=true;};
            }
            web.WebResourceResponseReceived+=Response;
            pageTimer.Start();if(silent)deadline.Start();
            if(netease){
                var scan=new Timer{Interval=2200};bool scanning=false;
                web.WebMessageReceived+=(o,message)=>{
                    Uri origin;
                    if(finishing || !Uri.TryCreate(message.Source,UriKind.Absolute,out origin) || origin.Scheme!="https" || origin.Host!="music.163.com")return;
                    try{
                        var json=message.WebMessageAsJson;
                        var packet=new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.DeserializeObject(json) as Dictionary<string,object>;
                        if(packet==null)return;
                        switch(Field(packet,"stage")){
                            case "waiting": note.Text=Field(packet,"message");break;
                            case "progress": if(authenticated){deadline.Stop();deadline.Start();}break;
                            case "authenticated": Background();break;
                            case "songs":
                                List<Song> items;
                                if(!authenticated || !CloudSongs.Decode(json,out items)){End("歌单数据不完整，已保留原资料库");return;}
                                foreach(var song in items){
                                    Song old;
                                    if(songs.TryGetValue(song.Id,out old)){foreach(var pair in song.CloudLists){old.CloudLists[pair.Key]=pair.Value;old.CloudOrder[pair.Key]=song.CloudOrder[pair.Key];}}
                                    else{order.Add(song.Id);songs[song.Id]=song;}
                                }
                                deadline.Stop();deadline.Start();break;
                            case "complete":
                                if(!authenticated)break;
                                if(Equals(packet["partial"],true)){
                                    var ids=packet["done"] as object[];
                                    if(ids==null){End("未取得完整同步结果");return;}
                                    UpdatedLists=new HashSet<string>(ids.Select(Convert.ToString));
                                }
                                completion="网易云已读取 "+Field(packet,"lists")+" 个歌单，共 "+songs.Count+" 首";
                                if(Field(packet,"failures")!="0")completion+="；未完成 "+Field(packet,"failures")+" 个："+Field(packet,"first");
                                Accept();break;
                            case "error": End("网易云同步失败："+Field(packet,"message"));break;
                        }
                    }catch(Exception){End("网易云歌单解析失败，已保留原资料库");}
                };
                scan.Tick+=async delegate{
                    if(scanning||IsDisposed||authenticated||!web.Source.StartsWith("https://music.163.com/"))return;
                    scanning=true;
                    try{await web.ExecuteScriptAsync(Launcher.Script("CloudList.js"));}catch(Exception){}finally{scanning=false;}
                };
                Disposed+=delegate{scan.Dispose();};scan.Start();
            }
            web.Navigate(Address);
        }catch(Exception ex){if(!IsDisposed)End("同步窗口未能启动："+ex.Message);}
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
                if(media.TryGetValue("url_list",out values)&&values is object[])urls=((object[])values).OfType<string>().Where(u=>u.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||u.StartsWith("http://",StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            var id=new[]{"id_str","mid","id"}.Select(k=>Field(song,k)).FirstOrDefault(x=>x.Length>0);
            int seconds;int.TryParse(Field(song,"duration"),out seconds);
            tracks.Add(new Song{Id=id??(title+"|"+Field(song,"author")+"|"+seconds),Title=title,Artist=Field(song,"author"),Seconds=seconds,Urls=urls});
        }
        return ((object[])list).Length==0 || tracks.Count>0;
    }
    async void Response(object sender,CoreWebView2WebResourceResponseReceivedEventArgs e){
        Uri uri;if(netease||!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out uri))return;
        if(uri.Host!="www.douyin.com")return;
        string path=uri.AbsolutePath.ToLowerInvariant();
        if(!path.Contains("music")||!(path.Contains("collect")||path.Contains("favorite"))||e.Response.StatusCode!=200)return;

        try{
            using(var body=await e.Response.GetContentAsync()){
                if(IsDisposed||body==null)return;
                using(var reader=new StreamReader(body)){
                    List<Song> page;bool more;
                    if(!Decode(await reader.ReadToEndAsync(),out page,out more)||IsDisposed)return;
                    foreach(var song in page){if(!songs.ContainsKey(song.Id))order.Add(song.Id);songs[song.Id]=song;}
                    if(songs.Count>0){
                        Background();
                        if(more){awaitingPage=true;ScrollNext(this,EventArgs.Empty);}
                        else {awaitingPage=false;Accept();}
                    }else if(silent&&!more)End("未读取到抖音收藏，已保留本地歌单");
                    else if(!more)note.Text="未读取到收藏。请确认已登录并在抖音收藏过音乐。";
                }
            }
        }catch(Exception){if(!IsDisposed)note.Text="收藏数据未能读取，可以重新同步。";}
    }
}
