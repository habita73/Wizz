// نافذة التشغيل الأولى — تظهر مرة واحدة لكل متصفح/جهاز بعد الدخول.
// تختار نوع النشاط (تفضيل محلي للاقتراح فقط) وتفضيلات عرض محلية موجودة أصلًا
// في الإعدادات السريعة (المظهر، حجم الخط، أهداف اللمس، حفظ السلة) وتطبّقها فورًا
// بمعاينة حية. لا تلمس أي بيانات متجر ولا تغيّر الوحدات.
// العلامة: wizz.firstrun.v1 = done في localStorage.
window.wizzFirstRun = {
    doneKey: 'wizz.firstrun.v1',
    themeKey: 'wizz.theme',
    fontKey: 'wizz.fontsize',
    targetsKey: 'wizz.targets',
    draftKey: 'wizz.cart.draft.enabled',
    draftCartKey: 'wizz.cart.draft.v1',
    activityKey: 'wizz.business.activity',
    // خريطة النشاط إلى اقتراح مظهر (اقتراح اختياري فقط، لا يُطبَّق تلقائيًا).
    activities: {
        cafe: { label: 'مقهى', theme: 'warm', themeName: 'الدافئ', reason: 'المظهر الدافئ بطابع القهوة يناسب المقاهي.' },
        bakery: { label: 'مخبزة', theme: 'warm', themeName: 'الدافئ', reason: 'المظهر الدافئ يمنح المخبزة إحساسًا مريحًا.' },
        grocery: { label: 'بقالة', theme: 'mint', themeName: 'المنعش', reason: 'المظهر المنعش الأخضر يناسب البقالة.' },
        restaurant: { label: 'مطعم / وجبات سريعة', theme: 'warm', themeName: 'الدافئ', reason: 'المظهر الدافئ يناسب المطاعم والوجبات السريعة.' },
        general: { label: 'متجر عام / أخرى', theme: 'light', themeName: 'الفاتح', reason: 'المظهر الفاتح محايد ويناسب المتجر العام.' }
    },

    _panel: null,
    _backdrop: null,
    _ready: false,

    _read: function (key, fallback) {
        try {
            var value = localStorage.getItem(key);
            return value === null || value === '' ? fallback : value;
        } catch (e) {
            return fallback;
        }
    },

    _write: function (key, value) {
        try {
            localStorage.setItem(key, value);
        } catch (e) {
            // التخزين المحلي معطّل: يبقى الاختيار ساريًا في هذه الصفحة.
        }
    },

    isDone: function () {
        return window.wizzFirstRun._read(window.wizzFirstRun.doneKey, '') === 'done';
    },

    markDone: function () {
        window.wizzFirstRun._write(window.wizzFirstRun.doneKey, 'done');
    },

    _mark: function (selector, attribute, current) {
        var nodes = document.querySelectorAll(selector);
        for (var i = 0; i < nodes.length; i++) {
            nodes[i].setAttribute('aria-pressed', nodes[i].getAttribute(attribute) === current ? 'true' : 'false');
        }
    },

    _activityInfo: function (value) {
        var api = window.wizzFirstRun;
        if (!value || !api.activities || !Object.prototype.hasOwnProperty.call(api.activities, value)) return null;
        return api.activities[value];
    },

    _syncActivityHint: function (activity) {
        var api = window.wizzFirstRun;
        if (!api._panel) return;
        var hint = api._panel.querySelector('[data-wizz-fr-activity-hint]');
        var themeNodes = api._panel.querySelectorAll('[data-wizz-fr-theme]');
        var i;
        for (i = 0; i < themeNodes.length; i++) themeNodes[i].classList.remove('wizz-fr-suggested');

        var info = api._activityInfo(activity);
        if (!hint) return;
        if (!info) {
            hint.hidden = true;
            return;
        }

        hint.hidden = false;
        var text = hint.querySelector('[data-wizz-fr-activity-hint-text]');
        if (text) {
            text.textContent = 'اقتراح المظهر: ' + info.themeName + ' — ' + info.reason + ' اختيارك للمظهر يبقى بيدك ولا يُطبَّق تلقائيًا.';
        }
        var apply = hint.querySelector('[data-wizz-fr-suggest-apply]');
        if (apply) {
            apply.textContent = 'جرّب المظهر ' + info.themeName;
            apply.setAttribute('data-wizz-fr-suggest-theme', info.theme);
        }
        var suggested = api._panel.querySelector('[data-wizz-fr-theme="' + info.theme + '"]');
        if (suggested) suggested.classList.add('wizz-fr-suggested');
    },

    _sync: function () {
        var api = window.wizzFirstRun;
        var theme = api._read(api.themeKey, 'system');
        if (theme !== 'light' && theme !== 'dark' && theme !== 'warm' && theme !== 'mint' && theme !== 'system') theme = 'system';
        api._mark('[data-wizz-fr-theme]', 'data-wizz-fr-theme', theme);
        api._mark('[data-wizz-fr-font]', 'data-wizz-fr-font', api._read(api.fontKey, 'normal'));
        api._mark('[data-wizz-fr-targets]', 'data-wizz-fr-targets', api._read(api.targetsKey, 'normal'));
        api._mark('[data-wizz-fr-draft]', 'data-wizz-fr-draft', api._read(api.draftKey, 'on'));
        var activity = api._read(api.activityKey, '');
        if (!api._activityInfo(activity)) activity = '';
        api._mark('[data-wizz-fr-activity]', 'data-wizz-fr-activity', activity);
        api._syncActivityHint(activity);
    },

    _focusable: function (panel) {
        var selector = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        return Array.prototype.filter.call(panel.querySelectorAll(selector), function (el) {
            if (el.hasAttribute('hidden') || el.closest('[hidden]')) return false;
            if (el.getAttribute('aria-hidden') === 'true') return false;
            return !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length);
        });
    },

    open: function () {
        var api = window.wizzFirstRun;
        if (!api._panel || !api._panel.hidden || api.isDone()) return;

        api._sync();
        if (api._backdrop) api._backdrop.hidden = false;
        api._panel.hidden = false;
        document.documentElement.classList.add('wizz-fr-open');

        var first = api._panel.querySelector('.wizz-fr-choice[aria-pressed="true"]') || api._panel.querySelector('.wizz-fr-choice') || api._panel;
        if (first && typeof first.focus === 'function') first.focus();
    },

    close: function () {
        var api = window.wizzFirstRun;
        if (!api._panel || api._panel.hidden) return;

        api.markDone();
        api._panel.hidden = true;
        if (api._backdrop) api._backdrop.hidden = true;
        document.documentElement.classList.remove('wizz-fr-open');

        var main = document.getElementById('wizz-main-content');
        if (main && typeof main.focus === 'function') {
            main.focus({ preventScroll: true });
        }
    },

    _applyTheme: function (value) {
        var api = window.wizzFirstRun;
        if (window.wizzQuickSettings && window.wizzQuickSettings.setTheme) {
            window.wizzQuickSettings.setTheme(value);
        } else {
            api._write(api.themeKey, value);
            document.documentElement.setAttribute('data-theme', value);
            try {
                document.cookie = 'wizz.theme=' + encodeURIComponent(value) + '; path=/; SameSite=Lax; Max-Age=31536000';
            } catch (e) { /* تجاهل */ }
        }
        api._sync();
    },

    _applyFont: function (value) {
        var api = window.wizzFirstRun;
        if (window.wizzQuickSettings && window.wizzQuickSettings.setFont) {
            window.wizzQuickSettings.setFont(value);
        } else {
            api._write(api.fontKey, value);
            document.documentElement.setAttribute('data-fontsize', value);
        }
        api._sync();
    },

    _applyTargets: function (value) {
        var api = window.wizzFirstRun;
        if (window.wizzQuickSettings && window.wizzQuickSettings.setTargets) {
            window.wizzQuickSettings.setTargets(value);
        } else {
            api._write(api.targetsKey, value);
            document.documentElement.setAttribute('data-targets', value);
        }
        api._sync();
    },

    _applyDraft: function (value) {
        var api = window.wizzFirstRun;
        if (window.wizzQuickSettings && window.wizzQuickSettings.setDraft) {
            window.wizzQuickSettings.setDraft(value);
        } else {
            api._write(api.draftKey, value);
            if (value === 'off') {
                try { localStorage.removeItem(api.draftCartKey); } catch (e) { /* تجاهل */ }
            }
        }
        api._sync();
    },

    // يحفظ نوع النشاط كتفضيل محلي فقط؛ لا يغيّر المظهر ولا الوحدات تلقائيًا.
    _applyActivity: function (value) {
        var api = window.wizzFirstRun;
        var info = api._activityInfo(value);
        if (!info) return;
        api._write(api.activityKey, value);
        api._sync();
    },

    init: function () {
        var api = window.wizzFirstRun;
        if (api._ready) return;

        api._panel = document.getElementById('wizz-first-run');
        if (!api._panel) {
            document.addEventListener('DOMContentLoaded', function () { api.init(); }, { once: true });
            return;
        }
        api._backdrop = document.querySelector('.wizz-fr-backdrop');
        api._ready = true;

        api._panel.addEventListener('click', function (event) {
            var target = event.target;
            if (!target || !target.closest) return;

            var activity = target.closest('[data-wizz-fr-activity]');
            if (activity) { api._applyActivity(activity.getAttribute('data-wizz-fr-activity')); return; }

            var suggest = target.closest('[data-wizz-fr-suggest-apply]');
            if (suggest) {
                var suggestedTheme = suggest.getAttribute('data-wizz-fr-suggest-theme');
                if (suggestedTheme) api._applyTheme(suggestedTheme);
                return;
            }

            var theme = target.closest('[data-wizz-fr-theme]');
            if (theme) { api._applyTheme(theme.getAttribute('data-wizz-fr-theme')); return; }

            var font = target.closest('[data-wizz-fr-font]');
            if (font) { api._applyFont(font.getAttribute('data-wizz-fr-font')); return; }

            var targets = target.closest('[data-wizz-fr-targets]');
            if (targets) { api._applyTargets(targets.getAttribute('data-wizz-fr-targets')); return; }

            var draft = target.closest('[data-wizz-fr-draft]');
            if (draft) { api._applyDraft(draft.getAttribute('data-wizz-fr-draft')); return; }

            if (target.closest('[data-wizz-fr-start]') || target.closest('[data-wizz-fr-skip]')) {
                api.close();
            }
        });

        document.addEventListener('keydown', function (event) {
            if (!api._panel || api._panel.hidden) return;

            if (event.key === 'Escape' || event.key === 'F1' || event.key === '?'
                || (event.altKey && (event.key === '1' || event.key === '2' || event.key === '3' || event.key === '4'))) {
                if (event.key === 'Escape') {
                    event.preventDefault();
                    event.stopImmediatePropagation();
                    api.close();
                    return;
                }
                if (event.key === 'F1' || event.key === '?' || event.altKey) {
                    event.preventDefault();
                    event.stopImmediatePropagation();
                    return;
                }
            }

            if (event.key !== 'Tab') return;
            var items = api._focusable(api._panel);
            if (!items.length) {
                event.preventDefault();
                api._panel.focus();
                return;
            }
            var first = items[0];
            var last = items[items.length - 1];
            var active = document.activeElement;
            if (!api._panel.contains(active)) {
                event.preventDefault();
                first.focus();
            } else if (event.shiftKey && active === first) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && active === last) {
                event.preventDefault();
                first.focus();
            }
        }, true);

        if (!api.isDone()) api.open();
    }
};

// جسر تفضيل نوع النشاط لصفحة الإعدادات (نفس المفتاح المحلي) — قراءة وكتابة فقط.
window.wizzBusinessActivity = {
    key: 'wizz.business.activity',
    get: function () {
        var api = window.wizzFirstRun;
        var value = api._read(api.activityKey, '');
        return api._activityInfo(value) ? value : '';
    },
    set: function (value) {
        var api = window.wizzFirstRun;
        if (value && api._activityInfo(value)) {
            api._write(api.activityKey, value);
        } else {
            try { localStorage.removeItem(api.activityKey); } catch (e) { /* تجاهل */ }
        }
    }
};

window.wizzFirstRun.init();
