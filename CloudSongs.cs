using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
internal static class CloudSongs {
    internal const string IdPrefix="netease:";
    internal static bool TryGetTrackId(string key,out long id){
        id=0;
        return key!=null && key.StartsWith(IdPrefix,StringComparison.Ordinal)
            && long.TryParse(key.Substring(IdPrefix.Length),System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out id) && id>0;
    }
    static object Get(Map m,string key){object v;return m!=null&&m.TryGetValue(key,out v)?v:null;}
    internal static bool Decode(string text,out List<Song> songs){
        songs=new List<Song>();
        var root=new JavaScriptSerializer{MaxJsonLength=32*1024*1024}.DeserializeObject(text) as Map;
        var playlist=(Get(root,"playlist")??Get(root,"result")) as Map;
        long listId;if(!long.TryParse(Convert.ToString(Get(playlist,"id")),out listId)||listId<=0)return false;
        var tracks=Get(playlist,"tracks") as object[];
        if(tracks==null)return false;
        int offset;int.TryParse(Convert.ToString(Get(playlist,"offset")),out offset);
        foreach(var item in tracks.OfType<Map>()){
            long id;if(!long.TryParse(Convert.ToString(Get(item,"id")),out id)||id<=0)continue;
            var artists=(Get(item,"ar")??Get(item,"artists")) as object[]??new object[0];
            int duration;int.TryParse(Convert.ToString(Get(item,"dt")??Get(item,"duration")),out duration);
            var title=Convert.ToString(Get(item,"name"));if(string.IsNullOrWhiteSpace(title))continue;
            songs.Add(new Song{Provider="netease",CloudLists=new Dictionary<string,string>{{listId.ToString(),Convert.ToString(Get(playlist,"name"))}},CloudOrder=new Dictionary<string,int>{{listId.ToString(),offset+songs.Count}},Id=IdPrefix+id,Title=title,Artist=string.Join(" / ",artists.OfType<Map>().Select(a=>Convert.ToString(Get(a,"name")))),Seconds=duration/1000,Urls=new string[0]});
        }
        return songs.Count>0 || tracks.Length==0;
    }
}
