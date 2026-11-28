using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
using System.Windows.Media;
using W=System.Windows.Controls;

internal sealed partial class PlayerWindow {
    CancellationTokenSource pendingAudio;
    string audioFile;
    static readonly HttpClient audioClient=new HttpClient(new HttpClientHandler{UseCookies=false}){Timeout=TimeSpan.FromSeconds(35)};
    static bool SecureUrl(string value,out Uri uri){
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri))return false;
        if(uri.Scheme=="http")uri=new UriBuilder(uri){Scheme="https",Port=-1}.Uri;
        return uri.Scheme=="https";
    }
    void StopAudio(){
        if(pendingAudio!=null){pendingAudio.Cancel();pendingAudio=null;}
        if(media!=null){var old=media;media=null;old.Close();}
        DeleteAudio(audioFile);audioFile=null;opened=playing=false;
    }
    static void DeleteAudio(string file){
        if(file==null)return;
        try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static string CloudAddress(string json,long songId){
        var root=new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
        object data;
        if(root==null || !root.TryGetValue("data",out data) || !(data is object[]))return null;
        foreach(var row in ((object[])data).OfType<Dictionary<string,object>>()){
            object id,url;
            Uri uri;
            if(row.TryGetValue("id",out id) && Convert.ToString(id)==songId.ToString(CultureInfo.InvariantCulture)
                && row.TryGetValue("url",out url) && SecureUrl(url as string,out uri))return uri.AbsoluteUri;
        }
        return null;
    }
    async Task<string> MemberAddress(Song song,CancellationToken token){
        long id;
        if(!CloudSongs.TryGetTrackId(song.Id,out id))throw new IOException("网易云歌曲编号无效");
        var done=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
        using(var browser=new WebView2{Visible=false})
        using(limit.Token.Register(()=>done.TrySetCanceled())){
            limit.CancelAfter(35000);
            Controls.Add(browser);
            var handle=browser.Handle;
            var env=await SyncWindow.ProfileEnvironment();
            token.ThrowIfCancellationRequested();
            await browser.EnsureCoreWebView2Async(env);
            token.ThrowIfCancellationRequested();
            var web=browser.CoreWebView2;web.IsMuted=true;
            web.Settings.AreHostObjectsAllowed=false;web.Settings.AreDefaultScriptDialogsEnabled=false;
            web.NewWindowRequested+=(s,e)=>e.Handled=true;
            string issue="网易云网页未返回该曲的播放地址";
            web.WebResourceResponseReceived+=async (s,e)=>{
                Uri u;
                if(!Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out u)||!(u.Host=="music.163.com"||u.Host.EndsWith(".music.163.com",StringComparison.OrdinalIgnoreCase))||!u.AbsolutePath.Contains("/song/enhance/player/url"))return;
                try{
                    if(e.Response.StatusCode!=200){issue="网易云播放请求返回 HTTP "+e.Response.StatusCode;return;}
                    using(var body=await e.Response.GetContentAsync()){
                        if(body==null)return;
                        using(var reader=new StreamReader(body)){
                            var url=CloudAddress(await reader.ReadToEndAsync(),id);
                            if(url!=null)done.TrySetResult(url);else issue="网易云未为当前网页登录会话返回这首歌的音源";
                        }
                    }
                }catch(Exception){}
            };
            web.NavigationCompleted+=async (s,e)=>{
                if(done.Task.IsCompleted || !web.Source.StartsWith("https://music.163.com/"))return;
                try{await web.ExecuteScriptAsync(@"(()=>{
                  fetch('/api/song/enhance/player/url?ids=%5B"+id+@"%5D&br=320000',{credentials:'same-origin',cache:'no-store'}).catch(()=>{});
                  let count=0;const click=()=>{const doc=document.querySelector('#g_iframe')?.contentDocument||document;
                    const play=doc.querySelector('[data-res-action=play][data-res-id="""+id+@"""],#content-operation .u-btni-play');
                    if(play){play.click();return;}if(++count<20)setTimeout(click,450);};click();
                })()");}catch(Exception){}
            };
            web.Navigate("https://music.163.com/song?id="+id);
            try{return await done.Task;}catch(OperationCanceledException){token.ThrowIfCancellationRequested();throw new IOException(issue+"。");}
        }
    }
    async Task<Song> FreshDouyin(Song song,CancellationToken token){
        var done=new TaskCompletionSource<Song>(TaskCreationOptions.RunContinuationsAsynchronously);
        using(var sync=new SyncWindow(items=>{
            var found=items.FirstOrDefault(x=>x.Id==song.Id);
            if(found!=null){song.Urls=found.Urls;done.TrySetResult(found);}
        },true))
        using(token.Register(()=>done.TrySetCanceled())){
            sync.Disposed+=delegate{done.TrySetException(new IOException(sync.Result!=null && !sync.Result.StartsWith("已同步")?sync.Result:"抖音收藏未返回这首歌的新地址"));};
            sync.StartHidden();
            return await done.Task;
        }
    }
    static async Task<string> ReadAudio(Uri uri,bool cloud,CancellationToken token){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        using(var req=new HttpRequestMessage(HttpMethod.Get,uri)){
            req.Headers.Referrer=new Uri(cloud?"https://music.163.com/":"https://www.douyin.com/");
            req.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
                limit.CancelAfter(45000);
                using(var res=await audioClient.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,limit.Token)){
                    if(!res.IsSuccessStatusCode)throw new IOException("音频服务器返回 HTTP "+(int)res.StatusCode);
                    var type=res.Content.Headers.ContentType;
                    if(type!=null && (type.MediaType.StartsWith("text/")||type.MediaType.Contains("json")))throw new IOException("音频服务器返回了非音频内容");
                    using(var src=await res.Content.ReadAsStreamAsync()){
                        var header=new byte[12];int used=0;
                        while(used<header.Length){
                            int n=await src.ReadAsync(header,used,header.Length-used,limit.Token);
                            if(n==0)throw new IOException("音频内容不完整");
                            used+=n;
                        }
                        string sig=System.Text.Encoding.ASCII.GetString(header);
                        string ext=sig.Substring(4,4)=="ftyp"?".m4a":sig.StartsWith("RIFF")?".wav":sig.StartsWith("fLaC")?".flac":sig.StartsWith("OggS")?".ogg":".mp3";
                        string folder=Path.Combine(Launcher.Data,"PlaybackTemp");
                        Directory.CreateDirectory(folder);
                        string file=Path.Combine(folder,Guid.NewGuid().ToString("N")+ext);
                        try{
                            using(var dst=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                                await dst.WriteAsync(header,0,used,limit.Token);
                                await src.CopyToAsync(dst,65536,limit.Token);
                            }
                            return file;
                        }catch{DeleteAudio(file);throw;}
                    }
                }
            }
        }
    }
    async void OpenSource(){
        StopAudio();SetPlay();
        var request=new CancellationTokenSource();pendingAudio=request;
        var token=request.Token;var song=current;bool cloud=song.Provider=="netease";
        try{
            Label("Status",cloud?"正在使用网易云登录状态获取音源…":"正在读取抖音音源…");
            var urls=cloud?new[]{await MemberAddress(song,token)}:song.Urls;
            string detail="没有可用音频地址";
            for(int attempt=0;attempt<(cloud?1:2);attempt++){
                if(attempt==1){
                    Label("Status","正在从抖音收藏刷新这首歌的地址…");
                    try{urls=(await FreshDouyin(song,token)).Urls;}
                    catch(IOException ex){throw new IOException(detail+"；刷新失败："+ex.Message);}
                }
                foreach(var value in (urls??new string[0]).Distinct()){
                    token.ThrowIfCancellationRequested();
                    Uri uri;if(!SecureUrl(value,out uri))continue;
                    try{
                        string file=await ReadAudio(uri,cloud,token);
                        if(token.IsCancellationRequested){DeleteAudio(file);token.ThrowIfCancellationRequested();}
                        audioFile=file;
                        var player=new MediaPlayer{Volume=Find<W.Slider>("Volume").Value/100};media=player;
                        player.MediaOpened+=delegate{if(media!=player)return;opened=true;if(resumeAt>0){player.Position=TimeSpan.FromSeconds(resumeAt);resumeAt=0;}Label("Status","正在播放 · "+song.SourceName);};
                        player.MediaEnded+=delegate{if(media!=player)return;if(Mode==2)Start(current);else Advance();};
                        player.MediaFailed+=delegate{if(media!=player)return;StopAudio();SetPlay();Label("Status","已收到音频，Windows 未能解码。");};
                        player.Open(new Uri(file));player.Play();playing=true;SetPlay();return;
                    }catch(OperationCanceledException){token.ThrowIfCancellationRequested();detail="音频请求超时";}
                    catch(HttpRequestException){detail="无法连接音频服务器";}
                    catch(IOException ex){detail=ex.Message;}
                }
            }
            throw new IOException(detail);
        }catch(Exception ex){
            if(!token.IsCancellationRequested && !IsDisposed){playing=false;SetPlay();Label("Status",song.SourceName+"播放失败："+ex.Message);}
        }finally{if(pendingAudio==request)pendingAudio=null;request.Dispose();}
    }
}
