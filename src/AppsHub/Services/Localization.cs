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
        ["home.uptodate"] = ("Everything is up to date", "كله محدّث"),
        ["home.buildtitle"] = ("Build on this PC", "ابني على الجهاز ده"),
        ["home.buildcard"] = ("Build an app from a project folder", "ابني تطبيق من مجلد مشروع"),
        ["home.buildcard.sub"] = ("Point it at a folder or a .zip. It builds, installs and lists the app here.", "وجّهه على مجلد أو ملف .zip، وهو يبني ويسطّب ويضيف التطبيق هنا."),
        ["home.openbuilder"] = ("Open the Builder", "افتح الـ Builder"),

        // apps page
        ["apps.title"] = ("Apps", "التطبيقات"),
        ["apps.sub"] = ("Everything in the catalog, plus anything you built on this PC.", "كل اللي في الكتالوج، وكمان أي حاجة بنيتها على الجهاز ده."),
        ["apps.all"] = ("All", "الكل"),
        ["apps.installed"] = ("Installed", "المتسطّب"),
        ["apps.updatesonly"] = ("Updates", "التحديثات"),
        ["apps.built"] = ("Built on this PC", "اتبنى على الجهاز ده"),
        ["apps.builtempty"] = ("Nothing built yet", "لسه مفيش حاجة اتبنت"),
        ["apps.builtempty.sub"] = ("Point the Builder at a project folder or a .zip and it shows up here, installed like any other app.", "وجّه الـ Builder على مجلد مشروع أو ملف .zip وهتلاقيه هنا، متسطّب زي أي تطبيق تاني."),
        ["apps.nothing"] = ("Nothing matches that search.", "مفيش حاجة بالاسم ده."),

        // cards and actions
        ["action.install"] = ("Install", "تسطيب"),
        ["action.update"] = ("Update", "تحديث"),
        ["action.open"] = ("Open", "افتح"),
        ["action.check"] = ("Check again", "افحص تاني"),
        ["action.checknow"] = ("Check now", "افحص دلوقتي"),
        ["state.notinstalled"] = ("Not installed", "مش متسطّب"),
        ["state.installed"] = ("Installed", "متسطّب"),
        ["state.uptodate"] = ("Up to date", "محدّث"),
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
        ["detail.published"] = ("Published", "نزل يوم"),
        ["detail.loading"] = ("Loading", "بيحمّل"),
        ["detail.nonotes"] = ("No notes for this release.", "مفيش ملاحظات مكتوبة للنسخة دي."),
        ["detail.reportsaved"] = ("Report saved", "التقرير اتحفظ"),
        ["detail.reportsaved.body"] = ("Saved to:\n{0}\n\nNothing was sent anywhere.", "اتحفظ في:\n{0}\n\nومفيش أي حاجة اتبعتت لأي مكان."),
        ["detail.showfile"] = ("Show the file", "وريني الملف"),
        ["detail.close"] = ("Close", "اقفل"),
        ["detail.reportfailed"] = ("The report was not written", "التقرير ما اتكتبش"),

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
