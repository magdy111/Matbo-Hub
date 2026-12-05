# Project Archiver 0.2.1 (beta)

Arabic below.

## What changed

The interface now uses the shared design system we are standardising across all our apps: one type scale (display, title, body, caption), only three font weights, one 8px spacing grid, one 24px gutter, and RTL rules that work from the same tokens. Every size, weight, colour and gap in the app comes from `ui/tokens.css`; nothing is written into the screens by hand, and a test fails if anything is.

Smaller fixes in the same pass:

- Numbers use Latin digits everywhere (1,234 and 1.8 GB), in Arabic and in English alike, so the app matches the other apps. No mixed numerals on any screen.
- The settings page is now one panel that fills the window instead of a small card with an empty half-screen under it: the switches sit at the top, the explanation and the log path at the bottom.
- A new scan clears the previous project's numbers and file list immediately, so old counts can never sit under a new file name.

Archiving, verifying and restoring are unchanged in this version. After Effects support and the DaVinci Resolve safe mode are as in 0.2.0.

## What was actually verified

- **Premiere Pro:** 11 real `.prproj` files parsed (versions 35 to 2025). One real project went through full archive, hash verification and restore.
- **After Effects:** 396 real `.aep` files parsed; results matched an independent reader on 393 of them (the other 3 were image-sequence or edge cases, explained). 50 projects with footage were relinked and re-read successfully.
- **Resolve:** 1 real `.drp` file read (version 21.1.1, audio-only timeline).

## What was NOT verified

- No project was opened in Premiere Pro, After Effects or DaVinci Resolve. The app was not tested against the applications themselves.
- No real `.aepx` file was tested.
- No `.drp` file that references video was tested.
- Large projects (many GB) were not tested.

**It is a beta. Work on a copy of your project.**

---

# Project Archiver 0.2.1 (نسخة تجريبية)

## ما تغيّر

الواجهة الآن تستخدم نظام التصميم الموحّد الذي نعتمده في كل تطبيقاتنا: مقياس واحد للخطوط (عرض، عنوان، نص، تعليق)، وثلاثة أوزان فقط، وشبكة مسافات على مضاعفات ٨، وهامش واحد ٢٤ بكسل من الحواف، وقواعد اتجاه من اليمين لليسار من نفس المصدر. كل مقاس ووزن ولون ومسافة في التطبيق تأتي من ملف `ui/tokens.css`، ولا شيء مكتوب يدويًا في الشاشات، واختبار يفشل إذا كُتب شيء يدويًا.

إصلاحات صغيرة في نفس المراجعة:

- الأرقام كلها بالأرقام اللاتينية (1,234 و 1.8 GB) في العربية والإنجليزية، مثل بقية التطبيقات. لا خلط بين نظامين في أي شاشة.
- شاشة الإعدادات أصبحت لوحة واحدة تملأ النافذة بدل بطاقة صغيرة تحتها نصف شاشة فارغة: المفاتيح في الأعلى، والشرح ومسار السجل في الأسفل.
- عند قراءة مشروع جديد تُمحى أرقام المشروع السابق وقائمة ملفاته فورًا، حتى لا تظهر أعداد قديمة تحت اسم ملف جديد.

الأرشفة والتحقق والاستعادة لم تتغير في هذا الإصدار. دعم After Effects ووضع Resolve الآمن كما في 0.2.0.

## ما جرى التحقق منه فعلاً

- **Premiere Pro:** قراءة 11 ملف `.prproj` حقيقياً (إصدارات 35 حتى 2025)، ومشروع حقيقي واحد عبر الأرشفة والتحقق من البصمات والاستعادة كاملة.
- **After Effects:** قراءة 396 ملف `.aep` حقيقياً، وتطابقت النتائج مع قارئ مستقل في 393 منها (الثلاثة الأخرى حالات تسلسل صور وحالات حدّية، موضّحة). 50 مشروعاً بوسائط جرى إعادة ربطها وقراءتها بنجاح.
- **Resolve:** قراءة ملف `.drp` حقيقي واحد (إصدار 21.1.1، خط زمني صوتي فقط).

## ما لم يُتحقق منه

- لم يُفتح أي مشروع في Premiere Pro أو After Effects أو DaVinci Resolve. التطبيق لم يُختبر مع البرامج نفسها.
- لم يُختبر ملف `.aepx` حقيقي.
- لم يُختبر ملف `.drp` يشير إلى فيديو.
- لم تُختبر المشاريع الكبيرة (عدة جيجابايت).

**نسخة تجريبية. اعمل على نسخة من مشروعك.**
