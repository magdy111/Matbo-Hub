# Project Archiver 0.2.3 (beta)

Arabic below.

## What changed

- **Instructions in both languages, inside the zip and on this page.** `Read-me-AR-EN.txt` sits next to `ProjectArchiver.exe`: how to unzip and run, the SmartScreen prompt, choosing a project, archiving, restoring, and exactly what the auto-report switch sends and does not send. Arabic first, then English, in the same file. The same text is at the bottom of this release page.
- If you are coming from 0.2.1: 0.2.2 and 0.2.3 together also move everything the app writes into one folder (`%LOCALAPPDATA%\ProjectArchiver`) and switch off the embedded browser's background traffic and spellcheck downloads.

Archiving, verifying and restoring are unchanged.

## What was actually verified

- **Premiere Pro:** 11 real `.prproj` files parsed (versions 35 to 2025). One real project went through full archive, hash verification and restore.
- **After Effects:** 396 real `.aep` files parsed; results matched an independent reader on 393 of them. 50 projects with footage were relinked and re-read successfully.
- **Resolve:** 1 real `.drp` file read (version 21.1.1, audio-only timeline).

## What was NOT verified

- No project was opened in Premiere Pro, After Effects or DaVinci Resolve.
- No real `.aepx` file, no `.drp` that references video, no large (multi-GB) project.
- The build is not code-signed, so Windows shows a SmartScreen warning on first run: More info, then Run anyway.

**It is a beta. Work on a copy of your project.**

---

# Project Archiver 0.2.3 (نسخة تجريبية)

## ما تغيّر

- **تعليمات بالعربية والإنجليزية، داخل الملف المضغوط وعلى هذه الصفحة.** ملف `Read-me-AR-EN.txt` بجانب `ProjectArchiver.exe`: كيفية فك الضغط والتشغيل، وتحذير ويندوز، واختيار المشروع، والأرشفة، والاستعادة، وما يرسله مفتاح التقرير التلقائي وما لا يرسله بالضبط. العربية أولًا ثم الإنجليزية في الملف نفسه، والنص ذاته في أسفل صفحة الإصدار.
- إذا كنت قادمًا من 0.2.1: الإصداران 0.2.2 و0.2.3 معًا ينقلان كل ما يكتبه التطبيق إلى مجلد واحد (`%LOCALAPPDATA%\ProjectArchiver`)، ويوقفان اتصال المتصفح المدمج في الخلفية وتنزيل قواميس التصحيح.

الأرشفة والتحقق والاستعادة لم تتغير.

## ما جرى التحقق منه فعلاً

- **Premiere Pro:** قراءة 11 ملف `.prproj` حقيقياً (إصدارات 35 حتى 2025)، ومشروع حقيقي واحد عبر الأرشفة والتحقق والاستعادة كاملة.
- **After Effects:** قراءة 396 ملف `.aep` حقيقياً، وتطابقت النتائج مع قارئ مستقل في 393 منها. 50 مشروعاً بوسائط جرى إعادة ربطها وقراءتها بنجاح.
- **Resolve:** قراءة ملف `.drp` حقيقي واحد (إصدار 21.1.1، خط زمني صوتي فقط).

## ما لم يُتحقق منه

- لم يُفتح أي مشروع في Premiere Pro أو After Effects أو DaVinci Resolve.
- لا ملف `.aepx` حقيقي، ولا ملف `.drp` يشير إلى فيديو، ولا مشروع كبير (عدة جيجابايت).
- النسخة غير موقّعة رقميًا، فسيظهر تحذير SmartScreen عند أول تشغيل: More info ثم Run anyway.

**نسخة تجريبية. اعمل على نسخة من مشروعك.**
