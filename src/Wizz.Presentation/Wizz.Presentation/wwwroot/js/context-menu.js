// منع قائمة الزر الأيمن في صفحات التطبيق (واجهة كاشير) كي لا تبدو الصفحة متصفحًا عاديًا.
// تبقى القائمة داخل حقول النص والمناطق القابلة للتحرير لتسهيل النسخ واللصق،
// وتعمل اختصارات لوحة المفاتيح (Ctrl+C/V) في كل الأحوال.
(function () {
    'use strict';

    document.addEventListener('contextmenu', function (e) {
        try {
            var target = e.target;
            if (!target) return;

            if (target.isContentEditable) return;

            var tag = (target.tagName || '').toUpperCase();
            if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

            if (target.closest && target.closest('[contenteditable="true"]')) return;

            e.preventDefault();
        } catch (err) {
            // منع القائمة لا يجب أن يُسقط الصفحة.
        }
    });
})();
