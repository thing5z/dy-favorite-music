(() => {
  if (location.hash !== '#dy-favorite-music') return;
  const host = document.createElement('div');
  host.style.cssText = 'position:fixed;inset:0;z-index:2147483647;display:block;color-scheme:dark';
  document.documentElement.append(host);
  const view = host.attachShadow({mode:'open'});
  view.innerHTML = `<style>
    *{box-sizing:border-box} :host{font:15px "Segoe UI","Microsoft YaHei UI",sans-serif;color:#fff}
    main{height:100%;overflow:auto;background:radial-gradient(ellipse at 6% 8%,#6f375d 0%,transparent 54%),radial-gradient(ellipse at 90% 90%,#404d79,transparent 55%),#171621;padding:clamp(16px,4vw,54px)}
    header,.tools,.controls,.times,.listhead{display:flex;align-items:center;justify-content:space-between;gap:12px}
    header{max-width:1150px;margin:0 auto 25px} header b{letter-spacing:.07em} button,input,select{font:inherit;color:inherit} button,select{cursor:pointer}
    button,input,select{background:#ffffff12;border:1px solid #ffffff29;border-radius:14px;padding:9px 14px} button:hover{background:#ffffff29} button:focus-visible,input:focus-visible,select:focus-visible{outline:2px solid #ffa4c0}
    article{max-width:1150px;margin:auto;display:grid;grid-template-columns:minmax(240px,.84fr) minmax(310px,1.16fr);gap:20px}
    section{min-width:0;border:1px solid #ffffff2c;border-radius:28px;background:linear-gradient(145deg,#ffffff1e,#ffffff08);box-shadow:inset 0 1px #ffffff28,0 18px 50px #0002;backdrop-filter:blur(32px);padding:clamp(18px,3vw,36px)}
    #art{width:min(100%,310px);aspect-ratio:1;margin:auto;display:grid;place-items:center;background:radial-gradient(ellipse at 18% 15%,#ffa8bb,transparent 48%),linear-gradient(150deg,#cf526f,#612b56 55%,#327b91);border-radius:22px;box-shadow:0 12px 32px #11091d66,inset 0 1px #ffffff88;overflow:hidden}
    #art span{font-size:7rem;color:#fffd} #art img{width:100%;height:100%;object-fit:cover} [hidden]{display:none!important}
    h1{font-size:clamp(21px,2.5vw,34px);line-height:1.25;margin:23px 0 5px;overflow-wrap:anywhere} h2{margin:0;font-size:24px} #artist,small,.times,#notice{color:#e0d4e0}.times{font:12px "Segoe UI";font-variant-numeric:tabular-nums}
    input[type=range]{width:100%;padding:0;accent-color:#ffb4cd;cursor:pointer;margin:18px 0 3px}.controls{justify-content:center;margin:18px 0}.controls button{border:0;border-radius:50%;width:46px;height:46px;padding:0;font:21px "Segoe UI Symbol"}.controls #toggle{width:58px;height:58px;background:#fff;color:#503448}
    .tools{justify-content:center}select option{background:#302635}#search{width:100%;margin:16px 0}input::placeholder{color:#dfceda}
    #rows{max-height:56vh;overflow:auto;scrollbar-width:thin} .row{width:100%;display:grid;grid-template-columns:28px 1fr auto;align-items:center;gap:8px;text-align:left;background:transparent;border:0;border-bottom:1px solid #ffffff13;border-radius:10px;padding:11px 5px}.row.active{background:#ffabc722}.row b,.row small{display:block;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.row div{min-width:0}.number,.length{font-size:12px;text-align:center;color:#e4cddd}#notice{line-height:1.6;font-size:13px}
    @media(max-width:650px){article{grid-template-columns:1fr} #art{width:140px}section{padding:18px}header{margin-bottom:15px}#rows{max-height:42vh}}
    </style><main><header><b>♫　抖音收藏音乐</b><button id="original">打开收藏原页 ↗</button></header><article><section>
    <div id="art"><span>♫</span><img hidden alt="歌曲封面"></div><h1 id="title">选择一首音乐</h1><div id="artist">我的收藏</div>
    <input type="range" id="seek" min="0" max="100" value="0" disabled aria-label="播放进度"><div class="times"><span id="elapsed">0:00</span><span id="total">0:00</span></div>
    <div class="controls"><button id="back" title="上一首" aria-label="上一首">⏮</button><button id="toggle" aria-label="播放">▶</button><button id="next" title="下一首" aria-label="下一首">⏭</button></div>
    <div class="tools"><select id="mode" aria-label="播放顺序"><option value="order">顺序播放</option><option value="shuffle">随机播放</option><option value="repeat">单曲循环</option></select></div></section>
    <section><div class="listhead"><h2>收藏曲目</h2><small id="count">0 首</small></div><input type="search" id="search" placeholder="搜索歌名或作者" aria-label="搜索歌名或作者"><div id="rows"></div><p id="notice" role="status">正在读取收藏。若需要登录，请打开收藏原页。</p></section></article></main>`;
  const el = id => view.getElementById(id);
  const audio = new Audio();
  let library = [], selected = null, history = [], bag = [], source = 0;
  const time = n => Number.isFinite(n) ? Math.floor(n/60)+':'+String(Math.floor(n%60)).padStart(2,'0') : '0:00';
  const mode = el('mode');
  try {mode.value = localStorage.getItem('dyfm.playMode') || 'order';} catch {}
  function draw() {
    const query = el('search').value.trim().toLowerCase();
    const frag = document.createDocumentFragment();
    library.forEach((song,i) => {
      if (!(song.title+' '+song.artist).toLowerCase().includes(query)) return;
      const row = document.createElement('button');
      row.className = 'row'+(song.id === selected?.id ? ' active':'');
      row.innerHTML = '<span class="number"></span><div><b></b><small></small></div><span class="length"></span>';
      row.firstChild.textContent = song.id === selected?.id ? '♫' : i+1;
      row.querySelector('b').textContent = song.title;
      row.querySelector('small').textContent = song.artist;
      row.lastChild.textContent = time(song.duration);
      row.onclick = () => choose(song);
      frag.append(row);
    });
    if (!frag.childNodes.length && library.length) frag.append('没有匹配的曲目');
    el('rows').replaceChildren(frag);
    el('count').textContent = library.length+' 首';
  }
  function resume() {
    audio.play().catch(e => {if(e.name!=='AbortError' && e.name!=='NotSupportedError') el('notice').textContent='播放未启动，请再点一次播放。';});
  }
  function choose(song,remember=true) {
    if (!song) return;
    if (remember && selected && selected.id!==song.id) history.push(selected.id);
    bag=bag.filter(id=>id!==song.id);
    selected = song; source = 0;
    el('title').textContent=song.title; el('artist').textContent=song.artist;
    const cover=view.querySelector('#art img');
    const hasCover=typeof song.cover==='string' && song.cover.startsWith('https://');
    cover.hidden=!hasCover;view.querySelector('#art span').hidden=hasCover;
    cover.onerror=()=>{cover.hidden=true;view.querySelector('#art span').hidden=false;};
    if(hasCover)cover.src=song.cover;
    el('notice').textContent=''; audio.src=song.urls[0]; resume(); draw();
  }
  function next(automatic=false) {
    if (!library.length) return;
    const i=library.findIndex(s=>s.id===selected?.id);
    if(automatic && mode.value==='repeat' && selected) {audio.currentTime=0;resume();return;}
    if(mode.value==='shuffle'){
      if(!bag.length) bag=library.filter(s=>s.id!==selected?.id || library.length===1).map(s=>s.id);
      const id=bag.splice(Math.floor(Math.random()*bag.length),1)[0];
      choose(library.find(s=>s.id===id));return;
    }
    choose(library[(i+1)%library.length]);
  }
  el('back').onclick=()=>{
    if(!library.length)return;
    const last=history.pop();
    const i=library.findIndex(s=>s.id===selected?.id);
    choose(library.find(s=>s.id===last) || library[(Math.max(0,i)-1+library.length)%library.length],false);
  };
  el('next').onclick=()=>next();
  el('toggle').onclick=()=>{if(!selected)next();else if(audio.paused)resume();else audio.pause();};
  mode.onchange=()=>{bag=[];try{localStorage.setItem('dyfm.playMode',mode.value);}catch{}};
  el('search').oninput=draw;
  const seek=el('seek');
  audio.ontimeupdate=audio.ondurationchange=()=>{
    seek.disabled=!Number.isFinite(audio.duration)||audio.duration<=0;
    seek.value=seek.disabled?0:audio.currentTime/audio.duration*100;
    el('elapsed').textContent=time(audio.currentTime);el('total').textContent=time(audio.duration);
  };
  seek.oninput=()=>{if(!seek.disabled)audio.currentTime=Number(seek.value)*audio.duration/100;};
  audio.onplay=audio.onpause=()=>{el('toggle').textContent=audio.paused?'▶':'❚❚';el('toggle').setAttribute('aria-label',audio.paused?'播放':'暂停');};
  audio.onended=()=>next(true);
  audio.onerror=()=>{if(selected && source+1<selected.urls.length){audio.src=selected.urls[++source];resume();}else el('notice').textContent='此音源暂时无法播放。可以跳到下一首，或刷新收藏页重新获取音源。';};
  const restore=document.createElement('button');
  restore.textContent='♫ 返回播放器';
  restore.style.cssText='position:fixed;bottom:25px;right:25px;z-index:2147483647;border-radius:24px;background:#702f54;color:white;padding:13px 21px;cursor:pointer';
  el('original').onclick=()=>{host.style.display='none';document.documentElement.append(restore);};
  restore.onclick=()=>{restore.remove();host.style.display='block';};
  document.addEventListener('dy-favorites-list',e=>{
    let incoming;try{incoming=JSON.parse(e.detail);}catch{return;}
    if(!Array.isArray(incoming))return;
    library=incoming.filter(s=>typeof s.title==='string' && Array.isArray(s.urls) && s.urls.some(u=>typeof u==='string' && u.startsWith('https://')));
    if(library.length)el('notice').textContent='';
    draw();
  });
  document.dispatchEvent(new Event('dy-favorites-ready'));
  document.title='抖音收藏音乐';
})();
