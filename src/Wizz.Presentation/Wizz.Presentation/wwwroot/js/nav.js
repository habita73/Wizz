// قائمة التنقل على الشاشات الضيقة (درج جانبي) — زر حقيقي بدل مربع اختيار مخفي.
// يغلق الدرج بالنقر على الخلفية أو رابط أو Escape، ويعيد التركيز إلى زر القائمة.
window.wizzNav = {
    _ready: false,

    init: function () {
        if (window.wizzNav._ready) return;
        window.wizzNav._ready = true;

        var isOpen = function () {
            var page = document.querySelector('.page');
            return !!(page && page.classList.contains('nav-open'));
        };

        var button = function () {
            return document.querySelector('[data-wizz-nav-toggle]');
        };

        var close = function (returnFocus) {
            var page = document.querySelector('.page');
            if (page) page.classList.remove('nav-open');
            var btn = button();
            if (btn) {
                btn.setAttribute('aria-expanded', 'false');
                btn.setAttribute('aria-label', 'فتح القائمة');
                if (returnFocus) btn.focus();
            }
        };

        var open = function () {
            var page = document.querySelector('.page');
            if (!page) return;
            page.classList.add('nav-open');
            var btn = button();
            if (btn) {
                btn.setAttribute('aria-expanded', 'true');
                btn.setAttribute('aria-label', 'إغلاق القائمة');
            }
            var first = document.querySelector('#wizz-sidebar .nav-link');
            if (first) first.focus();
        };

        document.addEventListener('click', function (event) {
            var toggle = event.target.closest && event.target.closest('[data-wizz-nav-toggle]');
            if (toggle) {
                if (isOpen()) close(true); else open();
                return;
            }

            if (event.target.closest && event.target.closest('[data-wizz-nav-close]')) {
                if (isOpen()) close(true);
                return;
            }

            if (isOpen() && event.target.closest && event.target.closest('#wizz-sidebar a')) {
                close(false);
            }
        });

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing) return;
            if (document.getElementById('wizz-scan-confirm')) return;
            if (document.querySelector('.modal.show')) return;
            if (!isOpen()) return;
            event.preventDefault();
            close(true);
        });

        window.addEventListener('resize', function () {
            if (window.innerWidth >= 641 && isOpen()) close(false);
        });
    }
};

window.wizzNav.init();

// تمرير سلس إلى عنصر داخل الصفحة (فهرس الإعدادات) دون تغيير العنوان عبر <base href="/">.
window.wizzScrollToElement = function (id) {
    var el = document.getElementById(id);
    if (el && typeof el.scrollIntoView === 'function') {
        el.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }
};

// قوائم الإجراءات «⋯» في الجداول: تُغلق عند النقر خارجها أو مغادرة التركيز أو Escape،
// وعند فتح قائمة أخرى تُغلق السابقة تلقائياً.
window.wizzOverflow = {
    _ready: false,
    _downInside: false,

    _closeAll: function (except) {
        var open = document.querySelectorAll('details.wizz-overflow[open]');
        for (var i = 0; i < open.length; i++) {
            if (open[i] !== except) open[i].removeAttribute('open');
        }
    },

    init: function () {
        if (window.wizzOverflow._ready) return;
        window.wizzOverflow._ready = true;
        var api = window.wizzOverflow;

        document.addEventListener('pointerdown', function (event) {
            var target = event.target;
            api._downInside = !!(target && target.closest && target.closest('details.wizz-overflow'));
        }, true);

        document.addEventListener('pointerup', function () {
            api._downInside = false;
        }, true);

        document.addEventListener('click', function (event) {
            var target = event.target;
            var inside = target && target.closest ? target.closest('details.wizz-overflow') : null;
            api._closeAll(inside);
        });

        document.addEventListener('focusout', function (event) {
            var target = event.target;
            var details = target && target.closest ? target.closest('details.wizz-overflow') : null;
            if (!details || !details.hasAttribute('open')) return;

            var next = event.relatedTarget;
            if (next && details.contains(next)) return;
            if (!next && api._downInside) return;
            details.removeAttribute('open');
        });

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing) return;
            var open = document.querySelectorAll('details.wizz-overflow[open]');
            if (!open.length) return;
            var last = open[open.length - 1];
            event.preventDefault();
            last.removeAttribute('open');
            var summary = last.querySelector(':scope > summary');
            if (summary) summary.focus();
        });
    }
};

window.wizzOverflow.init();
