using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Markup;
using System.Windows.Media;
using System.Web.Script.Serialization;
using W=System.Windows.Controls;

internal sealed class PlayerWindow : Form {
    readonly W.UserControl ui;
    readonly List<Song> tracks=new List<Song>();
    readonly List<Song> upcoming=new List<Song>();
    readonly Stack<Song> history=new Stack<Song>();
    readonly Random random=new Random();
    readonly Timer clock=new Timer{Interval=350};
    readonly string cache=Path.Combine(Launcher.Data,"library-v1.json");
    MediaPlayer media;
    Song current;
    int source;
    bool playing,opened,seeking,queueView;
    T Find<T>(string key) where T:class {return (T)ui.FindName(key);}
    void Label(string key,string value){Find<W.TextBlock>(key).Text=value;}
    void Button(string key,Action action){Find<W.Button>(key).Click+=delegate{action();};}
    int Mode{get{return Find<W.ComboBox>("Mode").SelectedIndex;}}
    public PlayerWindow(){
        Text=Launcher.Product;ClientSize=new System.Drawing.Size(1040,710);MinimumSize=new System.Drawing.Size(760,510);StartPosition=FormStartPosition.CenterScreen;
        ui=(W.UserControl)XamlReader.Parse(Launcher.Script("Library.xaml"));
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(var stream=Launcher.Resource("App.ico")){
            var decoder=new System.Windows.Media.Imaging.IconBitmapDecoder(stream,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Find<W.Image>("BrandIcon").Source=decoder.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-64)).First();
        }
        Controls.Add(new ElementHost{Dock=DockStyle.Fill,Child=ui});
        Button("Library",delegate{queueView=false;Render();});
        Button("Queue",delegate{queueView=true;Render();});
        Button("Sync",delegate{using(var sync=new SyncWindow(Import)){sync.ShowDialog(this);}});
        Button("Next",Advance);Button("Previous",Previous);Button("Play",Toggle);
        var rows=Find<W.ListBox>("Rows");
        Action pick=delegate{var song=rows.SelectedItem as Song;if(song!=null){if(current!=null)history.Push(current);ResetQueue(song);Start(song);}};
        rows.MouseDoubleClick+=delegate{pick();};rows.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter)pick();};
        Find<W.ComboBox>("Mode").SelectionChanged+=delegate{ResetQueue(current);Render();};
        Find<W.TextBox>("Search").TextChanged+=delegate{Render();};
        var slider=Find<W.Slider>("Seek");
        slider.PreviewMouseLeftButtonDown+=delegate{seeking=true;};
        slider.AddHandler(System.Windows.UIElement.MouseLeftButtonUpEvent,new System.Windows.Input.MouseButtonEventHandler(delegate{if(seeking&&opened&&media.NaturalDuration.HasTimeSpan)media.Position=TimeSpan.FromSeconds(slider.Value*media.NaturalDuration.TimeSpan.TotalSeconds/100);seeking=false;}),true);
        clock.Tick+=delegate{if(media==null||!opened)return;var p=media.Position.TotalSeconds;Label("Elapsed",Song.Format(p));if(media.NaturalDuration.HasTimeSpan){var d=media.NaturalDuration.TimeSpan.TotalSeconds;if(!seeking&&d>0)slider.Value=p/d*100;Label("Total",Song.Format(d));}};
        FormClosed+=delegate{clock.Dispose();if(media!=null)media.Close();};
        try{if(File.Exists(cache))tracks.AddRange(new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<List<Song>>(File.ReadAllText(cache)).Where(s=>s!=null&&s.Id!=null&&s.Title!=null));}catch(Exception){}
        ResetQueue(null);Render();clock.Start();
    }
    void Import(List<Song> list){
        try{
            Directory.CreateDirectory(Launcher.Data);
            var temp=cache+"."+Guid.NewGuid().ToString("N");
            try{File.WriteAllText(temp,new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(list));if(File.Exists(cache))File.Replace(temp,cache,null);else File.Move(temp,cache);}finally{if(File.Exists(temp))File.Delete(temp);}
        }catch(Exception ex){MessageBox.Show(this,"本次收藏可播放，保存到本机失败："+ex.Message);}
        if(media!=null){media.Close();media=null;}current=null;opened=playing=false;history.Clear();tracks.Clear();tracks.AddRange(list);ResetQueue(null);queueView=false;
        Label("Title","尚未播放");Label("Artist","");Label("Elapsed","0:00");Label("Total","0:00");Find<W.Slider>("Seek").Value=0;SetPlay();Render();
    }
    void ResetQueue(Song anchor){
        upcoming.Clear();
        int index=anchor==null?-1:tracks.FindIndex(s=>s.Id==anchor.Id);
        if(Mode==1){upcoming.AddRange(tracks.Where(s=>anchor==null||s.Id!=anchor.Id));for(int i=upcoming.Count-1;i>0;--i){int j=random.Next(i+1);var a=upcoming[i];upcoming[i]=upcoming[j];upcoming[j]=a;}}
        else for(int i=index+1;i<tracks.Count;i++)upcoming.Add(tracks[i]);
    }
    void Render(){
        string q=Find<W.TextBox>("Search").Text.Trim();
        var list=queueView?upcoming:tracks;
        Label("Heading",queueView?"接下来播放":"收藏歌曲");
        Label("Status",tracks.Count==0?"点击上方「登录 / 同步收藏」，把抖音收藏导入资料库。":list.Count+" 首　·　双击歌曲播放");
        Find<W.ListBox>("Rows").ItemsSource=list.Where(s=>(s.Title+" "+s.Artist).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
    }
    void Previous(){if(history.Count>0){if(current!=null)upcoming.Insert(0,current);Start(history.Pop());}else if(current!=null)Start(current);}
    void Advance(){
        if(tracks.Count==0)return;
        if(upcoming.Count==0){ResetQueue(Mode==1?current:null);if(upcoming.Count==0)upcoming.Add(tracks[0]);}
        var next=upcoming[0];upcoming.RemoveAt(0);if(current!=null)history.Push(current);Start(next);
    }
    void Toggle(){
        if(current==null){var selected=Find<W.ListBox>("Rows").SelectedItem as Song;if(selected==null)Advance();else{ResetQueue(selected);Start(selected);}return;}
        if(media==null){Start(current);return;}
        if(playing)media.Pause();else media.Play();playing=!playing;SetPlay();
    }
    void SetPlay(){Find<W.Button>("Play").Content=playing?"暂停":"播放";}
    void Start(Song song){current=song;source=0;Render();Label("Title",song.Title);Label("Artist",song.Artist);Label("Elapsed","0:00");Label("Total",song.Length);Find<W.Slider>("Seek").Value=0;OpenSource();}
    void OpenSource(){
        if(media!=null){var old=media;media=null;old.Close();}opened=false;
        if(current.Urls==null||source>=current.Urls.Length){playing=false;SetPlay();Label("Status","此曲音源不可用或已过期。请同步收藏后重试，也可以播放下一首。");return;}
        var player=new MediaPlayer();media=player;
        player.MediaOpened+=delegate{if(media==player)opened=true;};
        player.MediaEnded+=delegate{if(media!=player)return;if(Mode==2)Start(current);else Advance();};
        player.MediaFailed+=delegate{if(media==player){source++;OpenSource();}};
        try{player.Open(new Uri(current.Urls[source]));player.Play();playing=true;SetPlay();}
        catch(Exception){source++;OpenSource();}
    }
}

