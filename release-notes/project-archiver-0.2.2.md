# Project Archiver 0.2.2 (beta)

Arabic below.

## What changed

Two things, both about what the app touches on a machine you give it to. Nothing about archiving or restoring changed.

- **Everything it writes is in one folder:** `%LOCALAPPDATA%\ProjectArchiver`. That holds its settings, its log, its report queue, and the browser profile it runs on. Before this version the browser profile sat in `%APPDATA%` under a second folder; now there is only one.
- **No background traffic:** the app turns off the embedded browser's background networking and its spellcheck dictionary downloads. The only request it makes on its own is the log report described below, and only when the switch in Settings is on.

## What it sends, if you leave the switch on

One short report per distinct problem: the app version, the Windows version, the operation, the stage it reached, counts, a size range, the error code and message, and the last lines of the log. File names, paths, your user name and your machine name are removed before anything is sent. No media is ever sent. It sends at most three failures and three successes a day.

Turn the switch off in Settings and nothing is sent at all; the log stays on your machine.

## What was actually verified

- **Premiere Pro:** 11 real `.prproj` files parsed (versions 35 to 2025). One real project went through full archive, hash verification and restore.
- **After Effects:** 396 real `.aep` files parsed; results matched an independent reader on 393 of them. 50 projects with footage were relinked and re-read successfully.
- **Resolve:** 1 real `.drp` file read (version 21.1.1, audio-only timeline).

## What was NOT verified

- No project was opened in Premiere Pro, After Effects or DaVinci Resolve.
- No real `.aepx` file, no `.drp` that references video, no large (multi-GB) project.
- The app is not code-signed, so Windows shows a SmartScreen warning on first run: More info, then Run anyway.

**It is a beta. Work on a copy of your project.**

---

# Project Archiver 0.2.2 (نسخة تجريبية)

## ما تغيّر

حاجتان فقط، وكلتاهما عن ما يلمسه التطبيق على الجهاز الذي تعطيه له. لا تغيير في الأرشفة أو الاستعادة.

- **كل ما يكتبه في مجلد واحد:** `%LOCALAPPDATA%\ProjectArchiver`. فيه إعداداته وسجله وطابور التقارير وملف المتصفح الذي يعمل عليه. قبل هذا الإصدار كان ملف المتصفح في `%APPDATA%` في مجلد ثانٍ، والآن مجلد واحد فقط.
- **لا اتصال في الخلفية:** التطبيق يوقف شبكة المتصفح المدمج وتنزيل قواميس التصحيح. الاتصال الوحيد الذي يفعله من نفسه هو تقرير السجل الموضّح أدناه، وفقط إذا كان المفتاح في الإعدادات مفتوحًا.

## ما يُرسله إذا تركت المفتاح مفتوحًا

تقرير قصير واحد لكل مشكلة مختلفة: إصدار التطبيق، وإصدار ويندوز، والعملية، والمرحلة التي وصل إليها، والأعداد، ونطاق الحجم، وكود الخطأ ورسالته، وآخر أسطر السجل. أسماء الملفات والمسارات واسم المستخدم واسم الجهاز تُحذف قبل الإرسال. ولا تُرسل أي وسائط أبدًا. ويُرسل ثلاثة أعطال وثلاث نجاحات كحد أقصى في اليوم.

أوقف المفتاح من الإعدادات فلا يُرسل شيء إطلاقًا، ويبقى السجل على جهازك.

## ما جرى التحقق منه فعلاً

- **Premiere Pro:** قراءة 11 ملف `.prproj` حقيقياً (إصدارات 35 حتى 2025)، ومشروع حقيقي واحد عبر الأرشفة والتحقق والاستعادة كاملة.
- **After Effects:** قراءة 396 ملف `.aep` حقيقياً، وتطابقت النتائج مع قارئ مستقل في 393 منها. 50 مشروعاً بوسائط جرى إعادة ربطها وقراءتها بنجاح.
- **Resolve:** قراءة ملف `.drp` حقيقي واحد (إصدار 21.1.1، خط زمني صوتي فقط).

## ما لم يُتحقق منه

- لم يُفتح أي مشروع في Premiere Pro أو After Effects أو DaVinci Resolve.
- لا ملف `.aepx` حقيقي، ولا ملف `.drp` يشير إلى فيديو، ولا مشروع كبير (عدة جيجابايت).
- التطبيق غير موقّع رقمياً، فسيظهر تحذير SmartScreen عند أول تشغيل: More info ثم Run anyway.

**نسخة تجريبية. اعمل على نسخة من مشروعك.**
