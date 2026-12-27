// سلوكيات لوحة المفاتيح العامة — محلي بالكامل، بلا اعتماديات.
// Esc يغلق النافذة المنبثقة العليا المفتوحة (تعتمد نوافذ المشروع زر .btn-close في الرأس
// أو أي زر إغلاق قياسي data-bs-dismiss="modal").
window.wizzKeyboard = {
    _ready: false,

    init: function () {
        if (window.wizzKeyboard._ready) return;
        window.wizzKeyboard._ready = true;

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing) return;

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
        });
    }
};

window.wizzKeyboard.init();
