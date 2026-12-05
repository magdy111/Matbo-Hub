using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace AppsHub.Services;

public enum HubLanguage
{
    English,
    Arabic
}

/// <summary>
/// One place for every word the app shows, in both languages. Pages mark their text with
/// Tag="loc:some.key" and call Localization.Apply on load, so switching language is a
/// matter of re-applying, not of hunting through XAML.
/// </summary>
public static class Localization
{
    public static HubLanguage Current { get; private set; } = HubLanguage.English;

    public static bool IsArabic => Current == HubLanguage.Arabic;

    public static FlowDirection Direction =>
        Current == HubLanguage.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public static event EventHandler? Changed;

    public static void Load()
    {
        try
        {
            var saved = SettingsStore.Load().Language;
            Current = string.Equals(saved, "ar", StringComparison.OrdinalIgnoreCase)
                ? HubLanguage.Arabic
                : HubLanguage.English;
        }
        catch
        {
            Current = HubLanguage.English;
        }
    }

    public static void Set(HubLanguage language)
    {
        if (Current == language) return;

        Current = language;

        try
        {
            var settings = SettingsStore.Load();
            settings.Language = language == HubLanguage.Arabic ? "ar" : "en";
            SettingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            Log.Warn($"Language: the choice could not be saved ({ex.Message})");
        }

        Log.Info($"Language: switched to {language}");
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Toggle() => Set(IsArabic ? HubLanguage.English : HubLanguage.Arabic);

    /// <summary>
    /// Whichever of a pair matches the switch. The Arabic side of a changelog is optional, so an
    /// empty one falls back to English rather than showing a blank panel.
    /// </summary>
    public static string Pick(string english, string arabic) =>
        IsArabic && !string.IsNullOrWhiteSpace(arabic) ? arabic.Trim() : (english ?? "").Trim();

    public static string T(string key)
    {
        if (Strings.TryGetValue(key, out var pair))
        {
            return IsArabic ? pair.ar : pair.en;
        }

        return key;
    }

    /// <summary>Applies every loc: tag under this element. Call from Loaded.</summary>
    public static void Apply(DependencyObject root)
    {
        try
        {
            ApplyNode(root);
        }
        catch (Exception ex)
        {
            Log.Warn($"Language: the page text could not be applied ({ex.Message})");
        }
    }

    private static void ApplyNode(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            ApplyNode(VisualTreeHelper.GetChild(node, i));
        }

        if (node is not FrameworkElement element) return;
        if (element.Tag is not string tag || !tag.StartsWith("loc:", StringComparison.Ordinal)) return;

        var text = T(tag.Substring(4));
        switch (node)
        {
            case TextBlock block:
                block.Text = text;
                break;
            case Button button:
                button.Content = text;
                break;
            case ToggleButton toggle:
                toggle.Content = text;
                break;
            case HyperlinkButton link:
                link.Content = text;
                break;
            case TextBox box:
                box.PlaceholderText = text;
                break;
            case ComboBoxItem item:
                item.Content = text;
                break;
        }
    }

