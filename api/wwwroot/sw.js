// Offline shell and scoped shop products for the station register.
const CACHE = 'gaspos-v3';
const SCOPE = new URL('./', self.location).href;
const BASE_PATH = new URL(SCOPE).pathname;
const FONT_HOSTS = ['fonts.googleapis.com', 'fonts.gstatic.com'];
const FETCH_TIMEOUT_MS = 3000;

self.addEventListener('install', (event) => {
  event.waitUntil(precache().then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((names) => Promise.all(names.filter((name) => name === 'ilaw-v1' || (name.startsWith('gaspos-') && name !== CACHE)).map((name) => caches.delete(name))))
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('fetch', (event) => {
  const { request } = event;
  if (request.method !== 'GET') return;

  if (request.mode === 'navigate') {
    event.respondWith(navigation(request));
    return;
  }

  const url = new URL(request.url);

  // The Google fonts and icon font are the only cross-origin files the page needs.
  if (FONT_HOSTS.includes(url.hostname)) {
    event.respondWith(cacheFirst(request));
    return;
  }

  if (url.origin !== self.location.origin || !url.pathname.startsWith(BASE_PATH)) return;
  const path = url.pathname.slice(BASE_PATH.length);

  // Built files carry a content hash in their name, so a cached copy is never stale.
  if (path.startsWith('assets/')) {
    event.respondWith(cacheFirst(request));
  } else if (path.startsWith('img/') || path.startsWith('brand/') || path.startsWith('icons/') || path.startsWith('api/product-images/')) {
    // Product photos can be replaced under the same name.
    event.respondWith(staleWhileRevalidate(request));
  } else if (path === 'api/products' || path.startsWith('api/products/')) {
    event.respondWith(shopProducts(request));
  }
  // Everything else (orders, customers, payments, streams, session) goes straight to the network.
});

/** Keeps the app shell, this build's files and the manifest, and drops files of older builds. */
async function precache() {
  const cache = await caches.open(CACHE);
  const shell = await fetch(SCOPE, { cache: 'reload' });
  if (!shell.ok) throw new Error(`App shell answered ${shell.status}`);
  await cache.put(SCOPE, shell.clone());

  const html = await shell.text();
  const assets = [...html.matchAll(/(?:src|href)="([^"]*\/assets\/[^"]+)"/g)].map(
    (match) => new URL(match[1], SCOPE).href,
  );
  await cache.addAll([...assets, new URL('manifest.webmanifest', SCOPE).href]);

  for (const request of await cache.keys()) {
    if (request.url.includes('/assets/') && !assets.includes(request.url)) await cache.delete(request);
  }
}

async function navigation(request) {
  const cache = await caches.open(CACHE);
  const cached = await cache.match(SCOPE);
  try {
    const response = cached ? await fetchWithin(request, FETCH_TIMEOUT_MS) : await fetch(request);
    if (response.ok && (response.headers.get('content-type') ?? '').includes('text/html')) {
      await store(cache, SCOPE, response);
    }
    return response;
  } catch {
    return cached ?? Response.error();
  }
}

async function cacheFirst(request) {
  const cache = await caches.open(CACHE);
  const hit = await cache.match(request);
  if (hit) return hit;
  const response = await fetch(request);
  if (response.ok || response.type === 'opaque') await store(cache, request, response);
  return response;
}

async function staleWhileRevalidate(request) {
  const cache = await caches.open(CACHE);
  const hit = await cache.match(request);
  const refresh = fetch(request).then(async (response) => {
    if (response.ok) await store(cache, request, response);
    return response;
  });
  if (hit) {
    refresh.catch(() => {});
    return hit;
  }
  return refresh;
}

/**
 * Product availability is station-specific. A copy is kept only under the request's scope and
 * served only when the network fails or is slow: a stale copy must never beat a live answer.
 */
async function shopProducts(request) {
  const scope = request.headers.get('X-Cache-Scope');
  if (!scope) return fetch(request);

  const cache = await caches.open(CACHE);
  const key = new Request(`${request.url}${request.url.includes('?') ? '&' : '?'}__scope=${encodeURIComponent(scope)}`);
  const cached = await cache.match(key);
  try {
    // With a copy to fall back on, a slow server counts as offline; with none, wait for it.
    const response = cached ? await fetchWithin(request, FETCH_TIMEOUT_MS) : await fetch(request);
    if (response.ok) {
      await store(cache, key, response);
      return response;
    }
    return response.status < 500 ? response : (cached ?? response);
  } catch {
    return cached ?? Response.error();
  }
}

/** A full or failing cache must never turn a good answer into an error. */
async function store(cache, key, response) {
  try {
    await cache.put(key, response.clone());
  } catch {
    // Out of quota: the live answer still goes to the page.
  }
}

async function fetchWithin(request, ms) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), ms);
  try {
    return await fetch(request, { signal: controller.signal });
  } finally {
    clearTimeout(timer);
  }
}
