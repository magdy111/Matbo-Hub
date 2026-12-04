# AppsHub على ويندوز، نسخة 0.1.17

> **أسرع طريقة:** دبل كليك على `Setup-and-Run.cmd`.
> بيتأكد من .NET 10، ولو مش موجود ينزّله، وبعدها يبني المشروع ويشغّل AppsHub، كله لوحده.
> بيسيب ملف `setup-log.txt` جنبه، ولو حصل أي خطأ ابعتهولي هو.
> رسايله إنجليزي عشان تشتغل على أي نسخة ويندوز، بس اللي بيعمله هو نفسه الخطوات اللي تحت.

## ١. ده إيه؟

Hub التطبيقات على ويندوز، مبني بتصميم ويندوز ١١ نفسه (WinUI 3 + Mica).
بقى فيه: نافذة، أيقونة في التراي، شاشة تحديثات، قراءة الكتالوج، فحص SHA-256 بعد التحميل، صفحة لكل تطبيق، وتثبيت فعلي في `C:\Program Files\AppsHub`.
لسه **مفيش نسخ ويندوز من التطبيقات التلاتة**. إذن ويندوز بقى **مرة واحدة بس**: بعدها التحديثات بتحصل من غير ما تقاطعك (التفاصيل في قسم الإذن تحت).

## ٢. اللي محتاجه على الجهاز

- ويندوز ١٠ نسخة 19041 أو أحدث، أو ويندوز ١١ (٦٤ بت)
- .NET 10 SDK
- WinApp CLI (اختياري، بيخلي التشغيل أمر واحد)
- **Windows App Runtime 2.7** (مطلوب، مرة واحدة بس): النسخة دي بقت framework-dependent يعني مش شايلة runtime الويندوز جواها، عشان حجمها يبقى صغير.
  التحميل مرة واحدة حوالي ١٢٠ ميجا، وبعد كده كل تحديث حوالي ١١ ميجا.
  لو مش موجود، `Setup-and-Run.cmd` هيقوله لك ويوقف. التحميل من هنا (شغّله مرة واحدة، بيطلب صلاحيات أدمن):
  `https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe`
- حوالي ١ جيجا فاضي (الـ SDK لوحده)

## ٣. التسطيب خطوة بخطوة

> **لو عايز أسهل طريق:** في صفحة الريليز على GitHub فيه ملف `AppsHub-Setup-<version>.exe`.
> دبل كليك عليه، دوس Yes لإذن ويندوز، وهو بيسطّب على `C:\Program Files\AppsHub` ويعمل أيقونة في قائمة ابدأ.
> لو الجهاز لسه مفيهوش Windows App Runtime، السطّاب بينزّله لوحده (حوالي ١٢٠ ميجا، مرة واحدة، محتاج نت وقتها).
> الباقي تحت ده لو حبيت تبني من السورس بنفسك.

الخطوات دي لو عايز تعمل كل حاجة بإيدك. لو استخدمت `Setup-and-Run.cmd` تقدر تنط للقسم اللي بعده.

**الخطوة ١:** افتح PowerShell كمسؤول (كليك يمين على Start ← Terminal (Admin)).

