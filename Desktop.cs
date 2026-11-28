using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Markup;
using System.Windows.Media;
using System.Web.Script.Serialization;
using System.Windows.Input;
using D=System.Windows;
using W=System.Windows.Controls;

internal sealed partial class PlayerWindow : Form {
    readonly W.UserControl ui;
    readonly List<Song> tracks=new List<Song>();
    readonly List<Song> playOrder=new List<Song>();
    readonly Stack<Song> history=new Stack<Song>();
    readonly Random random=new Random();
    readonly Timer clock=new Timer{Interval=350};
    readonly string cache=Path.Combine(Launcher.Data,"library-v1.json");
    MediaPlayer media;
    Song current;
    bool playing,opened,seeking,queueView;
    T Find<T>(string key) where T:class {return (T)ui.FindName(key);}
    void Label(string key,string value){Find<W.TextBlock>(key).Text=value;}
    void Button(string key,Action action){Find<W.Button>(key).Click+=delegate{action();};}
    int Mode { get { return Find<W.RadioButton>("Shuffle").IsChecked==true ? 1 : Find<W.RadioButton>("Repeat").IsChecked==true ? 2 : 0; } }
    double previousVolume=65;

    Song dragSong;
    D.Point dragOrigin;
    void ConfigureControls(){
        foreach(var name in new[]{"Order","Shuffle","Repeat"})
            Find<W.RadioButton>(name).Checked+=delegate{
                Render();SaveState();
            };
        var volume=Find<W.Slider>("Volume");
        Action updateVolume=delegate{
            if(media!=null)media.Volume=volume.Value/100;
            Label("Level",Math.Round(volume.Value)+"%");
            Find<W.Button>("Mute").Content=volume.Value==0?"静音":"音量";
        };
        volume.ValueChanged+=delegate{updateVolume();SaveState();};updateVolume();
        Button("Mute",delegate{if(volume.Value>0){previousVolume=volume.Value;volume.Value=0;}else volume.Value=previousVolume;});
        var rows=Find<W.ListBox>("Rows");
        rows.AddHandler(W.Button.ClickEvent,new D.RoutedEventHandler(delegate(object sender,D.RoutedEventArgs args){
            var button=args.OriginalSource as W.Button;
            if(!queueView && button!=null && Equals(button.Tag,"Append")){
                var song=button.DataContext as Song;
                if(song!=null){if(!playOrder.Contains(song)){playOrder.Add(song);Render();SaveState();}else Label("Status","歌曲已经在播放队列中。");}
                args.Handled=true;return;
            }
            if(queueView && button!=null && Equals(button.Tag,"Remove")){
                RemoveQueued(button.DataContext as Song);args.Handled=true;
            }
        }));
        rows.PreviewMouseLeftButtonDown+=(s,e)=>{
            var handle=RowAction(e.OriginalSource);
            dragSong=queueView && handle!=null && Equals(handle.Tag,"Drag") ? handle.DataContext as Song : null;
            dragOrigin=e.GetPosition(rows);
        };
        rows.PreviewMouseLeftButtonUp+=delegate{dragSong=null;};
        rows.PreviewMouseMove+=(s,e)=>{
            if(dragSong==null || e.LeftButton!=MouseButtonState.Pressed)return;
            var pos=e.GetPosition(rows);
            if(Math.Abs(pos.Y-dragOrigin.Y)<D.SystemParameters.MinimumVerticalDragDistance && Math.Abs(pos.X-dragOrigin.X)<D.SystemParameters.MinimumHorizontalDragDistance)return;
            var item=dragSong;dragSong=null;
            D.DragDrop.DoDragDrop(rows,new D.DataObject(typeof(Song),item),D.DragDropEffects.Move);
        };
        rows.AllowDrop=true;
        rows.DragOver+=(s,e)=>{
            e.Effects=queueView && e.Data.GetDataPresent(typeof(Song))?D.DragDropEffects.Move:D.DragDropEffects.None;
            var row=W.ItemsControl.ContainerFromElement(rows,e.OriginalSource as D.DependencyObject) as W.ListBoxItem;
            if(e.Effects==D.DragDropEffects.Move && row!=null){
                int index=rows.ItemContainerGenerator.IndexFromContainer(row);double y=e.GetPosition(rows).Y;
                if(y<24 && index>0)rows.ScrollIntoView(rows.Items[index-1]);
                if(y>rows.ActualHeight-24 && index+1<rows.Items.Count)rows.ScrollIntoView(rows.Items[index+1]);
            }
            e.Handled=true;
        };
        rows.Drop+=(s,e)=>{
            if(!queueView || !e.Data.GetDataPresent(typeof(Song)))return;
            var row=W.ItemsControl.ContainerFromElement(rows,e.OriginalSource as D.DependencyObject) as W.ListBoxItem;
            MoveQueued(e.Data.GetData(typeof(Song)) as Song,row==null?null:row.DataContext as Song,row==null || e.GetPosition(row).Y>=row.ActualHeight/2);
            e.Handled=true;
        };
    }
    static D.FrameworkElement RowAction(object source){
        var node=source as D.DependencyObject;
        while(node is Visual){
            var element=node as D.FrameworkElement;
            if(element!=null && (Equals(element.Tag,"Append") || Equals(element.Tag,"Drag") || Equals(element.Tag,"Remove")))return element;
            if(node is W.ListBoxItem)break;
            node=VisualTreeHelper.GetParent(node);
        }
        return null;
    }
    void RemoveQueued(Song item){
        if(item==null || !playOrder.Remove(item))return;
        if(item==current)ResetCurrent();
        Render();SaveState();
    }
    void ResetCurrent(){
        StopAudio();current=null;resumeAt=0;history.Clear();
        Label("Title","尚未播放");Label("Artist","");Label("Elapsed","0:00");Label("Total","0:00");
        Find<W.Slider>("Seek").Value=0;SetPlay();
    }
    void MoveQueued(Song item,Song target,bool after){
        if(item==null || item==target || !playOrder.Contains(item) || (target!=null && !playOrder.Contains(target)))return;
        playOrder.Remove(item);
        int index=target==null?playOrder.Count:playOrder.IndexOf(target)+(after?1:0);
        playOrder.Insert(index,item);Render();SaveState();
    }
    void Pick(Song song){
        if(song==null)return;
        if(!playOrder.Contains(song))playOrder.Add(song);
        if(current!=null && current!=song)history.Push(current);
        Start(song);
    }
    public PlayerWindow(){
        Text=Launcher.Product;
        var area=Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        MinimumSize=new System.Drawing.Size(Math.Min(760,area.Width),Math.Min(510,area.Height));
        Size=new System.Drawing.Size(Math.Min(1440,(int)(area.Width*0.94)),Math.Min(960,(int)(area.Height*0.94)));
        StartPosition=FormStartPosition.Manual;
        Location=new System.Drawing.Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        ui=(W.UserControl)XamlReader.Parse(Launcher.Script("Library.xaml"));
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(var stream=Launcher.Resource("App.ico")){
            var decoder=new System.Windows.Media.Imaging.IconBitmapDecoder(stream,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Find<W.Image>("BrandIcon").Source=decoder.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-64)).First();
        }
        foreach(var site in new[]{"Douyin","Netease"})
        using(var stream=Launcher.Resource(site+"Site.png")){
            Find<W.Image>(site+"Icon").Source=System.Windows.Media.Imaging.BitmapFrame.Create(stream,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        }
        Controls.Add(new ElementHost{Dock=DockStyle.Fill,Child=ui});
        Button("Library",delegate{BrowseMain(false);});
        Button("Queue",delegate{BrowseMain(true);});
        BindSidebar("SourceLists","SavedLists");BindSidebar("SavedLists","SourceLists");
        Button("DouyinList",delegate{BrowseMain(false);browsed=douyinList;Find<W.TextBox>("Search").Clear();Render();});
        Button("ClearQueue",delegate{SetOrder("尚未播放",new Song[0]);});
        Button("PlayList",delegate{
            if(browsed==null || browsed.Songs.Count==0)return;
            var songs=browsed.Songs.ToArray();
            SetOrder("尚未播放",songs);Advance();
        });
        Button("Sync",SyncMenu);Button("Orders",OrdersMenu);
        Button("Next",Advance);Button("Previous",Previous);Button("Play",Toggle);
        var rows=Find<W.ListBox>("Rows");
        rows.MouseDoubleClick+=(s,e)=>{if(RowAction(e.OriginalSource)==null)Pick(rows.SelectedItem as Song);};
        rows.KeyDown+=(s,e)=>{
            if(e.Key==Key.Enter && RowAction(e.OriginalSource)==null){Pick(rows.SelectedItem as Song);e.Handled=true;}
            if(queueView && e.Key==Key.Delete){RemoveQueued(rows.SelectedItem as Song);e.Handled=true;}
        };
        ConfigureControls();
        Find<W.TextBox>("Search").TextChanged+=delegate{Render();};
        var slider=Find<W.Slider>("Seek");
        slider.PreviewMouseLeftButtonDown+=delegate{seeking=true;};
        slider.AddHandler(System.Windows.UIElement.MouseLeftButtonUpEvent,new System.Windows.Input.MouseButtonEventHandler(delegate{if(seeking&&opened&&media.NaturalDuration.HasTimeSpan)media.Position=TimeSpan.FromSeconds(slider.Value*media.NaturalDuration.TimeSpan.TotalSeconds/100);seeking=false;}),true);
        clock.Tick+=delegate{if(media==null||!opened)return;var p=media.Position.TotalSeconds;Label("Elapsed",Song.Format(p));if(media.NaturalDuration.HasTimeSpan){var d=media.NaturalDuration.TimeSpan.TotalSeconds;if(!seeking&&d>0)slider.Value=p/d*100;Label("Total",Song.Format(d));}};
        Resize+=delegate{
            if(ready && WindowState!=FormWindowState.Minimized)state.Maximized=WindowState==FormWindowState.Maximized;
        };
        FormClosing+=delegate{SaveState();ready=false;foreach(var window in manual.Values.ToArray())window.Dispose();if(backgroundSync!=null)backgroundSync.Dispose();};
        FormClosed+=delegate{clock.Dispose();StopAudio();};
        try{var savedLibrary=File.Exists(libraryFile)?libraryFile:cache;if(File.Exists(savedLibrary))tracks.AddRange(new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<List<Song>>(File.ReadAllText(savedLibrary)).Where(s=>s!=null&&s.Id!=null&&s.Title!=null));}catch(Exception){}
        queueView=true;RestoreState();clock.Start();Shown+=delegate{BeginInvoke(new Action(StartupSync));};
    }
    void Render(){
        Find<W.Button>("Queue").FontWeight=queueView?D.FontWeights.Bold:D.FontWeights.Normal;
        Find<W.Button>("Library").FontWeight=queueView||browsed!=null?D.FontWeights.Normal:D.FontWeights.Bold;
        string q=Find<W.TextBox>("Search").Text.Trim();
        var list=queueView?playOrder:browsed!=null?browsed.Songs:tracks;
        Find<W.Button>("PlayList").Visibility=browsed==null?D.Visibility.Collapsed:D.Visibility.Visible;
        Find<W.Button>("PlayList").IsEnabled=list.Count>0;
        Find<W.Button>("DouyinList").FontWeight=browsed!=null && browsed.Key=="douyin"?D.FontWeights.Bold:D.FontWeights.Normal;
        Find<W.Button>("ClearQueue").Visibility=queueView?D.Visibility.Visible:D.Visibility.Collapsed;
        Find<W.Button>("ClearQueue").IsEnabled=playOrder.Count>0;
        Label("Heading",queueView?"默认播放顺序":browsed!=null?browsed.Name:"全部收藏歌曲");
        Label("Status",!string.IsNullOrEmpty(syncStatus)?syncStatus+"　·　"+list.Count+" 首":tracks.Count==0?"点击上方「登录 / 同步收藏」，把抖音收藏导入资料库。":list.Count+" 首　·　双击歌曲播放");
        Find<W.ListBox>("Rows").ToolTip=string.IsNullOrEmpty(syncStatus)?null:syncStatus;
        Find<W.ListBox>("Rows").Tag=queueView?D.Visibility.Visible:D.Visibility.Collapsed;
        Find<W.ListBox>("Rows").ItemsSource=list.Where(s=>(s.Title+" "+s.Artist).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
    }
    void Previous(){
        if(playOrder.Count==0)return;
        if(Mode==1){
            while(history.Count>0){
                var previous=ResolveSong(history.Pop());
                if(playOrder.Contains(previous)){Start(previous);return;}
            }
        }
        Start(playOrder[Math.Max(0,playOrder.IndexOf(current)-1)]);
    }
    void Advance(){
        if(playOrder.Count==0)return;
        int index=playOrder.IndexOf(current);
        if(Mode==1 && playOrder.Count>1){
            int next=random.Next(playOrder.Count-(index>=0?1:0));
            if(index>=0 && next>=index)next++;
            index=next;
        }else index++;
        if(index>=playOrder.Count){
            StopAudio();SetPlay();resumeAt=0;Label("Status","默认播放顺序已播完");SaveState();return;
        }
        Pick(playOrder[index]);
    }
    void Toggle(){
        if(current==null){var selected=Find<W.ListBox>("Rows").SelectedItem as Song;if(selected==null)Advance();else Pick(selected);return;}
        if(pendingAudio!=null){StopAudio();SetPlay();Label("Status","已取消加载");return;}
        if(media==null){Start(current,true);return;}
        if(playing)media.Pause();else media.Play();playing=!playing;SetPlay();
    }
    void SetPlay(){Find<W.Button>("Play").Content=playing?"暂停":"播放";}
    void Start(Song song,bool resume=false){if(!resume)resumeAt=0;current=song;Render();Label("Title",song.Title);Label("Artist",song.Artist);Label("Elapsed","0:00");Label("Total",song.Length);Find<W.Slider>("Seek").Value=0;OpenSource();SaveState();}
}