    private static readonly Dictionary<string, (string en, string ar)> Strings = new()
    {
        // shell
        ["nav.home"] = ("Home", "الرئيسية"),
        ["nav.apps"] = ("Apps", "التطبيقات"),
        ["nav.updates"] = ("Updates", "التحديثات"),
        ["nav.builder"] = ("Builder", "Builder"),
        ["nav.settings"] = ("Settings", "الإعدادات"),
        ["shell.search"] = ("Search apps", "دور على تطبيق"),
        ["shell.checked"] = ("Checked today {0}", "آخر فحص النهاردة {0}"),
        ["shell.never"] = ("Not checked yet", "لسه ما اتفحصش"),
        ["lang.switch"] = ("العربية", "English"),
        ["lang.name"] = ("Language", "اللغة"),
        ["lang.hint"] = ("The whole app changes the moment you pick one. Nothing to restart.", "البرنامج كله بيتغير في نفس اللحظة اللي تختار فيها. مفيش حاجة تقفلها وتفتحها."),

        // updates (service lines are composed here so the whole line follows the language)
        ["updates.checking"] = ("Checking...", "بيفحص..."),
        ["updates.lastchecked"] = ("Last checked {0}", "آخر فحص {0}"),
        ["updates.count"] = ("{0} update(s) available", "{0} تحديث متاح"),
        ["updates.noupdates"] = ("Everything is up to date", "كله محدّث"),
        ["updates.failedline"] = ("The check did not go through", "الفحص ما كملش"),
        ["updates.nosourceline"] = ("No update source set", "مفيش مصدر متظبط"),
        ["helper.repair"] = ("Put it back", "رجّعه"),

        // builder
        ["builder.title"] = ("Builder", "Builder"),
        ["builder.addproject.plus"] = ("+ Add project", "+ ضيف مشروع"),
        ["builder.addproject"] = ("Add project", "ضيف مشروع"),
        ["builder.cancel"] = ("Cancel", "إلغاء"),
        ["builder.openlog"] = ("Open the log", "افتح اللوج"),
        ["builder.rebuild"] = ("Rebuild", "ابني تاني"),
        ["builder.build"] = ("Build", "ابني"),
        ["builder.choosezip"] = ("Choose a zip", "اختار ملف zip"),
        ["builder.empty"] = ("No projects yet", "لسه مفيش مشاريع"),
        ["builder.empty.sub"] = ("Point the Hub at a project folder or drop a .zip. It builds the app, adds it to All apps, and installs it like any other app.",
                                 "وجّه الـ Hub على مجلد مشروع أو اسحب ملف .zip. هو يبني التطبيق، ويضيفه لقائمة التطبيقات، ويسطّبه زي أي تطبيق تاني."),
        ["builder.needs"] = ("Needs a hubbuild.json, or a .NET project (.sln or .csproj)",
                             "محتاج ملف hubbuild.json، أو مشروع .NET (.sln أو .csproj)"),
        ["builder.drop"] = ("Drop a project folder or a .zip anywhere on this page",
                            "اسحب مجلد مشروع أو ملف .zip في أي مكان في الصفحة"),
        ["builder.drop.sub"] = ("A folder needs a hubbuild.json, or a .NET project the Builder can publish. A zip is unpacked to a staging folder first.",
                                "المجلد محتاج hubbuild.json، أو مشروع .NET الـ Builder يقدر ينشره. والـ zip بيتفك في مجلد مؤقت الأول."),
        ["builder.logsaved"] = ("Log is saved as you go", "اللوج بيتحفظ أول بأول"),
        ["builder.counters"] = ("0 warnings, 0 errors so far", "0 تحذير، 0 خطأ لحد دلوقتي"),

        // home
        ["home.title"] = ("Home", "الرئيسية"),
        ["home.sub"] = ("Everything you build or install on this PC, in one place.", "كل حاجة بتبنيها أو بتسطّبها على الجهاز ده، في مكان واحد."),
        ["home.featured"] = ("Featured", "مختار"),
        ["home.yourapps"] = ("Your apps", "تطبيقاتك"),
        ["home.seeall"] = ("See all", "شوف الكل"),
        ["home.uptodate"] = ("Everything is up to date", "كله على آخر نسخة"),
        ["home.buildtitle"] = ("Build on this PC", "ابني على الجهاز ده"),
        ["home.buildcard"] = ("Build an app from a project folder", "ابني تطبيق من مجلد مشروع"),
        ["home.buildcard.sub"] = ("Point it at a folder or a .zip. It builds, installs and lists the app here.", "وجّهه على مجلد أو ملف .zip، وهو يبني ويسطّب ويضيف التطبيق هنا."),
        ["home.openbuilder"] = ("Open the Builder", "افتح الـ Builder"),

        // apps page
        ["apps.title"] = ("Apps", "التطبيقات"),
        ["apps.sub"] = ("Everything in the catalog, plus anything you built on this PC.", "كل اللي في الكتالوج، وكمان أي حاجة بنيتها على الجهاز ده."),
        ["apps.all"] = ("All", "الكل"),
        ["apps.installed"] = ("Installed", "اللي عندك"),
        ["apps.updatesonly"] = ("Updates", "التحديثات"),
        ["apps.built"] = ("Built on this PC", "اتبنى على الجهاز ده"),
        ["apps.builtempty"] = ("Nothing built yet", "لسه مفيش حاجة اتبنت"),
        ["apps.builtempty.sub"] = ("Point the Builder at a project folder or a .zip and it shows up here, installed like any other app.", "وجّه الـ Builder على مجلد مشروع أو ملف .zip، وهو يبنيها ويسطّبها وتظهر هنا زي أي تطبيق تاني."),
        ["apps.nothing"] = ("Nothing matches that search.", "مفيش حاجة بالاسم ده."),

        // cards and actions
        ["action.install"] = ("Install", "تسطيب"),
        ["action.update"] = ("Update", "تحديث"),
        ["action.open"] = ("Open", "افتح"),
        ["action.check"] = ("Check again", "افحص تاني"),
        ["action.checknow"] = ("Check now", "افحص دلوقتي"),
        ["state.notinstalled"] = ("Not installed", "مش متسطّب"),
        ["state.installed"] = ("Installed", "متسطّب"),
        ["state.uptodate"] = ("Up to date", "آخر نسخة"),
        ["state.updateavailable"] = ("Update available", "فيه تحديث"),
        ["state.nobuild"] = ("No Windows build yet", "لسه مفيش نسخة ويندوز"),

        // detail page
        ["detail.back"] = ("Apps", "التطبيقات"),
        ["detail.publisher"] = ("AppsHub", "AppsHub"),
        ["detail.whatsnew"] = ("What's new", "إيه الجديد"),
        ["detail.shots"] = ("Screenshots", "صور من البرنامج"),
        ["detail.shot"] = ("screenshot", "صورة"),
        ["detail.reqs"] = ("System requirements", "متطلبات التشغيل"),
        ["detail.details"] = ("Details", "التفاصيل"),
        ["detail.os"] = ("OS", "النظام"),
        ["detail.cpu"] = ("Processor", "المعالج"),
        ["detail.disk"] = ("Disk", "المساحة"),
        ["detail.publisher.key"] = ("Publisher", "الناشر"),
        ["detail.version"] = ("Version", "النسخة"),
        ["detail.size"] = ("Size", "الحجم"),
        ["detail.updated"] = ("Updated", "آخر تحديث"),
        ["detail.source"] = ("Source", "المصدر"),
        ["detail.privatesource"] = ("private repository", "ريبو خاص"),
        ["detail.installnote"] = ("The download is checked against its SHA-256 before it installs. Installs under C:\\Program Files.", "الملف بيتفحص SHA-256 بعد التحميل قبل ما يتسطّب. التسطيب في C:\\Program Files."),
        ["detail.report"] = ("Report a problem", "بلّغ عن مشكلة"),
        ["detail.rollback"] = ("Roll back", "رجّع النسخة القديمة"),
        ["detail.installedlabel"] = ("Installed", "المتسطّب"),
        ["detail.latest"] = ("Latest", "الأحدث"),
        ["detail.published"] = ("Published", "نزل في"),
        ["detail.loading"] = ("Loading", "بيحمّل"),
        ["detail.nonotes"] = ("No notes for this release.", "مفيش ملاحظات مكتوبة للنسخة دي."),
        ["detail.reportsaved"] = ("Report saved", "التقرير اتحفظ"),
        ["detail.reportsaved.body"] = ("Saved to:\n{0}\n\nNothing was sent anywhere.", "اتحفظ في:\n{0}\n\nومفيش أي حاجة اتبعتت لأي مكان."),
        ["detail.showfile"] = ("Show the file", "وريني الملف"),
        ["detail.close"] = ("Close", "اقفل"),
        ["detail.reportfailed"] = ("The report was not written", "التقرير ما اتكتبش"),
        ["detail.sendreport"] = ("Send a report", "ابعت تقرير"),
        ["detail.sendingreport"] = ("Collecting the log...", "بيجمع اللوج..."),
        ["detail.reportsent"] = ("Report sent", "التقرير اتبعت"),
        ["detail.reportsent.body"] = ("It is issue {0} in the logs repository.", "اتفتح issue رقم {0} في ريبو اللوجات."),
        ["detail.openissue"] = ("Open it", "افتحه"),
        ["detail.reportbrowser"] = ("The server was not reachable, so the report opened in the browser instead.", "السيرفر ما اتوصلش، فالتقرير اتفتح في البراوزر بدل كده."),
        ["detail.reporttoolong"] = ("The report is on your clipboard", "التقرير على الكليب بورد"),
        ["detail.reporttoolong.body"] = ("It was too long to put in a link. Paste it into a new issue here:\n{0}", "كان طويل أوي على لينك. الصقه في issue جديد من هنا:\n{0}"),
        ["detail.remove"] = ("Remove", "شيل التطبيق"),
        ["detail.remove.body"] = ("This takes {0} away: its files, its Start menu entry, and its entry in Settings > Apps. You can install it again from here at any time.", "ده بيشيل {0}: الملفات، وأيقونته من قائمة ابدأ، وسطره في Settings > Apps. تقدر تسطّبه تاني من هنا في أي وقت."),
        ["detail.removedata"] = ("Delete its own data too (notes and settings)", "امسح بياناته كمان (الملاحظات والإعدادات)"),
        ["detail.removing"] = ("Removing...", "بيشيل..."),
        ["detail.removed"] = ("Removed", "اتشال"),
        ["settings.interval"] = ("Check for updates every", "افحص التحديثات كل"),
        ["settings.minutes.one"] = ("1 minute", "دقيقة"),
        ["settings.minutes.n"] = ("{0} minutes", "{0} دقايق"),
        ["settings.minutes.hour"] = ("60 minutes (an hour)", "60 دقيقة (ساعة)"),
        // detail page status lines - every one he can see while installing, updating or rolling back
        ["detail.unknown"] = ("Unknown app", "تطبيق مش معروف"),
        ["detail.unknown.body"] = ("This app is not in the list.", "التطبيق ده مش في القائمة."),
        ["detail.norepo"] = ("Waiting on the repository name", "مستني اسم الريبو"),
        ["detail.norepo.body"] = ("Nothing to check until this app has a GitHub repository with a release in it.", "مفيش حاجة تتفحص لحد ما يكون للتطبيق ريبو على جيت هاب وفيه نسخة منزّلة."),
        ["detail.nobuild"] = ("No Windows build in this release", "مفيش نسخة ويندوز في الإصدار ده"),
        ["detail.nobuild.body"] = ("The release exists but has no .zip for this app yet.", "الإصدار موجود بس لسه مفيش ملف .zip للتطبيق ده."),
        ["detail.ready"] = ("{0} is ready to install", "{0} جاهز يتسطّب"),
        ["detail.ready.body"] = ("{0} will be downloaded and checked before it runs.", "هيتحمّل {0} ويتفحص قبل ما يشتغل."),
        ["detail.updateavail"] = ("Update available: {0} to {1}", "فيه تحديث: من {0} لـ {1}"),
        ["detail.uptodate.body"] = ("Installed version {0}.", "النسخة المتسطّبة {0}."),
        ["detail.downloading"] = ("Downloading {0}...", "بيحمّل {0}..."),
        ["detail.verifying"] = ("Checksum matched. Asking Windows for permission to write Program Files...", "البصمة اتطابقت. بيطلب من ويندوز إذن الكتابة في Program Files..."),
        ["detail.downloadrefused"] = ("Download refused", "التحميل اترفض"),
        ["detail.installcancelled"] = ("Install cancelled", "التسطيب اتلغى"),
        ["detail.installfailed"] = ("Install failed", "التسطيب فشل"),
        ["detail.installed"] = ("{0} {1} installed", "{0} {1} اتسطّب"),
        ["detail.installed.reopening"] = ("Closing and opening the new version...", "بيقفل ويفتح النسخة الجديدة..."),
        ["detail.installed.relaunching"] = ("Closing the old copy and opening the new one...", "بيقفل النسخة القديمة ويفتح الجديدة..."),
        ["detail.installed.at"] = ("Installed in {0}", "اتسطّب في {0}"),
        ["detail.notreopened"] = ("Installed, but it did not reopen", "اتسطّب، بس ما فتحش تاني"),
        ["detail.notreopened.body"] = ("Close the Hub and open it again to run the new version.", "اقفل الـ Hub وافتحه تاني عشان تشغّل النسخة الجديدة."),
        ["detail.nothingtoopen"] = ("Nothing to open", "مفيش حاجة تتفتح"),
        ["detail.nothingtoopen.body"] = ("This app is not installed.", "التطبيق ده مش متسطّب."),
        ["detail.rollbackfailed"] = ("Rollback failed", "الرجوع للنسخة القديمة فشل"),
        ["detail.rolledback"] = ("Rolled back", "رجعت للنسخة القديمة"),
        ["detail.rolledback.opening"] = ("Opening the earlier version...", "بيفتح النسخة الأقدم..."),
        ["detail.rolledback.at"] = ("Now on the earlier version, in {0}", "دلوقتي على النسخة الأقدم، في {0}"),
        ["detail.rolledback.failed"] = ("The earlier version did not start", "النسخة الأقدم ما فتحتش"),
        ["detail.rolledback.failed.body"] = ("Close the Hub and open it again to run the earlier version.", "اقفل الـ Hub وافتحه تاني عشان تشغّل النسخة الأقدم."),
        ["detail.collecting"] = ("Collecting the log...", "بيجمع اللوج..."),
        ["detail.progress"] = ("{0}% of {1}", "{0}% من {1}"),
        ["updates.couldnot"] = ("Could not check for updates", "ما قدرتش أفحص التحديثات"),
        ["updates.norelease"] = ("No release yet", "لسه مفيش نسخة منزّلة"),
        ["updates.betaonly"] = ("Only a beta release so far", "لسه فيه نسخة بيتا بس"),
        ["detail.checking"] = ("Checking GitHub Releases...", "بيفحص إصدارات جيت هاب..."),
        ["detail.showing"] = ("Show the file", "وريني الملف"),

        // builder page status lines
        ["builder.notbuilt"] = ("Not built yet", "لسه ما اتبناش"),
        ["builder.builtlocal"] = ("Built locally, {0}", "متبني على الجهاز، {0}"),
        ["shell.tray"] = ("Apps Hub is still running in the tray. Exit from the tray icon stops it.", "Apps Hub لسه شغال في التراي. الخروج من أيقونة التراي هو اللي بيوقفه."),

        // updates page
        ["updates.title"] = ("Updates", "التحديثات"),
        ["updates.line"] = ("Updates come straight from the repository's own releases. Nothing is sent anywhere.", "التحديثات بتيجي من الريلِيزات بتاعة الريبو نفسه. مفيش أي حاجة بتتبعت لأي مكان."),
        ["updates.empty"] = ("Nothing to list yet. Once a source is set, the apps from the catalog show up here.", "لسه مفيش حاجة تتعرض. أول ما المصدر يتظبط، تطبيقات الكتالوج هتظهر هنا."),
        ["updates.nosource"] = ("No update source set yet", "مفيش مصدر تحديثات متظبط"),
        ["updates.nosource.body"] = ("Paste the catalog URL in Settings to turn checking on.", "حط لينك الكتالوج في الإعدادات عشان الفحص يشتغل."),
        ["updates.failed"] = ("Could not check for updates", "ما قدرتش أفحص التحديثات"),
        ["updates.offline"] = ("Offline", "أوفلاين"),
        ["updates.offline.body"] = ("Everything here comes from the last check that worked.", "كل اللي هنا جاي من آخر فحص نجح."),
        ["updates.opensettings"] = ("Open Settings", "افتح الإعدادات"),
        ["updates.openrelease"] = ("Open the release page", "افتح صفحة الريلِيز"),
        ["updates.never"] = ("Never checked", "ما اتفحصش ولا مرة"),

        // sent page
        ["sent.title"] = ("What was sent", "اللي اتبعت"),
        ["sent.line1"] = ("Nothing is uploaded in this build. Logs stay on this machine until report uploading is built and you turn it on.", "النسخة دي مش بترفع أي حاجة. اللوجز بتفضل على الجهاز ده لحد ما رفع التقارير يتبني وتشغّله بنفسك."),
        ["sent.line2"] = ("When it ships, each report will go to a private GitHub repo that only you can read: the full log file, one issue per report, and the log cleaned of anything personal before it leaves the machine.", "لما يتبني، كل تقرير هيروح لريبو GitHub خاص تقدر تقراه لوحدك: ملف اللوج كامل، ومشكلة واحدة لكل تقرير، واللوج منظّف من أي حاجة شخصية قبل ما يسيب الجهاز."),
        ["sent.openfolder"] = ("Open the logs folder", "افتح مجلد اللوجز"),

        // settings page
        ["settings.title"] = ("Settings", "الإعدادات"),
        ["settings.source"] = ("Update source (catalog JSON)", "مصدر التحديثات (ملف الكتالوج)"),
        ["settings.fallback"] = ("Fallback source, used when the first one fails", "مصدر بديل، بيتستخدم لو الأول فشل"),
        ["settings.channel"] = ("Channel", "القناة"),
        ["settings.interval"] = ("Check for updates every (hours)", "افحص التحديثات كل كام ساعة"),
        ["settings.helper"] = ("Elevated helper", "المساعد بصلاحيات"),
        ["settings.save"] = ("Save", "احفظ"),
        ["settings.opendata"] = ("Open the data folder", "افتح مجلد البيانات"),
        ["settings.copy"] = ("Copy settings", "انسخ الإعدادات"),
        ["settings.saved"] = ("Saved", "اتحفظ"),
        ["settings.saved.body"] = ("Settings were written to disk.", "الإعدادات اتكتبت على الجهاز."),
        ["settings.copied"] = ("Copied", "اتنسخ"),
        ["settings.copied.body"] = ("A summary of the settings is on the clipboard, ready to paste.", "ملخص الإعدادات بقى في الكليبورد، جاهز تلزقه."),
        ["settings.copyfailed"] = ("Could not copy", "ما قدرتش أنسخ"),

        // language switch entry
        ["lang.row"] = ("Interface language", "لغة الواجهة"),
        ["lang.english"] = ("English", "إنجليزي"),
        ["lang.arabic"] = ("Arabic", "عربي"),
    };
}
