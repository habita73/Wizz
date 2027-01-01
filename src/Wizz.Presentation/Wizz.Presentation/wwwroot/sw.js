// Service worker بسيط لتثبيت Wizz كتطبيق (PWA).
// يخزّن الأصول الثابتة فقط (تنسيقات/سكربتات/صور/خطوط) بشبكة أولًا، ولا يتدخل في صفحات Blazor Server
// ولا في الاتصال الحيّ (WebSocket)، كي لا تتعطل الخدمة أو تظهر بيانات قديمة.
const CACHE = 'wizz-static-v1';
const STATIC_PREFIXES = ['/css/', '/js/', '/images/', '/lib/', '/fonts/', '/icons/'];

self.addEventListener('install', () => {
    self.skipWaiting();
});

self.addEventListener('activate', (event) => {
    event.waitUntil((async () => {
        const keys = await caches.keys();
        await Promise.all(keys.filter(k => k !== CACHE).map(k => caches.delete(k)));
        await self.clients.claim();
    })());
});

self.addEventListener('fetch', (event) => {
    const request = event.request;
    if (request.method !== 'GET') return;
    const url = new URL(request.url);
    if (url.origin !== self.location.origin) return;
    if (!STATIC_PREFIXES.some(p => url.pathname.startsWith(p))) return;

    event.respondWith((async () => {
        try {
            const response = await fetch(request);
            if (response && response.ok) {
                const copy = response.clone();
                const cache = await caches.open(CACHE);
                cache.put(request, copy).catch(() => {});
            }
            return response;
        } catch (e) {
            const cached = await caches.match(request);
            if (cached) return cached;
            throw e;
        }
    })());
});
