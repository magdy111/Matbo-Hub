# نقل 1.0.0 / Transfer 1.0.0

**هذه أول نسخة. اقرأ آخر قسم قبل ما تجربها: فيه حاجات لم تُجرَّب على ويندوز بعد.**

## ما تفعله هذه النسخة

- **نافذة صغيرة على قد المحتوى.** 420×420 مطوية، وتكبر بس لما تفتح قائمة الملفات أو تظهر بطاقات القرار. بتتذكر مقاسها ومكانها.
- **طابور نقل واحد:** أضف ملفات أو مجلدات، اختر مكان الوصول، ابدأ. إيقاف مؤقت، استئناف، إلغاء، ومهمة جديدة.
- **الاستئناف من آخر بايت.** لو قفلت التطبيق أو انقطعت الكهرباء أو فصلت الهارد، المهمة ترجع متوقفة وتكمل من آخر بايت لكل ملف، مش من أوله.
- **تحقق SHA-256 لكل ملف** بعد نسخه، والمصدر يُفتح للقراءة فقط ولا يُعدَّل ولا يُحذف.
- **الأعطال مصنفة ومعها اقتراح.** كل عطل يظهر بسببه وبجملة «ما سيفعله» وزر موافقة. لا شيء يُنفَّذ بدون ضغطتك.
- **تقارير خاصة بالتطبيق:** سجل على جهازك، وتقرير عطل وسجل نجاح مختصر إلى نفس الـ Worker الخاص بالهب، بمعرّف التطبيق، وبلا أسماء ملفات ولا مسارات ولا محتوى.
- **عربي فصحى وإنجليزي** بمفتاح واحد، واتجاه RTL/LTR كامل.
- **شكل الهب:** نفس شبكة المسافات (8 بكسل) والهامش (24) والمقياس الطباعي المشترك من `assets/design/tokens.json` في مستودع الهب. لا نسخة خاصة داخل التطبيق.
- **قائمة الزر الأيمن** (اختيارية، من الإعدادات): «النقل بـ» على الملفات والمجلدات، لكل مستخدم، بلا حقن في المستكشف.
- **Ctrl+V داخل المستكشف** (اختياري، مفعّل افتراضيًا): راجع القسم الأخير.

## الأرقام المقاسة

- سرعة المحرك: لا فرق مقاس على هذا الجهاز. 2000 ملف × 32 كيلوبايت: 6.36 ثانية قبل، 6.39 بعده. ملف واحد 800 ميجابايت: 2.05 ثانية قبل، 2.05 بعده. التغيير (قراءة المصدر مرة واحدة، والتوازي التكيفي) لا يزيد السرعة في الحالتين؛ الفرق يظهر لو المصدر بطيء أو على الشبكة. لم نقس ذلك هنا.
- حجم النافذة المطوية: 420×420 (كانت 380 قبل شبكة المسافات؛ المحتوى يحتاج 324 بكسل + 44 للعنوان + 52 للتذييل).

## ما جُرِّب فعلًا (على لينكس، بمحرك حقيقي وملفات حقيقية)

- النسخ والتحقق، وعدم لمس المصدر (بصمة ووقت تعديل المصدر لم يتغيرا).
- الاستئناف من بايت جزئي، والاستئناف بعد إعادة تشغيل المحرك.
- تعارض الأسماء ← «احفظ النسختين»، وفشل ملف لا يوقف الطابور، والموافقة على التخطي.
- تصنيف عشرة أسباب للفشل.
- تنقية السجل من المسارات، وسقف التقارير (3 أعطال و3 نجاحات يوميًا، 40 مشكلة مختلفة، 3 معلّقة، وصمت عند 429).
- منطق Ctrl+V كاملًا بمحاكاة: 8 حالات، منها: نقل ناجح، فشل المحرك ← إعادة لصق، مجلد بلا مسار ← إعادة لصق، ثلاث محاولات فاشلة ← إيقاف المفتاح وإشعار واحد، نجاح بينهما يصفّر العد، المفتاح مغلق لا يثبّت شيئًا، ولا helper ← «غير متاح».
- كل الشاشات مرسومة من الواجهة الحقيقية: الرئيسية، الأعطال، الاستئناف، الإعدادات، الإنجليزية، الشريط الصغير، ونسخ بشبكة المسافات.

