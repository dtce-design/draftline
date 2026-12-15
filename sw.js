// Draftline offline cache. Bump VERSION whenever index.html changes.
const VERSION = 'draftline-20261215135201';
const SHELL = ['./', './index.html', './manifest.webmanifest', './privacy.html',
  './icons/icon-192.png', './icons/icon-512.png', './icons/maskable-192.png', './icons/maskable-512.png', './icons/favicon-32.png', './icons/apple-touch-icon.png'];

self.addEventListener('install', e => {
  e.waitUntil(caches.open(VERSION).then(c => c.addAll(SHELL)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', e => {
  e.waitUntil(caches.keys()
    .then(keys => Promise.all(keys.filter(k => k !== VERSION).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});

self.addEventListener('fetch', e => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  // Fonts: keep a copy so the app looks the same offline.
  if (url.hostname === 'fonts.googleapis.com' || url.hostname === 'fonts.gstatic.com') {
    e.respondWith(caches.open(VERSION).then(async c => {
      const hit = await c.match(req);
      if (hit) return hit;
      try { const res = await fetch(req); if (res.ok) c.put(req, res.clone()); return res; } catch (err) { return hit || Response.error(); }
    }));
    return;
  }
  if (url.origin !== location.origin) return;
  // The page: network first so updates arrive, cache when offline.
  if (req.mode === 'navigate') {
    // Only a good copy of the app page itself is kept; a slow network falls back to the cache after 4 s.
    const isApp = /\/(index\.html)?$/.test(url.pathname);
    const net = fetch(req).then(res => {
      if (res.ok && isApp) { const copy = res.clone(); caches.open(VERSION).then(c => c.put('./index.html', copy)); }
      return res;
    });
    const slow = new Promise(r => setTimeout(r, 4000)).then(() => isApp ? caches.match('./index.html') : null);
    e.respondWith(Promise.race([net, slow.then(hit => hit || net)])
      .catch(() => isApp ? caches.match('./index.html') : Response.error())
      .then(r => r || net));
    return;
  }
  // Other files (icons, the DWG reader): from the cache, else download once and keep a copy.
  e.respondWith(caches.match(req).then(hit => hit || fetch(req).then(res => {
    if (res.ok) { const copy = res.clone(); caches.open(VERSION).then(c => c.put(req, copy)); }
    return res;
  })));
});
