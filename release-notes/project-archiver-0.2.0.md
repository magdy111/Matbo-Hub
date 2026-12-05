# Project Archiver 0.2.0 (beta)

Arabic below.

## What this is

A small Windows app that copies a video project and every media file it uses into one folder you can move to another machine. Two pages: **أرشفة** (archive) and **استعادة** (restore).

## New in 0.2.0

- **After Effects support.** `.aep` and `.aepx` projects: footage paths are read from the project and rewritten on restore.
- **DaVinci Resolve, safe mode.** `.drp` files are read only. The app lists the media the project points to, collects and verifies it, and hands you the folder. **The `.drp` file itself is never modified** - you relink inside Resolve using `Media-map.txt`.
- **Logging and auto-report.** If something fails, the app writes a short log (on by default, switch it off in الإعدادات) and can send an anonymous report so a fix can be found. No file names, no paths, no media, ever.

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

## Notes

- A restore always keeps your original project file untouched next to the relinked copy (`Original/` folder).
- Existing files are never overwritten without asking.
- The app only logs its own activity. It never hooks or watches other programs.

---

# Project Archiver 0.2.0 (نسخة تجريبية)

تطبيق صغير لويندوز ينسخ ملف المشروع وكل الوسائط المستخدمة فيه إلى مجلد واحد تنقله لجهاز آخر. صفحتان: **أرشفة** و**استعادة**.

## الجديد في 0.2.0

- **دعم After Effects:** مشاريع `.aep` و`.aepx` - تُقرأ مسارات الوسائط وتُعدَّل عند الاستعادة.
- **DaVinci Resolve - وضع آمن:** ملف `.drp` يُقرأ فقط. التطبيق يعرض الوسائط التي يشير إليها المشروع، ويجمعها ويتحقق منها، ويسلّمك المجلد. **ملف `.drp` لا يُعدَّل إطلاقاً** - تعيد الربط داخل Resolve باستخدام `Media-map.txt`.
- **السجل والتقرير التلقائي:** عند حدوث خطأ يكتب التطبيق سجلاً قصيراً (مفعّل افتراضياً، أوقفه من الإعدادات) ويمكنه إرسال تقرير بلا بيانات شخصية حتى نعرف مكان المشكلة. لا أسماء ملفات ولا مسارات ولا وسائط.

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