## ما لم يُجرَّب على ويندوز (ولا يمكن تجربته هنا)

1. **غلاف Electron:** النافذة بلا إطار، الأزرار، الشريط الصغير، التراى وقائمته، تذكّر المقعد، والتثبيت والتحديث.
2. **Ctrl+V بالكامل:** خطاف لوحة المفاتيح، قراءة مسار مجلد المستكشف، خطف المفتاح، وإعادة اللصق بـ SendInput. الـ helper مكتوب ويُبنى في الـ workflow، لكنه لم يعمل ولا مرة على ويندوز.
3. **قائمة الزر الأيمن** في الريجستري.
4. **الأيقونة والتراى** على شاشة ويندوز الحقيقية.
5. **التوقيع والتحديث التلقائي:** غير موجودين في هذه النسخة.

## فحص الستين ثانية (شغّله على جهازك وأبلغني بالنتيجة)

1. نزّل الـ zip، فك الضغط، شغّل `Transfer.exe`. لو ظهر تحذير ويندوز: «مزيد من المعلومات» ← «شغّل على أي حال» (النسخة غير موقعة).
2. انسخ أي ملف كبير أو مجلد فيه صور (Ctrl+C) من أي مكان.
3. افتح مستكشف ويندوز، وادخل فولدر فاضي، واضغط **Ctrl+V**.
4. **المتوقع:** نافذة «نقل» تظهر وفيها اسم الملف والنسبة، والملفات تظهر في الفولدر.
5. لو لصق ويندوز زي العادي: افتح الإعدادات وقل لي سطر «Ctrl+V» بيقول إيه (يعمل / غير متاح)، وهل ظهرت رسالة.
6. جرّب مرة في **مجلد على سطح المكتب** ومرة في **مجلد داخل قرص D** لو موجود. وقل لي لو الملفات لصقت مرتين.

## حدود معروفة

- النوافذ التي تعمل **كمسؤول** لا يمكن اعتراضها؛ اللصق فيها يعمل عادي.
- إذا كان المؤشر في **شريط العنوان أو مربع البحث أو إعادة التسمية**، اللصق يبقى لويندوز.
- العناصر التي لا مسار حقيقي لها (داخل أرشيف، من هاتف، عناصر افتراضية) تبقى للصق ويندوز.
- Ctrl+Shift+V وCtrl+X والسحب والإفلات وقائمة الزر الأيمن لا تُلمس.
- بعد ثلاث محاولات فاشلة متتالية، التطبيق يوقف المفتاح بنفسه ويقول لك مرة واحدة.

---

# Transfer 1.0.0 (English)

First build. Read the last section before running it: some parts have never run on Windows.

What it does: a compact 420×420 window that grows only for the file list or decision cards; one transfer queue with pause, resume, cancel; resume from the last byte of each file after a close, a power cut or an unplugged drive; SHA-256 verification per file; the source opened read-only and never modified or deleted; every failure classified with a written proposal and an approve button that never runs without you; an own log plus capped, switchable failure and success reports to the Hub's private logs Worker under its own app id, with no file names, paths or content; Arabic (فصحى) and English with full RTL; the Hub look from the shared tokens in the Hub repo; an optional per-user right-click entry; and an optional Ctrl+V takeover inside Explorer, on by default.

Measured: the engine change made no measurable difference on this machine (2000×32 KB: 6.36 s before, 6.39 s after; one 800 MB file: 2.05 s both). The gain would show on a slow or network source, which was not measured here.

Proved (Linux, real engine, real files): copy and verify; source untouched; resume from a partial byte and after an engine restart; keep-both on a name conflict; a failed file does not stop the queue; approve-skip; ten classified causes; log path scrubbing and report caps; the whole Ctrl+V decision chain against fakes (8 cases); every screen rendered from the real UI.

Never run on Windows: the Electron shell (frameless window, tray, mini window, remembered bounds), the entire Ctrl+V path (keyboard hook, Explorer folder resolution, key suppression, SendInput reinjection), the right-click registration, the icon and tray on a real desktop, signing and auto-update (not in this build).

Known limits: windows running as administrator cannot be intercepted; pastes into the address bar, search box or rename field stay native; items with no real path (inside an archive, from a phone) stay native; Ctrl+Shift+V, Ctrl+X, drag and drop and the context menu are untouched; after three consecutive failures the app turns the hook off itself and says so once.
