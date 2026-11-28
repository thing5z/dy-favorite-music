(() => {
  if (location.origin !== 'https://music.163.com' || window.__dyfmImport) return;
  window.__dyfmImport = true;
  const send = message => window.chrome.webview.postMessage(message);
  const request = async path => {
    const response = await fetch(path, { credentials: 'same-origin', cache: 'no-store', signal: AbortSignal.timeout(20000) });
    if (!response.ok) throw Error('网页请求失败 (' + response.status + ')');
    const data = await response.json();
    if (data.code !== undefined && Number(data.code) !== 200) throw Error('网页暂未提供这部分数据');
    return data;
  };
  async function account() {
    const id = window.GUser?.userId || document.querySelector('.m-tophead a[href*="/user/home?id="]')?.href?.match(/[?&]id=(\d+)/)?.[1];
    if (Number(id) > 0) return String(id);
    const inner=panel().defaultView?.GUser?.userId;
    if(Number(inner)>0)return String(inner);
    if(directory().size)return '';
    const data = await request('/api/nuser/account/get');
    return String(data.profile?.userId || data.account?.id || '');
  }
  async function playlists(uid) {
    const result = new Map();
    for (let offset = 0; ; ) {
      const page = await request('/api/user/playlist?uid=' + uid + '&limit=100&offset=' + offset);
      if (!Array.isArray(page.playlist)) throw Error('未取得账号歌单目录');
      const count = result.size;
      for (const list of page.playlist) if (/^[1-9]\d*$/.test(String(list.id))) result.set(String(list.id), list.name || '歌单');
      if (!page.more) return result;
      if (result.size === count) throw Error('歌单目录未完整加载');
      offset += page.playlist.length;
    }
  }
  async function readPlaylist(id) {
    let data;
    try { data=await request('/api/v6/playlist/detail?id=' + id + '&n=100000&s=0'); }
    catch { data=await request('/api/playlist/detail?id=' + id); }
    const list = data.playlist || data.result;
    if (!list || String(list.id) !== id || !Array.isArray(list.tracks)) throw Error('无法读取歌单');
    const byId = new Map(list.tracks.map(t => [String(t.id), t]));
    const ids = (list.trackIds || list.tracks).map(t => String(t.id));
    if (Number(list.trackCount) > ids.length) throw Error('歌单曲目未完整加载');
    const missing = ids.filter(i => !byId.has(i));
    for (let j = 0; j < missing.length; j += 100) {
      const batch = missing.slice(j,j+100);
      if (!batch.every(i=>/^\d+$/.test(i))) throw Error('曲目编号无效');
      const details = await request('/api/song/detail/?ids=' + encodeURIComponent('['+batch.join(',')+']'));
      for (const t of details.songs || []) byId.set(String(t.id),t);
    }
    if (!ids.every(i=>byId.has(i))) throw Error('部分曲目信息缺失');
    return ids.map(i=>{const t=byId.get(i);return {id:i,name:t.name,ar:(t.ar || t.artists || []).map(a=>({name:a.name})),dt:t.dt || t.duration || 0};});
  }
  const sleep = ms => new Promise(resolve=>setTimeout(resolve,ms));
  function panel() {
    try { return document.querySelector('#g_iframe')?.contentDocument || document; }
    catch { return document; }
  }
  function directory() {
    const lists=new Map();
    const doc=panel();
    if(!location.hash.startsWith('#/my')) return lists;
    for(const row of doc.querySelectorAll('#auto-id-playlist li[data-id], .n-minelst li[data-id], .n-minelst li[data-res-id], a[href*="/my/m/music/playlist?id="]')){
      const link=row.matches('a')?row:row.querySelector('a[href*="playlist"], .nm a, a.s-fc0');
      const id=row.dataset.id || row.dataset.resId || link?.href?.match(/[?&]id=(\d+)/)?.[1];
      if(!/^[1-9]\d*$/.test(id||''))continue;
      const title=link?.title || link?.textContent?.trim() || row.querySelector('.name,.nm')?.textContent?.trim();
      if(!lists.has(id))lists.set(id,{name:title || '歌单 '+id, click:()=> (link||row).click()});
    }
    return lists;
  }
  function tableTracks(doc,id) {
    const controls=doc.querySelector('#content-operation [data-res-type="13"][data-res-id],.m-info [data-res-type="13"][data-res-id],#content-operation[data-rid]');
    if((controls?.dataset.resId || controls?.dataset.rid)!==id)return null;
    const table=doc.querySelector('table.m-table tbody');
    if(!table)return null;
    const count=doc.querySelector('#playlist-track-count,#flag_trackCount,.u-title .sub .s-fc3')?.textContent?.match(/\d+/)?.[0];
    const items=Array.from(table.querySelectorAll('tr')).flatMap(row=>{
      const link=row.querySelector('a[href*="/song?id="]');
      const tid=link?.href.match(/[?&]id=(\d+)/)?.[1];
      if(!tid)return [];
      const time=row.querySelector('.u-dur')?.textContent?.trim().split(':').map(Number);
      return [{id:tid,name:link.querySelector('b')?.title || link.textContent.trim(),ar:Array.from(row.querySelectorAll('a[href*="/artist?id="]')).map(a=>({name:a.textContent.trim()})),dt:time?.length===2?(time[0]*60+time[1])*1000:0}];
    });
    return count!==undefined && items.length===Number(count) ? items : null;
  }
  async function pageSongs(id) {
    const entry=directory().get(id);
    if(!entry)throw Error('网页目录中没有此歌单');
    entry.click();
    // The selection changes before the old song table is replaced.
    let previous=null;
    for(let n=0;n<20;n++){
      await sleep(350);
      const doc=panel(), items=tableTracks(doc,id);
      if(items!==null){
        const signature=JSON.stringify(items.map(t=>t.id));
        if(previous===signature)return items;
        previous=signature;
      }else previous=null;
    }
    throw Error('详情页未显示完整曲目');
  }
  (async()=>{
    let authenticated=false;
    try {
      const pageLists=directory();
      let uid='';
      try{uid=await account();}catch(e){if(!pageLists.size)send({stage:'waiting',message:'正在等待「我的音乐」页面显示歌单列表'});}
      if(!pageLists.size && !/^[1-9]\d*$/.test(uid))return;
      authenticated=true;
      send({stage:'authenticated'});
      const lists=new Map(Array.from(pageLists,([id,item])=>[id,item.name]));
      let exhaustive=false;
      if(/^[1-9]\d*$/.test(uid)){
        try{for(const [id,name] of await playlists(uid))lists.set(id,name);exhaustive=true;}
        catch(e){if(!lists.size){for(let n=0;n<15&&!lists.size;n++){await sleep(400);for(const [id,item] of directory())lists.set(id,item.name);}}}
      }
      if(!lists.size&&!exhaustive)throw Error('未读到「我的音乐」的歌单目录');
      const succeeded=[],failed=[];
      for(const [id,name] of lists){
        send({stage:'progress',message:'读取歌单：'+name});
        let tracks;
        try{tracks=pageLists.has(id)?await pageSongs(id):await readPlaylist(id);}
        catch(apiError){
          try{tracks=pageLists.has(id)?await readPlaylist(id):await pageSongs(id);}
          catch(pageError){failed.push(name+'（'+apiError.message+'；'+pageError.message+'）');continue;}
        }
        for(let n=0;n<tracks.length;n+=200)send({stage:'songs',playlist:{id,name,offset:n,tracks:tracks.slice(n,n+200)}});
        succeeded.push(id);
      }
      if(!succeeded.length && failed.length)throw Error(failed[0]);
      send({stage:'complete',lists:succeeded.length,partial:!exhaustive||failed.length>0,done:succeeded,failures:failed.length,first:failed[0]||''});
    } catch(e) {
      if(authenticated)send({stage:'error',message:String(e.message)});
    } finally {
      if(!authenticated)window.__dyfmImport=false;
    }
  })();
})();
