# Transfer 1.0.2

Arabic below.

## What changed

- **The app icon, and nothing else.** Explorer, the Start menu, the taskbar, the window title bar and the notification area now use the new Transfer icon: two linked rings with the flow crossing from one to the other, in the same family as the Hub, Project Archiver and Video Assets icons.
- The `.ico` carries seven frames: 16, 24, 32, 48, 64, 128 and 256 px. Each frame is drawn at its own size; the 16 is drawn as 16, not shrunk from the 256.
- The tray mark now ships in two colourways: white for a dark taskbar and near-black for a light one, as `.png` for the tray and `.ico` for the installer.

The copy engine, the queue, the hash check, pause and resume, the Explorer paste hook and the reports are unchanged. The version number moved only so the new icon reaches an installed copy through the Hub.

## What was verified

- Every frame inside `app.ico` decodes pixel-for-pixel to the artwork it was cut from.
- At 32 and 48 px the icon still reads as two linked rings with the crossing between them, not as one blob.
- The tray marks were checked at 16 and 32 px, white and near-black.
- **Not verified:** the icon as Windows actually draws it in Explorer, the taskbar and the notification area. There is no Windows machine here, so that is left for you to see on yours.

---

# Transfer 1.0.2

## ما تغيّر

- **أيقونة التطبيق فقط، ولا شيء غيرها.** المستكشف وقائمة ابدأ وشريط المهام وشريط عنوان النافذة ومنطقة الإشعارات صارت تستخدم أيقونة النقل الجديدة: حلقتان متداخلتان والعبور بينهما، من نفس عائلة أيقونات الهاب والأرشيف والأصول.
- ملف `.ico` يحمل سبعة مقاسات: ١٦ و٢٤ و٣٢ و٤٨ و٦٤ و١٢٨ و٢٥٦ بكسل. كل مقاس مرسوم بمقاسه، والـ١٦ مرسوم ١٦ ولا مصغّر من الـ٢٥٦.
- أيقونة شريط المهام تأتي الآن بلونين: بيضاء لشريط داكن، وقريبة من السوداء لشريط فاتح، بصيغة `.png` للشريط وصيغة `.ico` للمثبِّت.

محرّك النسخ والطابور والتحقق بالبصمة والإيقاف والاستكمال وخطّاف لصق المستكشف والتقارير لم تتغيّر. رقم الإصدار تحرّك فقط لكي تصل الأيقونة الجديدة إلى النسخة المثبَّتة عبر الهاب.

## ما جرى التحقق منه

- كل مقاس داخل `app.ico` يُقرأ بكسلًا ببكسل مطابقًا للرسم الذي قُصّ منه.
- عند ٣٢ و٤٨ بكسل تظل الأيقونة تُقرأ حلقتين متداخلتين والعبور بينهما، لا كتلة واحدة.
- أيقونة الشريط فُحصت عند ١٦ و٣٢ بكسل، باللونين الأبيض والقريب من الأسود.
- **ما لم يُتحقق منه:** الأيقونة كما يرسمها ويندوز فعلاً في المستكشف وشريط المهام ومنطقة الإشعارات. لا يوجد جهاز ويندوز هنا، فذلك متروك لتراه على جهازك.