**الخطوة ٢:** نزّل .NET 10 SDK:

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e --source winget
```

لو winget نفسه مش موجود، نزّل "App Installer" من Microsoft Store الأول.

**الخطوة ٣:** نزّل WinApp CLI:

```powershell
winget install --id Microsoft.winappcli -e --source winget
```

**الخطوة ٤:** اقفل التيرمنال وافتحه تاني (مهم، عشان المسارات الجديدة تتحمّل)، وبعدها اتأكد:

```powershell
dotnet --version
winapp --help
```

لازم `dotnet --version` يطلع رقم بيبدأ بـ `10.`.

**الخطوة ٥ (اختياري):** شغّل Developer Mode من Settings ← System ← For developers.
النسخة دي unpackaged فمش محتاجاه، بس هتحتاجه لما نبني نسخة MSIX.

## ٤. البيلد والتشغيل

**الخطوة ١:** فك ضغط الـ zip في مكان ثابت، مثلاً `C:\AppsHub-Windows`.

**الخطوة ٢:** افتح PowerShell جوّه المجلد:

```powershell
cd C:\AppsHub-Windows
```

**الخطوة ٣:** نزّل الحزم:

```powershell
dotnet restore src\AppsHub\AppsHub.csproj
```

**الخطوة ٤:** اعمل build:

```powershell
dotnet publish src\AppsHub\AppsHub.csproj -c Release -o publish
```

**الخطوة ٥:** شغّل:

```powershell
.\publish\AppsHub.exe
```

**طريقة تانية أسرع (لو نصّبت WinApp CLI):**

```powershell
cd src\AppsHub
winapp run
```

ولو حصل كراش وعايز تفاصيل:

```powershell
winapp run --debug-output
```

## ٥. إيه اللي تشوفه

- نافذة بتصميم ويندوز ١١: خلفية Mica، شريط جانبي، أيقونة النافذة.
- أيقونة AppsHub في التراي: كليك يمين ← Open / Check for updates / Exit، ودبل كليك يفتح النافذة.
- شاشة **Apps**: التطبيقات التلاتة (Video Assets، Project Archiver، Build Apps) وكلها مكتوب "No Windows build yet".
- شاشة **Updates**: زرار "Check now" ونتيجة الفحص ووقت آخر فحص.
- شاشة **What was sent**: بتقول إن مفيش أي حاجة بتترفع دلوقتي، وفين ملف اللوج.
- **Settings**: تحط فيها لينك الكتالوج (JSON)، القناة (stable/beta)، وكل كام ساعة يفحص، وحالة المساعد (متسجّل / شغال) وزرار يرجّعه.
- **Builder** (تحت Library في الشريط الجانبي): تجيب مجلد مشروع أو تسحب مجلد/zip على الصفحة، فيبني ويعمل zip ويضيف التطبيق للقائمة ويسطّبه ويفتحه، بخمس خطوات ولوج بيظهر سطر بسطر وزرار Cancel.

### التطبيقات بتتثبت فين

- مجلد النسخة: `C:\Program Files\AppsHub\apps\<اسم التطبيق>\<رقم النسخة>`
- ملف صغير في بروفايلك بيقول النسخة الحالية: `%LOCALAPPDATA%\AppsHub\pointers\<اسم التطبيق>.txt`
- التحديث بينزّل النسخة الجديدة في مجلد جديد، وما بيمسحش القديمة، فلو الجديدة فيها مشكلة تقدر ترجع للقديمة من غير ما تطلب إذن ويندوز تاني.

**إذن ويندوز (UAC):** الكتابة في `C:\Program Files` محتاجة صلاحيات أدمن، والإذن ده بقى **مرة واحدة بس**:
- السطّاب (`AppsHub-Setup-<version>.exe`) أصلاً شغال بصلاحيات أدمن، فبيعمل مهمة مجدولة اسمها `AppsHub\Helper` من غير ما يسألك أي حاجة زيادة.
- المهمة دي بتشغّل مساعد صغير (Helper) بيقعد في الخلفية، وهو اللي بيكتب النسخ الجديدة في `C:\Program Files` بدالك، فالتحديثات بعد كده بتحصل من غير أي نافذة إذن.
- لو نزّلت النسخة الجديدة بالسطّاب نفسه، الإذن اللي هتدوس عليه Yes مرة واحدة بيسجّل المهمة في نفس اللحظة.
- لو المهمة اتشالت من الجهاز، التحديث هيرجع يطلب الإذن **مرة واحدة** بس، و**Settings** فيها سطر بيقولك المساعد متسجّل ولا لأ وزرار **Put it back** يرجّعه.
- لو دوست **No** في نافذة الإذن، التثبيت بيتلغى وما بيتغيرش أي حاجة.
- كل طلب للمساعد موقّع بمفتاح خاص بحسابك على الجهاز (`%LOCALAPPDATA%\AppsHub\helper.key`)، فمفيش برنامج تاني يقدر يخليه يكتب حاجة.

ملف اللوج: `%LOCALAPPDATA%\AppsHub\logs\hub.log`
الإعدادات: `%LOCALAPPDATA%\AppsHub\settings.json`

**ملاحظة مهمة:** النسخة دي مش موقّعة رقمياً، فأول مرة تشغّلها ويندوز ممكن يطلعلك "Windows protected your PC".
دوس **More info** ← **Run anyway**. ده طبيعي، التوقيع المدفوع مؤجل لحد ما نبقى ننشر للناس.

ولو ويندوز وقف `Setup-and-Run.cmd` وقال إنه ملف من مصدر غير معروف: ابعتلي نص الرسالة اللي ظهرت زي ما هي (نسخ أو صورة)، وأنا أقولك تعمل إيه.

## ٦. لو عايز ترفعه على GitHub (اختياري)

الـ workflow اللي في `.github/workflows/build.yml` بيبني zip على كل push، لكنه مش هيعمل حاجة غير لما الريبو يبقى موجود.

```powershell
cd C:\AppsHub-Windows
git init
git add .
git commit -m "AppsHub M0"
gh repo create appshub-windows --private --source . --push
```

لو `gh` مش مسطّب: `winget install --id GitHub.cli -e`. أو اعمل الريبو من الموقع (Private) وبعدين:

```powershell
git remote add origin https://github.com/<اسمك>/appshub-windows.git
git branch -M main
git push -u origin main
```

بعد الـ push: تبويب Actions ← build ← هتلاقي `AppsHub-win-x64.zip` و`build-log` في Artifacts.

## ٧. لو حصل خطأ

ابعتلي الأربعة دول:

1. ملف `setup-log.txt` اللي جنب `Setup-and-Run.cmd`
   ولو موجود كمان `%LOCALAPPDATA%\AppsHub\startup-error.txt`
2. آخر ٥٠ سطر من `%LOCALAPPDATA%\AppsHub\logs\hub.log`
3. صورة الشاشة للخطأ
4. ناتج `winapp run --debug-output` لو استخدمته

**لو ظهرت رسالة فيها `WMC1509` أو `WMC9999`:** دي أعراض بتتبع خطأ C# قبلها في نفس اللوج، مش مشكلة في الـ XAML نفسه.
أول سطر فيه `error CS` هو المشكلة الحقيقية، والـ `Setup-and-Run.cmd` بيطبع لك أول الأخطاء في آخر الشاشة عشان تشوفها من غير ما تفتح اللوج.

**لو التطبيق فتح وقفل فوراً من غير نافذة:** الـ `Setup-and-Run.cmd` بقى يشغّل AppsHub في نفس شباك الـ cmd
ويستنى لحد ما يقفل، وبعدها يطبع كود الخروج ومعناه، ولو التطبيق نفسه وقع بيطلع رسالة ويندوز فيها نص المشكلة.
وفي الحالة دي هتلاقي ملف `%LOCALAPPDATA%\AppsHub\startup-error.txt` فيه آخر خطأ كتبه التطبيق.

## ٨. إيه اللي **متجربش** (اقرا الجزء ده)

الكود ده اتكتب على جهاز مش ويندوز، و**معملوش كومبايل ولا مرة**.
يعني أول كومبايل في الدنيا هيبقى على جهازك أو على GitHub Actions. بالتالي دي حاجات متأكدش منها:

- إن المشروع بيتكومبايل أصلاً من غير أخطاء
- خلفية Mica وشريط العنوان
- أيقونة التراي والمنيو بتاعها
- قراءة الكتالوج من النت
- حفظ الإعدادات وقراءتها
- التنقل بين الشاشات
- إن `dotnet publish` بيطلع نسخة تشتغل لوحدها
- الـ workflow بتاع GitHub Actions (معملوش run)
- المهمة المجدولة `AppsHub\Helper` والمساعد بتاعها: جداد في النسخة دي، ولسه متجربوش ولا مرة
- صفحة **Builder** والبيلد نفسه: الكود موجود بس متجربش على مشروع حقيقي ولا مرة، وأول بيلد على جهازك هو الاختبار
- أي حاجة عربية أو RTL (النسخة دي واجهتها إنجليزي، العربي في مرحلة جاية)

لو ظهرت أخطاء كومبايل، ابعتها زي ما هي وأنا أصلحها وأبعتلك نسخة تانية.

## ٩. اللي جاي

- **M1 (شغال دلوقتي):** التحميل وفحص SHA-256 والتثبيت في `C:\Program Files` والرجوع لآخر نسخة، الكود موجود، مستني أول ريبو حقيقي فيه Release عشان يتجرب عليه.
- رفع اللوج تلقائي لريبو GitHub خاص (الملف موجود في `docs/logs-repo.example.yml` بس مش مفعّل).
- واجهة عربي RTL زي الموك-أب.
- نسخ ويندوز من التطبيقات: Project Archiver الأول، بعده Video Assets وBuild Apps.

## ١٠. ملفات المشروع

```
Setup-and-Run.cmd        دبل كليك: يسطّب .NET 10 لو ناقص، يبني، ويشغّل
tools/install-dotnet.ps1 تسطيب .NET من غير صلاحيات أدمن
src/AppsHub/            الكود
  MainWindow.xaml       النافذة والتنقل
  Pages/                Apps / Updates / What was sent / Settings / Builder
  Services/             التراي، اللوج، الإعدادات، قراءة الكتالوج، التحديثات
                        والمساعد: HelperProtocol / HelperServer / HelperClient / HelperTask
                        والبيلد: BuildManifest / BuildRunner / BuildStore / LocalCatalog
  Assets/               الأيقونات
catalog/catalog.json    كتالوج تجريبي (بيتقرا من Settings)
.github/workflows/build.yml   بيبني zip على كل push
docs/logs-repo.example.yml    قالب رفع اللوج (مش مفعّل)
```
