// تثبيت Wizz كتطبيق (PWA): تسجيل service worker وإظهار زر التثبيت حين يسمح المتصفح بذلك.
(function () {
    var deferredPrompt = null;
    var api = {
        available: false,
        installed: false,
        prompt: function () {
            if (!deferredPrompt) return Promise.resolve(false);
            var prompt = deferredPrompt;
            deferredPrompt = null;
            api.available = false;
            api._sync();
            prompt.prompt();
            return prompt.userChoice.then(function (choice) {
                return choice && choice.outcome === 'accepted';
            }).catch(function () { return false; });
        },
        _sync: function () {
            var btn = document.getElementById('wizz-qs-install');
            if (!btn) return;
            if (api.available && !api.installed) {
                btn.removeAttribute('hidden');
            } else {
                btn.setAttribute('hidden', '');
            }
        }
    };

    window.wizzPwa = api;

    window.addEventListener('beforeinstallprompt', function (event) {
        event.preventDefault();
        deferredPrompt = event;
        api.available = true;
        api._sync();
    });

    window.addEventListener('appinstalled', function () {
        api.installed = true;
        api.available = false;
        api._sync();
    });

    document.addEventListener('DOMContentLoaded', function () {
        api._sync();
        var btn = document.getElementById('wizz-qs-install');
        if (btn) {
            btn.addEventListener('click', function () { api.prompt(); });
        }
    });

    if ('serviceWorker' in navigator) {
        window.addEventListener('load', function () {
            navigator.serviceWorker.register('/sw.js').catch(function () { /* غير حاسم */ });
        });
    }
})();
