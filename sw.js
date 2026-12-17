// Service worker du Tableau de Bord : réseau d'abord, cache en secours.
const vCache = 'dashboard-v1';
const vFichiers = ['./Dashboard.html', './manifest.webmanifest', './icon.svg', './icon-512.png'];

self.addEventListener('install', pEvent => {
    pEvent.waitUntil(caches.open(vCache).then(pC => pC.addAll(vFichiers)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', pEvent => {
    pEvent.waitUntil(
        caches.keys()
            .then(pCles => Promise.all(pCles.filter(pCle => pCle !== vCache).map(pCle => caches.delete(pCle))))
            .then(() => self.clients.claim())
    );
});

self.addEventListener('fetch', pEvent => {
    if (pEvent.request.method !== 'GET') return;
    const vUrl = new URL(pEvent.request.url);
    if (vUrl.origin !== self.location.origin) return; // API externes : réseau direct
    pEvent.respondWith(
        fetch(pEvent.request)
            .then(pReponse => {
                const vCopie = pReponse.clone();
                caches.open(vCache).then(pC => pC.put(pEvent.request, vCopie));
                return pReponse;
            })
            .catch(() => caches.match(pEvent.request, { ignoreSearch: true })
                .then(pEnCache => pEnCache || caches.match('./Dashboard.html')))
    );
});
