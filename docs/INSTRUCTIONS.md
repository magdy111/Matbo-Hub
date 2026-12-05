# AppsHub: التعليمات / Instructions

## العربية

### أول تشغيل
1. شغّل ملف التثبيت. يثبّت AppsHub في C:\Program Files\AppsHub ويضيف اختصارًا في قائمة ابدأ.
2. إن لم يكن Windows App Runtime موجودًا على الجهاز، ينزّله AppsHub بنفسه عند أول تشغيل.
3. يفتح AppsHub على صفحة التطبيقات.

### نافذة SmartScreen
النسخ غير موقّعة بعد، فقد يعرض ويندوز تحذيرًا أزرق. اضغط «مزيد من المعلومات» (More info) ثم «تشغيل على أي حال» (Run anyway). يظهر هذا مرة واحدة لكل ملف تنزّله.

### نافذة صلاحيات المسؤول (UAC)
يطلب التثبيت موافقة المسؤول مرة واحدة لأن البرنامج يُثبَّت داخل Program Files. اضغط «نعم».

### المساعد (Helper)
المساعد مهمة صغيرة بصلاحيات المسؤول تعمل في الخلفية. وجودها يجعل تثبيت التطبيقات وتحديثها لا يطلب موافقة في كل مرة. إن توقفت، افتح الإعدادات واضغط «استعادة» (Put it back) في قسم المساعد، أو «التحقق مرة أخرى» لمعرفة حالته. لا يعمل المساعد إلا لتثبيت تطبيقات AppsHub وتحديثها.

### تثبيت تطبيق
1. افتح صفحة التطبيقات واختر تطبيقًا.
2. اضغط «تثبيت». ينزّل AppsHub الملف ويتحقق من سلامته ببصمة SHA-256، ولا يثبّت ملفًا لا تطابق بصمته.
3. عند ظهور تحديث تضغط «تحديث» بالطريقة نفسها. يمكنك الرجوع إلى النسخة السابقة تلقائيًا إن لم تبدأ النسخة الجديدة.

### النسخة العامة والنسخة الشخصية
- النسخة العامة لا تثبّت شيئًا من تلقاء نفسها. في الإعدادات زر «التحقق من وجود تحديث» يعرض الإصدار والحجم وسطرًا عن التغيير، ولا يثبّت إلا بعد أن تضغط «تثبيت».
- النسخة العامة تتحقق من التحديثات عند التشغيل فقط وعند ضغط الزر.
- عند حدوث عطل يُرسَل تقرير تلقائي بلا اسم حساب ولا اسم جهاز ولا بريد، ولا يُرسَل أكثر من تقرير واحد لكل مشكلة.
- التنزيلات صغيرة قدر الإمكان، ولا يُنزَّل شيء دون أن تطلبه في النسخة العامة.

## English

### First run
1. Run the setup file. It installs AppsHub into C:\Program Files\AppsHub and adds a Start menu shortcut.
2. If Windows App Runtime is missing on the PC, AppsHub downloads it by itself on first launch.
3. AppsHub opens on the Apps page.

### The SmartScreen prompt
Builds are not signed yet, so Windows may show a blue warning. Click "More info", then "Run anyway". You see this once per downloaded file.

### The administrator prompt (UAC)
Setup asks for administrator approval once, because it installs into Program Files. Click "Yes".

### The helper
The helper is a small background task with administrator rights. It lets apps install and update without a permission prompt each time. If it stops, open Settings and press "Put it back" in the helper section, or "Check again" to see its state. It only installs and updates AppsHub apps.

### Installing an app
1. Open the Apps page and pick an app.
2. Press "Install". AppsHub downloads the file and checks it against its SHA-256 hash. A file whose hash does not match is never installed.
3. When an update appears, press "Update" the same way. If the new version does not start, the previous one is put back automatically.

### The public build and the personal build
- The public build never installs anything by itself. Settings has a "Check for an update" button that shows the version, size and a one-line summary, and installs only after you press "Install".
- The public build checks for updates only at launch and when you press that button.
- When something fails, one automatic report is sent with no account name, PC name or e-mail, and only one report per problem.
- Downloads are kept as small as possible, and the public build downloads nothing you did not ask for.
