using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using W=System.Windows.Controls;
internal sealed class PlayerState {
    public Song[] Queue {get;set;}
    public Song Current {get;set;}
    public double Position {get;set;}
    public int Mode {get;set;}
    public double Volume {get;set;}
    public double SidebarShare {get;set;}
    public int WindowWidth {get;set;}
    public int WindowHeight {get;set;}
    public bool Maximized {get;set;}
    public bool FullOrder {get;set;}
    public bool Edited {get;set;}
    public Dictionary<string,Song[]> Orders {get;set;}
    public PlayerState(){Volume=65;Orders=new Dictionary<string,Song[]>();}
}
internal sealed partial class PlayerWindow {
    readonly string stateFile=Path.Combine(Launcher.Data,"player-state-v2.json");
    readonly string libraryFile=Path.Combine(Launcher.Data,"library-v2.json");
    PlayerState state=new PlayerState();
    bool ready;
    double resumeAt;
    SyncWindow backgroundSync;
    readonly Dictionary<bool,SyncWindow> manual=new Dictionary<bool,SyncWindow>();
    string syncStatus="";
    static void WriteJson(string path,object data){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(data));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    Song ResolveSong(Song song){
        if(song==null)return null;
        return tracks.FirstOrDefault(s=>s.Id==song.Id && s.SourceName==song.SourceName)??song;
    }
    void SaveState(){
        if(!ready)return;
        var normalSize=WindowState==FormWindowState.Normal?Size:RestoreBounds.Size;
        if(normalSize.Width>0 && normalSize.Height>0){
            state.WindowWidth=normalSize.Width;state.WindowHeight=normalSize.Height;
        }
        if(WindowState!=FormWindowState.Minimized)state.Maximized=WindowState==FormWindowState.Maximized;
        state.Queue=playOrder.ToArray();state.Current=current;state.Edited=true;state.FullOrder=true;
        state.Position=media!=null&&opened?media.Position.TotalSeconds:resumeAt;
        var sidebar=Find<W.ColumnDefinition>("SidebarColumn").Width.Value;
        var songs=Find<W.ColumnDefinition>("SongsColumn").Width.Value;
        state.SidebarShare=sidebar/(sidebar+songs);
        state.Volume=Find<W.Slider>("Volume").Value;state.Mode=Mode;
        try{WriteJson(stateFile,state);}catch(Exception ex){Label("Status","无法保存播放顺序："+ex.Message);}
    }
    void RestoreState(){
        if(File.Exists(stateFile)){
            try{
                var saved=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<PlayerState>(File.ReadAllText(stateFile));
                if(saved!=null && saved.Queue!=null){
                    state=saved;
                    if(state.WindowWidth>0 && state.WindowHeight>0){
                        var area=Screen.FromRectangle(Bounds).WorkingArea;
                        Size=new System.Drawing.Size(Math.Min(state.WindowWidth,area.Width),Math.Min(state.WindowHeight,area.Height));
                        Location=new System.Drawing.Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
                        if(state.Maximized)WindowState=FormWindowState.Maximized;
                    }
                    if(state.SidebarShare>0 && state.SidebarShare<1){
                        Find<W.ColumnDefinition>("SidebarColumn").Width=new System.Windows.GridLength(state.SidebarShare,System.Windows.GridUnitType.Star);
                        Find<W.ColumnDefinition>("SongsColumn").Width=new System.Windows.GridLength(1-state.SidebarShare,System.Windows.GridUnitType.Star);
                    }
                    if(state.Orders==null)state.Orders=new Dictionary<string,Song[]>();
                    Find<W.RadioButton>(new[]{"Order","Shuffle","Repeat"}[Math.Max(0,Math.Min(2,state.Mode))]).IsChecked=true;
                    Find<W.Slider>("Volume").Value=state.Volume;current=ResolveSong(state.Current);
                    playOrder.Clear();
                    if(state.FullOrder || state.Edited)playOrder.AddRange(state.Queue.Where(s=>s!=null).Select(ResolveSong));
                    if(current!=null){
                        current=playOrder.FirstOrDefault(s=>s.Id==current.Id && s.SourceName==current.SourceName)??current;
                        if(!playOrder.Contains(current))playOrder.Insert(0,current);
                    }
                    resumeAt=state.Position;
                    if(current!=null){Label("Title",current.Title);Label("Artist",current.Artist);Label("Elapsed",Song.Format(resumeAt));Label("Total",current.Length);}
                }
            }catch(Exception){syncStatus="上次播放状态未能读取。";}
        }
        ready=true;RefreshSidebar();Render();
    }
    void SaveAs(){
        using(var form=new Form{Icon=Icon,Text="另存为歌单",Width=340,Height=145,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
            var input=new TextBox{Left=14,Top=12,Width=292,MaxLength=80};
            var ok=new Button{Left=220,Top=49,Text="保存",DialogResult=DialogResult.OK};
            form.Controls.Add(input);form.Controls.Add(ok);form.AcceptButton=ok;
            if(form.ShowDialog(this)!=DialogResult.OK)return;
            string name=input.Text.Trim();if(name.Length==0)return;
            if(state.Orders.ContainsKey(name)&&MessageBox.Show(this,"覆盖歌单「"+name+"」的已存顺序？","保存歌单",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            state.Orders[name]=playOrder.ToArray();
            RefreshSidebar();Render();SaveState();
        }
    }
    void LoadOrder(string name){SetOrder(name,state.Orders[name]);}
    void SetOrder(string name,Song[] songs){
        ResetCurrent();playOrder.Clear();
        playOrder.AddRange(songs.Where(s=>s!=null).Select(ResolveSong).Distinct());
        Find<W.TextBox>("Search").Clear();BrowseMain(true);SaveState();
    }
    static void MenuItem(W.ContextMenu menu,string label,Action action){
        var item=new W.MenuItem{Header=label};item.Click+=delegate{action();};menu.Items.Add(item);
    }
    void ShowMenu(string button,W.ContextMenu menu){
        menu.Style=(System.Windows.Style)ui.FindResource("GlassMenu");
        foreach(var item in menu.Items.OfType<W.MenuItem>())item.Style=(System.Windows.Style)ui.FindResource("GlassItem");
        menu.MaxHeight=Math.Max(180,Screen.FromControl(this).WorkingArea.Height/2);
        menu.PlacementTarget=Find<W.Button>(button);menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
    }
    public sealed class SidebarList {
        public string Key {get;set;}
        public string Name {get;set;}
        public string Hint {get;set;}
        public List<Song> Songs {get;set;}
    }
    SidebarList browsed,douyinList;
    bool changingSidebar;
    void BrowseMain(bool queue){
        changingSidebar=true;
        Find<W.ListBox>("SourceLists").SelectedIndex=-1;
        Find<W.ListBox>("SavedLists").SelectedIndex=-1;
        changingSidebar=false;
        browsed=null;queueView=queue;Render();
    }
    void BindSidebar(string name,string other){
        var list=Find<W.ListBox>(name);
        list.SelectionChanged+=delegate{
            var entry=list.SelectedItem as SidebarList;
            if(changingSidebar || entry==null)return;
            changingSidebar=true;
            Find<W.ListBox>(other).SelectedIndex=-1;
            changingSidebar=false;
            browsed=entry;queueView=false;Find<W.TextBox>("Search").Clear();Render();
        };
    }
    void RefreshSidebar(){
        bool showingDouyin=browsed!=null && browsed.Key=="douyin";
        douyinList=new SidebarList{Key="douyin",Name="抖音喜欢的音乐",Songs=tracks.Where(s=>s.Provider!="netease").ToList()};
        var sources=new List<SidebarList>();
        var groups=tracks.Where(s=>s.Provider=="netease" && s.CloudLists!=null)
            .SelectMany(s=>s.CloudLists.Select(k=>new {Song=s,Id=k.Key,Name=k.Value})).GroupBy(x=>x.Id);
        foreach(var group in groups.OrderBy(g=>g.First().Name)){
            var title=group.First().Name;
            sources.Add(new SidebarList{Key="cloud:"+group.Key,Name=title,Hint="网易云音乐 · "+title,
                Songs=group.OrderBy(x=>x.Song.CloudOrder!=null && x.Song.CloudOrder.ContainsKey(x.Id)?x.Song.CloudOrder[x.Id]:int.MaxValue).Select(x=>x.Song).ToList()});
        }
        var saved=state.Orders.OrderBy(k=>k.Key).Select(k=>new SidebarList{Key="saved:"+k.Key,Name=k.Key,Hint=k.Key,
            Songs=(k.Value??new Song[0]).Where(s=>s!=null).Select(ResolveSong).ToList()}).ToList();
        changingSidebar=true;
        foreach(var pair in new[]{new {Name="SourceLists",Items=sources},new {Name="SavedLists",Items=saved}}){
            var box=Find<W.ListBox>(pair.Name);box.ItemsSource=pair.Items;
            box.SelectedItem=browsed==null?null:pair.Items.FirstOrDefault(x=>x.Key==browsed.Key);
        }
        browsed=showingDouyin?douyinList:(Find<W.ListBox>("SourceLists").SelectedItem as SidebarList ?? Find<W.ListBox>("SavedLists").SelectedItem as SidebarList);
        changingSidebar=false;
        Find<W.TextBlock>("EmptyOrders").Visibility=saved.Count==0?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
    }
    void OrdersMenu(){
        var menu=new W.ContextMenu();MenuItem(menu,"另存当前顺序…",SaveAs);MenuItem(menu,"新建空队列",()=>SetOrder("新队列",new Song[0]));
        ShowMenu("Orders",menu);
    }
    void SyncMenu(){
        var menu=new W.ContextMenu();MenuItem(menu,"抖音收藏",()=>ManualSync(false));MenuItem(menu,"网易云音乐 · 我的歌单",()=>ManualSync(true));ShowMenu("Sync",menu);
    }
    void ManualSync(bool cloud){
        if(!cloud&&backgroundSync!=null)backgroundSync.Dispose();
        SyncWindow previous;
        if(manual.TryGetValue(cloud,out previous)){
            if(previous.Visible)previous.Activate();
            else {syncStatus="正在后台读取歌单…";Render();}
            return;
        }
        SyncWindow sync=null;
        sync=new SyncWindow(items=>{
            if(cloud && sync.UpdatedLists!=null)KeepUnrefreshed(items,sync.UpdatedLists);
            Merge(items,cloud);
        },false,cloud);
        manual[cloud]=sync;
        sync.Disposed+=delegate{
            manual.Remove(cloud);
            if(!IsDisposed&&!Disposing&&ready){syncStatus=sync.Result??"已关闭登录窗口";Render();}
        };
        sync.Show(this);
    }
    void StartupSync(){
        if(IsDisposed)return;
        var worker=new SyncWindow(items=>Merge(items,false),true);
        backgroundSync=worker;
        worker.Disposed+=delegate{backgroundSync=null;if(!IsDisposed && !Disposing){syncStatus=worker.Result??"";Render();}};
        worker.StartHidden();
    }
    void KeepUnrefreshed(List<Song> fresh,HashSet<string> updated){
        var byId=fresh.ToDictionary(s=>s.Id);
        foreach(var old in tracks.Where(s=>s.Provider=="netease")){
            Song song;byId.TryGetValue(old.Id,out song);
            var keep=(old.CloudLists??new Dictionary<string,string>()).Where(pair=>!updated.Contains(pair.Key)).ToList();
            if(keep.Count==0 && old.CloudLists!=null)continue;
            if(song==null){
                song=new Song{Id=old.Id,Provider=old.Provider,Title=old.Title,Artist=old.Artist,Seconds=old.Seconds,Urls=old.Urls,CloudLists=new Dictionary<string,string>(),CloudOrder=new Dictionary<string,int>()};
                fresh.Add(song);byId.Add(song.Id,song);
            }
            foreach(var pair in keep){
                int index;
                song.CloudLists[pair.Key]=pair.Value;
                song.CloudOrder[pair.Key]=old.CloudOrder!=null&&old.CloudOrder.TryGetValue(pair.Key,out index)?index:int.MaxValue;
            }
        }
    }
    void Merge(List<Song> list,bool cloud){
        var others=tracks.Where(s=>(s.Provider=="netease")!=cloud).ToList();
        var combined=cloud?others.Concat(list).ToList():list.Concat(others).ToList();
        try{WriteJson(libraryFile,combined);}catch(Exception ex){Label("Status","同步结果保存失败："+ex.Message);return;}
        tracks.Clear();tracks.AddRange(combined);
        var freshQueue=playOrder.Select(ResolveSong).ToList();
        playOrder.Clear();playOrder.AddRange(freshQueue);
        current=ResolveSong(current);RefreshSidebar();syncStatus="已同步 "+list.Count+" 首"+(cloud?"网易云音乐":"抖音收藏");Render();SaveState();
    }
}
