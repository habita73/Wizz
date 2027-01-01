// لوحة الإعدادات السريعة — تفضيلات عرض محلية، بلا اعتماديات وبلا مغادرة الصفحة.
// الهدف: تغيير المظهر/حجم الخط/الكثافة/التباين/الحركة/أهداف اللمس وحفظ السلة
// ورؤية معلومات المتجر دون فقدان عمل جارٍ (مثل سلة بيع غير مكتملة)، لأن أي
// انتقال إلى صفحة أخرى يعيد تحميل الصفحة.
// المفاتيح: wizz.theme · wizz.fontsize · wizz.density · wizz.contrast · wizz.motion
//           wizz.targets · wizz.bgintensity · wizz.cart.draft.enabled (مسودة السلة نفسها: wizz.cart.draft.v1)
window.wizzQuickSettings = {
    themeKey: 'wizz.theme',
    fontKey: 'wizz.fontsize',
    densityKey: 'wizz.density',
    contrastKey: 'wizz.contrast',
    motionKey: 'wizz.motion',
    targetsKey: 'wizz.targets',
    bgIntensityKey: 'wizz.bgintensity',
    draftKey: 'wizz.cart.draft.enabled',
    draftCartKey: 'wizz.cart.draft.v1',

    _panel: null,
    _trigger: null,
    _lastFocus: null,
    _ready: false,
    _downInside: false,

    // قراءة قيمة محفوظة مع بديل آمن عند تعطّل التخزين المحلي.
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
            // التخزين المحلي معطّل: يبقى التغيير سارياً في هذه الصفحة فقط.
        }
    },

    // كوكي يقرأه الخادم مع كل صفحة ليُرسل المظهر الصحيح في أول قطرة HTML.
    // ليس مصدر حفظ؛ localStorage هو المصدر الوحيد للتفضيل.
    _writeCookie: function (name, value, maxAgeSeconds) {
        try {
            document.cookie = name + '=' + encodeURIComponent(value)
                + '; path=/; SameSite=Lax; Max-Age=' + maxAgeSeconds;
        } catch (e) {
            // تجاهل: الافتراضي الذي يرسله الخادم يبقى ساريا.
        }
    },

    _removeCookie: function (name) {
        this._writeCookie(name, '', -1);
    },

    // يقبل فقط قيَم المظهر المعروفة (فاتح/دافئ/منعش/داكن/تلقائي) وإلا يعيد تلقائي.
    _normalizeTheme: function (value) {
        return value === 'light' || value === 'dark' || value === 'warm' || value === 'mint' || value === 'system'
            ? value
            : 'system';
    },

    // شدة الخلفية: normal (عادية) أو soft (خفيفة)، وأي قيمة أخرى تعود إلى normal.
    _normalizeBgIntensity: function (value) {
        return value === 'soft' ? 'soft' : 'normal';
    },

    // يوافق بين المظهر المحفوظ محليا والكوكي الذي يقرأه الخادم.
    _syncThemeCookie: function () {
        var api = window.wizzQuickSettings;
        var theme = api._normalizeTheme(api._read(api.themeKey, 'system'));
        api._writeCookie('wizz.theme', theme, 31536000);
    },

    _syncBgIntensityCookie: function () {
        var api = window.wizzQuickSettings;
        var intensity = api._normalizeBgIntensity(api._read(api.bgIntensityKey, 'normal'));
        api._writeCookie('wizz.bgintensity', intensity, 31536000);
    },

    // تطبيق التفضيلات على عنصر html (المصدر الوحيد للتنسيق).
    applyPreferences: function () {
        var api = window.wizzQuickSettings;
        var root = document.documentElement;
        root.setAttribute('data-theme', api._normalizeTheme(api._read(api.themeKey, 'system')));
        root.setAttribute('data-fontsize', api._read(api.fontKey, 'normal'));
        root.setAttribute('data-density', api._read(api.densityKey, 'comfortable'));
        root.setAttribute('data-contrast', api._read(api.contrastKey, 'normal'));
        root.setAttribute('data-motion', api._read(api.motionKey, 'normal'));
        root.setAttribute('data-targets', api._read(api.targetsKey, 'normal'));
        root.setAttribute('data-bgintensity', api._normalizeBgIntensity(api._read(api.bgIntensityKey, 'normal')));
        api._syncActive();
    },

    // إبراز الخيار المطابق للقيمة الحالية.
    _syncActive: function () {
        var api = window.wizzQuickSettings;
        var theme = api._normalizeTheme(api._read(api.themeKey, 'system'));
        var font = api._read(api.fontKey, 'normal');
        var density = api._read(api.densityKey, 'comfortable');
        var contrast = api._read(api.contrastKey, 'normal');
        var motion = api._read(api.motionKey, 'normal');
        var targets = api._read(api.targetsKey, 'normal');
        var bgIntensity = api._normalizeBgIntensity(api._read(api.bgIntensityKey, 'normal'));
        var draft = api._read(api.draftKey, 'on');

        api._mark('[data-wizz-qs-theme]', 'wizz-qs-theme', theme);
        api._mark('[data-wizz-qs-font]', 'wizz-qs-font', font);
        api._mark('[data-wizz-qs-density]', 'wizz-qs-density', density);
        api._mark('[data-wizz-qs-contrast]', 'wizz-qs-contrast', contrast);
        api._mark('[data-wizz-qs-motion]', 'wizz-qs-motion', motion);
        api._mark('[data-wizz-qs-targets]', 'wizz-qs-targets', targets);
        api._mark('[data-wizz-qs-bgintensity]', 'wizz-qs-bgintensity', bgIntensity);
        api._mark('[data-wizz-qs-draft]', 'wizz-qs-draft', draft);
        api._syncBgControl(theme);
    },

    // شدة الخلفية متاحة فقط للمظهرين الدافئ والمنعش؛ في غيرهما تظهر معطلة.
    _syncBgControl: function (theme) {
        var decorative = theme === 'warm' || theme === 'mint';
        var nodes = document.querySelectorAll('[data-wizz-qs-bgintensity]');
        for (var i = 0; i < nodes.length; i++) {
            nodes[i].disabled = !decorative;
        }
    },

    _mark: function (selector, attribute, current) {
        var nodes = document.querySelectorAll(selector);
        for (var i = 0; i < nodes.length; i++) {
            var isActive = nodes[i].getAttribute('data-' + attribute) === current;
            nodes[i].classList.toggle('is-active', isActive);
            nodes[i].setAttribute('aria-pressed', isActive ? 'true' : 'false');
        }
    },

    // العناصر القابلة للتركيز داخل اللوحة، لحصر Tab داخلها أثناء فتحها.
    _focusable: function (panel) {
        var selector = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';
        return Array.prototype.filter.call(panel.querySelectorAll(selector), function (el) {
            if (el.hasAttribute('hidden') || el.closest('[hidden]')) return false;
            if (el.getAttribute('aria-hidden') === 'true') return false;
            return !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length);
        });
    },

    isOpen: function () {
        var panel = window.wizzQuickSettings._panel;
        return !!panel && !panel.hidden;
    },

    open: function () {
        var api = window.wizzQuickSettings;
        if (!api._panel || api.isOpen()) return;

        api._lastFocus = document.activeElement;
        api.applyPreferences();
        api._panel.hidden = false;
        var backdrop = document.querySelector('.wizz-qs-backdrop');
        if (backdrop) backdrop.hidden = false;
        if (api._trigger) api._trigger.setAttribute('aria-expanded', 'true');

        var first = api._panel.querySelector('.wizz-qs-option.is-active:not([disabled])') || api._panel.querySelector('.btn-close');
        if (first) first.focus();
    },

    close: function () {
        var api = window.wizzQuickSettings;
        if (!api._panel || !api.isOpen()) return;

        api._panel.hidden = true;
        var backdrop = document.querySelector('.wizz-qs-backdrop');
        if (backdrop) backdrop.hidden = true;
        if (api._trigger) {
            api._trigger.setAttribute('aria-expanded', 'false');
            api._trigger.focus();
        } else if (api._lastFocus && api._lastFocus.focus) {
            api._lastFocus.focus();
        }
        api._lastFocus = null;
    },

    toggle: function () {
        if (window.wizzQuickSettings.isOpen()) {
            window.wizzQuickSettings.close();
        } else {
            window.wizzQuickSettings.open();
        }
    },

    setTheme: function (value) {
        var api = window.wizzQuickSettings;
        api._write(api.themeKey, value);
        api._syncThemeCookie();
        api.applyPreferences();
    },

    setFont: function (value) {
        window.wizzQuickSettings._write(window.wizzQuickSettings.fontKey, value);
        window.wizzQuickSettings.applyPreferences();
    },

    setDensity: function (value) {
        window.wizzQuickSettings._write(window.wizzQuickSettings.densityKey, value);
        window.wizzQuickSettings.applyPreferences();
    },

    setContrast: function (value) {
        window.wizzQuickSettings._write(window.wizzQuickSettings.contrastKey, value);
        window.wizzQuickSettings.applyPreferences();
    },

    setMotion: function (value) {
        window.wizzQuickSettings._write(window.wizzQuickSettings.motionKey, value);
        window.wizzQuickSettings.applyPreferences();
    },

    setTargets: function (value) {
        window.wizzQuickSettings._write(window.wizzQuickSettings.targetsKey, value);
        window.wizzQuickSettings.applyPreferences();
    },

    setBgIntensity: function (value) {
        var api = window.wizzQuickSettings;
        api._write(api.bgIntensityKey, api._normalizeBgIntensity(value));
        api._syncBgIntensityCookie();
        api.applyPreferences();
    },

    // إيقاف الحفظ يمسح أي مسودة سابقة كي لا تبقى سلة قديمة على الجهاز.
    setDraft: function (value) {
        var api = window.wizzQuickSettings;
        api._write(api.draftKey, value);
        if (value === 'off') {
            try {
                localStorage.removeItem(api.draftCartKey);
            } catch (e) {
                // لا شيء يعتمد على نجاح المسح.
            }
        }
        api._syncActive();
    },

    // استعادة الافتراضي: تفضيلات العرض فقط، دون المساس بالبيانات أو بالمسودة.
    reset: function () {
        var api = window.wizzQuickSettings;
        var keys = [
            api.themeKey,
            api.fontKey,
            api.densityKey,
            api.contrastKey,
            api.motionKey,
            api.targetsKey,
            api.bgIntensityKey
        ];
        for (var i = 0; i < keys.length; i++) {
            try {
                localStorage.removeItem(keys[i]);
            } catch (e) {
                // تجاهل: الوضع الافتراضي يُطبَّق في كل الأحوال أدناه.
            }
        }
        api._removeCookie('wizz.theme');
        api._removeCookie('wizz.bgintensity');
        api.applyPreferences();
    },

    // يربط الأزرار والاختصارات مرة واحدة لكل تحميل صفحة.
    init: function () {
        var api = window.wizzQuickSettings;
        if (api._ready) return;

        api._panel = document.getElementById('wizz-quick-settings');
        api._trigger = document.getElementById('wizz-qs-trigger');
        if (!api._panel) {
            document.addEventListener('DOMContentLoaded', function () { api.init(); }, { once: true });
            return;
        }
        api._ready = true;

        api.applyPreferences();
        // أول زيارة قد تجد مظهرا محفوظا بلا كوكي؛ نرسله الآن ليصل صحيحا مع كل تنقل لاحق.
        api._syncThemeCookie();
        api._syncBgIntensityCookie();

        api._panel.addEventListener('click', function (event) {
            var target = event.target;
            if (!target) return;

            var theme = target.closest ? target.closest('[data-wizz-qs-theme]') : null;
            if (theme) { api.setTheme(theme.getAttribute('data-wizz-qs-theme')); return; }

            var font = target.closest ? target.closest('[data-wizz-qs-font]') : null;
            if (font) { api.setFont(font.getAttribute('data-wizz-qs-font')); return; }

            var density = target.closest ? target.closest('[data-wizz-qs-density]') : null;
            if (density) { api.setDensity(density.getAttribute('data-wizz-qs-density')); return; }

            var contrast = target.closest ? target.closest('[data-wizz-qs-contrast]') : null;
            if (contrast) { api.setContrast(contrast.getAttribute('data-wizz-qs-contrast')); return; }

            var motion = target.closest ? target.closest('[data-wizz-qs-motion]') : null;
            if (motion) { api.setMotion(motion.getAttribute('data-wizz-qs-motion')); return; }

            var targets = target.closest ? target.closest('[data-wizz-qs-targets]') : null;
            if (targets) { api.setTargets(targets.getAttribute('data-wizz-qs-targets')); return; }

            var bgIntensity = target.closest ? target.closest('[data-wizz-qs-bgintensity]') : null;
            if (bgIntensity) {
                if (bgIntensity.disabled) return;
                api.setBgIntensity(bgIntensity.getAttribute('data-wizz-qs-bgintensity'));
                return;
            }

            var draft = target.closest ? target.closest('[data-wizz-qs-draft]') : null;
            if (draft) { api.setDraft(draft.getAttribute('data-wizz-qs-draft')); return; }

            var reset = target.closest ? target.closest('[data-wizz-qs-reset]') : null;
            if (reset) { api.reset(); return; }

            var closer = target.closest ? target.closest('[data-wizz-qs-close]') : null;
            if (closer) api.close();
        });

        // النقر خارج اللوحة يغلقها (على الخلفية المعتمة أو أي عنصر آخر في الصفحة).
        // يُستثنى زر الفتح نفسه حتى يتولى هو فتحها/إغلاقها بدل الإغلاق المزدوج.
        document.addEventListener('pointerdown', function (event) {
            var target = event.target;
            api._downInside = !!(target && api._panel && api._panel.contains(target));
        }, true);

        // إعادة ضبط المؤشر بعد كل نقرة كي لا تبقى القيمة عالقة وتُبقي اللوحة مفتوحة عند Tab لاحقًا.
        document.addEventListener('pointerup', function () {
            api._downInside = false;
        }, true);

        document.addEventListener('click', function (event) {
            if (!api.isOpen()) return;

            var target = event.target;
            if (!target || !target.closest) return;
            if (api._panel.contains(target)) return;
            if (target.closest('[data-wizz-qs-open]')) return;

            api.close();
        }, true);

        // زر/شريط الفتح: يفتح اللوحة إن كانت مغلقة، ويغلقها إن كانت مفتوحة.
        document.addEventListener('click', function (event) {
            var trigger = event.target && event.target.closest ? event.target.closest('[data-wizz-qs-open]') : null;
            if (!trigger) return;
            event.preventDefault();
            api.toggle();
        });

        // مغادرة التركيز للوحة (Tab إلى عنصر خارجها أو انتقال التركيز لنافذة أخرى).
        // النقر داخل اللوحة على نص غير قابل للتركيز لا يُغلقها.
        api._panel.addEventListener('focusout', function (event) {
            if (!api.isOpen()) return;

            var next = event.relatedTarget;
            if (next) {
                if (api._panel.contains(next) || (api._trigger && api._trigger.contains(next))) return;
                api.close();
                return;
            }

            if (api._downInside) return;
            api.close();
        });

        // مغادرة التطبيق أو النافذة (Alt+Tab أو النقر على شريط العنوان) تُغلق اللوحة.
        window.addEventListener('blur', function () {
            if (api.isOpen()) api.close();
        });

        document.addEventListener('keydown', function (event) {
            if (event.defaultPrevented) return;

            // F1 أو «?» لفتح/إغلاق اللوحة — لا نعترض الكتابة داخل الحقول.
            var target = event.target;
            var tag = target && target.tagName ? target.tagName : '';
            var typing = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (target && target.isContentEditable);

            if ((event.key === 'F1' || (event.key === '?' && !typing)) && !event.ctrlKey && !event.altKey && !event.metaKey) {
                event.preventDefault();
                api.toggle();
                return;
            }

            if (event.key === 'Escape' && api.isOpen()) {
                event.preventDefault();
                api.close();
                return;
            }

            // حصر التركيز داخل اللوحة أثناء فتحها (هي نافذة حوارية بخلفية معتمة).
            if (event.key === 'Tab' && api.isOpen()) {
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
            }
        }, true);

        // الخادم يرسل الآن سمة المظهر الصحيحة مع كل صفحة عبر الكوكي، فلا وميض عند التنقل.
        // نبقي إعادة التطبيق هذه شبكة أمان للحالات التي لا يصل فيها الكوكي (صفحة مخزنة
        // مؤقتا مثلا). وهي بلا أثر عندما تكون السمة التي أرسلها الخادم صحيحة بالفعل.
        var reapplyPreferences = function () {
            api.applyPreferences();
            var frames = 0;
            var step = function () {
                api.applyPreferences();
                frames += 1;
                if (frames < 20) {
                    window.requestAnimationFrame(step);
                }
            };
            window.requestAnimationFrame(step);
            window.setTimeout(function () { api.applyPreferences(); }, 400);
        };

        document.addEventListener('click', function (event) {
            var target = event.target;
            if (target && target.closest && target.closest('a[href]')) {
                reapplyPreferences();
            }
        }, true);

        window.addEventListener('popstate', reapplyPreferences);
        window.addEventListener('hashchange', reapplyPreferences);

        // مزامنة التفضيلات بين تبويبات المتصفح المفتوحة في الوقت نفسه.
        window.addEventListener('storage', function (event) {
            if (!event.key) return;
            if (event.key === api.draftKey && event.newValue === 'off') {
                try {
                    localStorage.removeItem(api.draftCartKey);
                } catch (e) {
                    // تجاهل.
                }
            }
            if (event.key === api.themeKey
                || event.key === api.fontKey
                || event.key === api.densityKey
                || event.key === api.contrastKey
                || event.key === api.motionKey
                || event.key === api.targetsKey
                || event.key === api.bgIntensityKey
                || event.key === api.draftKey) {
                api.applyPreferences();
            }
        });
    }
};

window.wizzQuickSettings.init();
