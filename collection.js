(() => {
  if (location.hash !== '#dy-favorite-music') return;
  const songs = new Map();
  const publish = () => document.dispatchEvent(new CustomEvent('dy-favorites-list', {
    detail: JSON.stringify(Array.from(songs.values()))
  }));
  document.addEventListener('dy-favorites-ready', publish);
  function collection(url) {
    try {
      const u = new URL(url, location.href);
      return u.origin === location.origin && /music/i.test(u.pathname) && /collect|favorite/i.test(u.pathname);
    } catch { return false; }
  }
  function visit(value) {
    if (!value || typeof value !== 'object') return;
    const media = value.play_url;
    if (value.title && media) {
      const urls = (media.url_list || [media.uri]).filter(u => typeof u === 'string' && /^https:\/\//.test(u));
      if (urls.length) {
        const id = String(value.id_str || value.mid || value.id || urls[0]);
        songs.set(id, {id, title:value.title, artist:value.author || '', duration:Number(value.duration)||0,
          cover:value.cover_medium?.url_list?.[0] || value.cover_thumb?.url_list?.[0] || '', urls});
      }
      return;
    }
    Object.values(value).forEach(visit);
  }
  function receive(value) { visit(value); publish(); }
  const fetchOriginal = window.fetch;
  window.fetch = function(input, ...args) {
    const result = fetchOriginal.call(this,input,...args);
    if (collection(input?.url || input)) result.then(r => r.clone().json()).then(receive).catch(()=>{});
    return result;
  };
  const openOriginal = XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open = function(method,url,...args) {
    if (collection(url)) this.addEventListener('load', () => {
      try { receive(this.responseType === 'json' ? this.response : JSON.parse(this.responseText)); } catch {}
    }, {once:true});
    return openOriginal.call(this,method,url,...args);
  };
})();
