# Project Archiver 0.1.0

## English

- **Archives a Premiere Pro project with the media it uses.** Pick a .prproj and the app reads which clips the sequences actually reach. Clips that sit in the folder but are not used are left out, and the count is shown before anything is copied.
- **One archive, checked.** The media, the project and a report go into one .zip. Every file is hashed while it is copied and checked again from the finished archive.
- **Missing files do not stop it.** They are listed in the app and in the archive's report, and the rest is archived.
- **Restore relinks the project.** The media is written to a folder you choose and the project's file paths are rewritten to it, so it opens without Media Offline.
- **Nothing is overwritten without asking.** Identical files are skipped. A file that differs is shown to you first: keep both, replace, or cancel. Free space is checked before anything is written.
- **Arabic and English interface, dark.** Your files are only read. Nothing is uploaded.
- **Limits of this first version:** only .prproj. After Effects links, Dynamic Link compositions and image sequences are not followed.

## العربية

- **يؤرشف مشروع Premiere Pro مع الوسائط التي يستخدمها.** تختار ملف .prproj فيقرأ التطبيق المقاطع التي تصل إليها التسلسلات فعلًا. المقاطع الموجودة في المجلد وغير المستخدمة تُستبعد، ويظهر عددها قبل نسخ أي شيء.
- **أرشيف واحد مفحوص.** تُجمع الوسائط والمشروع وتقرير في ملف .zip واحد. يُحسب بصمة كل ملف أثناء النسخ ويُفحص مرة أخرى من الأرشيف النهائي.
- **الملفات المفقودة لا توقف العملية.** تُعرض في التطبيق وفي تقرير الأرشيف، ويُؤرشف الباقي.
- **الاستعادة تعيد ربط المشروع.** تُكتب الوسائط في مجلد تختاره وتُعدَّل مسارات المشروع إليه، فيُفتح دون ظهور Media Offline.
- **لا يُستبدل شيء دون سؤالك.** الملفات المتطابقة تُتخطى. والملف المختلف يُعرض عليك أولًا: الاحتفاظ بالنسختين أو الاستبدال أو الإلغاء. وتُفحص المساحة الفارغة قبل الكتابة.
- **واجهة عربية وإنجليزية داكنة.** ملفاتك تُقرأ فقط ولا يُرفع شيء إلى الإنترنت.
- **حدود هذا الإصدار الأول:** ملفات .prproj فقط. روابط After Effects وتركيبات Dynamic Link وتسلسلات الصور لا تُتبع.
