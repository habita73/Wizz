// سلوكيات لوحة المفاتيح العامة — محلي بالكامل، بلا اعتماديات.
// 1) Esc يغلق النافذة المنبثقة العليا المفتوحة (تعتمد نوافذ المشروع زر .btn-close في الرأس
//    أو أي زر إغلاق قياسي data-bs-dismiss="modal").
// 2) حصر التركيز داخل النافذة المفتوحة وإعادته إلى العنصر الذي فتحها عند الإغلاق.
// 3) إكمال خصائص الوصول تلقائياً لأي نافذة يغفل كودها role="dialog" أو اسماً مقروءاً.
window.wizzKeyboard = {
    _ready: false,
    _activeModal: null,
    _lastFocused: null,
    _modalCounter: 0,

    _focusable: function (modal) {
        var selector = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        return Array.prototype.filter.call(modal.querySelectorAll(selector), function (el) {
            if (el.hasAttribute('hidden') || el.closest('[hidden]')) return false;
            if (el.getAttribute('aria-hidden') === 'true') return false;
            return !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length);
        });
    },

    _prepareModal: function (modal) {
        if (!modal.hasAttribute('role')) modal.setAttribute('role', 'dialog');
        modal.setAttribute('aria-modal', 'true');

        if (!modal.hasAttribute('aria-labelledby') && !modal.hasAttribute('aria-label')) {
            var title = modal.querySelector('.modal-title');
            if (title) {
                if (!title.id) {
                    window.wizzKeyboard._modalCounter += 1;
                    title.id = 'wizz-modal-title-' + window.wizzKeyboard._modalCounter;
                }
                modal.setAttribute('aria-labelledby', title.id);
            }
        }

        var close = modal.querySelector('.modal-header .btn-close') || modal.querySelector('.btn-close');
        if (close && !close.getAttribute('aria-label') && !close.getAttribute('aria-labelledby')) {
            close.setAttribute('aria-label', 'إغلاق');
        }
    },

    _syncModals: function () {
        var self = window.wizzKeyboard;
        var modals = document.querySelectorAll('.modal.show');
        var top = modals.length ? modals[modals.length - 1] : null;

        if (top === self._activeModal) {
            if (top && !top.contains(document.activeElement)) {
                var items = self._focusable(top);
                (items.length ? items[0] : top).focus();
            }
            return;
        }

        if (self._activeModal && (!top || self._activeModal !== top)) {
            var previous = self._lastFocused;
            self._activeModal = null;
            self._lastFocused = null;
            if (previous && document.contains(previous) && typeof previous.focus === 'function') {
                previous.focus();
            }
        }

        if (top) {
            self._prepareModal(top);
            if (document.activeElement && !top.contains(document.activeElement)) {
                self._lastFocused = document.activeElement;
            }
            self._activeModal = top;
            var focusables = self._focusable(top);
            (focusables.length ? focusables[0] : top).focus();
        }
    },

    init: function () {
        if (window.wizzKeyboard._ready) return;
        window.wizzKeyboard._ready = true;
        var self = window.wizzKeyboard;

        document.addEventListener('keydown', function (event) {
            if (event.isComposing) return;

            if (event.key === 'Escape' && !event.defaultPrevented) {
                // نافذة تأكيد المسح لها معالجها الخاص وهي أعلى من كل النوافذ.
                if (document.getElementById('wizz-scan-confirm')) return;

                var modals = document.querySelectorAll('.modal.show');
                if (!modals.length) return;

                var modal = modals[modals.length - 1];
                var close = modal.querySelector('.modal-header .btn-close')
                    || modal.querySelector('[data-bs-dismiss="modal"]')
                    || modal.querySelector('.btn-close');
                if (!close || close.disabled || close.getAttribute('aria-disabled') === 'true') return;

                event.preventDefault();
                close.click();
                return;
            }

            if (event.key === 'Tab' && self._activeModal) {
                var items = self._focusable(self._activeModal);
                if (!items.length) {
                    event.preventDefault();
                    self._activeModal.focus();
                    return;
                }
                var first = items[0];
                var last = items[items.length - 1];
                var active = document.activeElement;
                if (!self._activeModal.contains(active)) {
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
        });

        document.addEventListener('focusin', function (event) {
            if (!self._activeModal) return;
            if (self._activeModal.contains(event.target)) return;
            var items = self._focusable(self._activeModal);
            (items.length ? items[0] : self._activeModal).focus();
        });

        var observer = new MutationObserver(function () {
            self._syncModals();
        });
        observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'style'] });
        self._syncModals();
    }
};

window.wizzKeyboard.init();
