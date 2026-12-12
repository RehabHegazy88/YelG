// YelG Lens — the employee's attendance screen: reads the phone's position, then checks in or out.
(function () {
    'use strict';

    const root = document.getElementById('attendance');
    if (!root) return;
    const geo = document.getElementById('attGeo');
    const say = (message, bad) => { geo.textContent = message; geo.classList.toggle('bad', !!bad); };

    const GEO_ERRORS = {
        1: 'لم يُسمح للمتصفح باستخدام الموقع. اسمحي به من إعدادات المتصفح ثم حاولي مرة أخرى.',
        2: 'تعذر تحديد موقعك. فعّلي الـGPS وتأكدي من الاتصال بالإنترنت.',
        3: 'استغرق تحديد الموقع وقتًا طويلًا. حاولي مرة أخرى في مكان مفتوح.'
    };

    /** The phone's position now: { latitude, longitude, accuracy }. Rejects with an Arabic message. */
    function locate() {
        return new Promise((resolve, reject) => {
            if (!window.isSecureContext)
                return reject(new Error('تحديد الموقع يعمل فقط عند فتح النظام برابط https.'));
            if (!navigator.geolocation)
                return reject(new Error('هذا المتصفح لا يدعم تحديد الموقع.'));
            navigator.geolocation.getCurrentPosition(
                position => resolve({
                    latitude: position.coords.latitude,
                    longitude: position.coords.longitude,
                    accuracy: position.coords.accuracy
                }),
                error => reject(new Error(GEO_ERRORS[error.code] || GEO_ERRORS[2])),
                { enableHighAccuracy: true, timeout: 20000, maximumAge: 0 });
        });
    }

    async function send(button, url, body) {
        yelg.setBusy(button, true, 'جارٍ تحديد الموقع…');
        say('جارٍ تحديد موقعك…');
        try {
            const position = await locate();
            say('تم تحديد الموقع بدقة ' + Math.round(position.accuracy) + ' متر. جارٍ التسجيل…');
            await yelg.api(url, Object.assign(body, position));
            window.location.reload();
        } catch (error) {
            say(error.message, true);
            yelg.toast(error.message, true);
            yelg.setBusy(button, false);
        }
    }

    // ---- check in
    const form = document.getElementById('checkInForm');
    if (form) {
        const showFields = () => {
            const place = form.querySelector('input[name=Place]:checked')?.value;
            form.querySelectorAll('[data-for-place]').forEach(box => box.hidden = box.dataset.forPlace !== place);
        };
        form.addEventListener('change', showFields);
        showFields();

        form.addEventListener('submit', event => {
            event.preventDefault();
            const place = form.querySelector('input[name=Place]:checked')?.value;
            const companyId = form.elements.CompanyId.value;
            const placeName = form.elements.PlaceName.value.trim();
            if (place === 'ClientCompany' && !companyId) { say('اختاري الشركة التي تتم المأمورية عندها.', true); form.elements.CompanyId.focus(); return; }
            if (place === 'OtherDestination' && placeName.length < 2) { say('اكتبي اسم جهة المأمورية.', true); form.elements.PlaceName.focus(); return; }
            send(document.getElementById('checkIn'), '/Attendance/CheckIn', {
                place,
                companyId: place === 'ClientCompany' ? Number(companyId) : null,
                placeName: place === 'OtherDestination' ? placeName : null,
                note: form.elements.Note.value
            });
        });
    }

    // ---- check out
    const out = document.getElementById('checkOut');
    if (out) {
        out.addEventListener('click', () => {
            if (window.confirm('تسجيل الانصراف الآن؟')) send(out, '/Attendance/CheckOut', {});
        });

        // The time since the check-in, refreshed while the page stays open.
        const since = Number(root.dataset.since);
        const elapsed = document.getElementById('attElapsed');
        if (since && elapsed) {
            const tick = () => {
                const minutes = Math.max(0, Math.floor((Date.now() - since) / 60000));
                elapsed.textContent = Math.floor(minutes / 60) + ':' + String(minutes % 60).padStart(2, '0');
            };
            setInterval(tick, 30000);
        }
    }
})();
