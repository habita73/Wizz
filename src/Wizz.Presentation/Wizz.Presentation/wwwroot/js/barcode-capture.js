// التقاط المسح من أي مكان في التطبيق (قارئ HID / لوحة مفاتيح بلوتوث).
// - في شاشة البيع: يُمرَّر الرمز مباشرةً إلى OnGlobalScan لإضافته إلى السلة.
// - في الصفحات الأخرى: لا يُترك أثر في الحقول، ويُسأل المستخدم تأكيد الانتقال إلى شاشة
//   بيع جديد ثم يُنقل الرمز في عنوان الصفحة (?scan=...) ليُضاف هناك.
// داخل حقول الإدخال لا يبدأ الالتقاط إلا بعد التأكد من سرعة المسح، ثم يُستعاد نص الحقل الأصلي.
(function () {
    'use strict';

    const MIN_LENGTH = 3;
    // الحد الأدنى لإنهاء المسح تلقائيًا بلا Enter/Tab: الأقصر منه يُشترط له Enter/Tab.
    const AUTO_MIN_LENGTH = 4;
    const MAX_LENGTH = 128;
    // داخل حقل إدخال: أول 3 محارف يجب أن تصل بفواصل قصيرة جدًا (سرعة قارئ HID) حتى نعتبرها مسحًا.
    const EDITABLE_START_GAP_MS = 80;
    // أقصى فجوة بين محرفين لاعتبار التسلسل مسحًا سريعًا يُنهى تلقائيًا بلا Enter/Tab.
    const SCANNER_MAX_GAP_MS = 80;
    // بعد بدء الالتقاط: أقصى فجوة بين محرفين قبل اعتبار التسلسل منتهيًا.
    const MAX_GAP_MS = 1500;
    // إنهاء تلقائي عند عدم وصول Enter/Tab: مهلة قصيرة للمسح السريع وأطول قليلًا للتسلسل الأبطأ.
    const IDLE_FAST_MS = 260;
    const IDLE_SLOW_MS = 650;

    // خريطة رموز لوحة المفاتيح الأمريكية (event.code) إلى المحارف المقصودة.
    // نعتمد على الموضع الفيزيائي للمفتاح لأن تخطيط Windows قد يكون عربيًا أو فرنسيًا
    // بينما قارئ البلوتوث يرسل رموز HID الأمريكية للباركود.
    const KEY_CODE_MAP = {
        Backquote: ['`', '~'],
        Digit1: ['1', '!'],
        Digit2: ['2', '@'],
        Digit3: ['3', '#'],
        Digit4: ['4', '$'],
        Digit5: ['5', '%'],
        Digit6: ['6', '^'],
        Digit7: ['7', '&'],
        Digit8: ['8', '*'],
        Digit9: ['9', '('],
        Digit0: ['0', ')'],
        Minus: ['-', '_'],
        Equal: ['=', '+'],
        KeyQ: ['q', 'Q'],
        KeyW: ['w', 'W'],
        KeyE: ['e', 'E'],
        KeyR: ['r', 'R'],
        KeyT: ['t', 'T'],
        KeyY: ['y', 'Y'],
        KeyU: ['u', 'U'],
        KeyI: ['i', 'I'],
        KeyO: ['o', 'O'],
        KeyP: ['p', 'P'],
        BracketLeft: ['[', '{'],
        BracketRight: [']', '}'],
        Backslash: ['\\', '|'],
        KeyA: ['a', 'A'],
        KeyS: ['s', 'S'],
        KeyD: ['d', 'D'],
        KeyF: ['f', 'F'],
        KeyG: ['g', 'G'],
        KeyH: ['h', 'H'],
        KeyJ: ['j', 'J'],
        KeyK: ['k', 'K'],
        KeyL: ['l', 'L'],
        Semicolon: [';', ':'],
        Quote: ["'", '"'],
        KeyZ: ['z', 'Z'],
        KeyX: ['x', 'X'],
        KeyC: ['c', 'C'],
        KeyV: ['v', 'V'],
        KeyB: ['b', 'B'],
        KeyN: ['n', 'N'],
        KeyM: ['m', 'M'],
        Comma: [',', '<'],
        Period: ['.', '>'],
        Slash: ['/', '?'],
        Space: [' ', ' '],
        Numpad0: ['0', '0'],
        Numpad1: ['1', '1'],
        Numpad2: ['2', '2'],
        Numpad3: ['3', '3'],
        Numpad4: ['4', '4'],
        Numpad5: ['5', '5'],
        Numpad6: ['6', '6'],
        Numpad7: ['7', '7'],
        Numpad8: ['8', '8'],
        Numpad9: ['9', '9'],
        NumpadMultiply: ['*', '*'],
        NumpadAdd: ['+', '+'],
        NumpadSubtract: ['-', '-'],
        NumpadDecimal: ['.', '.'],
        NumpadDivide: ['/', '/']
    };

    // مسارات لا يعمل فيها الالتقاط العام: شاشة البيع لها التقاطها الخاص،
    // وصفحات الدخول/الإعداد خارج نطاق المسح.
    const GLOBAL_EXCLUDED_PATHS = ['/sales/new', '/login', '/setup'];

    // إعدادات قارئ الباركود التي يرسلها الخادم (تُحدَّث لحظيًا عبر configure).
    let readerSettings = {
        mode: 'both',
        otherPage: 'confirm',
        duplicateWindowMs: 1000
    };
    let lastScanCode = '';
    let lastScanAt = 0;

    function normalizeSettings(raw) {
        const source = raw && typeof raw === 'object' ? raw : {};
        let mode = String(source.mode || 'both').toLowerCase();
        if (mode !== 'hid' && mode !== 'external' && mode !== 'both') {
            mode = 'both';
        }

        let otherPage = String(source.otherPage || 'confirm').toLowerCase();
        if (otherPage !== 'navigate' && otherPage !== 'ignore' && otherPage !== 'confirm') {
            otherPage = 'confirm';
        }

        let duplicateWindowMs = Number(source.duplicateWindowMs);
        if (!isFinite(duplicateWindowMs) || duplicateWindowMs < 0) {
            duplicateWindowMs = 1000;
        }
        if (duplicateWindowMs > 10000) {
            duplicateWindowMs = 10000;
        }

        return { mode: mode, otherPage: otherPage, duplicateWindowMs: duplicateWindowMs };
    }

    function applySettings(raw) {
        readerSettings = normalizeSettings(raw);
        lastScanCode = '';
        lastScanAt = 0;
        return readerSettings;
    }

    applySettings(typeof window !== 'undefined' ? window.wizzBarcodeReaderSettings : null);

    let active = false;
    let dotNetRef = null;
    let buffer = '';
    let lastKeyTime = 0;
    let maxGap = 0;
    let idleTimer = null;
    let session = null;

    function currentPath() {
        try {
            return (window.location && window.location.pathname) || '';
        } catch (e) {
            return '';
        }
    }

    function isExcludedPath(path) {
        if (!path) return true;
        for (var i = 0; i < GLOBAL_EXCLUDED_PATHS.length; i++) {
            var excluded = GLOBAL_EXCLUDED_PATHS[i];
            if (path === excluded || path.indexOf(excluded + '/') === 0) {
                return true;
            }
        }
        if (path.indexOf('/auth/') === 0) return true;
        return false;
    }

    function isSalesCaptureActive() {
        return active && !!dotNetRef;
    }

    // تتبّع آخر تبويب نشط في Wizz عبر localStorage بدل اشتراط document.hasFocus():
    // عند المسح من الهاتف يكون تركيز النظام غالبًا على نافذة أخرى (أو على الهاتف نفسه)،
    // ومع ذلك يجب أن يستجيب تبويب Wizz المفتوح. المالك هو آخر تبويب تفاعل معه
    // المستخدم، ويُجدد نبضه دوريًا؛ وإن أُغلقت نافذة المتصفح أو حُجبت/صُغّرت بقي المالك
    // هو آخر تبويب نشط كي لا يبتلع المسحَ تبويبٌ آخر غير مقصود. عند فتح تبويب ظاهر جديد
    // ينتقل الملك إليه فورًا، وإذا أُغلق تبويب انتقل الملك بعد مهلة قصيرة.
    const ACTIVE_TAB_KEY = 'wizz.barcode.activeTab';
    const ACTIVE_TAB_ID_KEY = 'wizz.barcode.tabId';
    const ACTIVE_TAB_STALE_MS = 8000;
    // معرّف التبويب يبقى ثابتًا عبر التنقل وإعادة التحميل داخل التبويب نفسه (sessionStorage)،
    // ويختلف بين تبويبات المتصفح، حتى لا يظن التبويب بعد التحديث أن تبويبًا آخر يملك القراءة.
    const tabId = (function () {
        try {
            if (window.sessionStorage) {
                const existing = window.sessionStorage.getItem(ACTIVE_TAB_ID_KEY);
                if (existing) return existing;
                const created = 'tab-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2);
                window.sessionStorage.setItem(ACTIVE_TAB_ID_KEY, created);
                return created;
            }
        } catch (e) {
            // التخزين الجلسي غير متاح.
        }
        return 'tab-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2);
    })();

    function readActiveTab() {
        try {
            if (!window.localStorage) return null;
            const raw = window.localStorage.getItem(ACTIVE_TAB_KEY);
            if (!raw) return null;
            const parsed = JSON.parse(raw);
            if (parsed && typeof parsed.id === 'string') return parsed;
        } catch (e) {
            // التخزين المحلي غير متاح أو القيمة تالفة.
        }
        return null;
    }

    function claimActiveTab() {
        try {
            if (!window.localStorage) return;
            window.localStorage.setItem(ACTIVE_TAB_KEY, JSON.stringify({ id: tabId, ts: Date.now() }));
        } catch (e) {
            // التخزين المحلي غير متاح.
        }
    }

    function releaseActiveTab() {
        try {
            if (!window.localStorage) return;
            const owner = readActiveTab();
            if (owner && owner.id === tabId) {
                window.localStorage.removeItem(ACTIVE_TAB_KEY);
            }
        } catch (e) {
            // التخزين المحلي غير متاح.
        }
    }

    function claimActiveTabIfVisible() {
        if (document.visibilityState && document.visibilityState !== 'visible') return;
        claimActiveTab();
    }

    function isDocumentVisible() {
        return !document.visibilityState || document.visibilityState === 'visible';
    }

    function heartbeatActiveTab() {
        const owner = readActiveTab();
        if (owner && owner.id === tabId) {
            // مالك التبويب يجدد نبضه حتى لو حُجبت النافذة مؤقتًا (تعتبرها بعض المتصفحات
            // مخفية عند تغطيتها بنافذة أخرى)، فلا يستطيع تبويب آخر خطف المسح بلا سبب.
            claimActiveTab();
            return;
        }
        if (!isDocumentVisible()) return;
        if (!owner || (Date.now() - Number(owner.ts || 0)) >= ACTIVE_TAB_STALE_MS) {
            claimActiveTab();
        }
    }

    // هل هذه الصفحة هي النافذة النشطة؟ تُستخدم لتجنب تنفيذ قراءة خارجية (TCP/COM)
    // في أكثر من تبويب مفتوح في الوقت نفسه.
    // لا نشترط document.visibilityState === 'visible': متصفح Edge/Chrome يعتبر نافذة
    // Wizz «مخفية» حين تغطيها نافذة أخرى (Window Occlusion) أو تُصغّر، بخلاف نافذة
    // WebView2 المدمجة؛ فتجاهل القراءة حينها يجعل المسح من الهاتف يعمل في النافذة
    // المستقلة ولا يعمل في المتصفح. الملكية وحدها تحدد التبويب المقصود (آخر تبويب نشط).
    function isDocumentActive() {
        try {
            const owner = readActiveTab();
            if (owner && owner.id !== tabId && (Date.now() - Number(owner.ts || 0)) < ACTIVE_TAB_STALE_MS) {
                return false;
            }
            claimActiveTab();
        } catch (e) {
            // عند تعذر الفحص نعتبر الصفحة نشطة.
        }
        return true;
    }

    function isGlobalScanPage() {
        return !isExcludedPath(currentPath());
    }

    function isHidEnabled() {
        return readerSettings.mode !== 'external';
    }

    function isExternalEnabled() {
        return readerSettings.mode !== 'hid';
    }

    function isHandlerEnabled() {
        return isHidEnabled() && (isSalesCaptureActive() || isGlobalScanPage());
    }

    // منع تكرار نفس الرمز خلال المهلة المضبوطة (يمنع إضافة الكمية مرتين عند
    // إعادة إرسال القارئ للرمز نفسه أثناء بقائه أمامه).
    function isDuplicateScan(code) {
        const now = Date.now();
        if (readerSettings.duplicateWindowMs > 0
            && code === lastScanCode
            && now - lastScanAt < readerSettings.duplicateWindowMs) {
            return true;
        }
        lastScanCode = code;
        lastScanAt = now;
        return false;
    }

    function clearIdle() {
        if (idleTimer !== null) {
            clearTimeout(idleTimer);
            idleTimer = null;
        }
    }

    function isEditable(target) {
        if (!target || !target.tagName) return false;
        const tag = target.tagName.toLowerCase();
        if (tag === 'input' || tag === 'textarea' || tag === 'select') return true;
        return target.isContentEditable === true;
    }

    function hasOpenDialog() {
        return !!confirmDialogEl || !!document.querySelector('.modal.show, dialog[open]');
    }

    function readSelection(target) {
        try {
            if (target && typeof target.selectionStart === 'number') {
                return [target.selectionStart, target.selectionEnd];
            }
        } catch (e) {
            // بعض أنواع الحقول (مثل number) لا تدعم تحديد النص.
        }
        return [null, null];
    }

    function startSession(target, editable) {
        clearIdle();
        buffer = '';
        lastKeyTime = 0;
        maxGap = 0;
        const selection = editable ? readSelection(target) : [null, null];
        session = {
            target: target,
            editable: editable,
            capturing: false,
            mode: isSalesCaptureActive() ? 'sales' : 'global',
            initialValue: editable && target && typeof target.value === 'string' ? target.value : null,
            initialText: editable && target && target.isContentEditable === true ? target.textContent : null,
            initialSelectionStart: selection[0],
            initialSelectionEnd: selection[1]
        };
    }

    // يعيد نص الحقل إلى ما كان عليه قبل بدء المسح (يزيل المحارف التي تسرّبت أثناء أول محرفين).
    function cleanupLeaked(sess) {
        if (!sess || !sess.capturing || !sess.editable || !sess.target) return;
        const el = sess.target;
        if (el.isConnected === false) return;
        try {
            if (typeof el.value === 'string') {
                if (sess.initialValue !== null && el.value !== sess.initialValue) {
                    el.value = sess.initialValue;
                    if (typeof sess.initialSelectionStart === 'number' && typeof el.setSelectionRange === 'function') {
                        try {
                            el.setSelectionRange(sess.initialSelectionStart, sess.initialSelectionEnd);
                        } catch (e) {
                            // الحقول الرقمية لا تدعم setSelectionRange.
                        }
                    }
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                }
            } else if (el.isContentEditable === true && sess.initialText !== null && el.textContent !== sess.initialText) {
                el.textContent = sess.initialText;
                el.dispatchEvent(new Event('input', { bubbles: true }));
            }
        } catch (e) {
            // فشل التنظيف لا يجب أن يُسقط الصفحة.
        }
    }

    function resetBuffer() {
        clearIdle();
        buffer = '';
        lastKeyTime = 0;
        maxGap = 0;
        session = null;
    }

    function abortSession(cleanup) {
        if (cleanup) {
            cleanupLeaked(session);
        }
        resetBuffer();
    }

    function invokeScan(code) {
        if (!dotNetRef) return;
        try {
            const result = dotNetRef.invokeMethodAsync('OnGlobalScan', code);
            if (result && typeof result.catch === 'function') {
                result.catch(function () { });
            }
        } catch (e) {
            // انقطاع الاتصال بالخادم؛ لا نُسقط الصفحة.
        }
    }

    function navigateToSale(code) {
        try {
            window.location.href = '/sales/new?scan=' + encodeURIComponent(code);
        } catch (e) {
            // فشل التنقل لا يجب أن يُسقط الصفحة.
        }
    }

    var confirmDialogEl = null;

    function closeScanConfirmDialog() {
        if (!confirmDialogEl) return;
        var overlay = confirmDialogEl;
        confirmDialogEl = null;
        try {
            document.removeEventListener('keydown', onConfirmDialogKeyDown, true);
        } catch (e) { }
        try {
            if (overlay.parentNode) overlay.parentNode.removeChild(overlay);
        } catch (e) { }
    }

    function onConfirmDialogKeyDown(event) {
        if (!confirmDialogEl) return;
        var key = event.key;
        var isEnter = key === 'Enter' || event.keyCode === 13 || event.code === 'NumpadEnter';
        var isEscape = key === 'Escape' || event.keyCode === 27;
        if (!isEnter && !isEscape) return;
        if (event.repeat) return;
        event.preventDefault();
        event.stopPropagation();
        var code = confirmDialogEl.getAttribute('data-scan-code') || '';
        closeScanConfirmDialog();
        if (isEnter && code) navigateToSale(code);
    }

    function showScanConfirmDialog(code, message) {
        if (typeof document === 'undefined' || typeof document.createElement !== 'function' || !document.body) {
            var confirmed = false;
            try { confirmed = window.confirm(message); } catch (e) { confirmed = false; }
            if (confirmed) navigateToSale(code);
            return;
        }
        closeScanConfirmDialog();
        var overlay = document.createElement('div');
        overlay.id = 'wizz-scan-confirm';
        overlay.setAttribute('data-scan-code', code);
        overlay.setAttribute('role', 'dialog');
        overlay.setAttribute('aria-modal', 'true');
        overlay.setAttribute('dir', 'rtl');
        overlay.style.cssText = 'position:fixed;inset:0;z-index:10000;background:rgba(15,23,42,.55);display:flex;align-items:center;justify-content:center;padding:24px;direction:rtl;';
        var box = document.createElement('div');
        box.style.cssText = 'background:#fff;color:#111827;border-radius:14px;max-width:540px;width:100%;padding:22px 24px;box-shadow:0 20px 60px rgba(0,0,0,.35);font-family:inherit;text-align:right;';
        var title = document.createElement('h3');
        title.textContent = 'إضافة المنتج إلى السلة';
        title.style.cssText = 'margin:0 0 10px;font-size:20px;';
        var text = document.createElement('div');
        text.textContent = message;
        text.style.cssText = 'white-space:pre-line;line-height:1.8;font-size:15px;color:#374151;';
        var actions = document.createElement('div');
        actions.style.cssText = 'display:flex;gap:10px;justify-content:flex-start;margin-top:18px;flex-wrap:wrap;';
        var okButton = document.createElement('button');
        okButton.type = 'button';
        okButton.textContent = 'موافق (Enter)';
        okButton.setAttribute('data-action', 'ok');
        okButton.style.cssText = 'background:#2563eb;color:#fff;border:0;border-radius:8px;padding:9px 18px;font-size:15px;font-weight:600;cursor:pointer;';
        var cancelButton = document.createElement('button');
        cancelButton.type = 'button';
        cancelButton.textContent = 'إلغاء (Esc)';
        cancelButton.setAttribute('data-action', 'cancel');
        cancelButton.style.cssText = 'background:#f3f4f6;color:#111827;border:1px solid #d1d5db;border-radius:8px;padding:9px 18px;font-size:15px;font-weight:600;cursor:pointer;';
        okButton.addEventListener('click', function (ev) {
            if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
            closeScanConfirmDialog();
            navigateToSale(code);
        });
        cancelButton.addEventListener('click', function (ev) {
            if (ev && typeof ev.stopPropagation === 'function') ev.stopPropagation();
            closeScanConfirmDialog();
        });
        overlay.addEventListener('click', function (ev) {
            if (ev && ev.target === overlay) closeScanConfirmDialog();
        });
        actions.appendChild(okButton);
        actions.appendChild(cancelButton);
        box.appendChild(title);
        box.appendChild(text);
        box.appendChild(actions);
        overlay.appendChild(box);
        document.body.appendChild(overlay);
        confirmDialogEl = overlay;
        document.addEventListener('keydown', onConfirmDialogKeyDown, true);
        try { okButton.focus(); } catch (e) { }
    }

    // في صفحة غير شاشة البيع: نطبّق سلوك الإعدادات (تأكيد / انتقال تلقائي / تجاهل).
    function promptNavigate(code) {
        if (!isGlobalScanPage()) return;
        if (hasOpenDialog()) return;
        if (readerSettings.otherPage === 'ignore') return;
        if (readerSettings.otherPage === 'navigate') {
            navigateToSale(code);
            return;
        }

        var message = 'تم مسح الباركود: ' + code
            + '\nهل تريد الانتقال إلى شاشة «بيع جديد» وإضافة المنتج إلى السلة؟';
        showScanConfirmDialog(code, message);
    }

    function finalizeCurrent() {
        clearIdle();
        const code = buffer;
        const sess = session;
        buffer = '';
        lastKeyTime = 0;
        maxGap = 0;
        session = null;

        if (sess && sess.capturing) {
            cleanupLeaked(sess);
        }

        if (code.length >= MIN_LENGTH && code.length <= MAX_LENGTH) {
            if (isDuplicateScan(code)) {
                return false;
            }

            if (sess && sess.mode === 'global') {
                promptNavigate(code);
            } else {
                invokeScan(code);
            }
            return true;
        }
        return false;
    }

    function scheduleIdle() {
        clearIdle();
        const delay = maxGap <= SCANNER_MAX_GAP_MS ? IDLE_FAST_MS : IDLE_SLOW_MS;
        idleTimer = setTimeout(function () {
            idleTimer = null;
            if (!isHandlerEnabled()) {
                resetBuffer();
                return;
            }
            if (session && session.editable && !session.capturing) {
                // كتابة عادية داخل حقل: لا نلتقطها كمسح.
                resetBuffer();
                return;
            }
            const scannerLike = buffer.length >= AUTO_MIN_LENGTH && maxGap <= SCANNER_MAX_GAP_MS;
            if (scannerLike) {
                finalizeCurrent();
            } else if (session && session.capturing) {
                // تسلسل بطيء داخل حقل بعد بدء الالتقاط: نتراجع ونستعيد الحقل.
                abortSession(true);
            } else {
                // كتابة بشرية بلا Enter/Tab: لا نعتبرها مسحًا.
                resetBuffer();
            }
        }, delay);
    }

    function isPrintableAscii(ch) {
        if (typeof ch !== 'string' || ch.length !== 1) return false;
        const cp = ch.charCodeAt(0);
        return cp >= 32 && cp <= 126;
    }

    // فك ترميز الضغطة معًا من مفتاح النظام (key) والموضع الفيزيائي (code):
    // - قارئ HID قد يرسل رموز US الفيزيائية بينما تخطيط Windows عربي/فرنسي.
    // - وقد يرسل أرقامًا مع Shift (تخطيط أزيرتي) فيكون key هو الرقم الصحيح بينما
    //   خريطة الموضع الأمريكي تعطي رمزًا مثل ')' أو '@'.
    function decodeKey(event) {
        if (event.isComposing) return null;

        const code = event.code || '';
        const rawKey = typeof event.key === 'string' && event.key.length === 1 ? event.key : null;
        const keyAscii = isPrintableAscii(rawKey) ? rawKey : null;
        const pair = code ? KEY_CODE_MAP[code] : null;
        const usChar = pair ? pair[event.shiftKey ? 1 : 0] : null;

        // الحروف: نثق بمفتاح النظام إن كان حرفًا لاتينيًا، وإلا نعود للموضع الفيزيائي
        // (مثل التخطيط العربي الذي يعطي حرفًا عربيًا للمفتاح الفيزيائي نفسه).
        // القارئ يرسل الحرف المقصود عبر HID ولا يعرف حالة CapsLock؛ لذا نُلغي أثر
        // CapsLock من مفتاح النظام ونعتمد Shift وحده.
        if (/^Key[A-Z]$/.test(code)) {
            const caps = !!(event.getModifierState && event.getModifierState('CapsLock'));
            if (keyAscii && /^[A-Za-z]$/.test(keyAscii)) {
                if (caps) {
                    return keyAscii === keyAscii.toLowerCase() ? keyAscii.toUpperCase() : keyAscii.toLowerCase();
                }
                return keyAscii;
            }
            if (pair) {
                return pair[event.shiftKey ? 1 : 0];
            }
        }

        // الأرقام: الرقم من مفتاح النظام أولًا؛ ثم الرقم من الموضع الفيزيائي.
        if (/^(Digit|Numpad)[0-9]$/.test(code)) {
            const digit = code.slice(-1);
            if (keyAscii && /^[0-9]$/.test(keyAscii)) {
                return keyAscii;
            }
            if (pair && keyAscii && event.shiftKey && keyAscii === pair[1] && pair[1] !== digit) {
                // Shift عالق مع رمز أمريكي مثل ')' أو '@': المقصود هو الرقم.
                return digit;
            }
            if (keyAscii) {
                // رمز مقصود من التخطيط (مثل '-' على مفتاح 6 في أزيرتي).
                return keyAscii;
            }
            return digit;
        }

        // الشرطة: القارئ يرسل المفتاح الفيزيائي Minus عادةً، وترجمة التخطيط قد تعطي ')'.
        if (code === 'Minus') {
            if (keyAscii === '-' || keyAscii === '_') return keyAscii;
            if (pair) return pair[event.shiftKey ? 1 : 0];
        }

        if (pair) {
            if (keyAscii) {
                if (/^[A-Za-z0-9]$/.test(keyAscii) || /^[-._/+*: ]$/.test(keyAscii)) {
                    return keyAscii;
                }
                if (usChar && /^[-._/+*: ]$/.test(usChar)) {
                    return usChar;
                }
                return keyAscii;
            }
            return usChar;
        }

        // احتياط للأحداث التي لا تحمل code (مثل بعض لوحات المفاتيح الافتراضية).
        if (keyAscii) return keyAscii;
        if (rawKey) {
            const codePoint = rawKey.charCodeAt(0);
            if (codePoint >= 32 && codePoint !== 127) {
                return rawKey;
            }
        }
        return null;
    }

    function onKeyDown(event) {
        if (!isHandlerEnabled()) return;
        if (event.defaultPrevented) return;
        if (event.repeat) return;

        const key = event.key;
        const code = event.code;
        const isEnter = key === 'Enter' || event.keyCode === 13 || code === 'NumpadEnter';
        const isTab = key === 'Tab' || code === 'Tab';

        if (key === 'Escape' || event.ctrlKey || event.altKey || event.metaKey) {
            abortSession(!!(session && session.capturing));
            return;
        }

        // داخل نوافذ الحوار: نترك السلوك الطبيعي للمتصفح.
        if (hasOpenDialog()) {
            abortSession(!!(session && session.capturing));
            return;
        }

        // مفاتيح التعديل لا تكسر التسلسل.
        if (key === 'Shift' || key === 'CapsLock' || key === 'AltGraph') {
            return;
        }

        if (isEnter || isTab) {
            const validLength = buffer.length >= MIN_LENGTH && buffer.length <= MAX_LENGTH;
            const canCapture = session && (!session.editable || session.capturing);
            if (validLength && canCapture) {
                event.preventDefault();
                event.stopPropagation();
                finalizeCurrent();
            } else {
                // Enter/Tab في الكتابة العادية داخل الحقول: نتركهما للمتصفح.
                resetBuffer();
            }
            return;
        }

        if (key === 'Backspace' || key === 'Delete' || key === 'ArrowLeft' || key === 'ArrowRight'
            || key === 'ArrowUp' || key === 'ArrowDown' || key === 'Home' || key === 'End'
            || key === 'PageUp' || key === 'PageDown') {
            abortSession(!!(session && session.capturing));
            return;
        }

        const ch = decodeKey(event);
        if (ch === null) {
            return;
        }

        const now = Date.now();
        const target = event.target;
        const editable = isEditable(target);

        // تغيير الهدف أثناء التسلسل: أنهِ القديم وابدأ من جديد.
        if (session && session.target !== target) {
            if (session.capturing && buffer.length >= MIN_LENGTH) {
                finalizeCurrent();
            } else {
                resetBuffer();
            }
        }

        if (!session) {
            startSession(target, editable);
        }

        let gap = lastKeyTime ? now - lastKeyTime : 0;

        if (session.editable && !session.capturing) {
            if (lastKeyTime && gap > EDITABLE_START_GAP_MS) {
                // كتابة بشرية عادية: المحارف السابقة تبقى كما هي ونبدأ مرشحًا جديدًا.
                resetBuffer();
                startSession(target, editable);
                gap = 0;
            }

            if (buffer.length >= MAX_LENGTH) {
                abortSession(false);
                return;
            }

            buffer += ch;
            lastKeyTime = now;
            if (gap > 0) maxGap = Math.max(maxGap, gap);

            if (buffer.length >= MIN_LENGTH) {
                // تسلسل سريع مؤكد: أول محرفين تسرّبا إلى الحقل، وهذا المحرف وما بعده نمنعهما.
                session.capturing = true;
                event.preventDefault();
                event.stopPropagation();
            }

            scheduleIdle();
            return;
        }

        // هدف غير قابل للتحرير، أو وضع التقاط داخل حقل إدخال.
        if (lastKeyTime && gap > MAX_GAP_MS) {
            if (buffer.length >= MIN_LENGTH) {
                finalizeCurrent();
            } else {
                resetBuffer();
            }
            startSession(target, editable);
            gap = 0;
        }

        if (buffer.length >= MAX_LENGTH) {
            abortSession(!!(session && session.capturing));
            return;
        }

        buffer += ch;
        lastKeyTime = now;
        if (gap > 0) maxGap = Math.max(maxGap, gap);

        if (!session.editable && !session.capturing && buffer.length >= MIN_LENGTH) {
            session.capturing = true;
        }

        if (session.capturing) {
            event.preventDefault();
            event.stopPropagation();
        }

        scheduleIdle();
    }

    function onWindowBlur() {
        if (!isHandlerEnabled()) return;
        const canFinalize = session
            && buffer.length >= AUTO_MIN_LENGTH
            && maxGap <= SCANNER_MAX_GAP_MS
            && (session.capturing || !session.editable);
        if (canFinalize) {
            finalizeCurrent();
        } else {
            abortSession(!!(session && session.capturing));
        }
    }

    // المستمع يبقى مثبتًا طوال عمر الصفحة: يخدم شاشة البيع عند تفعيلها،
    // ويخدم الالتقاط العام في بقية الصفحات (مع استثناء شاشة البيع من الالتقاط العام).
    document.addEventListener('keydown', onKeyDown, true);
    window.addEventListener('blur', onWindowBlur);

    // تسجيل التبويب النشط: أي تفاعل في هذه الصفحة يجعلها مالك القراءات الخارجية.
    // الظهور (تحميل الصفحة أو العودة إلى التبويب) يخطف الملكية فورًا بدل انتظار انتهاء
    // ملكية التبويب السابق. إخفاء التبويب لا يحرّر الملكية عمدًا: آخر تبويب نشط يبقى
    // مالكًا ليستقبل مسح الهاتف حتى لو غُطّيت نافذته أو صُغّرت؛ ويُحرَّر الملك عند إغلاق
    // التبويب فقط (pagehide)، فتنتقل القراءة إلى تبويب ظاهر أو آخر تبويب نشط.
    window.addEventListener('focus', claimActiveTab);
    document.addEventListener('pointerdown', claimActiveTab, true);
    document.addEventListener('keydown', claimActiveTab, true);
    document.addEventListener('visibilitychange', function () {
        if (isDocumentVisible()) {
            claimActiveTab();
        }
    });
    window.addEventListener('pageshow', claimActiveTabIfVisible);
    window.addEventListener('pagehide', releaseActiveTab);
    setInterval(heartbeatActiveTab, 2000);
    claimActiveTabIfVisible();

    window.wizzBarcodeCapture = {
        start: function (reference) {
            if (!reference) return;
            resetBuffer();
            dotNetRef = reference;
            active = true;
        },

        stop: function () {
            active = false;
            dotNetRef = null;
            resetBuffer();
        },

        isActive: function () {
            return active;
        },

        // هل هذه الصفحة هي النافذة النشطة؟
        isDocumentActive: function () {
            return isDocumentActive();
        },

        // تطبيق إعدادات قارئ الباركود القادمة من شاشة الإعدادات دون إعادة تحميل الصفحة.
        configure: function (settings) {
            return applySettings(settings);
        },

        getSettings: function () {
            return normalizeSettings(readerSettings);
        },

        // قراءة خارجية (TCP/COM/SPP) وصلت من الخادم إلى صفحة غير شاشة البيع:
        // نتحقق أن هذه هي النافذة النشطة؛ إن كانت الصفحة الحالية تملك معالج مسح خاصًا
        // (مثل شاشة المشتريات أو نموذج منتج جديد) نسلّمها الرمز مباشرة بدل اقتراح الانتقال للبيع،
        // وإلا نطبّق سلوك الصفحات الأخرى.
        handleExternalScan: function (code) {
            if (typeof code !== 'string') return 'ignored';
            var trimmed = code.trim();
            if (!trimmed) return 'ignored';
            if (!isExternalEnabled()) return 'ignored';
            if (!isGlobalScanPage()) return 'excluded';
            if (!isDocumentActive()) return 'inactive';
            if (isSalesCaptureActive()) {
                invokeScan(trimmed);
                return 'handled';
            }
            if (hasOpenDialog()) return 'dialog';
            if (readerSettings.otherPage === 'ignore') return 'ignored';
            promptNavigate(trimmed);
            return readerSettings.otherPage === 'navigate' ? 'navigated' : 'prompted';
        }
    };
})();
