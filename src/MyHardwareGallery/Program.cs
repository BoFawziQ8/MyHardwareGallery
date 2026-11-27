using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Text.Json;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using Timer = System.Windows.Forms.Timer;

namespace ControllerBattery
{
    // The app's names live here. The rename carries the old stores over instead of starting empty:
    // the tuned devices, the imported pictures and the history would otherwise be lost, and a
    // renamed app that forgets his setup is worse than the old name.
    internal static class AppInfo
    {
        public const string Name = "My Hardware Gallery";
        public const string Folder = "MyHardwareGallery";
        public const string RegistryKey = @"Software\MyHardwareGallery";

        private const string OldFolder = "ControllerBattery";
        private const string OldRegistryKey = @"Software\ControllerBattery";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string OldRunValue = "ControllerBattery";
        private const string NewRunValue = "MyHardwareGallery";

        public static string DataFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Folder);

        public static void Migrate()
        {
            MoveFolder();
            MoveRegistry();
            MoveStartup();
        }

        private static void MoveFolder()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string oldFolder = Path.Combine(local, OldFolder);
                string newFolder = Path.Combine(local, Folder);
                if (!Directory.Exists(oldFolder))
                {
                    return;
                }

                if (!Directory.Exists(newFolder))
                {
                    Directory.Move(oldFolder, newFolder);
                    return;
                }

                CopyLeft(oldFolder, newFolder);
                Directory.Delete(oldFolder, true);
            }
            catch
            {
                // A cache file held open is not worth failing the start over; the app runs either way.
            }
        }

        private static void CopyLeft(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(to, Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Copy(file, target);
                }
            }

            foreach (string dir in Directory.GetDirectories(from))
            {
                CopyLeft(dir, Path.Combine(to, Path.GetFileName(dir)));
            }
        }

        private static void MoveRegistry()
        {
            try
            {
                using RegistryKey? oldKey = Registry.CurrentUser.OpenSubKey(OldRegistryKey);
                if (oldKey == null)
                {
                    return;
                }

                using RegistryKey newKey = Registry.CurrentUser.CreateSubKey(RegistryKey);
                foreach (string name in oldKey.GetValueNames())
                {
                    if (newKey.GetValue(name) == null)
                    {
                        newKey.SetValue(name, oldKey.GetValue(name)!, oldKey.GetValueKind(name));
                    }
                }

                foreach (string sub in oldKey.GetSubKeyNames())
                {
                    using RegistryKey? from = oldKey.OpenSubKey(sub);
                    using RegistryKey to = newKey.CreateSubKey(sub);
                    if (from == null)
                    {
                        continue;
                    }

                    foreach (string name in from.GetValueNames())
                    {
                        if (to.GetValue(name) == null)
                        {
                            to.SetValue(name, from.GetValue(name)!, from.GetValueKind(name));
                        }
                    }
                }

                Registry.CurrentUser.DeleteSubKeyTree(OldRegistryKey, false);
            }
            catch
            {
            }
        }

        // The old Run entry belongs to the old name. It is carried over only when it names this
        // app's own exe; anything else is a leftover that would start a stranger at logon.
        private static void MoveStartup()
        {
            try
            {
                using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                if (run?.GetValue(OldRunValue) is not string value)
                {
                    return;
                }

                run.DeleteValue(OldRunValue, false);
                string exe = Environment.ProcessPath ?? string.Empty;
                string wanted = value.Trim().Trim('"');
                if (exe.Length > 0
                    && string.Equals(Path.GetFileName(wanted), OldFolder + ".exe", StringComparison.OrdinalIgnoreCase))
                {
                    run.SetValue(NewRunValue, $"\"{exe}\"");
                }
            }
            catch
            {
            }
        }
    }

    internal enum BattKind { None, Off, Wired, Wireless, Empty, Low, Medium, Full }

    internal enum Lang { En, Ar }

    internal enum ThemeMode { System, Dark, Light }

    internal static class Loc
    {
        private const string KeyPath = AppInfo.RegistryKey;
        private const string ValueName = "Language";

        public static Lang Current { get; private set; } = Lang.En;

        public static bool IsArabic => Current == Lang.Ar;

        public static void Load()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                Current = key?.GetValue(ValueName) as string == "ar" ? Lang.Ar : Lang.En;
            }
            catch
            {
                Current = Lang.En;
            }
        }

        public static void Set(Lang lang)
        {
            Current = lang;
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue(ValueName, lang == Lang.Ar ? "ar" : "en");
            }
            catch
            {
            }
        }

        private static string T(string en, string ar) => IsArabic ? ar : en;

        public static string Title => T("My Hardware Gallery", "معرض أجهزتي");
        public static string NoController => T("No controller connected", "لا يوجد كونترولر متصل");
        public static string RefreshNow => T("Refresh now", "تحديث الآن");
        public static string Exit => T("Exit", "خروج");
        public static string Language => T("Language", "اللغة");
        public static string English => "English";
        public static string Arabic => "العربية";
        public static string StartWithWindows => T("Start with Windows", "التشغيل مع ويندوز");
        public static string Settings => T("Settings", "الإعدادات");
        public static string Slot => T("Slot", "المنفذ");
        public static string Battery => T("Battery", "البطارية");
        public static string Close => T("Close", "إغلاق");
        public static string OpenWindow => T("Open window", "فتح النافذة");
        public static string Details => T("Details", "التفاصيل");
        public static string WindowsPage => T("Windows settings", "إعدادات ويندوز");
        public static string Device => T("Device", "الجهاز");
        public static string ConnectedDevices => T("Connected devices", "الأجهزة المتصلة");
        public static string Charging => T("charging", "قيد الشحن");
        public static string NoDevice => T("No device connected", "لا يوجد جهاز متصل");
        public static string Gamepads => T("Gamepads", "أذرع التحكم");
        public static string TabAll => T("All", "الكل");
        public static string TabPads => T("Pads", "أذرع");
        public static string TabMice => T("Mice", "ماوس");
        public static string TabKeyboards => T("Keys", "كيبورد");
        public static string TabAudio => T("Audio", "صوت");
        public static string TabCameras => T("Cameras", "كاميرات");
        public static string TabDisks => T("Disks", "أقراص");
        public static string TabScanners => T("Scanners", "ماسحات");
        public static string TabHubs => T("Hubs", "موزعات");
        public static string NoTypeDevices => T("No devices of this type", "لا توجد أجهزة من هذا النوع");
        public static string SummaryOfType(string label, int online) =>
            IsArabic ? $"{label} · {online} متصلة" : $"{label} · {online} online";
        public static string CardsView => T("Cards", "البطاقات");
        public static string ShelfView => T("3D shelf", "الرف ثلاثي الأبعاد");
        public static string Wireless => T("2.4 GHz", "لاسلكي 2.4");
        public static string ReceiverReady => T("Receiver ready", "المستقبل متصل");
        public static string Connected => T("Connected", "متصل");
        public static string LowBattery => T("Low battery", "بطارية منخفضة");
        public static string AlertBelow => T("Alert below", "تنبيه تحت");
        public static string AlertOff => T("Off", "إيقاف");
        public static string TrayIcon => T("Tray icon", "أيقونة شريط المهام");
        public static string TrayAuto => T("Auto · lowest", "تلقائي · الأقل");
        public static string Approx => T("approx.", "تقريباً");
        public static string ConnectedEvent => T("Connected", "تم الاتصال");
        public static string DisconnectedEvent => T("Disconnected", "انقطع الاتصال");
        public static string LowShutdown => T("Shut down on low battery", "أُغلق بسبب نفاد البطارية");
        public static string About => T("About", "حول البرنامج");
        public static string Appearance => T("Appearance", "المظهر");
        public static string FollowSystem => T("Follow system", "اتباع النظام");
        public static string DarkMode => T("Dark", "داكن");
        public static string LightMode => T("Light", "فاتح");
        public static string CreatedOn => T("Created on", "أُنشئ في");
        public static string CreatedDate => T("10 November 2026", "10 نوفمبر 2026");
        public static string Creator => T("Creator", "المطوّر");
        public static string VersionLabel => T("Version", "الإصدار");
        public static string VisitBlog => T("Visit blog", "زيارة المدونة");
        public static string OptionsTitle => T("Options", "الخيارات");
        public static string DevicesTitle => T("Per-device settings", "إعدادات الأجهزة");
        public static string Display => T("Display", "العرض");
        public static string TrayStyleLabel => T("Tray icon style", "شكل أيقونة الشريط");
        public static string TooltipRows => T("Tooltip lines", "أسطر الوصف");
        public static string SortBy => T("Sort by", "الترتيب");
        public static string Density => T("Card spacing", "تباعد البطاقات");
        public static string Columns => T("Columns", "الأعمدة");
        public static string ScanRate => T("Scan every", "مدة الفحص");
        public static string Notify => T("Notifications", "التنبيهات");
        public static string NoticeIconLabel => T("Notification icon", "أيقونة التنبيه");
        public static string NoticeIconName(NoticeIcon icon) => icon == NoticeIcon.Device
            ? T("The device itself", "الجهاز المتصل")
            : T("App icon", "أيقونة التطبيق");
        public static string NoticeIconNote => T(
            "Shows the picture you chose for the device, otherwise the product picture already stored on this PC, otherwise the device type icon.",
            "تُعرض الصورة التي اخترتها للجهاز، وإلا صورة المنتج المحفوظة على هذا الجهاز، وإلا فأيقونة نوع الجهاز.");
        public static string NoticeStyleLabel => T("Notification style", "شكل التنبيه");
        public static string NoticeStyleName(NoticeStyle style) => style == NoticeStyle.Card
            ? T("Card", "بطاقة")
            : T("One line", "سطر واحد");
        public static string NoticeMotionLabel => T("Notification motion", "حركة التنبيه");
        public static string NoticeMotionName(NoticeMotion motion) => motion switch
        {
            NoticeMotion.None => T("None", "بدون"),
            NoticeMotion.Slide => T("Slide", "انزلاق"),
            _ => T("Fade", "تلاشٍ"),
        };
        public static string PresenceEvents => T("Connect and disconnect", "الاتصال والانقطاع");
        public static string AnnounceJoin => T("Announce a device connecting", "إبلاغ عند اتصال جهاز");
        public static string AnnounceLeave => T("Announce a device leaving", "إبلاغ عند انقطاع جهاز");
        public static string LeaveGrace => T("Wait before a departure is announced", "المدة قبل إعلان الانقطاع");
        public static string GraceOff => T("At once", "فوراً");
        public static string GraceSeconds(int n) => T($"{n} seconds", $"{n} ثانية");
        public static string ChargingEvents => T("Charging starts and stops", "بدء الشحن وانقطاعه");
        public static string RepeatAlerts => T("Repeat low alerts", "تكرار تنبيه الانخفاض");
        public static string Never => T("Never", "أبداً");
        public static string Sound => T("Play a sound", "إصدار صوت");
        public static string Quiet => T("Quiet hours", "ساعات الهدوء");
        public static string From => T("from", "من");
        public static string To => T("to", "إلى");
        public static string LogSection => T("History", "السجل");
        public static string LogOn => T("Keep a charge history on this PC", "حفظ سجل الشحن على هذا الجهاز");
        public static string LogNote => T("Stored locally in your app data folder. Nothing leaves this PC.", "يُحفظ محلياً في مجلد بيانات التطبيق. لا يخرج أي شيء من هذا الجهاز.");
        public static string TooltipFold => T("Count rows with no percentage", "عدّ الصفوف بلا نسبة");
        public static string ClearHistory => T("Clear history", "مسح السجل");
        public static string FollowGlobal => T("Follow the global setting", "اتباع الإعداد العام");
        public static string ReportedName => T("Reported name", "الاسم من التعريف");
        public static string NotSeen => T("Not seen yet", "لم يُرصد بعد");
        public static string OfflineSection => T("Not connected", "غير متصلة");
        public static string OfflineTab => T("Offline", "غير متصلة");
        public static string LastSeenOn(DateTime when) =>
            T("Last seen ", "آخر ظهور ") + when.ToString("d MMM", CultureInfo.GetCultureInfo(IsArabic ? "ar-KW" : "en-US"));
        public static string HistoryOff => T("History is off · turn it on in Options", "السجل متوقف · فعّله من الخيارات");
        public static string Rename => T("Name shown", "الاسم الظاهر");
        public static string IconShape => T("Icon", "الأيقونة");
        public static string DeviceThreshold => T("Alert below", "تنبيه تحت");
        public static string MuteDevice => T("Mute alerts for this device", "إسكات تنبيهات هذا الجهاز");
        public static string HideDevice => T("Hide this device", "إخفاء هذا الجهاز");
        public static string ShowHidden => T("Show hidden", "إظهار المخفية");
        public static string HiddenRow => T("hidden", "مخفي");
        public static string HidePicked(int count) => T($"Hide ({count})", $"إخفاء ({count})");
        public static string TrayLine => T("Show in the tray tooltip", "إظهار في وصف الشريط");
        public static string LastSeen => T("Last seen", "آخر ظهور");
        public static string Samples => T("samples", "قراءة");
        public static string Forget => T("Forget settings", "نسيان الإعدادات");
        public static string CopyReport => T("Copy report", "نسخ التقرير");
        public static string HiddenDevices => T("Hidden devices", "الأجهزة المخفية");
        public static string HiddenTab => T("Hidden", "المخفية");
        public static string HiddenSection(int count) => T($"Hidden · {count}", $"المخفية · {count}");
        public static string NoHidden => T("Nothing is hidden", "لا توجد أجهزة مخفية");
        public static string Restore => T("Show it again", "إظهاره مجدداً");
        public static string Minutes(int n) => T($"{n} min", $"{n} دقيقة");
        public static string Auto => T("Auto", "تلقائي");
        public static string All => T("All", "الكل");
        public static string Seconds(int n) => n % 60 == 0 ? T($"{n / 60} s", $"{n / 60} ثانية") : T($"{n} ms", $"{n} ملّي ثانية");

        public static string FirmwareSection => T("Firmware, drivers and official pages", "البرنامج الثابت والتعريفات والصفحات الرسمية");
        public static string Firmware => T("Firmware", "البرنامج الثابت");
        public static string Driver => T("Driver", "التعريف");
        public static string NotReported => T("the device does not report it", "لا يبلّغ عنه الجهاز");
        public static string ProductPage => T("Product page", "صفحة المنتج");
        public static string SupportPage => T("Support page", "صفحة الدعم");
        public static string OfficialSite => T("Official site", "الموقع الرسمي");
        public static string Website => T("Website", "الموقع");
        public static string WebsiteSet => T("Set website…", "حدد الموقع…");
        public static string WebsiteChange => T("Change website…", "غيّر الموقع…");
        public static string WebsiteClear => T("Remove website", "أزل الموقع");
        public static string WebsiteTitle => T("Device website", "موقع الجهاز");
        public static string WebsitePrompt => T(
            "Paste the page that belongs to this device — the maker's page, or the one you use. Its picture is taken from it when the device has none.",
            "الصق الصفحة التي تخص هذا الجهاز — صفحة الصانع أو الصفحة التي تستخدمها. تُؤخذ منها الصورة إذا لم تكن للجهاز صورة.");
        public static string NoPage => T("No official page is recorded for this device — set its website below.", "لا توجد صفحة رسمية مسجّلة لهذا الجهاز — حدّد موقعه أدناه.");
        public static string UpdaterOf(string name) => T($"Open {name}", $"فتح {name}");
        public static string CheckUpdate => T("Check Windows Update", "فحص تحديثات Windows");
        public static string CheckingUpdate => T("Asking Windows Update…", "جارٍ سؤال تحديثات Windows…");
        public static string UpdateNone => T("Windows Update has no driver update for this device right now.", "لا يوجد تحديث تعريف لهذا الجهاز في تحديثات Windows حالياً.");
        public static string UpdateOffered => T("Windows Update is offering a driver update for this device:", "عرضت تحديثات Windows تحديث تعريف لهذا الجهاز:");
        public static string UpdateUnrelated(int count) => T($"Windows Update is offering {count} driver updates; none of them names this device.", $"عرضت تحديثات Windows {count} تحديث تعريف، ولا يُذكر اسم هذا الجهاز في أي منها.");
        public static string UpdateFailed(string why) => T($"Windows Update could not be asked: {why}", $"لم يُمكن سؤال تحديثات Windows: {why}");
        public static string OptionalUpdates => T("Windows Update · optional updates", "تحديثات Windows · التحديثات الاختيارية");

        // The official app of the maker: opened when it is on this PC, and when it is not the two
        // honest ways to get it are a web search of the words named here and the file that runs it.
        public static string OfficialApp => T("Open the official app", "فتح التطبيق الرسمي");
        public static string AppTitle => T("Official app", "التطبيق الرسمي");
        public static string AppMissing(string query) => T(
            $"The official app is not on this PC. Search the web for “{query}”, link the file that runs it, or link its page or Store entry if you already have one.",
            // The Latin name is one unbreakable run so Arabic cannot split the quoted phrase across
            // two lines and swap the guillemets around the halves.
            $"التطبيق الرسمي غير موجود على هذا الجهاز. ابحث في الإنترنت عن «\u200E{query.Replace(' ', '\u00A0')}\u200E»، أو اربط الملف الذي يشغّله، أو اربط صفحته أو رابط متجره إن كان لديك.");
        public static string AppSearch => T("Search the web", "ابحث في الإنترنت");
        public static string AppLink => T("Link a file", "اربط ملفًا");
        public static string AppLinkPage => T("Link a page", "اربط صفحة");
        public static string AppPageTitle => T("App page", "صفحة التطبيق");
        public static string AppPagePrompt => T(
            "Paste the app's own page, or its Microsoft Store link (ms-windows-store:…).",
            "الصق صفحة التطبيق أو رابط متجر مايكروسوفت (ms-windows-store:…).");
        public static string AppBadLink => T("The address has to be http, https or a Store link.", "يجب أن يبدأ العنوان بـ http أو https أو أن يكون رابط متجر.");
        public static string StoreApp => T("Store app", "تطبيق المتجر");
        public static string AppChange => T("Change app", "تغيير التطبيق");
        public static string AppSet => T("Choose an app", "اختيار تطبيق");
        public static string AppUnlink => T("Remove the link", "إزالة الربط");
        public static string AppFilter => T(
            "Programs (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|All files (*.*)|*.*",
            "البرامج (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|كل الملفات (*.*)|*.*");

        // The picture on the device page: his own choice outranks the maker's, and every way of
        // getting one ends in the same store, so the dialog and the notification agree.
        public static string PictureFromFile => T("From a file", "من ملف");
        public static string PictureFromLink => T("From a link", "من رابط");
        public static string PictureFind => T("Find an image", "ابحث عن صورة");
        public static string PictureMaker => T("Remove the picture", "إزالة الصورة");

        // A solid model of his own stands on the shelf in place of the picture's relief.
        public static string ModelImport => T("Import a 3D model", "استيراد مجسم ثلاثي الأبعاد");
        public static string ModelRemove => T("Remove the 3D model", "إزالة المجسم");
        public static string ModelFiles => T("3D models (*.obj;*.stl)", "المجسمات (*.obj;*.stl)");
        public static string ModelReading => T("Reading the model…", "جارٍ قراءة المجسم…");
        public static string ModelSet => T(
            "The shelf now shows this device as your own 3D model.",
            "الرف يعرض هذا الجهاز بمجسمك ثلاثي الأبعاد.");
        public static string ModelBad => T(
            "That file is not a 3D model the shelf can read. Wavefront .obj and .stl are read.",
            "هذا الملف ليس مجسماً يستطيع الرف قراءته. يُقرأ \u200E.obj\u200E و\u200E.stl\u200E.");
        public static string ModelGone => T(
            "The model was removed; the shelf goes back to the picture.",
            "أُزيل المجسم، وعاد الرف إلى الصورة.");
        public static string CardPicture => T("Picture or icon", "الصورة أو الأيقونة");
        public static string CardPhoto => T("The device's picture", "صورة الجهاز");
        public static string CardIcon => T("Device icon", "أيقونة الجهاز");
        public static string PictureFiles => T("Pictures", "الصور");
        public static string PictureSet => T("This device now uses the picture you chose.", "صارت صورة هذا الجهاز هي التي اخترتها.");
        public static string PictureAuto => T(
            "The maker's picture was imported for this device.",
            "استُوردت صورة الشركة لهذا الجهاز تلقائياً.");
        public static string PictureBack => T("The picture was removed; the device keeps its icon.", "أُزيلت الصورة، ويعود للجهاز رمزه.");
        public static string PictureUnreadable => T("That file is not a picture this app can read.", "هذا الملف ليس صورة يستطيع التطبيق قراءتها.");
        public static string PictureFetching => T("Bringing the picture…", "جارٍ إحضار الصورة…");
        public static string PictureNothing => T("No picture was found at that address.", "لم أجد صورة في هذا العنوان.");
        public static string PictureFailed => T("The address did not answer.", "لم يستجب العنوان.");
        public static string PictureLinkTitle => T("Import a picture from the internet", "استيراد صورة من الإنترنت");
        public static string PictureLinkPrompt => T("Paste the address of a picture, or of the page that shows it.", "الصق عنوان صورة، أو عنوان صفحة تعرضها.");
        public static string PictureBadLink => T("The address has to start with http or https.", "يجب أن يبدأ العنوان بـ http أو https.");
        public static string Import => T("Import", "استيراد");

        // A model the app has never been told about is looked up on the maker's own site, and the
        // wording has to say whose site is being asked — the answer is only ever the maker's page.
        public static string LookingUp(string brand) => T($"Asking {brand}'s site about this model…", $"جارٍ سؤال موقع {brand} عن هذا الطراز…");
        public static string LookupFailed(string brand) => T($"{brand}'s site had no page naming this model.", $"لم يجد موقع {brand} صفحة تُسمّي هذا الطراز.");
        public static string LookupNone => T("The maker's site had no page naming this model.", "لم يجد موقع الشركة المصنعة صفحة تُسمّي هذا الطراز.");
        public static string SiteSearch(string model) => T($"Search the maker's site for “{model}”", $"ابحث في موقع الشركة المصنعة عن «{model}»");
        public static string WebSearch(string model) => T($"Search the web for “{model}”", $"ابحث في الإنترنت عن «{model}»");
        public static string FoundOn(string brand) => T($"Found on {brand}'s own site.", $"وُجدت في موقع {brand} نفسه.");
        public static string OnlineHeading => T("Online", "عبر الإنترنت");
        public static string OnlineLookup => T("Look new devices up online", "البحث عن الأجهزة الجديدة عبر الإنترنت");
        public static string OnlineNote => T(
            "When the app meets a model it has no page for, it sends that device's name and vendor id to the maker's own site — to no other address — and keeps the answer in this app's folder. Nothing about battery levels, and nothing about you, leaves the PC.",
            "عندما يقابل التطبيق طرازاً لا يملك صفحة له، يرسل اسم ذلك الجهاز ومعرّف مصنّعه إلى موقع الشركة المصنعة نفسه فقط — ولا عنوان غيره — ويحفظ الجواب في مجلد التطبيق. لا يخرج من الحاسوب أي شيء يتعلق بمستويات البطارية ولا أي شيء يخصك.");


        public static string TrayStyleName(TrayStyle style) => style switch
        {
            TrayStyle.Glyph => T("Glyph only", "أيقونة فقط"),
            TrayStyle.Percent => T("Percent only", "النسبة وحدها"),
            TrayStyle.Ring => T("Ring", "حلقة"),
            TrayStyle.Capsule => T("Capsule + percent", "كبسولة مع النسبة"),
            TrayStyle.Badge => T("Colored badge", "شارة ملوّنة"),
            _ => T("Number + gauge", "الرقم مع شريط"),
        };

        public static string SortName(ListSort sort) => sort switch
        {
            ListSort.Level => T("Battery level", "مستوى البطارية"),
            ListSort.Name => T("Name", "الاسم"),
            ListSort.State => T("State", "الحالة"),
            _ => T("How they were found", "ترتيب الاكتشاف"),
        };

        public static string DensityName(CardDensity density) =>
            density == CardDensity.Comfortable ? T("Comfortable", "مريح") : T("Compact", "مضغوط");

        public static string ChargingOf(bool charging) =>
            charging ? T("Charging", "بدأ الشحن") : T("Not charging", "انقطع الشحن");

        public static string ShapeName(DeviceShape shape) => shape switch
        {
            DeviceShape.Gamepad => T("Gamepad", "يد تحكم"),
            DeviceShape.Mouse => T("Mouse", "ماوس"),
            DeviceShape.Keyboard => T("Keyboard", "لوحة مفاتيح"),
            DeviceShape.Headset => T("Headset", "سماعة"),
            DeviceShape.Mic => T("Microphone", "ميكروفون"),
            DeviceShape.Camera => T("Camera", "كاميرا"),
            DeviceShape.Drive => T("Drive", "قرص"),
            DeviceShape.Scanner => T("Scanner", "ماسح ضوئي"),
            DeviceShape.Hub => T("USB hub", "موزّع USB"),
            _ => T("Other", "أخرى"),
        };

        public static string Summary(int pads, int devices, int offline)
        {
            string head;
            if (IsArabic)
            {
                head = $"{pads} أذرع تحكم · {devices} أجهزة";
            }
            else
            {
                head = pads == 1 ? $"1 gamepad · {devices} devices" : $"{pads} gamepads · {devices} devices";
            }

            if (offline == 0)
            {
                return head;
            }

            return IsArabic ? $"{head} · {offline} غير متصلة" : $"{head} · {offline} offline";
        }

        public static string Describe(BattKind kind)
        {
            switch (kind)
            {
                case BattKind.Wired: return T("Wired", "موصول بالكابل");
                case BattKind.Wireless: return T("2.4 GHz", "لاسلكي 2.4");
                case BattKind.Off: return T("Off", "غير متصل");
                case BattKind.Empty: return T("Empty", "فارغة");
                case BattKind.Low: return T("Low", "منخفضة");
                case BattKind.Medium: return T("Medium", "متوسطة");
                case BattKind.Full: return T("Full", "ممتلئة");
                default: return T("Unknown", "غير معروفة");
            }
        }

        public static string SubType(byte subType)
        {
            switch (subType)
            {
                case 0x01: return T("Gamepad", "يد تحكم");
                case 0x02: return T("Racing wheel", "مقود قيادة");
                case 0x03: return T("Arcade stick", "عصا أركيد");
                case 0x04: return T("Flight stick", "عصا طيران");
                case 0x05: return T("Dance pad", "بساط رقص");
                case 0x06:
                case 0x07:
                case 0x0B: return T("Guitar", "جيتار");
                case 0x08: return T("Drum kit", "طقم طبول");
                case 0x13: return T("Arcade pad", "لوحة أركيد");
                default: return T("Controller", "كونترولر");
            }
        }
    }

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MyHardwareGallery";
        private const string TaskId = "MyHardwareGalleryStartup";

        private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

        // A packaged app writes into its own registry container, so the Run value it sets
        // is never read at logon; those builds go through the windows.startupTask instead.
        private static bool Packaged
        {
            get
            {
                uint length = 0;
                const int noPackage = 15700;
                return GetCurrentPackageFullName(ref length, null) != noPackage;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);

        public static bool IsEnabled()
        {
            return Packaged ? TaskState() : RegistryState();
        }

        public static void SetEnabled(bool enabled)
        {
            if (Packaged)
            {
                SetTaskState(enabled);
            }
            else
            {
                SetRegistryState(enabled);
            }
        }

        private static bool RegistryState()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                if (key?.GetValue(ValueName) is not string value)
                {
                    return false;
                }

                return string.Equals(value.Trim().Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static void SetRegistryState(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled)
                {
                    key?.SetValue(ValueName, $"\"{ExePath}\"");
                }
                else
                {
                    key?.DeleteValue(ValueName, false);
                }
            }
            catch
            {
            }
        }

        private static bool TaskState()
        {
            return RunTask(task => task.State == Windows.ApplicationModel.StartupTaskState.Enabled, false);
        }

        private static void SetTaskState(bool enabled)
        {
            RunTask(task =>
            {
                if (enabled)
                {
                    // Desktop packages get no consent dialog; the state simply flips.
                    task.RequestEnableAsync().GetAwaiter().GetResult();
                }
                else
                {
                    task.Disable();
                }

                return enabled;
            }, false);
        }

        private static T RunTask<T>(Func<Windows.ApplicationModel.StartupTask, T> action, T fallback)
        {
            try
            {
                return Task.Run(() =>
                {
                    Windows.ApplicationModel.StartupTask task = Windows.ApplicationModel.StartupTask
                        .GetAsync(TaskId)
                        .GetAwaiter()
                        .GetResult();
                    return action(task);
                }).GetAwaiter().GetResult();
            }
            catch
            {
                return fallback;
            }
        }
    }

    internal readonly struct PadInfo
    {
        public PadInfo(int slot, string name, BattKind kind, int? percent, bool connected,
            bool charging = false, bool exact = false, string? link = null, string? bus = null)
        {
            Slot = slot;
            Name = name;
            Kind = kind;
            Percent = percent;
            Connected = connected;
            Charging = charging;
            Exact = exact;
            Link = link;
            Bus = bus;
        }

        public int Slot { get; }
        public string Name { get; }
        public BattKind Kind { get; }
        public int? Percent { get; }
        public bool Connected { get; }
        public bool Charging { get; }
        public bool Exact { get; }

        // Set for controllers that only the HID driver sees (no XInput slot), where there is
        // no slot number to show and the bus is the only honest subtitle.
        public string? Link { get; }

        // The VID:PID of whatever carries this pad: its own devnode on a cable, or the receiver it
        // links through. While that pair is on the bus the hardware is plugged in, whether or not
        // it is answering — so this is what separates a sleeping pad from an unplugged one.
        public string? Bus { get; }
    }

    internal sealed class GamepadEntry
    {
        public GamepadEntry(ushort vendorId, ushort productId, string? name, DeviceShape shape,
            bool asusWired = false, bool bluetooth = false, ushort revision = 0,
            IReadOnlyList<string>? chain = null)
        {
            VendorId = vendorId;
            ProductId = productId;
            Name = name;
            Shape = shape;
            AsusWired = asusWired;
            Bluetooth = bluetooth;
            Revision = revision;
            Chain = chain ?? Array.Empty<string>();
        }

        public ushort VendorId { get; }
        public ushort ProductId { get; }
        public string? Name { get; }
        public DeviceShape Shape { get; }
        public bool AsusWired { get; }
        public bool Bluetooth { get; }

        // bcdDevice, the number the USB descriptor itself calls the firmware revision. Zero means
        // the descriptor left it out, which is not the same thing as firmware version 0.
        public ushort Revision { get; }

        // The device node and every parent above it, innermost first. The vendor driver, the
        // serial number and the REV_ token live further up than the interface HID exposes.
        public IReadOnlyList<string> Chain { get; }
    }

    internal static class HidGamepads
    {
        private static readonly Guid HidInterface = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");

        // HidP_GetCaps answers HIDP_STATUS_SUCCESS, not zero.
        private const int HidpSuccess = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData
        {
            public uint Size;
            public Guid ClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Caps
        {
            // HIDP_CAPS really puts Usage first and UsagePage second; reading them the other way
            // round silently turns a mouse collection into a gamepad.
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;

            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Attributes
        {
            public uint Size;
            public ushort VendorId;
            public ushort ProductId;
            public ushort VersionNumber;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref InterfaceData data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref InterfaceData data, IntPtr detail, uint size, out uint required, IntPtr info);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        // Win32 BOOLEAN is one byte; marshalling it as a 4-byte BOOL lets the undefined high
        // bytes of RAX turn a failed call into a false success.
        [DllImport("hid.dll")]
        private static extern byte HidD_GetAttributes(IntPtr handle, ref Attributes attributes);

        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        private static extern byte HidD_GetProductString(IntPtr handle, StringBuilder buffer, int size);

        [DllImport("hid.dll")]
        private static extern byte HidD_GetPreparsedData(IntPtr handle, out IntPtr data);

        [DllImport("hid.dll")]
        private static extern byte HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr data, ref Caps caps);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Parent(out uint parent, uint devInst, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_IDW(uint devInst, StringBuilder buffer, uint length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

        // Raw buffer on purpose: the answer is one MULTI_SZ, and marshalling it into a string stops
        // at the first NUL — which silently kept only the first device and nothing else.
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_ListW(string filter, IntPtr buffer, uint length, uint flags);

        public static List<GamepadEntry> Read()
        {
            // The USB parent of each composite device, refreshed with the HID pass: a peripheral's
            // own collection can be retired for a while (the HID driver reloads it, and a call is
            // when that happens) while the hardware never leaves the machine.
            _usb = UsbPairs();

            var pads = new List<GamepadEntry>();
            Guid guid = HidInterface;
            IntPtr set = SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                return pads;
            }

            try
            {
                var data = new InterfaceData { Size = (uint)Marshal.SizeOf(typeof(InterfaceData)) };
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
                {
                    GamepadEntry? pad = ReadInterface(set, ref data);
                    if (pad != null)
                    {
                        pads.Add(pad);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }

            // Recorded on every pass: the pairs still on the bus are what a later check compares a
            // silent device against, to tell sleep from a real unplug.
            var links = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GamepadEntry entry in pads)
            {
                links.Add(Pair(entry.VendorId, entry.ProductId));
            }

            _links = links;
            return pads;
        }

        public static string Pair(ushort vendorId, ushort productId) =>
            $"{vendorId:X4}:{productId:X4}";

        // Replaced wholesale rather than mutated, so a reader never sees a half-written pass.
        private static IReadOnlyCollection<string> _links = Array.Empty<string>();
        private static HashSet<string> _usb = new(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyCollection<string> Links => _links;

        public static bool OnBus(string? pair) => pair != null && _links.Contains(pair);

        // The composite device itself, not one of its functions. A USB mic whose HID collection is
        // being reloaded is still plugged in, and this is the pair that says so.
        public static bool OnUsb(string? pair) => pair != null && _usb.Contains(pair);

        private static HashSet<string> UsbPairs()
        {
            var pairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const uint present = 0x100;
            const uint byEnumerator = 0x1;
            try
            {
                if (CM_Get_Device_ID_List_SizeW(out uint size, "USB", present | byEnumerator) != 0 || size == 0)
                {
                    return pairs;
                }

                IntPtr buffer = Marshal.AllocHGlobal((int)size * 2);
                string ids;
                try
                {
                    if (CM_Get_Device_ID_ListW("USB", buffer, size, present | byEnumerator) != 0)
                    {
                        return pairs;
                    }

                    ids = Marshal.PtrToStringUni(buffer, (int)size) ?? string.Empty;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }

                foreach (string id in ids.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    int vid = id.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
                    int pid = id.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
                    if (vid >= 0 && pid >= 0 && id.Length >= pid + 8)
                    {
                        pairs.Add(id.Substring(vid + 4, 4) + ":" + id.Substring(pid + 4, 4));
                    }
                }
            }
            catch
            {
            }

            return pairs;
        }

        private static GamepadEntry? ReadInterface(IntPtr set, ref InterfaceData data)
        {
            SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out uint required, IntPtr.Zero);
            if (required == 0)
            {
                return null;
            }

            IntPtr detail = Marshal.AllocHGlobal((int)required);
            string? path;
            try
            {
                Marshal.WriteInt32(detail, 0, 8);
                if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, required, out _, IntPtr.Zero))
                {
                    return null;
                }

                path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
            }
            finally
            {
                Marshal.FreeHGlobal(detail);
            }

            if (path == null)
            {
                return null;
            }

            IntPtr handle = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1) || handle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                if (HidD_GetPreparsedData(handle, out IntPtr preparsed) == 0)
                {
                    return null;
                }

                var caps = new Caps { Reserved = new ushort[17] };
                try
                {
                    if (HidP_GetCaps(preparsed, ref caps) != HidpSuccess)
                    {
                        return null;
                    }
                }
                finally
                {
                    HidD_FreePreparsedData(preparsed);
                }

                DeviceShape shape = ShapeOf(caps.UsagePage, caps.Usage);
                if (shape == DeviceShape.Other)
                {
                    return null;
                }

                var attributes = new Attributes { Size = (uint)Marshal.SizeOf(typeof(Attributes)) };
                HidD_GetAttributes(handle, ref attributes);

                var text = new StringBuilder(256);
                // The size is the buffer's own length: telling HID the buffer is bigger than it is
                // lets the driver write past it, and the heap's reaction is impossible to predict.
                string? name = HidD_GetProductString(handle, text, text.Capacity) != 0 ? Clean(text.ToString()) : null;
                string? busName = AsusBusName(path, out bool asusWired);
                return new GamepadEntry(attributes.VendorId, attributes.ProductId, busName ?? name, shape,
                    asusWired, IsBluetooth(path), attributes.VersionNumber, Chain(Locate(path)));
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        // Top-level collections name themselves: generic desktop carries mouse, keyboard and
        // gamepad, the simulation page wheels and sticks, the game-controls page 3D controllers,
        // pinball boxes and guns, and Telephony 0x05 is a headset — what a USB microphone is.
        private static DeviceShape ShapeOf(ushort usagePage, ushort usage)
        {
            if (usagePage == 0x01)
            {
                return usage switch
                {
                    0x02 => DeviceShape.Mouse,
                    0x04 or 0x05 => DeviceShape.Gamepad,
                    0x06 => DeviceShape.Keyboard,
                    _ => DeviceShape.Other,
                };
            }

            if (usagePage == 0x02 && (usage == 0x01 || usage == 0x02))
            {
                return DeviceShape.Gamepad;
            }

            if (usagePage == 0x05 && (usage == 0x01 || usage == 0x02 || usage == 0x03))
            {
                return DeviceShape.Gamepad;
            }

            if (usagePage == 0x0B && usage == 0x05)
            {
                return DeviceShape.Headset;
            }

            return DeviceShape.Other;
        }

        // \\?\HID#vid_…&pid_…\instance->{guid} becomes the devnode id cfgmgr32 understands.
        private static uint Locate(string interfacePath)
        {
            string id = interfacePath.Substring(4).Replace('#', '\\');
            int brace = id.IndexOf('{');
            if (brace > 0)
            {
                id = id.Substring(0, brace - 1);
            }

            if (CM_Locate_DevNodeW(out uint node, id, 0) != 0)
            {
                return 0;
            }

            return node;
        }

        // Everything worth knowing about a peripheral — the vendor driver package, the serial
        // number, the REV_ firmware token — hangs off a node above the interface HID reports on,
        // so the whole parent chain is collected while the devnode is still at hand.
        private static IReadOnlyList<string> Chain(uint node)
        {
            var ids = new List<string>();
            var buffer = new StringBuilder(512);
            for (int hop = 0; hop < 6 && node != 0; hop++)
            {
                buffer.Clear();
                if (CM_Get_Device_IDW(node, buffer, 512, 0) != 0)
                {
                    break;
                }

                string id = buffer.ToString();
                if (id.Length > 0 && !ids.Contains(id, StringComparer.OrdinalIgnoreCase))
                {
                    ids.Add(id);
                }

                if (CM_Get_Parent(out node, node, 0) != 0)
                {
                    break;
                }
            }

            return ids;
        }

        private static bool IsBluetooth(string interfacePath)
        {
            uint node = Locate(interfacePath);
            var buffer = new StringBuilder(512);
            for (int hop = 0; hop < 5 && node != 0; hop++)
            {
                buffer.Clear();
                if (CM_Get_Device_IDW(node, buffer, 512, 0) != 0)
                {
                    return false;
                }

                string id = buffer.ToString();
                if (id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (id.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (CM_Get_Parent(out node, node, 0) != 0)
                {
                    return false;
                }
            }

            return false;
        }

        // Wired, the Raikiri Pro wears Microsoft's Xbox PID (045E:02FF) and a generic Xbox product
        // string; only its USB parent (0B05:1ABB) still says what the hardware really is.
        private static string? AsusBusName(string interfacePath, out bool wired)
        {
            wired = false;
            uint node = Locate(interfacePath);
            if (node == 0)
            {
                return null;
            }

            var buffer = new StringBuilder(512);
            for (int hop = 0; hop < 4; hop++)
            {
                if (CM_Get_Parent(out node, node, 0) != 0)
                {
                    return null;
                }

                buffer.Clear();
                if (CM_Get_Device_IDW(node, buffer, 512, 0) != 0)
                {
                    return null;
                }

                string parent = buffer.ToString();
                if (parent.Contains("VID_0B05&PID_1ABB", StringComparison.OrdinalIgnoreCase))
                {
                    wired = true;
                    return "ROG RAIKIRI PRO";
                }

                if (parent.Contains("VID_0B05&PID_1A3C", StringComparison.OrdinalIgnoreCase))
                {
                    return "ROG RAIKIRI PRO";
                }
            }

            return null;
        }

        private static string? Clean(string product)
        {
            string text = product.Trim();
            const string prefix = "Controller (";
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.EndsWith(")", StringComparison.Ordinal))
            {
                text = text.Substring(prefix.Length, text.Length - prefix.Length - 1).Trim();
            }

            if (text.Length == 0 || text.Equals("Controller", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return text;
        }
    }

    // What Windows recorded about the hardware behind a name this app already shows: the firmware
    // revision spelled out in the bus hardware ID and the driver package installed for it. Every
    // number here was written into the registry by the device itself, so a device that reports
    // nothing gets a blank rather than a guess.
    internal sealed record DeviceIdentity
    {
        public string Name { get; init; } = string.Empty;

        public ushort VendorId { get; init; }

        public ushort ProductId { get; init; }

        public bool Bluetooth { get; init; }

        // The bus node Windows hangs the vendor driver on, e.g. USB\VID_0B05&PID_1A3C\5&…
        public string? BusId { get; init; }

        // Firmware revision as the USB descriptor states it — bcdDevice, the same four hex digits
        // the hardware ID spells out as REV_xxxx. Null when the descriptor leaves it out.
        public string? Firmware { get; init; }

        public string? DriverVersion { get; init; }

        public string? DriverDate { get; init; }

        public string? InfPath { get; init; }

        public string? ClassName { get; init; }

        public string VidPid => $"{VendorId:X4}:{ProductId:X4}";
    }

    internal static class DeviceIdentities
    {
        private const string EnumRoot = @"SYSTEM\CurrentControlSet\Enum";
        private const string ClassRoot = @"SYSTEM\CurrentControlSet\Control\Class";

        // Two minutes: the dialog shows this while he is looking at it, and a driver package does
        // not change under a running device. A fresh device appears at the next expiry.
        private const int LiveSeconds = 120;

        private static readonly Dictionary<string, DeviceIdentity> _byName =
            new Dictionary<string, DeviceIdentity>(StringComparer.OrdinalIgnoreCase);

        // A row whose Windows name is not the node's own name — a disk loses its "USB Device"
        // tail, a hub carries its controller pair in the label — is found by the bus pair instead.
        private static readonly Dictionary<string, DeviceIdentity> _byBus =
            new Dictionary<string, DeviceIdentity>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _gate = new object();
        private static DateTime _readAt = DateTime.MinValue;

        public static DeviceIdentity? For(string name, string? bus = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            lock (_gate)
            {
                Scan();
                if (_byName.TryGetValue(name, out DeviceIdentity? found))
                {
                    // A disk node carries no vendor id of its own; the bus node that carries it
                    // does, and that is the pair the row and the catalog are keyed by.
                    return found.VendorId == 0 && bus != null && _byBus.TryGetValue(bus, out DeviceIdentity? carrier)
                        ? found with { VendorId = carrier.VendorId, ProductId = carrier.ProductId }
                        : found;
                }

                return bus != null && _byBus.TryGetValue(bus, out DeviceIdentity? carried) ? carried : null;
            }
        }

        private static void Scan()
        {
            if (_byName.Count > 0 && (DateTime.UtcNow - _readAt).TotalSeconds < LiveSeconds)
            {
                return;
            }

            _readAt = DateTime.UtcNow;
            var next = new Dictionary<string, DeviceIdentity>(StringComparer.OrdinalIgnoreCase);
            var nextBus = new Dictionary<string, DeviceIdentity>(StringComparer.OrdinalIgnoreCase);

            foreach (GamepadEntry entry in HidGamepads.Read())
            {
                // A second interface of the same hardware (a pad answers as gamepad and as a
                // vendor collection) would otherwise replace the first reading with its own.
                if (entry.Name == null || entry.VendorId == 0 || next.ContainsKey(entry.Name))
                {
                    continue;
                }

                DeviceIdentity described = Describe(entry);
                next[entry.Name] = described;
                string pair = $"{entry.VendorId:X4}:{entry.ProductId:X4}";
                if (!nextBus.ContainsKey(pair))
                {
                    nextBus[pair] = described;
                }
            }

            AddNodes(next, nextBus);

            _byName.Clear();
            foreach (var pair in next)
            {
                _byName[pair.Key] = pair.Value;
            }

            _byBus.Clear();
            foreach (var pair in nextBus)
            {
                _byBus[pair.Key] = pair.Value;
            }
        }

        // Everything else Windows hangs on the USB bus — disks, cameras, scanners, hubs — is a
        // devnode of its own, and the driver package that serves it is what the registry records.
        // The names read here are the same names the scanners above give their rows, so a row is
        // matched by what Windows called it; the pair is there for rows that rename themselves.
        // Disks are also read from their own class, since an internal SATA or NVMe disk is not on
        // the USB bus at all and still has a driver package Windows can name.
        private static void AddNodes(Dictionary<string, DeviceIdentity> next, Dictionary<string, DeviceIdentity> buses)
        {
            IntPtr usb = SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, 0x02 | 0x04);
            if (usb != IntPtr.Zero && usb != new IntPtr(-1))
            {
                try
                {
                    Collect(usb, next, buses);
                }
                catch
                {
                }
                finally
                {
                    SetupDiDestroyDeviceInfoList(usb);
                }
            }

            var disks = new Guid("4d36e967-e325-11ce-bfc1-08002be10318");
            IntPtr set = SetupDiGetClassDevsW(ref disks, IntPtr.Zero, IntPtr.Zero, 0x02);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                return;
            }

            try
            {
                Collect(set, next, buses);
            }
            catch
            {
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        private static void Collect(IntPtr set, Dictionary<string, DeviceIdentity> next, Dictionary<string, DeviceIdentity> buses)
        {
            for (uint i = 0; ; i++)
            {
                var info = new SpDeviceInfo { Size = (uint)Marshal.SizeOf<SpDeviceInfo>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref info))
                {
                    break;
                }

                var id = new StringBuilder(512);
                if (!SetupDiGetDeviceInstanceIdW(set, ref info, id, (uint)id.Capacity, out _))
                {
                    continue;
                }

                string instance = id.ToString();
                (ushort vendor, ushort product) = Ids(instance);

                string name = Property(set, ref info, 0x0C);
                if (name.Length == 0)
                {
                    name = Property(set, ref info, 0x00);
                }

                name = name.Trim();
                if (name.Length == 0)
                {
                    continue;
                }

                DeviceIdentity identity = WithDriver(new DeviceIdentity
                {
                    Name = name,
                    VendorId = vendor,
                    ProductId = product,
                    BusId = instance,
                    Firmware = Revision(instance),
                });

                if (!next.ContainsKey(name))
                {
                    next[name] = identity;
                }

                string bare = Bare(name);
                if (!string.Equals(bare, name, StringComparison.OrdinalIgnoreCase) && !next.ContainsKey(bare))
                {
                    next[bare] = identity;
                }

                // A hub's row is "USB Hub VID:PID", since Windows calls every one of them
                // "Generic USB Hub"; the row is matched by that label before the pair below.
                if (name.StartsWith("Generic ", StringComparison.OrdinalIgnoreCase))
                {
                    string label = name.Substring(8) + " " + $"{vendor:X4}:{product:X4}";
                    if (!next.ContainsKey(label))
                    {
                        next[label] = identity;
                    }
                }

                if (vendor == 0 || product == 0)
                {
                    continue;
                }

                string pair = $"{vendor:X4}:{product:X4}";
                if (!buses.ContainsKey(pair))
                {
                    buses[pair] = identity;
                }
            }
        }

        // The name the disk row keeps: what Windows shows minus the tails that describe the
        // connection, with the doubled space one disk's maker left in it collapsed.
        private static string Bare(string name)
        {
            string text = name.Trim();
            foreach (string tail in new[] { " USB Device", " SCSI Disk Device" })
            {
                if (text.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                {
                    text = text.Substring(0, text.Length - tail.Length);
                }
            }

            while (text.Contains("  "))
            {
                text = text.Replace("  ", " ");
            }

            return text.Trim();
        }

        private static (ushort Vendor, ushort Product) Ids(string instance)
        {
            int v = instance.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
            int p = instance.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
            if (v < 0 || p < 0 || instance.Length < v + 8 || instance.Length < p + 8)
            {
                return ((ushort)0, (ushort)0);
            }

            return ushort.TryParse(instance.Substring(v + 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort vendor)
                && ushort.TryParse(instance.Substring(p + 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort product)
                ? (vendor, product)
                : ((ushort)0, (ushort)0);
        }

        private static DeviceIdentity Describe(GamepadEntry entry)
        {
            string? bus = BusInstance(entry.Chain);

            // bcdDevice is what the descriptor itself answers with; the REV_ token written into the
            // instance path and the hardware ID is the same four digits spelled out for the installer.
            string? firmware = entry.Revision == 0 ? null : entry.Revision.ToString("X4");
            if (firmware == null)
            {
                firmware = Revision(entry.Chain);
            }

            return WithDriver(new DeviceIdentity
            {
                Name = entry.Name!,
                VendorId = entry.VendorId,
                ProductId = entry.ProductId,
                Bluetooth = entry.Bluetooth,
                BusId = bus,
                Firmware = firmware,
            });
        }

        // The driver package serving the node, read from the class key the node's own Driver value
        // points at; the firmware token is taken from the hardware ids when the descriptor had none.
        private static DeviceIdentity WithDriver(DeviceIdentity info)
        {
            string? bus = info.BusId;
            if (bus == null)
            {
                return info;
            }

            string? firmware = info.Firmware;
            try
            {
                using var device = Registry.LocalMachine.OpenSubKey(EnumRoot + "\\" + bus);
                if (device == null)
                {
                    return info;
                }

                if (firmware == null)
                {
                    firmware = Revision(device.GetValue("HardwareIDs")) ?? Revision(device.GetValue("HardwareID"));
                }

                string driverKey = device.GetValue("Driver") as string ?? string.Empty;
                int split = driverKey.IndexOf('\\', StringComparison.Ordinal);
                if (split <= 0)
                {
                    return info with { Firmware = firmware };
                }

                string classGuid = driverKey.Substring(0, split);
                using var installed = Registry.LocalMachine.OpenSubKey(
                    ClassRoot + "\\" + classGuid + driverKey.Substring(split));
                using var folder = Registry.LocalMachine.OpenSubKey(ClassRoot + "\\" + classGuid);
                return info with
                {
                    Firmware = firmware,
                    DriverVersion = Text(installed, "DriverVersion"),
                    DriverDate = Date(installed),
                    InfPath = Text(installed, "InfPath"),
                    ClassName = Text(folder, "Class"),
                };
            }
            catch
            {
                return info with { Firmware = firmware };
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SpDeviceInfo
        {
            public uint Size;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string? enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SpDeviceInfo info);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SpDeviceInfo info, StringBuilder id, uint size, out uint required);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref SpDeviceInfo info, uint property, out uint type, byte[] buffer, uint size, out uint required);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        private static string Property(IntPtr set, ref SpDeviceInfo info, uint property)
        {
            var buffer = new byte[1024];
            if (!SetupDiGetDeviceRegistryPropertyW(set, ref info, property, out _, buffer, (uint)buffer.Length, out uint got) || got < 2)
            {
                return string.Empty;
            }

            return Encoding.Unicode.GetString(buffer, 0, (int)got).TrimEnd('\0');
        }

        // The HID node repeats its parent's vendor and product ids but not the firmware revision,
        // and the root hub carries neither, so the bus node is the one that starts with a bus
        // class name rather than HID.
        private static string? BusInstance(IReadOnlyList<string> chain)
        {
            foreach (string id in chain)
            {
                if (id.StartsWith("USB", StringComparison.OrdinalIgnoreCase)
                    || id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                    || id.StartsWith("Bluetooth", StringComparison.OrdinalIgnoreCase)
                    || id.StartsWith("I2C", StringComparison.OrdinalIgnoreCase)
                    || id.StartsWith("HDC", StringComparison.OrdinalIgnoreCase))
                {
                    return id;
                }
            }

            return chain.Count > 0 ? chain[0] : null;
        }

        private static string? Revision(IEnumerable<string> ids)
        {
            foreach (string id in ids)
            {
                int at = id.IndexOf("REV_", StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                {
                    continue;
                }

                // Only the hex run that follows the marker is the revision; what comes after it is
                // the path separator. Four digits is the shape of a bcdDevice, but a machine that
                // recorded a shorter run is shown the run it recorded, never the padding.
                var digits = new StringBuilder();
                for (int i = at + 4; i < id.Length && digits.Length < 4 && Uri.IsHexDigit(id[i]); i++)
                {
                    digits.Append(char.ToUpperInvariant(id[i]));
                }

                if (digits.Length > 0)
                {
                    return digits.ToString();
                }
            }

            return null;
        }

        // The firmware token is filed under HardwareIDs on some packages, under the singular
        // HardwareID on others, and in the instance path of the node itself on a third group —
        // every shape is read because which one is present depends on who wrote the INF.
        private static string? Revision(object? raw) => raw switch
        {
            IEnumerable<string> many => Revision(many),
            string one => Revision(new[] { one }),
            _ => null,
        };

        private static string? Text(RegistryKey? key, string name)
        {
            try
            {
                return key?.GetValue(name) as string;
            }
            catch
            {
                return null;
            }
        }

        // Windows stores the driver date as text in whatever short-date shape the machine that
        // staged the package was using — "11-8-2026" is November the eighth on this one, and no
        // parser can promise that about every machine. So the text is shown exactly as recorded,
        // and only the binary form, which is an unambiguous filetime, is turned into a date.
        private static string? Date(RegistryKey? key)
        {
            object? raw = null;
            try
            {
                raw = key?.GetValue("DriverDate");
            }
            catch
            {
                return null;
            }

            long? ticks = raw switch
            {
                byte[] bytes when bytes.Length >= 8 => BitConverter.ToInt64(bytes, 0),
                long value => value,
                _ => null,
            };
            if (ticks is long stamp && stamp > 0)
            {
                try
                {
                    return DateTime.FromFileTime(stamp).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                catch
                {
                    return null;
                }
            }

            string? text = (raw as string)?.Trim();

            // The installer writes the text form as M-d-yyyy. The same day is put in the order the
            // binary form already uses, because a bare digit run reorders itself in an Arabic line.
            return DateTime.TryParseExact(
                text, "M-d-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day)
                ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : text;
        }
    }

    // Windows Update is asked, on a background thread, whether it has a driver package for this
    // machine right now. The answer reported is only ever what the Windows Update Agent says: a
    // search that returns nothing is shown as nothing, and a search that fails is shown as failed.
    // Nothing here downloads, installs, or asks for elevation — that is Windows' decision to make,
    // and the button next to this read-out hands him straight to the page where he makes it.
    internal static class WindowsUpdate
    {
        internal enum Status { Idle, Running, Failed, Empty, Offered, Unrelated }

        internal readonly record struct Result(Status Kind, int Count, string? Title, string? Error);

        // The Agent takes its time: fifteen to forty-five seconds on a real machine, measured. A
        // second call while one is running is refused rather than queued, so two dialogs cannot
        // pile searches up.
        private static int _running;

        public static bool IsBusy => Volatile.Read(ref _running) != 0;

        // done runs on the calling thread's context: the caller is expected to marshal.
        public static void Begin(Func<Result> work, Action<Result> done)
        {
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            {
                done(new Result(Status.Running, 0, null, null));
                return;
            }

            var thread = new Thread(() =>
            {
                Result result;
                try
                {
                    result = work();
                }
                catch (Exception error)
                {
                    result = new Result(Status.Failed, 0, null, Com.Why(error));
                }

                Interlocked.Exchange(ref _running, 0);
                done(result);
            })
            {
                IsBackground = true,
                Name = "ControllerBattery.WindowsUpdate",
            };

            // The Agent's COM object lives in its own apartment; a thread pool worker would be
            // rejected by it, so this search gets a thread of its own.
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public static Result Search(DeviceIdentity? identity)
        {
            try
            {
                Type? session = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (session == null)
                {
                    return new Result(Status.Failed, 0, null, "Microsoft.Update.Session");
                }

                object searcher = Com.Call(Activator.CreateInstance(session)!, "CreateUpdateSearcher");
                object found = Com.Call(searcher, "Search", "IsInstalled=0 and Type='Driver'");
                object updates = Com.Get(found, "Updates");
                int count = Com.Number(updates, "Count");
                if (count == 0)
                {
                    return new Result(Status.Empty, 0, null, null);
                }

                // The driver details a search result carries are not reachable through late
                // binding, so the title is what the comparison has to work from — and a title that
                // does not name this device is reported as such instead of being called a match.
                string? match = null;
                for (int i = 0; i < count && match == null; i++)
                {
                    object update = Com.Call(updates, "Item", i);
                    string title = Com.Text(update, "Title");
                    if (Names(title, identity))
                    {
                        match = title;
                    }
                }

                return new Result(match == null ? Status.Unrelated : Status.Offered,
                    count, match, null);
            }
            catch (Exception error)
            {
                return new Result(Status.Failed, 0, null, Com.Why(error));
            }
        }

        private static bool Names(string title, DeviceIdentity? identity)
        {
            if (identity == null || title.Length == 0)
            {
                return false;
            }

            if (title.Contains($"VID_{identity.VendorId:X4}", StringComparison.OrdinalIgnoreCase)
                || title.Contains($"PID_{identity.ProductId:X4}", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (string word in identity.Name.Split(new[] { ' ', '-', '/', '(', ')' },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                // Short words name several devices at once; a title that repeats one of the long
                // ones is the same hardware being talked about.
                if (word.Length >= 4 && title.Contains(word, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The vendor's own updater is a Windows app rather than an executable at a known path, so it is
    // opened by its application id through the Apps folder. Before a button promises to open one,
    // that folder is read to check the app is actually installed on this machine — a button that
    // silently does nothing is worse than no button.
    internal static class Launcher
    {
        private static readonly Dictionary<string, string> _apps =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _gate = new object();
        private static DateTime _readAt = DateTime.MinValue;
        private static bool _read;
        private static bool _reading;
        private static bool _ready;

        // Warmed away from the dialog: the Apps folder holds every app on the machine and the first
        // read costs a second or so that the user should not have to wait inside a click.
        public static void Warm()
        {
            lock (_gate)
            {
                if (_reading)
                {
                    return;
                }

                _reading = true;
            }

            var thread = new Thread(() =>
            {
                lock (_gate)
                {
                    Read();
                    _reading = false;
                }
            })
            {
                IsBackground = true,
                Name = "ControllerBattery.Launcher",
            };
            thread.Start();
        }

        // Not every maker's app is packaged, and not every desktop one leaves a Start-menu entry:
        // SetPoint registers neither, so the place its own installer writes is asked directly.
        private static readonly Dictionary<string, string[]> Desktop =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Logitech.SetPoint"] = new[]
                {
                    @"Logitech\SetPointP\SetPoint.exe",
                    @"Logitech\SetPoint\SetPoint.exe",
                },
            };

        private static string? DesktopExe(string id)
        {
            if (!Desktop.TryGetValue(id, out string[]? tails))
            {
                return null;
            }

            foreach (string root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            })
            {
                foreach (string tail in tails)
                {
                    string file = Path.Combine(root, tail);
                    if (File.Exists(file))
                    {
                        return file;
                    }
                }
            }

            return null;
        }

        // Before the folder has been read the answer is unknown, and unknown is reported as
        // installed: a button that does not appear until a background read finished is a button
        // that appears to be missing from the app.
        public static bool Installed(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            if (DesktopExe(id) != null)
            {
                return true;
            }

            lock (_gate)
            {
                if (!_ready)
                {
                    Warm();
                    return true;
                }

                // The folder spells each entry as shell:AppsFolder\<id>!<class>, so a catalog entry
                // that names only the package family still matches.
                return _apps.Keys.Any(key => key.Contains(id, StringComparison.OrdinalIgnoreCase))
                    || _apps.Values.Any(name => string.Equals(name, id, StringComparison.OrdinalIgnoreCase));
            }
        }

        public static bool Open(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            if (DesktopExe(id) is string desktop)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(desktop) { UseShellExecute = true });
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            try
            {
                // The shell only opens a packaged app by its full family name and entry point
                // (B9ECED6F.ArmouryCrate_qmba6cd70vzyy!App), while the catalog carries the short
                // family prefix, so resolve the exact key the folder reported when it is known.
                string target = id;
                lock (_gate)
                {
                    string? full = _apps.Keys
                        .FirstOrDefault(key => key.Contains(id, StringComparison.OrdinalIgnoreCase));
                    if (full != null)
                    {
                        target = full;
                    }
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + target,
                    UseShellExecute = true,
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void Read()
        {
            if (_read && (DateTime.UtcNow - _readAt).TotalSeconds < 300)
            {
                return;
            }

            _read = true;
            _readAt = DateTime.UtcNow;
            _apps.Clear();
            try
            {
                Type? shell = Type.GetTypeFromProgID("Shell.Application");
                if (shell == null)
                {
                    return;
                }

                object folder = Com.Call(Activator.CreateInstance(shell)!, "NameSpace", "shell:AppsFolder");
                object items = Com.Call(folder, "Items");

                // Walked as an enumerator rather than by index: the folder holds every app on the
                // machine, and one COM round trip per item by number takes seconds.
                int count = 0;
                foreach (object item in (System.Collections.IEnumerable)items)
                {
                    string path = Com.Text(item, "Path");
                    if (path.Length > 0)
                    {
                        _apps.TryAdd(path, Com.Text(item, "Name"));
                        count++;
                    }
                }

                _ready = count > 0;
            }
            catch
            {
                // An Apps folder that cannot be read says nothing about what is installed, so the
                // next caller is sent through the same read again instead of a cached emptiness.
                _read = false;
                _ready = false;
            }
        }
    }

    // Late-bound COM calls, the way the Windows Update Agent and the shell are reached from a
    // project that cannot take a COM reference: .NET Core's MSBuild refuses ResolveComReference.
    internal static class Com
    {
        public static object Get(object target, string name, params object[] args) =>
            target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, args)!;

        public static object Call(object target, string name, params object[] args) =>
            target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args)!;

        public static string Text(object target, string name) =>
            Get(target, name) as string ?? string.Empty;

        public static int Number(object target, string name)
        {
            object? value = null;
            try
            {
                value = Get(target, name);
            }
            catch
            {
                return 0;
            }

            try
            {
                return value is IConvertible convertible ? Convert.ToInt32(convertible) : 0;
            }
            catch
            {
                return 0;
            }
        }

        // Reflection wraps whatever the COM server threw, and "Exception has been thrown by the
        // target of an invocation" tells the user nothing; the sentence underneath is the one that
        // names the member or the denial.
        public static string Why(Exception error) =>
            error is TargetInvocationException { InnerException: Exception inner } ? inner.Message : error.Message;
    }

    // The official pages for hardware this app can name. Every address here was opened from this
    // machine and answered 200 on 2026-11-14. Where a product page could not be confirmed the entry
    // points at the maker's own support front page instead, because a wrong link is worse than a
    // general one and a guessed one is not offered at all.
    internal static class DeviceCatalog
    {
        internal sealed record Entry(
            string Brand,
            string? Site,
            string? Product,
            string? Support,
            string? Updater,
            string? UpdaterName,
            string? Picture = null,
            bool NoPicture = false)
        {
            // The page to take a picture from. Usually the product page, but a page can be the
            // right link and still carry no photograph (a comparison article), so an entry may
            // name a separate page for the picture alone. A maker's front page is deliberately
            // left out: it carries a logo, and a logo reads as a photograph of the product. A
            // support hub shared by every model of a maker is such a page too, and NoPicture
            // keeps the automatic picture away from it while the link itself is still offered.
            public string? ImagePage => NoPicture ? null : Picture ?? Product ?? Support;
        }

        // The maker behind a vendor id, and the two ways its own site can be asked about a model
        // this app has never heard of. HelpCenter is an article search that answers without a key
        // and Sitemap is the list of pages the maker publishes; both were read from this machine on
        // 2026-11-14. A maker with neither is left with only its front page, because nothing here
        // is allowed to invent an address.
        internal sealed record Maker(
            string Name,
            string Site,
            string? HelpCenter,
            string? Sitemap,
            string? Updater,
            string? UpdaterName);

        private static readonly Dictionary<string, Maker> Makers =
            new Dictionary<string, Maker>(StringComparer.OrdinalIgnoreCase)
            {
                ["046D"] = new Maker("Logitech", "https://www.logitech.com", "https://support.logi.com",
                    "https://www.logitech.com/sitemap.xml", "Logi.OptionsPlus.App", "Logi Options+"),
                ["1038"] = new Maker("SteelSeries", "https://steelseries.com",
                    "https://support.steelseries.com", null, null, null),
                ["1532"] = new Maker("Razer", "https://www.razer.com", null, null, null, null),
                ["0B05"] = new Maker("ASUS", "https://rog.asus.com", null, null,
                    "B9ECED6F.ArmouryCrate", "Armoury Crate"),
                ["045E"] = new Maker("Microsoft", "https://www.xbox.com", null, null,
                    "Microsoft.XboxDevices", "Xbox Accessories"),
                ["0413"] = new Maker("Microsoft", "https://www.xbox.com", null, null,
                    "Microsoft.XboxDevices", "Xbox Accessories"),
                ["054C"] = new Maker("Sony", "https://www.playstation.com", null, null, null, null),
                ["1B1C"] = new Maker("Corsair", "https://www.corsair.com", null, null, null, null),
                ["0951"] = new Maker("HyperX", "https://www.hyperx.com", null, null, null, null),
                ["2DC8"] = new Maker("8BitDo", "https://www.8bitdo.com", null, null, null, null),
            };

        private static readonly Maker Logi = Makers["046D"];
        private static readonly Maker Rog = Makers["0B05"];
        private static readonly Maker Xbox = Makers["045E"];
        private static readonly Maker Razer = Makers["1532"];

        // Disk and flash makers have no updater this app can open and no page it has read on this
        // machine, so only the addresses checked by hand are offered: the support hub where one
        // exists, and the maker's front page. No model page is claimed for a model it never named.
        private static readonly Maker Hp = new Maker("HP", "https://www.hp.com", null, null, null, null);
        private static readonly Maker Seagate = new Maker("Seagate", "https://www.seagate.com",
            null, null, null, null);
        private static readonly Maker Western = new Maker("Western Digital", "https://www.westerndigital.com",
            null, null, null, null);
        private static readonly Maker Transcend = new Maker("Transcend", "https://www.transcend-info.com",
            null, null, null, null);
        private static readonly Maker Lexar = new Maker("Lexar", "https://www.lexar.com", null, null, null, null);
        private static readonly Maker Adata = new Maker("ADATA", "https://www.adata.com", null, null, null, null);
        private static readonly Maker Xpg = new Maker("XPG", "https://www.xpg.com", null, null, null, null);

        private static Entry Of(Maker maker, string? product, string? support) =>
            new(maker.Name, maker.Site, product, support, maker.Updater, maker.UpdaterName);

        private static Entry Of(Maker maker, string? product, string? support, string picture) =>
            new(maker.Name, maker.Site, product, support, maker.Updater, maker.UpdaterName, picture);

        // A model can want a different app than its maker's current one: the K400 predates Logi
        // Options+, and Logitech's own page for it names SetPoint.
        private static Entry Of(Maker maker, string? product, string? support, string updater, string updaterName) =>
            new(maker.Name, maker.Site, product, support, updater, updaterName);

        // A page that belongs to the maker but not to one model: offered as the link, never read
        // for a picture, because a hub shared by a whole catalogue carries the catalogue's art.
        private static Entry LinksOnly(Maker maker, string? site, string? support) =>
            new(maker.Name, site ?? maker.Site, null, support, maker.Updater, maker.UpdaterName, null, true);

        private static readonly Entry SeagateHub = LinksOnly(Seagate, null, "https://www.seagate.com/support/");
        private static readonly Entry WesternHub = LinksOnly(Western, null, "https://support.wdc.com/");

        private static readonly Entry RaikiriPro = Of(Rog,
            "https://rog.asus.com/controllers/rog-raikiri-pro-model/",
            "https://rog.asus.com/controllers/rog-raikiri-pro-model/helpdesk/");

        // The Xbox controller family shares one update page; the individual models are not
        // separated by anything the device reports, so no per-model page is claimed for them.
        private static readonly Entry XboxPad = Of(Xbox,
            "https://www.xbox.com/en-US/accessories/controllers/xbox-wireless-controller",
            "https://support.xbox.com/en-US/help/hardware-network/controller/update-xbox-wireless-controller");

        // The Seiren X was retired: its product address now redirects to the Seiren family page,
        // which is not a page about this microphone, so only the support page is offered.
        private static readonly Entry SeirenX = Of(Razer, null,
            "https://support.razer.com/microphones/razer-seiren-x/");

        private static readonly Dictionary<string, Entry> Devices =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase)
            {
                // The Raikiri Pro answers as ASUS on the dongle and as Microsoft's Xbox PID on the
                // cable, where only its USB parent (1ABB) still says who made it.
                ["0B05:1A3C"] = RaikiriPro,
                ["0B05:1ABB"] = RaikiriPro,

                ["045E:02E6"] = Of(Xbox, XboxPad.Product,
                    "https://support.xbox.com/en-US/help/hardware-network/accessories/xbox-wireless-adapter-for-windows-setup"),

                ["1532:0511"] = SeirenX,

                // The Scanjet 300 is retired and has no product page left, so the official driver
                // page is the only page there is; HP publishes no photograph of it to take.
                ["03F0:1D05"] = Of(Hp, null,
                    "https://support.hp.com/us-en/drivers/hp-scanjet-300-flatbed-scanner/5251703"),
            };

        // What is known about a maker as a whole, used when the exact product id is not in the table:
        // the site and support front page are offered, the model page is not.
        private static readonly Dictionary<string, Entry> Families =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase)
            {
                ["045E"] = XboxPad,
                ["0413"] = XboxPad,
                ["046D"] = Of(Logi, null, "https://www.logitech.com/en-us/support"),
                ["1532"] = Of(Razer, null, "https://support.razer.com/"),
            };

        // A radio slot is not a device Windows can name: a mouse sitting in a Unifying receiver has
        // no devnode, so no vendor id, and the tables above cannot reach it. The name the vendor
        // channel reports is what the maker's own pages are matched against here. A key lists every
        // token that has to be in the name, so the more specific entry wins when two would match.
        private static readonly Dictionary<string, Entry> Models =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase)
            {
                // The HID++ slot answers "M585/M590" for both mice, and the only official page that
                // is true of the name the app actually holds is the one comparing them: a product
                // page for one would be a wrong link for the owner of the other. That article
                // carries no photograph, so the picture is taken from the M585 page instead — the
                // two bodies are the same shape and it is the first model the name lists.
                ["m585,m590"] = Of(Logi, null,
                    "https://support.logi.com/hc/en-us/articles/360023193614-Difference-between-M585-Multi-Device-and-M590-Multi-Device-Silent",
                    "https://www.logitech.com/en-us/shop/p/m585-wireless-mouse"),
                ["m585"] = Of(Logi,
                    "https://www.logitech.com/en-us/shop/p/m585-wireless-mouse",
                    "https://support.logi.com/hc/en-us/articles/360023492673-M585-Multi-Device-Mouse"),
                ["m590"] = Of(Logi,
                    "https://www.logitech.com/en-us/shop/p/m590-silent-wireless-mouse", null),
                ["k400,plus"] = Of(Logi,
                    "https://www.logitech.com/en-us/shop/p/k400-plus-touchpad-keyboard",
                    "https://support.logi.com/hc/en-us/articles/360024322853-Getting-started-Wireless-Touch-Keyboard-K400-Plus"),
                ["k400"] = Of(Logi, null,
                    "https://support.logi.com/hc/en-us/articles/360024789293-Wireless-Touch-Keyboard-K400",
                    "Logitech.SetPoint", "Logitech SetPoint"),
                ["unifying"] = Of(Logi,
                    "https://www.logitech.com/en-us/shop/p/unifying-receiver-usb", null),
                // A pad can reach the app before Windows gives its devnode a vendor id; the name is
                // then all there is, and it is the same name the Xbox family page is written for.
                ["xbox,controller"] = XboxPad,
                ["raikiri,pro"] = RaikiriPro,
                ["seiren,x"] = SeirenX,
                ["scanjet,300"] = Of(Hp, null,
                    "https://support.hp.com/us-en/drivers/hp-scanjet-300-flatbed-scanner/5251703"),

                // Disks and flash drives: the model name is what Windows reports, and the support
                // hub is the page every one of that maker's models shares.
                ["seagate"] = SeagateHub,
                ["wd"] = WesternHub,
                ["transcend"] = LinksOnly(Transcend, null, "https://www.transcend-info.com/Support"),
                ["lexar"] = LinksOnly(Lexar, null, "https://www.lexar.com/support/"),
                ["xpg"] = LinksOnly(Xpg, null, null),
                ["gammix"] = LinksOnly(Xpg, null, null),
                ["adata"] = LinksOnly(Adata, null, null),
            };

        // Words that are in almost every device name, and single letters: they cannot identify a
        // model, so they are dropped before anything is matched or asked.
        private static readonly HashSet<string> Generic =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "usb", "hid", "device", "devices", "wireless", "wired", "bluetooth", "keyboard",
                "mouse", "mice", "controller", "gamepad", "headset", "headphones", "receiver",
                "dongle", "multi", "silent", "touch", "gaming", "and", "with", "for", "the",
                "radio", "trackpad", "input", "standard", "consumer", "composite", "virtual",
                "adapter", "series", "model", "rgb", "led", "pad", "box", "mic", "cam", "hub",
                "dock", "case", "type", "voice", "chat", "game", "games",
            };

        private static readonly char[] Cuts =
        {
            ' ', '/', '\\', '(', ')', ',', '-', '_', '.', ':', ';', '\t', '“', '»',
        };

        public static List<string> Tokens(string? name)
        {
            var found = new List<string>();
            if (string.IsNullOrWhiteSpace(name))
            {
                return found;
            }

            foreach (string word in name.Split(Cuts, StringSplitOptions.RemoveEmptyEntries))
            {
                string token = new string(word.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                if (token.Length == 0 || token.Length > 24 || found.Contains(token))
                {
                    continue;
                }

                // A word only identifies a model if it is unusual: digits make it distinctive at any
                // length, a version word ("Plus") is distinctive even when short, a bare brand word
                // ("logitech") is not a model, and a category word ("mouse") is in every name. Every
                // word of the name is kept, because a dropped one lets a neighbouring model answer:
                // "Arctis Nova Pro" asked without "nova" is happily answered for the older Arctis Pro.
                if (!Variants.Contains(token) && (!token.Any(char.IsDigit) && token.Length < 3
                        || Generic.Contains(token) || BrandWord(token)))
                {
                    continue;
                }

                found.Add(token);
            }

            return found;
        }

        // The words that say which version of a model it is. They are asked for as whole words, so a
        // page about "products" is not read as a page about a "Pro" device.
        private static readonly HashSet<string> Variants =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "pro", "plus", "mini", "ultra", "lite", "max", "v2", "v3", "v4", "gen2", "elite",
            };

        // Whether a page — its title or its address — is about this model: every plain word of the
        // name must appear, and where the name carries a version word at least one of those must
        // appear too. Without that second half "G502 X PLUS" is happily answered with the older G502.
        public static bool Names(string? text, IReadOnlyList<string> tokens)
        {
            if (tokens.Count == 0)
            {
                return false;
            }

            List<string> words = Words(text);
            List<string> versions = tokens.Where(Variants.Contains).ToList();
            return tokens.Where(t => !Variants.Contains(t)).All(t => Says(words, t))
                && (versions.Count == 0 || versions.Any(t => Says(words, t)));
        }

        // How many of the model's words this page carries. A page that spells the whole name out is a
        // better answer than one that only repeats the number, and the answer shown should be the
        // better one.
        public static int Score(string? text, IReadOnlyList<string> tokens)
        {
            List<string> words = Words(text);
            return tokens.Count(t => Says(words, t));
        }

        // A long word may sit inside a longer one the maker writes without a break; a short one has to
        // stand on its own, or "pro" would match half the web.
        private static bool Says(List<string> words, string token) =>
            words.Contains(token, StringComparer.Ordinal)
            || token.Length >= 5 && words.Any(w => w.Contains(token, StringComparison.Ordinal));

        private static List<string> Words(string? text) => text == null
            ? new List<string>()
            : text.Split(Cuts, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant())
                .Where(w => w.Length > 0)
                .ToList();

        private static bool BrandWord(string token) => Makers.Values.Any(
            m => string.Equals(new string(m.Name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(), token, StringComparison.Ordinal));

        public static Entry? For(DeviceIdentity? identity, string? name)
        {
            if (identity != null && identity.VendorId != 0)
            {
                if (Devices.TryGetValue($"{identity.VendorId:X4}:{identity.ProductId:X4}", out Entry? exact))
                {
                    return exact;
                }

                if (Families.TryGetValue($"{identity.VendorId:X4}", out Entry? family))
                {
                    return family;
                }
            }

            Entry? best = null;
            int bestTokens = 0;
            if (!string.IsNullOrWhiteSpace(name))
            {
                foreach (KeyValuePair<string, Entry> row in Models)
                {
                    string[] needed = row.Key.Split(',');
                    if (!needed.All(t => name!.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (needed.Length > bestTokens)
                    {
                        best = row.Value;
                        bestTokens = needed.Length;
                    }
                }
            }

            if (best != null)
            {
                return best;
            }

            // A drive that Windows names only by model number still names its maker: "ST…" is a
            // Seagate model and "WD…" a Western Digital one. The digit right after the letters is
            // what keeps a word like "Studio" from being read as a model number.
            if (!string.IsNullOrWhiteSpace(name) && name.Length > 2 && char.IsDigit(name[2]))
            {
                if (name.StartsWith("ST", StringComparison.OrdinalIgnoreCase))
                {
                    return SeagateHub;
                }

                if (name.StartsWith("WD", StringComparison.OrdinalIgnoreCase))
                {
                    return WesternHub;
                }
            }

            // A device Windows can name but whose maker is not in the table still gets its maker's
            // front page: that much is certain, and the model's own page is what has to be asked.
            return identity == null || identity.VendorId == 0
                ? null
                : Makers.TryGetValue($"{identity.VendorId:X4}", out Maker? maker) ? Of(maker, null, null) : null;
        }

        // The maker whose site may be asked about this device: the vendor id when Windows gave one,
        // otherwise the brand name the resolved entry already carries.
        public static Maker? Source(DeviceIdentity? identity, Entry? entry)
        {
            if (identity != null && identity.VendorId != 0
                && Makers.TryGetValue($"{identity.VendorId:X4}", out Maker? byVid))
            {
                return byVid;
            }

            return entry == null
                ? null
                : Makers.Values.FirstOrDefault(m => string.Equals(m.Name, entry.Brand, StringComparison.OrdinalIgnoreCase));
        }

        // Where he is sent when neither the table nor the maker's own search names his model: the
        // maker's site search when it has one, so the wording can promise whose site is searched,
        // and a quoted web search of the exact name otherwise.
        public static string SearchUrl(Maker? maker, string name)
        {
            if (maker?.HelpCenter != null)
            {
                return maker.HelpCenter + "/hc/en-us/search?query=" + Uri.EscapeDataString(name);
            }

            return "https://www.google.com/search?q=" + Uri.EscapeDataString("\"" + name + "\"");
        }

        // Where "find a picture" sends him: the device's exact name into the picture tab of the
        // search engine the app already uses. Nothing leaves for it until he asks, and nothing is
        // downloaded until he pastes an address back into the dialog.
        public static string ImageSearchUrl(string name) =>
            "https://www.google.com/search?tbm=isch&q=" + Uri.EscapeDataString("\"" + name + "\"");

        // Where "search the web" for the maker's app goes: the same words the prompt shows, so the
        // page he lands on is the one that was promised, and nothing else.
        public static string AppSearchUrl(string query) =>
            "https://www.google.com/search?q=" + Uri.EscapeDataString(query);

        // What one device is filed under when it is asked about: the name it reports, plus the id
        // Windows gave it when it gave one. A radio slot has no id, so its name alone is the key.
        public static string AskKey(DeviceIdentity? identity, string name) => identity == null
            ? name
            : $"{identity.VendorId:X4}:{identity.ProductId:X4} {name}";
    }

    // The part that has to work for hardware that did not exist when this app was written: a model
    // the catalog cannot name is asked of its maker's own site, and only what that site returns is
    // ever shown. Two channels are used, both of which answer without a key — the maker's help
    // centre article search, and the list of pages it publishes. Nothing is sent anywhere else, and
    // the only thing sent is the name the device itself reports.
    internal static class WebLookup
    {
        internal sealed record Found(string? Product, string? Support);

        private static readonly string CachePath = Path.Combine(AppInfo.DataFolder, "lookup.txt");

        // A maker's page for a model moves rarely. A month is cheap enough to ask again only now and
        // then, and short enough that a page the maker later deletes does not stay in the dialog.
        private const int FreshDays = 30;

        // A maker's sitemap can be the list of every page it has ever published. The scan is
        // streamed, not buffered, and stops once it has read more entries than a device page is
        // worth, so a catalogue dump cannot run away with a lookup done beside the HID scan.
        private const int MaxUrls = 90000;

        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
        private static readonly HashSet<string> _inFlight = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object _gate = new object();

        static WebLookup()
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ControllerBattery/1.0");
        }

        private static string Slid(string key) => string.Join("|", key.Split(
            new[] { ' ', '/', '\\', ':', '"', '\t' }, StringSplitOptions.RemoveEmptyEntries));

        public static Found? Cached(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            string want = Slid(key);
            try
            {
                foreach (string line in File.Exists(CachePath) ? File.ReadAllLines(CachePath) : Array.Empty<string>())
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length < 4 || parts[0] != want)
                    {
                        continue;
                    }

                    if (!DateTime.TryParse(parts[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day)
                        || (DateTime.UtcNow - day).TotalDays > FreshDays)
                    {
                        return null;
                    }

                    return new Found(Clean(parts[1]), Clean(parts[2]));
                }
            }
            catch
            {
            }

            return null;
        }

        private static string? Clean(string stored) => stored == "-" || stored.Length == 0 ? null : stored;

        // An empty answer is kept too: a model the maker's own site does not name is not asked about
        // again on every second tick of the dialog.
        private static void Remember(string key, Found? found)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
                string want = Slid(key);
                var keep = new List<string>();
                if (File.Exists(CachePath))
                {
                    keep.AddRange(File.ReadAllLines(CachePath)
                        .Where(l => !l.StartsWith(want + "\t", StringComparison.Ordinal)));
                }

                while (keep.Count > 400)
                {
                    keep.RemoveAt(0);
                }

                keep.Add(string.Join("\t", want, found?.Product ?? "-", found?.Support ?? "-",
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
                File.WriteAllLines(CachePath, keep);
            }
            catch
            {
            }
        }

        // What the tray does when it first meets a device, before he ever opens its dialog: the
        // answer is put in the cache while he is not looking, so the page is there when he asks.
        // The answer is also handed back, because the picture is fetched from it right away.
        public static void Prefetch(DeviceCatalog.Maker maker, string key, string model, Action<Found?> ready) =>
            Begin(maker, key, model, ready);

        // Whether this maker has a page list or an article search that answers without a key. A maker
        // with neither is left with its front page and a labelled search, because nothing here is
        // allowed to invent an address it was never given.
        public static bool Channel(DeviceCatalog.Maker? maker) =>
            maker != null && (maker.HelpCenter != null || maker.Sitemap != null);

        public static void Begin(DeviceCatalog.Maker maker, string key, string model, Action<Found?> ready)
        {
            if (!Options.Online || string.IsNullOrWhiteSpace(model) || DeviceCatalog.Tokens(model).Count == 0
                || !Channel(maker))
            {
                Complete(ready, null);
                return;
            }

            if (Cached(key) is Found stored)
            {
                Complete(ready, stored);
                return;
            }

            lock (_gate)
            {
                if (!_inFlight.Add(Slid(key)))
                {
                    return;
                }
            }

            Task.Run(() =>
            {
                Found? result = null;
                try
                {
                    result = Ask(maker, model);
                }
                catch
                {
                }

                lock (_gate)
                {
                    _inFlight.Remove(Slid(key));
                }

                Remember(key, result);
                Complete(ready, result);
            });
        }

        // The answer always arrives off the caller's thread, whether it came from the disk in the
        // last month or from the maker's site a moment ago: a dialog that re-checks itself every
        // second cannot tell a cached answer from a live one, and has to be able to.
        private static void Complete(Action<Found?> ready, Found? result) => Task.Run(() => ready(result));

        private static Found? Ask(DeviceCatalog.Maker maker, string model)
        {
            List<string> tokens = DeviceCatalog.Tokens(model);
            string? support = maker.HelpCenter == null ? null : HelpCenter(maker.HelpCenter, tokens);
            string? product = maker.Sitemap == null ? null : Sitemap(maker.Sitemap, tokens);
            return support == null && product == null ? null : new Found(product, support);
        }

        // The article whose title names the model. The one that spells the name out best wins, and the
        // shortest title breaks a tie, because a maker's landing article for a product is short
        // ("M585 Multi-Device Mouse") while the articles written about it are long ("Program buttons
        // on the G29 and G920 racing wheels with …").
        private static string? HelpCenter(string hosted, IReadOnlyList<string> tokens)
        {
            string url = hosted + "/api/v2/help_center/articles/search.json?query="
                + Uri.EscapeDataString(string.Join(" ", tokens)) + "&per_page=20";
            using JsonDocument json = JsonDocument.Parse(Text(url));
            if (!json.RootElement.TryGetProperty("results", out JsonElement rows))
            {
                return null;
            }

            string? best = null;
            int bestScore = 0;
            int bestLength = 0;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                string title = Read(row, "title");

                // An asset article rather than a page a person is meant to read.
                if (title.StartsWith("GalleryImage", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string link = Read(row, "html_url");
                if (!OnOwnSite(link, hosted) || !DeviceCatalog.Names(title, tokens))
                {
                    continue;
                }

                int score = DeviceCatalog.Score(title, tokens);
                if (best == null || score > bestScore || score == bestScore && title.Length < bestLength)
                {
                    best = link;
                    bestScore = score;
                    bestLength = title.Length;
                }
            }

            return best;
        }

        private static string Read(JsonElement row, string name) =>
            row.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty
                : string.Empty;

        private static bool OnOwnSite(string link, string hosted) =>
            link.StartsWith(hosted + "/", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(link, UriKind.Absolute, out Uri? made)
            && made.Scheme == Uri.UriSchemeHttps;

        // A page from the maker's own list of everything it publishes. The file is read as a stream
        // and abandoned once it has grown past what a device page is worth: a maker that dumps its
        // whole catalogue into one file is not asked to hand it over.
        private static string? Sitemap(string url, IReadOnlyList<string> tokens)
        {
            var settings = new XmlReaderSettings
            {
                IgnoreComments = true,
                IgnoreWhitespace = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };

            string? best = null;
            int bestScore = 0;
            int seen = 0;
            try
            {
                using Stream stream = _http.GetStreamAsync(url).GetAwaiter().GetResult();
                using var reader = XmlReader.Create(stream, settings);
                while (reader.Read() && seen++ < MaxUrls)
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "loc")
                    {
                        continue;
                    }

                    string link = reader.ReadElementContentAsString().Trim();
                    if (!Page(link, tokens))
                    {
                        continue;
                    }

                    int score = DeviceCatalog.Score(link, tokens);
                    if (best == null || score > bestScore || score == bestScore && link.Length < best.Length)
                    {
                        best = link;
                        bestScore = score;
                    }
                }
            }
            catch
            {
                return best;
            }

            return best;
        }

        private static readonly string[] SubPages =
        {
            "/spec/", "/gallery/", "/award/", "/helpdesk/", "/download/", "/manual/", "/faq/",
            "/wtb/", "/where-to-buy/", "/support/",
        };

        private static bool Page(string link, IReadOnlyList<string> tokens)
        {
            if (!link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(link, UriKind.Absolute, out Uri? made)
                || !DeviceCatalog.Names(link, tokens))
            {
                return false;
            }

            // A maker's page list mixes the product itself with its spec sheet, its picture gallery
            // and its award page. Those are not the page a person wants from a battery tray app.
            string path = made.AbsolutePath.ToLowerInvariant();
            return !SubPages.Any(part => path.Contains(part, StringComparison.Ordinal))
                && !path.EndsWith("-spec", StringComparison.Ordinal)
                && !path.EndsWith("-gallery", StringComparison.Ordinal);
        }

        private static string Text(string url)
        {
            using var response = _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead)
                .GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
    }

    // The product picture is read off the maker's own page and kept in this app's data folder, so
    // the dialog opens with a picture after the first visit without bundling anything from a
    // third party. Only the page's host is ever asked, and only for the image that page names.
    internal static class ProductImage
    {
        private static readonly string Folder = Path.Combine(AppInfo.DataFolder, "images");

        private static readonly Dictionary<string, List<Action<string?>>> _waiting =
            new Dictionary<string, List<Action<string?>>>(StringComparer.Ordinal);

        private static readonly object _gate = new object();

        // One client for the whole app: the pages are fetched a few at a time and a new socket per
        // dialog repaint would be wasteful.
        private static readonly HttpClient _http = new HttpClient() { Timeout = TimeSpan.FromSeconds(20) };

        private const int MaxBytes = 2 * 1024 * 1024;

        static ProductImage()
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ControllerBattery/1.0");
        }

        // Asked before the network is: a picture fetched on an earlier run comes off disk, so
        // reopening the dialog for the same product costs nothing at all.
        public static string? Cached(string? page)
        {
            if (string.IsNullOrWhiteSpace(page))
            {
                return null;
            }

            string file = Path.Combine(Folder, Hash(page) + ".img");
            return Usable(file) ? file : null;
        }

        // A file written by an older rule can be a 774-byte badge; it is treated as not cached so
        // the page is asked again instead of the badge being trusted forever.
        private static bool Usable(string file) =>
            File.Exists(file) && new FileInfo(file).Length >= 4096;

        // ready receives a local file path, or null when the page names no picture the app can
        // read. It runs on the fetch thread, so the caller marshals to its own UI thread. Every
        // caller that asks while the page is in flight is answered by the same fetch — the device
        // dialog and the status window can both want it without asking the maker's site twice.
        public static void Load(string? page, string? site, Action<string?> ready)
        {
            if (string.IsNullOrWhiteSpace(page) || !Uri.IsWellFormedUriString(page, UriKind.Absolute))
            {
                ready(null);
                return;
            }

            string file = Path.Combine(Folder, Hash(page) + ".img");
            bool start;
            lock (_gate)
            {
                if (_waiting.TryGetValue(page, out List<Action<string?>>? waiters))
                {
                    waiters.Add(ready);
                    start = false;
                }
                else
                {
                    _waiting[page] = new List<Action<string?>> { ready };
                    start = true;
                }
            }

            if (!start)
            {
                return;
            }

            if (Usable(file))
            {
                Deliver(page, file);
                return;
            }

            var thread = new Thread(() =>
            {
                string? result = Fetch(page, site, file) ? file : null;
                Deliver(page, result);
            })
            {
                IsBackground = true,
                Name = "ControllerBattery.ProductImage",
            };
            thread.Start();
        }

        private static void Deliver(string page, string? result)
        {
            Action<string?>[] tell;
            lock (_gate)
            {
                tell = _waiting.TryGetValue(page, out List<Action<string?>>? waiters)
                    ? waiters.ToArray()
                    : Array.Empty<Action<string?>>();
                _waiting.Remove(page);
            }

            foreach (Action<string?> answer in tell)
            {
                try
                {
                    answer(result);
                }
                catch
                {
                    // One dialog closing mid-fetch must not silence the others.
                }
            }
        }

        // A product picture has to be a picture of the product. The first og:image on a page is
        // often the site's own logo — a support article hands over a 49x37 badge that looked, once
        // stretched into the slot, like the device itself. So every picture the page names is
        // tried, and one that carries the model's own name in its address beats every other; a
        // support article is trusted for nothing else, because the rest of it is the help site's
        // chrome.
        private const int MinWidth = 320;
        private const int MinHeight = 220;

        // A picture that names the model is the product even when the maker published only a
        // thumbnail of it: the article for the K400 carries its photograph at 150x150.
        private const int NamedWidth = 150;
        private const int NamedHeight = 120;

        private const int MaxCandidates = 14;

        private static bool Fetch(string page, string? site, string file)
        {
            try
            {
                string html = _http.GetStringAsync(page).GetAwaiter().GetResult();
                var pageUri = new Uri(page);
                List<string> wants = ModelTokens(pageUri);
                bool article = Article(pageUri);
                byte[]? band = null;
                long bandArea = 0;
                byte[]? tall = null;
                long tallArea = 0;
                byte[]? other = null;
                long otherArea = 0;
                var named = new List<(byte[] Bytes, long Pixels, double Aspect)>();
                int tried = 0;
                foreach (string image in Pictures(html, pageUri, site))
                {
                    if (tried >= MaxCandidates)
                    {
                        break;
                    }

                    bool near = Names(image, wants);
                    if (article && !near)
                    {
                        continue;
                    }

                    tried++;
                    byte[]? bytes = Download(image);
                    if (bytes == null)
                    {
                        continue;
                    }

                    Size size;
                    try
                    {
                        using var stream = new MemoryStream(bytes);
                        using Image picture = Image.FromStream(stream);
                        size = picture.Size;
                    }
                    catch
                    {
                        continue;
                    }

                    long pixels = (long)size.Width * size.Height;
                    if (size.Width < (near ? NamedWidth : MinWidth) || size.Height < (near ? NamedHeight : MinHeight))
                    {
                        continue;
                    }

                    if (!near)
                    {
                        if (pixels > otherArea)
                        {
                            other = bytes;
                            otherArea = pixels;
                        }

                        continue;
                    }

                    // The picture is shown in a band as wide as the dialog, so a landscape render
                    // of the product is taken over a taller canvas of the same photograph — the
                    // portrait canvas is mostly empty space and would frame a small product.
                    if (size.Width >= size.Height)
                    {
                        if (pixels > bandArea)
                        {
                            band = bytes;
                            bandArea = pixels;
                        }
                    }
                    else if (pixels > tallArea)
                    {
                        tall = bytes;
                        tallArea = pixels;
                    }

                    named.Add((bytes, pixels, size.Width / (double)size.Height));
                }

                byte[]? best = band ?? tall ?? other;
                if (best == null)
                {
                    return false;
                }

                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(file, best);
                KeepViews(file, best, named);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // The page's other photographs of the same device, kept beside the main picture so the
        // shelf can turn the piece onto its real sides. Only a shot whose own proportions differ
        // from the main one is kept: that is what proves the camera moved. Another colourway, a
        // second crop, or the same asset at a different width has the same proportions and would
        // only pretend to be a side of the piece.
        private static void KeepViews(string file, byte[] best, List<(byte[] Bytes, long Pixels, double Aspect)> named)
        {
            string folder = Path.GetDirectoryName(file)!;
            string stem = Path.GetFileNameWithoutExtension(file);
            foreach (string stale in Directory.GetFiles(folder, stem + ".v*.img"))
            {
                try
                {
                    File.Delete(stale);
                }
                catch
                {
                }
            }

            if (Measure(best) is not Size main)
            {
                return;
            }

            double mainAspect = main.Width / (double)main.Height;
            var sides = new List<(byte[] Bytes, long Pixels)>();
            foreach (var candidate in named)
            {
                if (ReferenceEquals(candidate.Bytes, best) || candidate.Pixels < 150_000
                    || Math.Abs(Math.Log(candidate.Aspect / mainAspect)) < 0.20)
                {
                    continue;
                }

                sides.Add((candidate.Bytes, candidate.Pixels));
            }

            sides.Sort((a, b) => b.Pixels.CompareTo(a.Pixels));
            for (int i = 0; i < sides.Count && i < 3; i++)
            {
                try
                {
                    File.WriteAllBytes(Path.Combine(folder, stem + ".v" + (i + 1) + ".img"), sides[i].Bytes);
                }
                catch
                {
                }
            }
        }

        // The model as the maker writes it in the page's own address: "m585-wireless-mouse" gives
        // "m585". Only a run that mixes letters and digits counts, which keeps article ids, locale
        // segments and prose words such as "difference" out of the match.
        private static List<string> ModelTokens(Uri page)
        {
            var found = new List<string>();
            string last = page.Segments.Length > 0 ? page.Segments[^1].Trim('/') : string.Empty;
            foreach (string part in last.Split('-', '_', '.'))
            {
                if (part.Length < 3 || part.Length > 14
                    || !part.Any(char.IsDigit) || !part.Any(char.IsLetter))
                {
                    continue;
                }

                found.Add(part);
            }

            return found;
        }

        private static bool Names(string image, List<string> wants) =>
            wants.Count > 0 && wants.Any(want => image.Contains(want, StringComparison.OrdinalIgnoreCase));

        // A support article is about one model, so its own pictures are the only ones that can be
        // the product: everything else on the page is the help site's header, its loader, or an
        // illustration of some other product.
        private static bool Article(Uri page) =>
            page.Host.StartsWith("support.", StringComparison.OrdinalIgnoreCase)
            || page.Host.StartsWith("help.", StringComparison.OrdinalIgnoreCase)
            || page.AbsolutePath.Contains("/hc/", StringComparison.OrdinalIgnoreCase);

        // Anything smaller than a photograph is a badge, an avatar or a favicon, and the byte floor
        // keeps those out before the pixels are even looked at.
        private static byte[]? Download(string image) => Download(image, MaxBytes);

        private static byte[]? Download(string image, int limit)
        {
            try
            {
                byte[] bytes = _http.GetByteArrayAsync(image).GetAwaiter().GetResult();
                return bytes.Length >= 4096 && bytes.Length <= limit ? bytes : null;
            }
            catch
            {
                return null;
            }
        }

        // The byte floor above keeps badges out of a maker's page; on an address he pasted the
        // pixels are the test, since a clean product render can compress well under 4 KB.
        private static byte[]? DownloadAny(string image, int limit)
        {
            try
            {
                byte[] bytes = _http.GetByteArrayAsync(image).GetAwaiter().GetResult();
                return bytes.Length > 0 && bytes.Length <= limit ? bytes : null;
            }
            catch
            {
                return null;
            }
        }

        // A picture he names himself. A direct image address is taken as it stands; any other
        // address is read as a page and its own pictures are ranked by area, with the logo names
        // skipped. The maker-host rule is not applied here: he vouched for the address by pasting
        // it, and a photograph on a picture service or a shop's own CDN is exactly what he wants.
        internal enum GrabResult
        {
            Imported,
            NotPicture,
            Failed,
        }

        private const int MaxImportBytes = 12 * 1024 * 1024;

        public static GrabResult Grab(string? link, out byte[]? picture)
        {
            picture = null;
            if (!Uri.TryCreate(link?.Trim(), UriKind.Absolute, out Uri? page)
                || (page.Scheme != "https" && page.Scheme != "http"))
            {
                return GrabResult.Failed;
            }

            try
            {
                byte[] raw;
                using (HttpResponseMessage response = _http
                           .GetAsync(page, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        return GrabResult.Failed;
                    }

                    if (response.Content.Headers.ContentLength is long announced && announced > MaxImportBytes)
                    {
                        return GrabResult.NotPicture;
                    }

                    using Stream stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using var buffer = new MemoryStream();
                    byte[] chunk = new byte[81920];
                    int read;
                    while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buffer.Length + read > MaxImportBytes)
                        {
                            return GrabResult.NotPicture;
                        }

                        buffer.Write(chunk, 0, read);
                    }

                    raw = buffer.ToArray();
                }

                if (Measure(raw) != null)
                {
                    picture = raw;
                    return GrabResult.Imported;
                }

                byte[]? best = null;
                long bestArea = 0;
                int tried = 0;
                foreach (string address in Pictures(Encoding.UTF8.GetString(raw), page, null, true))
                {
                    if (tried >= MaxCandidates)
                    {
                        break;
                    }

                    tried++;
                    byte[]? bytes = DownloadAny(address, MaxImportBytes);
                    if (Measure(bytes) is not Size size || size.Width < 150 || size.Height < 100)
                    {
                        continue;
                    }

                    long area = (long)size.Width * size.Height;
                    if (area > bestArea)
                    {
                        best = bytes;
                        bestArea = area;
                    }
                }

                if (best == null)
                {
                    return GrabResult.NotPicture;
                }

                picture = best;
                return GrabResult.Imported;
            }
            catch
            {
                return GrabResult.Failed;
            }
        }

        public static Size? Measure(byte[]? bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            try
            {
                using var stream = new MemoryStream(bytes);
                using Image image = Image.FromStream(stream);
                return image.Size;
            }
            catch
            {
                return null;
            }
        }

        // What the page says its picture is, in the order the maker is likeliest to mean it:
        // og:image, twitter:image, then the pictures carried in the page body. Protocol-relative
        // and root-relative values are completed against the page, because several makers write
        // them that way, and the host rule below refuses anything the maker does not serve itself.
        private static IEnumerable<string> Pictures(string html, Uri page, string? site, bool anyHost = false)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match tag in Regex.Matches(html,
                         "<meta[^>]+(?:property|name)=[\"'](?:og|twitter):image[^\"']*[\"'][^>]*>",
                         RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                Match content = Regex.Match(tag.Value, "content=[\"']([^\"']+)[\"']",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!content.Success)
                {
                    continue;
                }

                string? picture = Complete(content.Groups[1].Value.Trim(), page, site, anyHost);
                if (picture != null && seen.Add(picture))
                {
                    yield return picture;
                }
            }

            foreach (Match tag in Regex.Matches(html, "<img[^>]+src=[\"']([^\"']+)[\"']",
                         RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string value = tag.Groups[1].Value;
                if (Chrome(value))
                {
                    continue;
                }

                string? picture = Complete(value.Trim(), page, site, anyHost);
                if (picture == null || !seen.Add(picture))
                {
                    continue;
                }

                yield return picture;

                // Logitech publishes one photograph at several sizes through a numbered segment:
                // the article names the 150px thumbnail and the same asset, one number over, is
                // the 455px render. Each variant is offered behind the original, so ranking still
                // decides, and a maker whose asset server has no such segment simply answers 404.
                foreach (string larger in Variants(picture))
                {
                    if (seen.Add(larger))
                    {
                        yield return larger;
                    }
                }
            }
        }

        // The parts of a page that are never a picture of the product, whatever size they measure.
        private static bool Chrome(string value)
        {
            string low = value.ToLowerInvariant();
            return low.Contains("icon") || low.Contains("logo") || low.Contains("avatar")
                || low.Contains("sprite") || low.Contains("theming_assets")
                || low.Contains("theme_assets") || low.Contains("og-image")
                || low.Contains("preloader") || low.EndsWith(".svg", StringComparison.Ordinal);
        }

        private static IEnumerable<string> Variants(string picture)
        {
            Match sizes = Regex.Match(picture, "^(https?://[^/]+/assets/\\d+)/(\\d+)/(.+)$");
            if (!sizes.Success)
            {
                yield break;
            }

            yield return sizes.Groups[1].Value + "/" + sizes.Groups[3].Value;
            yield return sizes.Groups[1].Value + "/4/" + sizes.Groups[3].Value;
        }

        private static string? Complete(string value, Uri page, string? site, bool anyHost = false)
        {
            if (value.StartsWith("//", StringComparison.Ordinal))
            {
                value = page.Scheme + ":" + value;
            }

            // Resolved against the page rather than only understood as root-relative: several
            // pages name their pictures the way they do in the HTML, and dropping those lost the
            // photograph on a page that worked.
            if (!Uri.TryCreate(page, value, out Uri? picture)
                || (picture.Scheme != "https" && picture.Scheme != "http"))
            {
                return null;
            }

            return anyHost || OwnHost(picture.Host, page, site)
                ? picture.ToString()
                : null;
        }

        // The picture has to be the maker's own: the image host and the page host are compared down
        // to their registered domain, so rog.asus.com accepts dlcdnwebimgs.asus.com. The maker's
        // main site counts as well, because Logitech serves a support article's photograph from
        // secure.logitech.com while the article itself sits on support.logi.com. A host outside
        // both is refused even when the page names it — several makers park a generic logo on a
        // separate asset domain, and a logo shown in a product-photo slot reads as the product.
        private static bool OwnHost(string imageHost, Uri page, string? site)
        {
            string left = Domain(imageHost);
            if (left.Length == 0)
            {
                return false;
            }

            if (SameBrand(left, Domain(page.Host)))
            {
                return true;
            }

            return site != null && Uri.TryCreate(site, UriKind.Absolute, out Uri? brand)
                && SameBrand(left, Domain(brand.Host));
        }

        // Makers serve their own photographs from a domain that spells the brand again rather
        // than from the site itself: xbox.com's controllers live on xboxservices.com, razer.com's
        // pictures on razerzone.com, playstation.com's on playstation.net. Comparing the brand
        // label lets those through, while a host with nothing in common with the maker's is still
        // refused exactly as before.
        private static bool SameBrand(string left, string right)
        {
            string a = Label(left);
            string b = Label(right);
            return a.Length > 0 && b.Length > 0
                && (a.StartsWith(b, StringComparison.OrdinalIgnoreCase)
                    || b.StartsWith(a, StringComparison.OrdinalIgnoreCase));
        }

        private static string Label(string domain)
        {
            int dot = domain.IndexOf('.');
            return dot > 0 ? domain[..dot] : string.Empty;
        }

        // Two labels, because that is where a vendor's own CDN usually sits. A page under a public
        // suffix deeper than two labels (a .co.uk support site) is narrowed one label further than
        // strictly needed, which only ever costs a picture, never gains a host.
        private static string Domain(string host)
        {
            string[] parts = host.Split('.');
            return parts.Length < 2 ? host : string.Join(".", parts[^2..]);
        }

        public static string Hash(string page) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(page))).Substring(0, 32).ToLowerInvariant();

        // The bytes are copied into memory before the image is made: loading straight from the file
        // keeps it locked, and the next fetch would then fail to overwrite it.
        public static Image? Read(string file)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(file);
                var picture = Image.FromStream(new MemoryStream(bytes));
                return picture;
            }
            catch
            {
                return null;
            }
        }
    }

    // A picture he chose for one device, from a file or a link. It outranks the maker's own page:
    // he picked it, and the dialog and the notification read it through the same lookup. The file
    // existing is the whole record; removing it is how the maker's picture comes back.
    internal static class UserPicture
    {
        private static readonly string Folder = Path.Combine(AppInfo.DataFolder, "images", "mine");

        private const long MaxBytes = 12 * 1024 * 1024;

        // Bumped when a picture is stored or removed, so the status window can tell the cards
        // changed without stat-ing every device's file on each tick.
        private static int _revision;
        public static int Revision => Volatile.Read(ref _revision);

        public static string? Cached(string key) => Cached(key, 0);

        // The maker's other shots of the same device, kept beside the main picture. The shelf uses
        // them at the quarter turns so the piece carries its real sides.
        public static string? Cached(string key, int index)
        {
            if (key.Length == 0)
            {
                return null;
            }

            string file = FileFor(key, index);
            return File.Exists(file) && new FileInfo(file).Length > 0 ? file : null;
        }

        public static IEnumerable<string> Views(string key)
        {
            for (int i = 1; i <= 3; i++)
            {
                if (Cached(key, i) is string file)
                {
                    yield return file;
                }
            }
        }

        public static bool Has(string key) => Cached(key) != null;

        // The status window rebuilds its cards whenever a reading lands, and decoding a photo of up
        // to twelve megabytes for a chip forty pixels wide on each of them would stutter the list.
        // One small copy is kept per key, replaced when the file behind the key changes, and each
        // card is handed its own bitmap so the card can own and dispose it. The copy keeps the
        // picture's own proportions, because the chip takes its shape from them.
        private const int ThumbSide = 256;

        // The shelf stands a device's picture on a plank several times wider than a card chip, so
        // it decodes its own deeper copy. Two caches stay separate because the chip should not pay
        // for the shelf's pixels and the shelf should not be blurry with the chip's.
        private const int ArtSide = 640;
        private static readonly Dictionary<string, (long Stamp, Bitmap Small)> _thumbs =
            new Dictionary<string, (long Stamp, Bitmap Small)>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (long Stamp, Bitmap Small)> _arts =
            new Dictionary<string, (long Stamp, Bitmap Small)>(StringComparer.Ordinal);

        public static Image? Thumb(string key) => Small(key, 0, ThumbSide, _thumbs);

        public static Image? Art(string key) => Small(key, 0, ArtSide, _arts);

        public static Image? Art(string key, int index) => Small(key, index, ArtSide, _arts);

        private static Image? Small(string key, int index, int side, Dictionary<string, (long Stamp, Bitmap Small)> cache)
        {
            string? file = Cached(key, index);
            if (file == null)
            {
                return null;
            }

            long stamp = 0;
            try
            {
                var info = new FileInfo(file);
                stamp = info.Length ^ info.LastWriteTimeUtc.Ticks;
            }
            catch
            {
            }

            string slot = index == 0 ? key : key + "#" + index;
            lock (cache)
            {
                if (cache.TryGetValue(slot, out var hit) && hit.Stamp == stamp)
                {
                    return new Bitmap(hit.Small);
                }

                using Image? photo = ProductImage.Read(file);
                if (photo == null || photo.Width <= 0 || photo.Height <= 0)
                {
                    return null;
                }

                // Longest side to the cache's side, both sides in step: the card draws the chip at
                // the picture's own shape, and a square crop here would have thrown that shape away.
                double k = side / (double)Math.Max(photo.Width, photo.Height);
                int w = Math.Max(1, (int)Math.Round(photo.Width * k));
                int h = Math.Max(1, (int)Math.Round(photo.Height * k));
                var small = new Bitmap(w, h);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(photo, new Rectangle(0, 0, w, h), new Rectangle(0, 0, photo.Width, photo.Height), GraphicsUnit.Pixel);
                }

                if (cache.Remove(slot, out var stale))
                {
                    stale.Small.Dispose();
                }

                cache[slot] = (stamp, small);
                return new Bitmap(small);
            }
        }

        // Only bytes that decode into a picture are written, so a renamed document or a download
        // that turned out to be a web page is refused here rather than shown as a broken frame.
        public static bool Save(string key, byte[] bytes, out string file)
        {
            file = key.Length == 0 ? string.Empty : FileFor(key, 0);
            if (file.Length == 0 || bytes.Length == 0 || bytes.Length > MaxBytes
                || ProductImage.Measure(bytes) is not Size size || size.Width < 16 || size.Height < 16)
            {
                return false;
            }

            string temp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Folder);

                // The difference shots belonged to the old picture; the new one brings its own.
                DropViews(key);
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, file, true);
                Interlocked.Increment(ref _revision);
                return true;
            }
            catch
            {
                try
                {
                    File.Delete(temp);
                }
                catch
                {
                }

                return false;
            }
        }

        // A side shot the maker published for the page this picture came from. Only bytes that
        // decode into a picture are written, exactly as for the main picture.
        public static bool SaveView(string key, int index, byte[] bytes)
        {
            if (key.Length == 0 || index < 1 || index > 3 || bytes.Length == 0 || bytes.Length > MaxBytes
                || ProductImage.Measure(bytes) is not Size size || size.Width < 16 || size.Height < 16)
            {
                return false;
            }

            string file = FileFor(key, index);
            string temp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, file, true);
                Cutout.Forget(key);
                Interlocked.Increment(ref _revision);
                return true;
            }
            catch
            {
                try
                {
                    File.Delete(temp);
                }
                catch
                {
                }

                return false;
            }
        }

        private static void DropViews(string key)
        {
            foreach (string file in Views(key).ToArray())
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                }
            }
        }

        public static void Clear(string key)
        {
            if (key.Length == 0)
            {
                return;
            }

            try
            {
                File.Delete(FileFor(key, 0));
                DropViews(key);
                Cutout.Forget(key);
                foreach (var cache in new[] { _thumbs, _arts })
                {
                    lock (cache)
                    {
                        for (int i = 0; i <= 3; i++)
                        {
                            string slot = i == 0 ? key : key + "#" + i;
                            if (cache.Remove(slot, out var stale))
                            {
                                stale.Small.Dispose();
                            }
                        }
                    }
                }

                Interlocked.Increment(ref _revision);
            }
            catch
            {
            }
        }

        private static string FileFor(string key, int index) =>
            Path.Combine(Folder, ProductImage.Hash(key) + (index == 0 ? string.Empty : ".v" + index) + ".img");
    }

    // A maker's page carries its product on a white studio sweep. The shelf wants the object, not
    // the sweep: the backdrop reaches from the frame's border inwards and is cut away here, once
    // per picture, so the piece stands on the plank under its own shape. A photo whose background
    // the cut cannot follow (a real room behind it) is refused instead of mangled, and its card
    // stays as it was.
    internal static class Cutout
    {
        private const int Tolerance = 34;
        private const int MinBackdrop = 12;
        private static readonly Dictionary<string, (long Stamp, Bitmap? Art)> _cache =
            new Dictionary<string, (long Stamp, Bitmap? Art)>(StringComparer.Ordinal);

        public static Bitmap? Get(string key) => Get(key, 0);

        // Index 0 is the device's picture; 1..3 are the maker's other shots of the same device.
        // Each is cut on its own, because each has its own silhouette.
        public static Bitmap? Get(string key, int index)
        {
            string? file = UserPicture.Cached(key, index);
            if (file == null)
            {
                return null;
            }

            long stamp = 0;
            try
            {
                var info = new FileInfo(file);
                stamp = info.Length ^ info.LastWriteTimeUtc.Ticks;
            }
            catch
            {
                return null;
            }

            string slot = index == 0 ? key : key + "#" + index;
            lock (_cache)
            {
                if (_cache.TryGetValue(slot, out var hit) && hit.Stamp == stamp)
                {
                    return hit.Art == null ? null : new Bitmap(hit.Art);
                }
            }

            Bitmap? made;
            using (Image? art = UserPicture.Art(key, index))
            {
                made = art is Bitmap photo ? Cut(photo) : null;
            }

            lock (_cache)
            {
                if (_cache.Remove(slot, out var stale))
                {
                    stale.Art?.Dispose();
                }

                _cache[slot] = (stamp, made);
            }

            return made == null ? null : new Bitmap(made);
        }

        public static void Forget(string key)
        {
            lock (_cache)
            {
                for (int i = 0; i <= 3; i++)
                {
                    string slot = i == 0 ? key : key + "#" + i;
                    if (_cache.Remove(slot, out var stale))
                    {
                        stale.Art?.Dispose();
                    }
                }
            }

            Relief3D.Forget(key);
        }

        private static Bitmap? Cut(Bitmap source)
        {
            int w = source.Width;
            int h = source.Height;
            if (w < 16 || h < 16)
            {
                return null;
            }

            var px = new int[w * h];
            using (var flat = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(flat))
                {
                    g.DrawImage(source, 0, 0, w, h);
                }

                System.Drawing.Imaging.BitmapData data = flat.LockBits(
                    new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    Marshal.Copy(data.Scan0, px, 0, px.Length);
                }
                finally
                {
                    flat.UnlockBits(data);
                }
            }

            // A maker's own cut-out already carries the outline they drew. Rebuilding a mask
            // from colour would punch holes wherever the picture glows white and paint its soft
            // transparent shadows solid, so a real matte wins outright.
            int clear = 0;
            foreach (int p in px)
            {
                if (((p >> 24) & 255) < 8)
                {
                    clear++;
                }
            }

            // A maker's own cut-out is mostly clear. A photograph merely resampled onto an alpha
            // canvas has a one-pixel fringe instead: no clear field, only a blend at the border.
            // Counting partial pixels as a matte would then skip the backdrop key entirely, and a
            // white sweep would turn the piece into a lit card once it is turned.
            bool matted = clear > px.Length / 100;

            // The sweep's own colour is read from the frame's corners rather than assumed white:
            // some makers photograph on a light grey or cream sheet.
            int br = 0, bg = 0, bb = 0, samples = 0;
            foreach (int corner in new[] { 0, w - 1, (h - 1) * w, (h - 1) * w + w - 1 })
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = Math.Clamp(corner % w + dx, 0, w - 1);
                        int y = Math.Clamp(corner / w + dy, 0, h - 1);
                        int p = px[y * w + x];
                        br += (p >> 16) & 255;
                        bg += (p >> 8) & 255;
                        bb += p & 255;
                        samples++;
                    }
                }
            }

            br /= Math.Max(1, samples);
            bg /= Math.Max(1, samples);
            bb /= Math.Max(1, samples);

            bool Near(int p) =>
                Math.Abs(((p >> 16) & 255) - br) <= Tolerance
                && Math.Abs(((p >> 8) & 255) - bg) <= Tolerance
                && Math.Abs((p & 255) - bb) <= Tolerance;

            // Only the backdrop that touches the border is the backdrop; a white logo set in the
            // middle of a device is enclosed by the device and is left alone.
            var gone = new bool[px.Length];
            var queue = new Queue<int>();
            if (matted)
            {
                for (int i = 0; i < px.Length; i++)
                {
                    gone[i] = ((px[i] >> 24) & 255) < 96;
                }
            }
            else
            {
                for (int x = 0; x < w; x++)
                {
                    Seed(x, 0);
                    Seed(x, h - 1);
                }

                for (int y = 0; y < h; y++)
                {
                    Seed(0, y);
                    Seed(w - 1, y);
                }

                while (queue.Count > 0)
                {
                    int at = queue.Dequeue();
                    int ax = at % w;
                    if (ax > 0) Visit(at - 1);
                    if (ax < w - 1) Visit(at + 1);
                    if (at >= w) Visit(at - w);
                    if (at < px.Length - w) Visit(at + w);
                }
            }

            // Islands stranded on the sweep — an award badge beside a product, a detached cable —
            // are not the device: the largest outline is the piece, and the small satellites go
            // with the backdrop they were printed on.
            var seen = new bool[px.Length];
            var parts = new List<List<int>>();
            for (int start = 0; start < px.Length; start++)
            {
                if (gone[start] || seen[start])
                {
                    continue;
                }

                var cells = new List<int> { start };
                seen[start] = true;
                for (int head = 0; head < cells.Count; head++)
                {
                    int at = cells[head];
                    int ax = at % w;
                    if (ax > 0) Take(at - 1);
                    if (ax < w - 1) Take(at + 1);
                    if (at >= w) Take(at - w);
                    if (at < px.Length - w) Take(at + w);
                }

                parts.Add(cells);

                void Take(int at)
                {
                    if (!gone[at] && !seen[at])
                    {
                        seen[at] = true;
                        cells.Add(at);
                    }
                }
            }

            int biggest = 0;
            foreach (List<int> part in parts)
            {
                biggest = Math.Max(biggest, part.Count);
            }

            foreach (List<int> part in parts)
            {
                if (part.Count < biggest * 0.25)
                {
                    foreach (int at in part)
                    {
                        gone[at] = true;
                    }
                }
            }

            int covered = 0;
            foreach (bool pixel in gone)
            {
                if (pixel)
                {
                    covered++;
                }
            }

            double share = covered / (double)px.Length;
            if ((!matted && share < MinBackdrop / 100.0) || share > 0.97)
            {
                return null;
            }

            var alpha = new byte[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                alpha[i] = gone[i] ? (byte)0 : matted ? (byte)((px[i] >> 24) & 255) : (byte)255;
            }

            // One soft pass over the cut's edge, so the piece keeps a clean outline instead of the
            // stair-step the flood fill leaves behind at three hundred percent. A maker's own matte
            // is already soft, so it is kept exactly as drawn.
            var soft = (byte[])alpha.Clone();
            for (int y = 1; !matted && y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int at = y * w + x;
                    int sum = alpha[at - w - 1] + alpha[at - w] + alpha[at - w + 1]
                        + alpha[at - 1] + alpha[at] + alpha[at + 1]
                        + alpha[at + w - 1] + alpha[at + w] + alpha[at + w + 1];
                    if (sum > 0 && sum < 255 * 9)
                    {
                        soft[at] = (byte)(sum / 9);
                    }
                }
            }

            int left = w, right = -1, top = h, bottom = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (soft[y * w + x] > 0)
                    {
                        if (x < left) left = x;
                        if (x > right) right = x;
                        if (y < top) top = y;
                        if (y > bottom) bottom = y;
                    }
                }
            }

            if (right < left || bottom < top)
            {
                return null;
            }

            int pad = 3;
            left = Math.Max(0, left - pad);
            top = Math.Max(0, top - pad);
            right = Math.Min(w - 1, right + pad);
            bottom = Math.Min(h - 1, bottom + pad);

            var output = new Bitmap(right - left + 1, bottom - top + 1, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            System.Drawing.Imaging.BitmapData outData = output.LockBits(
                new Rectangle(0, 0, output.Width, output.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[output.Width];
                for (int y = 0; y < output.Height; y++)
                {
                    int sy = top + y;
                    for (int x = 0; x < output.Width; x++)
                    {
                        int sx = left + x;
                        int p = px[sy * w + sx];
                        row[x] = (soft[sy * w + sx] << 24) | (p & 0x00FFFFFF);
                    }

                    Marshal.Copy(row, 0, IntPtr.Add(outData.Scan0, y * outData.Stride), row.Length);
                }
            }
            finally
            {
                output.UnlockBits(outData);
            }

            return output;

            void Seed(int x, int y)
            {
                int at = y * w + x;
                if (!gone[at] && Near(px[at]))
                {
                    gone[at] = true;
                    queue.Enqueue(at);
                }
            }

            void Visit(int at)
            {
                if (!gone[at] && Near(px[at]))
                {
                    gone[at] = true;
                    queue.Enqueue(at);
                }
            }
        }
    }

    // A device's picture is looked for on the page this app already knows for the model — the
    // maker's own page — and kept as the device's picture without anyone picking a file. Nothing
    // is searched and nothing is guessed: a device with no known page keeps its glyph.
    internal static class AutoPicture
    {
        public static bool Wanted(string key) =>
            key.Length > 0 && !UserPicture.Has(key) && !PerDevice.Get(key).NoAutoPic;

        // Stores the picture the maker's page named, and says whether it landed. Only a file the
        // app fetched itself arrives here, so nothing but a decoded picture can be written.
        public static bool Keep(string key, string file)
        {
            if (!Wanted(key))
            {
                return false;
            }

            try
            {
                if (!UserPicture.Save(key, File.ReadAllBytes(file), out _))
                {
                    return false;
                }

                // The page's other shots were filed beside the main picture under the same name;
                // they belong to this device too, so the shelf can carry its real sides.
                string folder = Path.GetDirectoryName(file)!;
                string stem = Path.GetFileNameWithoutExtension(file);
                for (int i = 1; i <= 3; i++)
                {
                    string side = Path.Combine(folder, stem + ".v" + i + ".img");
                    if (File.Exists(side))
                    {
                        UserPicture.SaveView(key, i, File.ReadAllBytes(side));
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    // A solid model he brought himself and pointed at one device: .obj or .stl, drawn on the shelf
    // where the piece would stand. The file existing is the whole record, exactly like a picture;
    // removing it puts the device back on the relief its photograph makes.
    internal static class UserModel
    {
        private static readonly string Folder = Path.Combine(AppInfo.DataFolder, "models");
        private const long MaxBytes = 96L * 1024 * 1024;
        private static readonly string[] Extensions = { ".obj", ".stl" };

        public static string? Cached(string key)
        {
            if (key.Length == 0)
            {
                return null;
            }

            foreach (string ext in Extensions)
            {
                string file = Path.Combine(Folder, ProductImage.Hash(key) + ext);
                if (File.Exists(file) && new FileInfo(file).Length > 0)
                {
                    return file;
                }
            }

            return null;
        }

        public static bool Has(string key) => Cached(key) != null;

        // The file is parsed before it is stored, so a renamed document or a model this shelf
        // cannot draw is refused here instead of standing as an empty plank later.
        public static bool Save(string key, string source)
        {
            if (key.Length == 0)
            {
                return false;
            }

            string ext = Path.GetExtension(source).ToLowerInvariant();
            if (!Extensions.Contains(ext))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(source);
                if (!info.Exists || info.Length < 64 || info.Length > MaxBytes || !Relief3D.CanRead(source))
                {
                    return false;
                }

                Directory.CreateDirectory(Folder);
                Clear(key);
                File.Copy(source, Path.Combine(Folder, ProductImage.Hash(key) + ext), true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void Clear(string key)
        {
            if (key.Length == 0)
            {
                return;
            }

            foreach (string ext in Extensions)
            {
                try
                {
                    File.Delete(Path.Combine(Folder, ProductImage.Hash(key) + ext));
                }
                catch
                {
                }
            }

            Relief3D.Forget(key);
        }
    }

    // The Raikiri Pro tells Windows nothing: its dongle has no query channel and the cable speaks
    // Xbox GIP. Armoury Crate's power service does get a real reading and logs it once a minute,
    // so that log is the only honest source for this pad's percent.
    internal static class ArmouryCrate
    {
        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "ASUS", "ARMOURY CRATE Diagnosis", "MainSDK", "AcPowerNotification");

        // Armoury Crate's model numbers for this pad: 6843 on the USB cable, 6716 on its dongle.
        private static readonly string[] Models = { "6843", "6716" };

        private static DateTime _readAt;
        private static Reading? _cached;

        internal readonly record struct Reading(int Percent, bool Charging);

        public static Reading? Read()
        {
            if ((DateTime.UtcNow - _readAt).TotalSeconds < 5)
            {
                return _cached;
            }

            _readAt = DateTime.UtcNow;
            _cached = Scan();
            return _cached;
        }

        private static Reading? Scan()
        {
            try
            {
                if (!Directory.Exists(Folder))
                {
                    return null;
                }

                string? file = Directory.GetFiles(Folder, "*.log")
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (file == null)
                {
                    return null;
                }

                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                Reading? found = null;
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    int at = line.IndexOf("recv msg: ", StringComparison.Ordinal);
                    if (at < 0 || line.Length < 20 || !line.Contains("\"cmd\":\"10200\"", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss",
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.None, out DateTime stamp) ||
                        (DateTime.Now - stamp).TotalMinutes > 5)
                    {
                        continue;
                    }

                    using var doc = System.Text.Json.JsonDocument.Parse(line.Substring(at + 10));
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("modelNumber", out var model) || !Models.Contains(model.GetString()))
                    {
                        continue;
                    }

                    if (!root.TryGetProperty("isDeviceAlive", out var alive) || !alive.GetBoolean())
                    {
                        found = null;
                        continue;
                    }

                    if (!root.TryGetProperty("powerStatus", out var power))
                    {
                        continue;
                    }

                    found = new Reading(Math.Clamp(power.GetInt32(), 0, 100),
                        root.TryGetProperty("isCharging", out var flag) && flag.GetBoolean());
                }

                return found;
            }
            catch
            {
                return null;
            }
        }
    }

    // The Xbox Accessories app shows this battery over GIP, and Windows exposes the same fuel
    // gauge through Windows.Gaming.Input. XInput's own battery field stays empty while the pad
    // is half-linked, so this is the only live percent for an Xbox pad.
    internal static class XboxBattery
    {
        private static DateTime _readAt;
        private static Dictionary<ushort, (int Percent, bool Charging)> _cached =
            new Dictionary<ushort, (int, bool)>();

        public static (int Percent, bool Charging)? Read(ushort productId)
        {
            if ((DateTime.UtcNow - _readAt).TotalSeconds >= 2)
            {
                _readAt = DateTime.UtcNow;
                _cached = Scan();
            }

            return _cached.TryGetValue(productId, out var value) ? value : null;
        }

        private static Dictionary<ushort, (int, bool)> Scan()
        {
            var found = new Dictionary<ushort, (int, bool)>();
            try
            {
                foreach (var raw in Windows.Gaming.Input.RawGameController.RawGameControllers)
                {
                    // Only Microsoft's own pads: ASUS dongles wear a 0B05 VID and report a fake
                    // full gauge here, exactly like their lying XInput battery field.
                    if (raw.HardwareVendorId != 0x045E)
                    {
                        continue;
                    }

                    var report = raw.TryGetBatteryReport();
                    int? remaining = report?.RemainingCapacityInMilliwattHours;
                    int? full = report?.FullChargeCapacityInMilliwattHours;
                    if (remaining == null || full == null || full <= 0)
                    {
                        continue;
                    }

                    int percent = Math.Clamp((int)Math.Round(remaining.Value * 100.0 / full.Value), 0, 100);
                    found[raw.HardwareProductId] = (percent, report!.Status.ToString() == "Charging");
                }
            }
            catch
            {
            }

            return found;
        }
    }

    internal static class XInputReader
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Gamepad
        {
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short LeftThumbX;
            public short LeftThumbY;
            public short RightThumbX;
            public short RightThumbY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct State
        {
            public uint PacketNumber;
            public Gamepad Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vibration
        {
            public ushort LeftMotorSpeed;
            public ushort RightMotorSpeed;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Capabilities
        {
            public byte Type;
            public byte SubType;
            public ushort Flags;
            public Gamepad Gamepad;
            public Vibration Vibration;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BatteryInfo
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint index, out State state);

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetCapabilities(uint index, uint flags, out Capabilities caps);

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetBatteryInformation(uint index, byte deviceType, out BatteryInfo info);

        // The shelf borrows the first pad that has reported anything, so a controller can walk the
        // pieces the same way the games it plays would.
        public static bool TryInput(out ushort buttons, out float thumbX, out float thumbY)
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out var state) != 0 || state.PacketNumber == 0)
                {
                    continue;
                }

                buttons = state.Gamepad.Buttons;
                thumbX = state.Gamepad.LeftThumbX / 32768f;
                thumbY = state.Gamepad.LeftThumbY / 32768f;
                return true;
            }

            buttons = 0;
            thumbX = 0;
            thumbY = 0;
            return false;
        }

        public static List<PadInfo> Read()
        {
            List<GamepadEntry> devices = HidGamepads.Read();
            var used = new bool[devices.Count];
            var pads = new List<PadInfo>();
            int wiredAsus = -1;
            int dongleAsus = -1;
            bool asusUsb = false;
            foreach (var entry in devices)
            {
                if (entry.AsusWired)
                {
                    asusUsb = true;
                }
            }

            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out var state) != 0)
                {
                    continue;
                }

                XInputGetCapabilities(i, 0, out var caps);
                XInputGetBatteryInformation(i, 0, out var battery);

                ushort vendorId = 0;
                ushort productId = 0;
                bool hasBusIds = TryGetBusIds(i, out vendorId, out productId);
                bool receiver = hasBusIds && vendorId == 0x0B05 && productId == 0x1A3C;

                bool active = state.PacketNumber > 0 || battery.BatteryType >= 2;
                if (!active && !receiver)
                {
                    // A 2.4 GHz dongle of another make exposes an XInput pad with a
                    // "wired" battery even while the controller is off; it never
                    // reports input. ASUS receivers are handled above so the pad
                    // stays visible (as "receiver ready") until it is switched on.
                    continue;
                }

                string? name = null;
                bool asusWired = false;
                if (hasBusIds)
                {
                    for (int d = 0; d < devices.Count; d++)
                    {
                        if (!used[d] && devices[d].Shape == DeviceShape.Gamepad
                            && devices[d].VendorId == vendorId && devices[d].ProductId == productId)
                        {
                            used[d] = true;
                            name = devices[d].Name;
                            asusWired = devices[d].AsusWired;
                            break;
                        }
                    }
                }

                name = FriendlyName(vendorId, productId, name) ?? Loc.SubType(caps.SubType);

                int? percent = PercentFor(battery);
                bool charging = false;
                bool exact = false;
                if (percent == null && asusUsb && (receiver || asusWired))
                {
                    ArmouryCrate.Reading? imported = ArmouryCrate.Read();
                    if (imported != null)
                    {
                        percent = imported.Value.Percent;
                        charging = imported.Value.Charging;
                        exact = true;
                    }
                }

                if (percent == null && vendorId == 0x045E && !asusWired)
                {
                    var gip = XboxBattery.Read(productId);
                    if (gip != null)
                    {
                        percent = gip.Value.Percent;
                        charging = gip.Value.Charging;
                        exact = true;
                    }
                }

                BattKind kind;
                if (receiver)
                {
                    kind = active ? BattKind.Wireless : BattKind.Off;
                }
                else if (asusWired)
                {
                    // XInput reports no battery type at all on this cable, which would otherwise
                    // fall through to "2.4 GHz" — the wrong link for a pad plugged into USB.
                    kind = BattKind.Wired;
                }
                else
                {
                    kind = MapKind(battery);
                    if (kind == BattKind.None && active)
                    {
                        // The Xbox adapter links the pad before its battery query answers;
                        // show the link state instead of "unknown".
                        kind = BattKind.Wireless;
                    }
                }

                pads.Add(new PadInfo((int)i, name, kind, percent, active, charging, exact,
                    null, hasBusIds ? HidGamepads.Pair(vendorId, productId) : null));
                if (asusWired)
                {
                    wiredAsus = pads.Count - 1;
                }
                else if (receiver)
                {
                    dongleAsus = pads.Count - 1;
                }
            }

            // On the cable the same pad also answers through its dongle, so Windows offers two
            // slots for one controller. Keep the wired row — but only if it is really present,
            // otherwise a pad charging by cable while playing wireless would disappear.
            if (wiredAsus >= 0 && dongleAsus >= 0)
            {
                pads.RemoveAt(dongleAsus);
            }

            // Whatever the HID driver sees that no XInput slot claimed — DualSense on its
            // cable, a Switch Pro, any DirectInput-only stick — used to vanish from this list.
            // The driver proves the link, so the row is honest; no channel reports a percent,
            // so the card says "connected" instead of inventing one.
            var extraIds = new HashSet<(ushort, ushort)>();
            for (int d = 0; d < devices.Count; d++)
            {
                if (used[d] || !extraIds.Add((devices[d].VendorId, devices[d].ProductId)))
                {
                    continue;
                }

                GamepadEntry entry = devices[d];
                if (entry.Shape != DeviceShape.Gamepad || IsRadio(entry.Name))
                {
                    continue;
                }

                string name = FriendlyName(entry.VendorId, entry.ProductId, entry.Name) ?? Loc.SubType(0x01);
                if (pads.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                pads.Add(new PadInfo(-1, name, entry.Bluetooth ? BattKind.Wireless : BattKind.Wired,
                    null, true, false, false, entry.Bluetooth ? "Bluetooth" : "USB",
                    HidGamepads.Pair(entry.VendorId, entry.ProductId)));
            }

            return pads;
        }

        // A dongle answers the gamepad usages on its own even while no controller is linked, and
        // Windows names it after the radio ("USB Receiver", "Cordless Device"). Listing it as a
        // pad would claim a controller that is not there.
        internal static bool IsRadio(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string n = name.ToLowerInvariant();
            return n.Contains("receiver") || n.Contains("dongle") || n.Contains("unifying") || n.Contains("cordless");
        }

        private static string? FriendlyName(ushort vendorId, ushort productId, string? name)
        {
            if (vendorId == 0x045E && productId == 0x0B12)
            {
                return "Xbox Wireless Controller";
            }

            if (vendorId == 0x0B05 && productId == 0x1A3C)
            {
                return "ROG RAIKIRI PRO";
            }

            return name;
        }

        private static int? PercentFor(BatteryInfo battery)
        {
            if (battery.BatteryType != 2 && battery.BatteryType != 3)
            {
                return null;
            }

            switch (battery.BatteryLevel)
            {
                case 0: return 8;
                case 1: return 30;
                case 2: return 60;
                case 3: return 100;
                default: return null;
            }
        }

        public static string Text(PadInfo pad) => Text(pad, pad.Name);

        // The same line with the name the user gave the device, so a rename cannot drift away from
        // the reading it belongs to.
        public static string Text(PadInfo pad, string label)
        {
            if (pad.Kind == BattKind.Off)
            {
                return $"{label}: {Loc.ReceiverReady}";
            }

            if (!pad.Percent.HasValue)
            {
                return $"{label}: {Loc.Connected}";
            }

            string charge = pad.Charging ? "⚡ " : string.Empty;
            string mark = pad.Exact ? string.Empty : "~";
            return $"{label}: {charge}{mark}{pad.Percent.Value}%";
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint CapabilitiesEx(uint index, uint userIndex, uint flags, IntPtr caps);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, IntPtr ordinal);

        private static CapabilitiesEx? _capabilitiesEx;

        private static bool TryGetBusIds(uint index, out ushort vendorId, out ushort productId)
        {
            vendorId = 0;
            productId = 0;
            if (!LoadCapabilitiesEx())
            {
                return false;
            }

            IntPtr buffer = Marshal.AllocHGlobal(256);
            try
            {
                for (int i = 0; i < 256; i++)
                {
                    Marshal.WriteByte(buffer, i, 0);
                }

                if (_capabilitiesEx!(1, index, 0, buffer) != 0)
                {
                    return false;
                }

                vendorId = (ushort)Marshal.ReadInt16(buffer, 20);
                productId = (ushort)Marshal.ReadInt16(buffer, 22);
                return vendorId != 0 && productId != 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static bool LoadCapabilitiesEx()
        {
            if (_capabilitiesEx != null)
            {
                return true;
            }

            try
            {
                IntPtr module = LoadLibraryW("xinput1_4.dll");
                IntPtr function = GetProcAddress(module, (IntPtr)108);
                if (function == IntPtr.Zero)
                {
                    return false;
                }

                _capabilitiesEx = Marshal.GetDelegateForFunctionPointer<CapabilitiesEx>(function);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static int Rank(BattKind kind)
        {
            switch (kind)
            {
                case BattKind.Empty: return 0;
                case BattKind.Low: return 1;
                case BattKind.Medium: return 2;
                case BattKind.Full: return 3;
                case BattKind.Wired:
                case BattKind.Wireless: return 4;
                case BattKind.None: return 5;
                default: return 6;
            }
        }

        private static BattKind MapKind(BatteryInfo b)
        {
            switch (b.BatteryType)
            {
                case 2:
                case 3:
                    switch (b.BatteryLevel)
                    {
                        case 0: return BattKind.Empty;
                        case 1: return BattKind.Low;
                        case 2: return BattKind.Medium;
                        case 3: return BattKind.Full;
                        default: return BattKind.None;
                    }
                case 1:
                    return BattKind.Wired;
                default:
                    return BattKind.None;
            }
        }
    }

    internal sealed class DeviceBattery
    {
        public string Name { get; init; } = string.Empty;

        public string Detail { get; init; } = string.Empty;

        // Null means no channel reports a number for this device — the views must then say
        // "connected", never 0%.
        public int? Percent { get; init; }

        public bool Charging { get; init; }

        public bool Online { get; init; } = true;

        public int Voltage { get; init; }

        public string Firmware { get; init; } = string.Empty;

        public string Serial { get; init; } = string.Empty;

        public DeviceShape Shape { get; set; } = DeviceShape.Other;

        // For a HID peripheral: the VID:PID of the USB device that carries it. The device can stay
        // plugged in while its own HID collection is unloaded and reloaded, so this is what tells
        // "the mic is gone" apart from "Windows is reloading its button collection".
        public string? Bus { get; init; }
    }

    internal static class LogitechBattery
    {
        private const ushort LogitechVendor = 0x046D;
        private const ushort VendorUsagePage = 0xFF00;
        private const byte SoftwareId = 0x0B;

        private const uint DIGCF_PRESENT = 0x02;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x01;
        private const uint FILE_SHARE_WRITE = 0x02;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const int ERROR_IO_PENDING = 997;

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetAttributes(IntPtr handle, ref HidAttributes attributes);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetPreparsedData(IntPtr handle, out IntPtr data);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr data, ref HidCaps caps);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwnd, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid classGuid, uint index, ref DeviceInterfaceData data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref DeviceInterfaceData data, IntPtr detail, int detailSize, out int required, IntPtr info);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr handle, byte[] buffer, int count, out uint written, ref NativeOverlapped overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr handle, byte[] buffer, int count, out uint read, ref NativeOverlapped overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResult(IntPtr handle, ref NativeOverlapped overlapped, out uint transferred, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelIoEx(IntPtr handle, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateEventW(IntPtr attributes, bool manual, bool initial, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct HidAttributes
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInterfaceData
        {
            public int Size;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HidCaps
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        private sealed class Collection
        {
            public string Path = string.Empty;
            public ushort Usage;
        }

        private sealed class Cached
        {
            public string Name = string.Empty;
            public int Percent;
            public bool Charging;
            public int BatteryFeature;
            public int NameFeature = -1;
            public DateTime Stamp = DateTime.MinValue;
            public int Voltage;
            public string Firmware = string.Empty;
            public string Serial = string.Empty;
            public int Failures;
        }

        private static readonly Guid HidGuid = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Cached> Known = new Dictionary<string, Cached>();
        private static List<DeviceBattery> _last = new List<DeviceBattery>();
        private static string _countPath = string.Empty;
        private static long _lastScan;
        private static long _burst;
        private static bool _busy;
        private static int _expected;
        private static bool _loaded;

        // Raised from the scan thread when the answering set of devices changes.
        public static event Action? PresenceChanged;

        private static string CacheFile => Path.Combine(AppInfo.DataFolder, "logitech.txt");

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            try
            {
                if (!File.Exists(CacheFile))
                {
                    return;
                }

                foreach (string raw in File.ReadAllLines(CacheFile))
                {
                    string line = raw.TrimEnd('\r');
                    string[] parts = line.Split('\t');
                    if (parts.Length < 7 || parts[1].Length == 0)
                    {
                        continue;
                    }

                    if (!int.TryParse(parts[2], out int percent) || percent <= 0 || percent > 100)
                    {
                        continue;
                    }

                    var cached = new Cached
                    {
                        Name = parts[1],
                        Percent = percent,
                        Charging = parts[3] == "1",
                    };

                    if (int.TryParse(parts[4], out int batteryFeature))
                    {
                        cached.BatteryFeature = batteryFeature;
                    }

                    if (int.TryParse(parts[5], out int nameFeature))
                    {
                        cached.NameFeature = nameFeature;
                    }

                    if (long.TryParse(parts[6], out long ticks))
                    {
                        cached.Stamp = new DateTime(ticks, DateTimeKind.Utc);
                    }

                    if (parts.Length > 7 && int.TryParse(parts[7], out int voltage))
                    {
                        cached.Voltage = voltage;
                    }

                    if (parts.Length > 8)
                    {
                        cached.Firmware = parts[8];
                    }

                    if (parts.Length > 9)
                    {
                        cached.Serial = parts[9];
                    }

                    Known[parts[0]] = cached;
                }
            }
            catch (Exception)
            {
            }
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
                File.WriteAllLines(CacheFile, Known
                    .Where(entry => entry.Value.Name.Length > 0)
                    .Select(entry => string.Join(
                        "\t",
                        entry.Key,
                        entry.Value.Name,
                        entry.Value.Percent.ToString(),
                        entry.Value.Charging ? "1" : "0",
                        entry.Value.BatteryFeature.ToString(),
                        entry.Value.NameFeature.ToString(),
                        entry.Value.Stamp.Ticks.ToString(),
                        entry.Value.Voltage.ToString(),
                        entry.Value.Firmware,
                        entry.Value.Serial)));
            }
            catch (Exception)
            {
            }
        }

        public static List<DeviceBattery> Read()
        {
            return Snapshot(false);
        }

        public static List<DeviceBattery> ReadNow()
        {
            return Snapshot(true);
        }

        private static List<DeviceBattery> Snapshot(bool wait)
        {
            lock (Gate)
            {
                EnsureLoaded();
                long now = Environment.TickCount64;

                // Healthy and talking earns the calm cadence; anything suspect gets a short
                // burst of fast probes so a flipped switch lands in about a second. The burst
                // expires on purpose: hammering a dozing device forever would keep waking it
                // and spend the very battery being displayed.
                bool allAwake = _last.Count >= _expected
                    && _last.TrueForAll(device => device.Online)
                    && !Troubled();
                long interval = allAwake ? 1000 : (now - _burst < 8000 ? 400 : 1200);
                bool due = now - _lastScan >= interval;
                if (due && wait)
                {
                    List<DeviceBattery> scanned = ScanSafe();
                    if (Signature(scanned) != Signature(_last))
                    {
                        _burst = Environment.TickCount64;
                    }

                    _last = scanned;
                    _lastScan = Environment.TickCount64;
                }
                else if (due && !_busy)
                {
                    _busy = true;
                    Task.Run(() =>
                    {
                        List<DeviceBattery> devices;
                        try
                        {
                            devices = ScanSafe();
                        }
                        finally
                        {
                            lock (Gate)
                            {
                                _busy = false;
                            }
                        }

                        bool moved;
                        lock (Gate)
                        {
                            moved = Signature(devices) != Signature(_last);
                            if (moved)
                            {
                                _burst = Environment.TickCount64;
                            }

                            _last = devices;
                            _lastScan = Environment.TickCount64;
                        }

                        if (moved)
                        {
                            PresenceChanged?.Invoke();
                        }
                    });
                }

                return new List<DeviceBattery>(_last);
            }
        }

        // Only the answering set matters here: a slot appearing or going quiet is what the
        // tray has to repaint for, and a battery digit drifting must not spam the wakeup.
        private static string Signature(List<DeviceBattery> devices) =>
            string.Join(";", devices.Where(device => device.Online).Select(device => device.Name));

        // Called when Windows reports hardware arriving or leaving, or when the user asks:
        // the next call must scan, and it must scan at the fast rate.
        public static void Invalidate()
        {
            lock (Gate)
            {
                _lastScan = 0;
                _burst = Environment.TickCount64;
            }
        }

        private static bool Troubled()
        {
            foreach (Cached entry in Known.Values)
            {
                if (entry.Failures > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static List<DeviceBattery> ScanSafe()
        {
            try
            {
                return Scan();
            }
            catch (Exception)
            {
                return new List<DeviceBattery>();
            }
        }

        private static List<DeviceBattery> Scan()
        {
            var result = new List<DeviceBattery>();
            List<Collection> collections = Enumerate();
            if (collections.Count == 0)
            {
                return result;
            }

            List<Collection> longInterfaces = collections.Where(collection => collection.Usage == 20).ToList();
            if (longInterfaces.Count == 0)
            {
                longInterfaces.Add(collections[0]);
            }

            int count = ReadDeviceCount(collections);
            if (count > 0)
            {
                _expected = count;
            }

            foreach (Collection collection in longInterfaces)
            {
                IntPtr handle = Open(collection.Path);
                if (handle == new IntPtr(-1))
                {
                    continue;
                }

                try
                {
                    var indices = new List<byte>();
                    for (byte index = 1; index <= 6 && index <= count; index++)
                    {
                        indices.Add(index);
                    }

                    if (indices.Count == 0)
                    {
                        indices.Add(0xFF);
                    }

                    foreach (byte index in indices)
                    {
                        DeviceBattery? battery = ReadDevice(handle, collection.Path, index);
                        if (battery != null)
                        {
                            result.Add(battery);
                        }
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }

            Save();
            return OneRowPerDevice(result);
        }

        // A Unifying receiver answers on more than one HID interface on this machine, so the same
        // mouse is reported once per interface. One row per name is what every view expects, and
        // the answering copy wins, so the same device can never read "connected" and "off" in a
        // single scan — which is what made the tray look like it was reconnecting.
        private static List<DeviceBattery> OneRowPerDevice(List<DeviceBattery> rows)
        {
            var kept = new List<DeviceBattery>(rows.Count);
            var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DeviceBattery row in rows)
            {
                if (!at.TryGetValue(row.Name, out int seen))
                {
                    at[row.Name] = kept.Count;
                    kept.Add(row);
                }
                else if (!kept[seen].Online && row.Online)
                {
                    kept[seen] = row;
                }
            }

            return kept;
        }

        private static int ReadDeviceCount(List<Collection> collections)
        {
            List<Collection> shortInterfaces = collections.Where(collection => collection.Usage == 7).ToList();
            List<Collection> candidates = shortInterfaces.Count > 0 ? shortInterfaces : collections;
            if (_countPath.Length > 0)
            {
                // Opening every interface costs a timeout each, so try last scan's winner first.
                candidates = candidates.OrderByDescending(collection => collection.Path == _countPath).ToList();
            }

            foreach (Collection collection in candidates)
            {
                IntPtr handle = Open(collection.Path);
                if (handle == new IntPtr(-1))
                {
                    continue;
                }

                try
                {
                    byte[]? reply = ReadRegister(handle, 0xFF, 0x02, 250);
                    if (reply != null && reply.Length >= 2)
                    {
                        _countPath = collection.Path;
                        return reply[1];
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }

            return 0;
        }

        private static DeviceBattery? ReadDevice(IntPtr handle, string path, byte index)
        {
            string key = path + "#" + index;
            Known.TryGetValue(key, out Cached? cached);
            if (cached == null)
            {
                cached = new Cached();
                Known[key] = cached;
            }

            // A slot already suspected of going quiet needs one short ping to catch it waking; a
            // slot in good standing keeps one retry so a single dropped frame never flashes "Off".
            byte[]? protocol = null;
            int attempts = cached.Failures > 0 ? 1 : 2;
            int pingTimeout = cached.Failures > 0 ? 250 : 400;
            for (int attempt = 0; attempt < attempts && protocol == null; attempt++)
            {
                protocol = Request(handle, index, 0x00, 0x01, null, pingTimeout);
            }

            if (protocol == null)
            {
                // No ping reply means the device is switched off or out of range;
                // serving the cached battery number would present it as connected.
                cached.Failures++;
                return OfflineRow(cached);
            }

            if (cached.BatteryFeature <= 0)
            {
                cached.BatteryFeature = FeatureIndex(handle, index, 0x1000);
            }

            if (cached.BatteryFeature <= 0)
            {
                return StaleRow(cached);
            }

            byte[] status = Request(handle, index, (byte)cached.BatteryFeature, 0x00, null, cached.Failures > 0 ? 250 : 400)
                ?? Array.Empty<byte>();
            int percent = status.Length > 0 ? status[0] : 0;
            if (percent <= 0 || percent > 100)
            {
                // The receiver keeps answering pings for a slot whose device is gone but cannot
                // serve its battery reads, so two consecutive failures mean the same thing a
                // missing ping does. Waiting for the stamp to age took minutes.
                cached.Failures++;
                return cached.Failures >= 2 ? OfflineRow(cached) : StaleRow(cached);
            }

            cached.Failures = 0;

            bool charging = status.Length > 2 && (status[2] == 0x01 || status[2] == 0x02 || status[2] == 0x04);

            if (cached.Name.Length == 0)
            {
                cached.Name = ReadName(handle, index, ref cached.NameFeature);
            }

            cached.Percent = percent;
            cached.Charging = charging;
            cached.Stamp = DateTime.UtcNow;

            if (cached.Voltage <= 0)
            {
                int voltageFeature = FeatureIndex(handle, index, 0x1001);
                if (voltageFeature > 0)
                {
                    byte[]? volt = Request(handle, index, (byte)voltageFeature, 0x00, null, 700);
                    if (volt != null && volt.Length >= 2)
                    {
                        int millivolts = (volt[0] << 8) | volt[1];
                        if (millivolts > 500 && millivolts < 10000)
                        {
                            cached.Voltage = millivolts;
                        }
                    }
                }
            }

            if (cached.Firmware.Length == 0)
            {
                cached.Firmware = ReadFirmware(handle, index);
            }

            if (cached.Serial.Length == 0)
            {
                cached.Serial = ReadSerial(handle, index);
            }

            string name = cached.Name.Length > 0 ? cached.Name : "Logitech device " + index;
            return new DeviceBattery
            {
                Name = name,
                Detail = "Logitech",
                Percent = percent,
                Charging = charging,
                Voltage = cached.Voltage,
                Firmware = cached.Firmware,
                Serial = cached.Serial,
            };
        }

        private static string Tidy(string raw)
        {
            var kept = raw.Where(c => c >= 0x20 && c <= 0x7E);
            string tidied = string.Concat(kept).Trim();
            return tidied;
        }

        private static string ReadFirmware(IntPtr handle, byte index)
        {
            try
            {
                int feature = FeatureIndex(handle, index, 0x0003);
                if (feature <= 0)
                {
                    return string.Empty;
                }

                byte[]? head = Request(handle, index, (byte)feature, 0x00, null, 700);
                if (head == null || head.Length < 1 || head[0] < 1)
                {
                    return string.Empty;
                }

                // Reply layout (verified against M585/K400): [0]=kind (0=main app),
                // [1..3]=3-letter name, [4]=version major, [5]=version minor, [6..7]=build.
                // The M585 lists its bootloader first, so scan until the main entry appears.
                string fallback = string.Empty;
                for (byte entry = 0; entry < head[0] && entry < 5; entry++)
                {
                    byte[]? part = Request(handle, index, (byte)feature, 0x01, new byte[] { entry }, 700);
                    if (part == null || part.Length < 8)
                    {
                        continue;
                    }

                    string name = Tidy(Encoding.ASCII.GetString(part, 1, 3));
                    if (part[0] == 0 && name.Length == 3)
                    {
                        return $"{name} {part[4]}.{part[5]:00}";
                    }

                    if (fallback.Length == 0 && name.Length == 3)
                    {
                        fallback = $"{name} {part[4]}.{part[5]:00}";
                    }
                }

                return fallback;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ReadSerial(IntPtr handle, byte index)
        {
            try
            {
                int feature = FeatureIndex(handle, index, 0x0016);
                if (feature <= 0)
                {
                    return string.Empty;
                }

                byte[]? reply = Request(handle, index, (byte)feature, 0x00, null, 700);
                if (reply == null || reply.Length < 4)
                {
                    return string.Empty;
                }

                int length = 0;
                while (length < reply.Length && reply[length] >= 0x20 && reply[length] <= 0x7E)
                {
                    length++;
                }

                return length >= 4 ? Tidy(Encoding.ASCII.GetString(reply, 0, length)) : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static DeviceBattery? CachedBattery(Cached cached)
        {
            if (cached.Name.Length == 0 || cached.Percent <= 0 || cached.Percent > 100)
            {
                return null;
            }

            return new DeviceBattery { Name = cached.Name, Detail = "Logitech", Percent = cached.Percent, Charging = cached.Charging };
        }

        private static DeviceBattery? OfflineRow(Cached cached)
        {
            if (cached.Name.Length == 0)
            {
                return null;
            }

            return new DeviceBattery { Name = cached.Name, Detail = "Logitech", Online = false };
        }

        // Backstop for a slot that fails its battery read once or twice: the receiver keeps
        // answering pings for devices that are gone, so only an aging stamp says it is really
        // lost. The failure counter in ReadDevice normally calls it first.
        private static DeviceBattery? StaleRow(Cached cached)
        {
            if (cached.Name.Length == 0)
            {
                return null;
            }

            if ((DateTime.UtcNow - cached.Stamp).TotalSeconds > 90)
            {
                return new DeviceBattery { Name = cached.Name, Detail = "Logitech", Online = false };
            }

            return CachedBattery(cached);
        }

        private static string ReadName(IntPtr handle, byte index, ref int nameFeature)
        {
            if (nameFeature <= 0)
            {
                nameFeature = FeatureIndex(handle, index, 0x0005);
            }

            if (nameFeature <= 0)
            {
                return string.Empty;
            }

            byte[]? head = Request(handle, index, (byte)nameFeature, 0x00, null, 700);
            if (head == null || head.Length < 1)
            {
                return string.Empty;
            }

            int length = head[0];
            if (length <= 0 || length > 120)
            {
                return string.Empty;
            }

            var bytes = new List<byte>(length);
            while (bytes.Count < length)
            {
                byte[]? part = Request(handle, index, (byte)nameFeature, 0x01, new[] { (byte)bytes.Count }, 700);
                if (part == null || part.Length == 0)
                {
                    break;
                }

                for (int i = 0; i < part.Length && bytes.Count < length; i++)
                {
                    bytes.Add(part[i]);
                }
            }

            return Encoding.UTF8.GetString(bytes.ToArray()).Trim();
        }

        private static int FeatureIndex(IntPtr handle, byte index, ushort featureId)
        {
            byte[]? reply = Request(handle, index, 0x00, 0x00, new[] { (byte)(featureId >> 8), (byte)featureId }, 700);
            if (reply == null || reply.Length < 1)
            {
                return 0;
            }

            return reply[0];
        }

        private static byte[]? ReadRegister(IntPtr handle, byte index, byte register, int timeout)
        {
            foreach (byte reportId in new byte[] { 0x10, 0x11 })
            {
                int size = reportId == 0x11 ? 20 : 7;
                var output = new byte[size];
                output[0] = reportId;
                output[1] = index;
                output[2] = 0x81;
                output[3] = register;

                if (!Write(handle, output))
                {
                    continue;
                }

                var deadline = Environment.TickCount64 + timeout;
                while (Environment.TickCount64 < deadline)
                {
                    byte[]? input = ReadReport(handle, deadline);
                    if (input == null)
                    {
                        break;
                    }

                    if (input[1] == index && input[2] == 0x81 && input[3] == register)
                    {
                        var payload = new byte[input.Length - 4];
                        Array.Copy(input, 4, payload, 0, payload.Length);
                        return payload;
                    }
                }
            }

            return null;
        }

        private static byte[]? Request(IntPtr handle, byte index, byte featureIndex, byte function, byte[]? args, int timeout)
        {
            byte header = (byte)((function << 4) | SoftwareId);

            foreach (byte reportId in new byte[] { 0x11, 0x10 })
            {
                int size = reportId == 0x11 ? 20 : 7;
                var output = new byte[size];
                output[0] = reportId;
                output[1] = index;
                output[2] = featureIndex;
                output[3] = header;

                if (args != null)
                {
                    for (int i = 0; i < args.Length && 4 + i < output.Length; i++)
                    {
                        output[4 + i] = args[i];
                    }
                }

                if (!Write(handle, output))
                {
                    continue;
                }

                var deadline = Environment.TickCount64 + timeout;
                while (Environment.TickCount64 < deadline)
                {
                    byte[]? input = ReadReport(handle, deadline);
                    if (input == null)
                    {
                        break;
                    }

                    if (input[1] == index && input[2] == featureIndex && input[3] == header)
                    {
                        var payload = new byte[input.Length - 4];
                        Array.Copy(input, 4, payload, 0, payload.Length);
                        return payload;
                    }

                    if (input[1] == index && input[2] == 0xFF)
                    {
                        return null;
                    }
                }
            }

            return null;
        }

        private static bool Write(IntPtr handle, byte[] output)
        {
            IntPtr evt = CreateEventW(IntPtr.Zero, true, false, null);
            var overlapped = new NativeOverlapped { EventHandle = evt };
            bool ok = WriteFile(handle, output, output.Length, out _, ref overlapped);
            if (ok)
            {
                CloseHandle(evt);
                return true;
            }

            int error = Marshal.GetLastWin32Error();
            if (error != ERROR_IO_PENDING)
            {
                CloseHandle(evt);
                return false;
            }

            if (WaitForSingleObject(evt, 200) != 0)
            {
                CancelIoEx(handle, IntPtr.Zero);
                CloseHandle(evt);
                return false;
            }

            ok = GetOverlappedResult(handle, ref overlapped, out _, false);
            CloseHandle(evt);
            return ok;
        }

        private static byte[]? ReadReport(IntPtr handle, long deadline)
        {
            var input = new byte[64];
            IntPtr evt = CreateEventW(IntPtr.Zero, true, false, null);
            var overlapped = new NativeOverlapped { EventHandle = evt };
            bool ok = ReadFile(handle, input, input.Length, out uint read, ref overlapped);
            if (!ok)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != ERROR_IO_PENDING)
                {
                    CloseHandle(evt);
                    return null;
                }

                long remaining = deadline - Environment.TickCount64;
                if (remaining <= 0 || WaitForSingleObject(evt, (uint)remaining) != 0)
                {
                    CancelIoEx(handle, IntPtr.Zero);
                    CloseHandle(evt);
                    return null;
                }

                GetOverlappedResult(handle, ref overlapped, out read, false);
            }

            CloseHandle(evt);
            if (read < 4)
            {
                return null;
            }

            var report = new byte[read];
            Array.Copy(input, report, read);
            return report;
        }

        private static IntPtr Open(string path)
        {
            return CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        }

        private static List<Collection> Enumerate()
        {
            var result = new List<Collection>();
            Guid guid = HidGuid;
            HidD_GetHidGuid(out guid);

            IntPtr set = SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1))
            {
                return result;
            }

            try
            {
                var data = new DeviceInterfaceData { Size = Marshal.SizeOf<DeviceInterfaceData>() };
                for (uint index = 0; ; index++)
                {
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data))
                    {
                        break;
                    }

                    SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out int required, IntPtr.Zero);
                    if (required == 0)
                    {
                        continue;
                    }

                    IntPtr detail = Marshal.AllocHGlobal(required);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, required, out _, IntPtr.Zero))
                        {
                            continue;
                        }

                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4)) ?? string.Empty;
                        if (path.Length == 0)
                        {
                            continue;
                        }

                        IntPtr handle = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (handle == new IntPtr(-1))
                        {
                            continue;
                        }

                        try
                        {
                            var attributes = new HidAttributes { Size = Marshal.SizeOf<HidAttributes>() };
                            if (!HidD_GetAttributes(handle, ref attributes) || attributes.VendorID != LogitechVendor)
                            {
                                continue;
                            }

                            if (!HidD_GetPreparsedData(handle, out IntPtr preparsed))
                            {
                                continue;
                            }

                            var caps = new HidCaps { Reserved = new ushort[17] };
                            int status = HidP_GetCaps(preparsed, ref caps);
                            HidD_FreePreparsedData(preparsed);
                            if (status < 0 || caps.UsagePage != VendorUsagePage)
                            {
                                continue;
                            }

                            result.Add(new Collection { Path = path, Usage = caps.OutputReportByteLength });
                        }
                        finally
                        {
                            CloseHandle(handle);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }

            return result;
        }
    }

    internal static class DeviceBatteries
    {
        private static readonly string[] Keys =
        {
            "System.Devices.Aep.IsConnected",
            "System.Devices.BatteryLife",
            "System.Devices.BatteryPlusCharging",
            "System.ItemNameDisplay",
        };

        private static readonly object Gate = new object();
        private static List<DeviceBattery> _items = new List<DeviceBattery>();
        private static DateTime _stamp = DateTime.MinValue;

        public static List<DeviceBattery> Read()
        {
            lock (Gate)
            {
                if (DateTime.UtcNow - _stamp < TimeSpan.FromMilliseconds(1500))
                {
                    return _items;
                }

                _items = Load();
                _stamp = DateTime.UtcNow;
                return _items;
            }
        }

        // Hardware came or went: the next Read() must not serve the cached list.
        public static void Invalidate()
        {
            lock (Gate)
            {
                _stamp = DateTime.MinValue;
            }
        }

        public static BattKind KindFor(int? percent, bool charging)
        {
            if (charging)
            {
                return BattKind.Wired;
            }

            if (percent == null)
            {
                return BattKind.None;
            }

            if (percent < 10)
            {
                return BattKind.Empty;
            }

            if (percent < 35)
            {
                return BattKind.Low;
            }

            return percent < 70 ? BattKind.Medium : BattKind.Full;
        }

        private static List<DeviceBattery> Load()
        {
            var items = new List<DeviceBattery>();

            try
            {
                string selector =
                    "(" + Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true) + ") OR (" +
                    Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) + ")";

                var devices = Task
                    .Run(() => Windows.Devices.Enumeration.DeviceInformation
                        .FindAllAsync(selector, Keys, Windows.Devices.Enumeration.DeviceInformationKind.AssociationEndpoint)
                        .GetAwaiter()
                        .GetResult())
                    .GetAwaiter()
                    .GetResult();

                foreach (var device in devices)
                {
                    if (!IsTrue(device.Properties, "System.Devices.Aep.IsConnected"))
                    {
                        continue;
                    }

                    int? percent = Number(device.Properties, "System.Devices.BatteryLife");
                    if (percent == null)
                    {
                        continue;
                    }

                    string? name = device.Name;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        name = Text(device.Properties, "System.ItemNameDisplay");
                    }

                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    if (items.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    items.Add(new DeviceBattery
                    {
                        Name = name!,
                        Detail = "Bluetooth",
                        Percent = Math.Clamp(percent.Value, 0, 100),
                        Charging = (Number(device.Properties, "System.Devices.BatteryPlusCharging") ?? 0) > 0,
                    });
                }
            }
            catch
            {
            }

            foreach (DeviceBattery device in LogitechBattery.Read())
            {
                int at = items.FindIndex(item => string.Equals(item.Name, device.Name, StringComparison.OrdinalIgnoreCase));
                if (at < 0)
                {
                    items.Add(device);
                }
                else if (!items[at].Online && device.Online)
                {
                    // One row per name, and the copy that answered is the one kept: a device listed
                    // twice by Windows must not appear twice here, once with a number and once off.
                    items[at] = device;
                }
            }

            AddHidPeripherals(items);
            AddCameras(items);
            AddDisks(items);
            AddScanners(items);
            AddHubs(items);
            RestoreQuietPeripherals(items);

            foreach (DeviceBattery device in items)
            {
                if (device.Shape == DeviceShape.Other)
                {
                    device.Shape = Shapes.Of(device.Name);
                }
                else if (device.Shape == DeviceShape.Headset && Shapes.IsMic(device.Name))
                {
                    device.Shape = DeviceShape.Mic;
                }

                // Only a function that can unload off its bus belongs in the restore table: a disk
                // or a camera leaves with its node and is not coming back while the node is here.
                if (device.Bus != null
                    && device.Shape is not (DeviceShape.Drive or DeviceShape.Camera or DeviceShape.Scanner or DeviceShape.Hub))
                {
                    _peripherals[device.Bus] = device;
                }
            }

            lock (_busGate)
            {
                _busOf.Clear();
                foreach (DeviceBattery device in items)
                {
                    if (device.Bus != null && !_busOf.ContainsKey(device.Name))
                    {
                        _busOf[device.Name] = device.Bus;
                    }
                }
            }

            return items;
        }

        // The last row each USB peripheral showed, by the pair of the device that carries it.
        private static readonly Dictionary<string, DeviceBattery> _peripherals = new(StringComparer.OrdinalIgnoreCase);

        // A HID collection is a function, not the hardware: Windows unloads and reloads it — the
        // Seiren's headset collection fails to load exactly at the moment a call starts — and a row
        // that only exists while the collection answers drops out of the list and comes back, which
        // reads as the mic disconnecting mid-call. The row is kept while the USB device itself is
        // still on the bus, under the name, type and link it last had.
        private static void RestoreQuietPeripherals(List<DeviceBattery> items)
        {
            foreach (var remembered in _peripherals)
            {
                if (!HidGamepads.OnUsb(remembered.Key))
                {
                    continue;
                }

                if (items.Any(item => string.Equals(item.Name, remembered.Value.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                items.Add(new DeviceBattery
                {
                    Name = remembered.Value.Name,
                    Detail = remembered.Value.Detail,
                    Shape = remembered.Value.Shape,
                    Bus = remembered.Key,
                });
            }
        }

        // A camera is an imaging device: no battery and no HID collection, so Windows has to be
        // asked for that class by name. The row reports the link, the way a mic row does.
        private static void AddCameras(List<DeviceBattery> items)
        {
            try
            {
                var cameras = Task
                    .Run(() => Windows.Devices.Enumeration.DeviceInformation
                        .FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture)
                        .GetAwaiter()
                        .GetResult())
                    .GetAwaiter()
                    .GetResult();

                foreach (var camera in cameras)
                {
                    string name = camera.Name?.Trim() ?? string.Empty;
                    if (name.Length == 0 || !camera.IsEnabled)
                    {
                        continue;
                    }

                    // A virtual camera has no bus: it is a picture source an app serves, so the row
                    // says so instead of pretending there is a piece of hardware behind it.
                    string id = camera.Id ?? string.Empty;
                    bool usb = id.IndexOf(@"USB#", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool builtin = id.IndexOf(@"ACPI#", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (items.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    items.Add(new DeviceBattery
                    {
                        Name = name,
                        Detail = usb ? "USB" : builtin ? "Built-in" : "Virtual",
                        Shape = DeviceShape.Camera,
                        Bus = usb ? NodeBus(camera.Id) : null,
                    });
                }
            }
            catch
            {
            }
        }

        // Hard disks are their own setup class: the class carries the maker's name, and the disk
        // interface carries the handle the size and the bus come from. Opening that handle is
        // read-only and needs no elevation.
        private static void AddDisks(List<DeviceBattery> items)
        {
            Dictionary<string, (long Bytes, int Bus)> facts = DiskFacts();
            foreach ((string id, string name) in DiskNames())
            {
                string label = DiskLabel(name);
                if (label.Length == 0 || items.Any(item => string.Equals(item.Name, label, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                facts.TryGetValue(id, out (long Bytes, int Bus) fact);
                items.Add(new DeviceBattery
                {
                    Name = label,
                    Detail = DiskDetail(fact.Bus, fact.Bytes),
                    Shape = DeviceShape.Drive,
                    Bus = DiskBus(id),
                });
            }
        }

        // The friendly name is what Windows shows in Device Manager; the repeated suffixes are
        // not part of the model name, and one disk had the maker's double space in it.
        private static string DiskLabel(string friendly)
        {
            string label = friendly.Trim();
            foreach (string tail in new[] { " USB Device", " SCSI Disk Device" })
            {
                if (label.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                {
                    label = label.Substring(0, label.Length - tail.Length);
                }
            }

            while (label.Contains("  "))
            {
                label = label.Replace("  ", " ");
            }

            return label.Trim();
        }

        private static string DiskDetail(int bus, long bytes)
        {
            string link = bus switch
            {
                7 => "USB",
                17 => "NVMe",
                11 or 3 => "SATA",
                10 => "SAS",
                13 => "SD",
                _ => "Disk",
            };

            if (bytes <= 0)
            {
                return link;
            }

            string size = bytes >= 1000000000000L
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.#} TB", bytes / 1000000000000d)
                : string.Format(CultureInfo.InvariantCulture, "{0:0} GB", bytes / 1000000000d);
            return link + " · " + size;
        }

        // Sizes and bus types do not change for a disk, so each is asked once. A disk that was
        // asleep and refused to answer is asked again a minute later instead of every scan.
        private static readonly Dictionary<string, (long Bytes, int Bus, DateTime Stamp)> _diskFacts =
            new Dictionary<string, (long, int, DateTime)>(StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, (long Bytes, int Bus)> DiskFacts()
        {
            var facts = new Dictionary<string, (long, int)>(StringComparer.OrdinalIgnoreCase);
            var disks = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
            try
            {
                if (CM_Get_Device_Interface_List_SizeW(out uint size, ref disks, null, 0) != 0 || size == 0)
                {
                    return facts;
                }

                IntPtr buffer = Marshal.AllocHGlobal((int)size * 2);
                string list;
                try
                {
                    if (CM_Get_Device_Interface_ListW(ref disks, null, buffer, size, 0) != 0)
                    {
                        return facts;
                    }

                    list = Marshal.PtrToStringUni(buffer, (int)size) ?? string.Empty;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }

                foreach (string path in list.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    string id = DiskId(path);
                    if (id.Length == 0)
                    {
                        continue;
                    }

                    if (_diskFacts.TryGetValue(id, out var known)
                        && (known.Bytes > 0 || DateTime.UtcNow - known.Stamp < TimeSpan.FromMinutes(1)))
                    {
                        facts[id] = (known.Bytes, known.Bus);
                        continue;
                    }

                    (long bytes, int bus) = AskDisk(path);
                    _diskFacts[id] = (bytes, bus, DateTime.UtcNow);
                    facts[id] = (bytes, bus);
                }
            }
            catch
            {
            }

            return facts;
        }

        private static (long Bytes, int Bus) AskDisk(string path)
        {
            const uint access = 0x80;
            IntPtr handle = CreateFileW(path, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                handle = CreateFileW(path, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            }

            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return (0, 0);
            }

            try
            {
                long bytes = 0;
                int bus = 0;
                var geometry = new byte[256];
                if (DeviceIoControl(handle, 0x700A0, null, 0, geometry, (uint)geometry.Length, out _, IntPtr.Zero))
                {
                    bytes = BitConverter.ToInt64(geometry, 24);
                }

                var query = new byte[12];
                var descriptor = new byte[512];
                if (DeviceIoControl(handle, 0x2D1400, query, (uint)query.Length, descriptor, (uint)descriptor.Length, out _, IntPtr.Zero))
                {
                    bus = BitConverter.ToInt32(descriptor, 28);
                }

                return (bytes, bus);
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        private static string DiskId(string interfacePath)
        {
            string text = interfacePath.StartsWith(@"\\?\", StringComparison.Ordinal)
                ? interfacePath.Substring(4)
                : interfacePath;
            int tail = text.IndexOf("#{", StringComparison.Ordinal);
            if (tail > 0)
            {
                text = text.Substring(0, tail);
            }

            return text.Replace('#', '\\');
        }

        // The USB pair a camera interface path carries, e.g. USB\VID_046D&PID_085B&MI_00\…
        private static string? NodeBus(string? interfacePath)
        {
            return interfacePath == null || interfacePath.IndexOf("USB", StringComparison.OrdinalIgnoreCase) < 0
                ? null
                : PairOf(DiskId(interfacePath));
        }

        private static string? PairOf(string instance)
        {
            int v = instance.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
            int p = instance.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
            return v < 0 || p < 0 || instance.Length < v + 8 || instance.Length < p + 8
                ? null
                : instance.Substring(v + 4, 4) + ":" + instance.Substring(p + 4, 4);
        }

        // A disk node hangs under the USB node that carries it, and that node is the one whose
        // instance path names the pair; a SATA or NVMe disk has no such parent and gets none.
        private static string? DiskBus(string instance)
        {
            try
            {
                if (CM_Locate_DevNodeW(out uint node, instance, 0) != 0)
                {
                    return null;
                }

                for (int step = 0; step < 2; step++)
                {
                    if (CM_Get_Parent(out uint parent, node, 0) != 0)
                    {
                        return null;
                    }

                    var id = new StringBuilder(512);
                    if (CM_Get_Device_IDW(parent, id, (uint)id.Capacity, 0) != 0)
                    {
                        return null;
                    }

                    string? pair = PairOf(id.ToString());
                    if (pair != null)
                    {
                        return pair;
                    }

                    node = parent;
                }
            }
            catch
            {
            }

            return null;
        }

        // The pair each row reports by, so a name the identity scan reads under another spelling
        // (a disk without its "USB Device" tail, a hub with its controller in the label) can still
        // reach the node Windows recorded for it.
        private static readonly Dictionary<string, string> _busOf =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _busGate = new object();

        internal static string? BusOf(string name)
        {
            lock (_busGate)
            {
                return _busOf.TryGetValue(name, out string? bus) ? bus : null;
            }
        }

        private static List<(string Id, string Name)> DiskNames()
        {
            var found = new List<(string, string)>();
            var disks = new Guid("4d36e967-e325-11ce-bfc1-08002be10318");
            IntPtr set = SetupDiGetClassDevsW(ref disks, IntPtr.Zero, IntPtr.Zero, 0x02);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                return found;
            }

            try
            {
                for (uint i = 0; ; i++)
                {
                    var info = new SpDeviceInfo { Size = (uint)Marshal.SizeOf<SpDeviceInfo>() };
                    if (!SetupDiEnumDeviceInfo(set, i, ref info))
                    {
                        break;
                    }

                    var id = new StringBuilder(512);
                    if (!SetupDiGetDeviceInstanceIdW(set, ref info, id, (uint)id.Capacity, out _))
                    {
                        continue;
                    }

                    string name = SpProperty(set, ref info, 0x0C);
                    if (name.Length == 0)
                    {
                        name = SpProperty(set, ref info, 0x00);
                    }

                    if (name.Length > 0)
                    {
                        found.Add((id.ToString(), name));
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }

            return found;
        }

        // A scanner is the one other external class with a name of its own; the rest of what
        // Windows lists beside it is a hub, a port or a piece of the computer itself.
        private static void AddScanners(List<DeviceBattery> items)
        {
            var images = new Guid("6bdd1fc6-810f-11d0-bec7-08002be2092f");
            IntPtr set = SetupDiGetClassDevsW(ref images, IntPtr.Zero, IntPtr.Zero, 0x02);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                return;
            }

            try
            {
                for (uint i = 0; ; i++)
                {
                    var info = new SpDeviceInfo { Size = (uint)Marshal.SizeOf<SpDeviceInfo>() };
                    if (!SetupDiEnumDeviceInfo(set, i, ref info))
                    {
                        break;
                    }

                    string name = SpProperty(set, ref info, 0x0C);
                    if (name.Length == 0)
                    {
                        name = SpProperty(set, ref info, 0x00);
                    }

                    name = name.Trim();
                    if (name.Length == 0 || Shapes.Of(name) == DeviceShape.Camera)
                    {
                        continue;
                    }

                    var id = new StringBuilder(512);
                    SetupDiGetDeviceInstanceIdW(set, ref info, id, (uint)id.Capacity, out _);
                    bool usb = id.ToString().IndexOf(@"USB\", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (items.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    items.Add(new DeviceBattery
                    {
                        Name = name,
                        Detail = usb ? "USB" : "Scanner",
                        Shape = DeviceShape.Scanner,
                        Bus = usb ? PairOf(id.ToString()) : null,
                    });
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        // Hubs are what the other devices hang from, and they were asked for by name. Windows
        // calls every one of them "Generic USB Hub", so the controller pair is part of the label
        // and the port location tells apart the ports of one hub that share it.
        private static void AddHubs(List<DeviceBattery> items)
        {
            var usb = new Guid("36fc9e60-c465-11cf-8056-444553540000");
            IntPtr set = SetupDiGetClassDevsW(ref usb, IntPtr.Zero, IntPtr.Zero, 0x02);
            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                return;
            }

            try
            {
                for (uint i = 0; ; i++)
                {
                    var info = new SpDeviceInfo { Size = (uint)Marshal.SizeOf<SpDeviceInfo>() };
                    if (!SetupDiEnumDeviceInfo(set, i, ref info))
                    {
                        break;
                    }

                    string name = SpProperty(set, ref info, 0x0C);
                    if (name.Length == 0)
                    {
                        name = SpProperty(set, ref info, 0x00);
                    }

                    name = name.Trim();
                    if (name.Length == 0
                        || name.IndexOf("hub", StringComparison.OrdinalIgnoreCase) < 0
                        || name.IndexOf("root", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    if (name.StartsWith("Generic ", StringComparison.OrdinalIgnoreCase))
                    {
                        name = name.Substring(8);
                    }

                    var id = new StringBuilder(512);
                    if (!SetupDiGetDeviceInstanceIdW(set, ref info, id, (uint)id.Capacity, out _))
                    {
                        continue;
                    }

                    string instance = id.ToString();
                    int vid = instance.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
                    int pid = instance.IndexOf("PID_", StringComparison.OrdinalIgnoreCase);
                    if (vid < 0 || pid < 0 || instance.Length < pid + 8)
                    {
                        continue;
                    }

                    string label = name + " " + instance.Substring(vid + 4, 4) + ":" + instance.Substring(pid + 4, 4);
                    if (items.Any(item => string.Equals(item.Name, label, StringComparison.OrdinalIgnoreCase)))
                    {
                        string where = SpProperty(set, ref info, 0x0D);
                        if (where.Length > 0)
                        {
                            label = label + " (" + HubPlace(where) + ")";
                        }

                        if (items.Any(item => string.Equals(item.Name, label, StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }
                    }

                    items.Add(new DeviceBattery
                    {
                        Name = label,
                        Detail = "USB",
                        Shape = DeviceShape.Hub,
                        Bus = instance.Substring(vid + 4, 4) + ":" + instance.Substring(pid + 4, 4),
                    });
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        // "Port_#0009.Hub_#0005" is where a hub sits on the tree; the numbers are the only part
        // of it anyone can act on.
        private static string HubPlace(string location)
        {
            int hub = NumberAfter(location, "Hub_#");
            int port = NumberAfter(location, "Port_#");
            if (hub > 0 && port > 0)
            {
                return "hub " + hub + " · port " + port;
            }

            return location;
        }

        private static int NumberAfter(string text, string marker)
        {
            int at = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return 0;
            }

            int start = at + marker.Length;
            int end = start;
            while (end < text.Length && char.IsDigit(text[end]))
            {
                end++;
            }

            return end > start && int.TryParse(text.Substring(start, end - start), out int value) ? value : 0;
        }

        private static string SpProperty(IntPtr set, ref SpDeviceInfo info, uint property)
        {
            var buffer = new byte[1024];
            if (!SetupDiGetDeviceRegistryPropertyW(set, ref info, property, out _, buffer, (uint)buffer.Length, out uint got))
            {
                return string.Empty;
            }

            return Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(got, buffer.Length)).TrimEnd('\0');
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SpDeviceInfo
        {
            public uint Size;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid guid, string? instance, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_Interface_ListW(ref Guid guid, string? instance, IntPtr buffer, uint length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Parent(out uint parent, uint devInst, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_IDW(uint devInst, StringBuilder buffer, uint size, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SpDeviceInfo info);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SpDeviceInfo info, StringBuilder id, uint size, out uint required);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref SpDeviceInfo info, uint property, out uint type, byte[] buffer, uint size, out uint required);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(IntPtr handle, uint code, byte[]? input, uint inSize, byte[] output, uint outSize, out uint returned, IntPtr overlapped);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        // The HID driver names every mouse, keyboard and headset plugged into this machine, so
        // they can be listed whether or not anyone sells a battery protocol for them. Windows
        // gives no percentage for them here — the row reports the link and leaves the number out.
        private static void AddHidPeripherals(List<DeviceBattery> items)
        {
            var seen = new HashSet<(ushort, ushort, DeviceShape)>();
            foreach (GamepadEntry entry in HidGamepads.Read())
            {
                // Controllers already have their own row, radio or no radio, and a dongle named
                // after its radio is not a peripheral worth a card of its own.
                if (entry.Shape == DeviceShape.Gamepad || entry.Name == null || XInputReader.IsRadio(entry.Name))
                {
                    continue;
                }

                if (!seen.Add((entry.VendorId, entry.ProductId, entry.Shape)))
                {
                    continue;
                }

                string name = entry.Name!;
                DeviceShape shape = entry.Shape;
                string? bus = entry.Bluetooth ? null : $"{entry.VendorId:X4}:{entry.ProductId:X4}";

                // A collection that is being reloaded can answer with only the front of its product
                // string ("Razer Seire"); the full name heard before is the one this device goes by,
                // so a reload cannot rename the row and leave the old one behind as a stranger.
                if (bus != null && _peripherals.TryGetValue(bus, out DeviceBattery? known)
                    && name.Length < known.Name.Length
                    && known.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    name = known.Name;
                    shape = known.Shape;
                }

                if (items.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                items.Add(new DeviceBattery
                {
                    Name = name,
                    Detail = entry.Bluetooth ? "Bluetooth" : "USB",
                    Shape = shape,
                    Bus = bus,
                });
            }
        }

        private static bool IsTrue(IReadOnlyDictionary<string, object> properties, string key)
        {
            return properties.TryGetValue(key, out object? value) && value is bool flag && flag;
        }

        private static int? Number(IReadOnlyDictionary<string, object> properties, string key)
        {
            if (!properties.TryGetValue(key, out object? value) || value is string)
            {
                return null;
            }

            try
            {
                return value is IConvertible convertible ? Convert.ToInt32(convertible) : null;
            }
            catch
            {
                return null;
            }
        }

        private static string? Text(IReadOnlyDictionary<string, object> properties, string key)
        {
            return properties.TryGetValue(key, out object? value) ? value as string : null;
        }
    }

    internal static class LowAlert
    {
        private const string KeyPath = AppInfo.RegistryKey;

        // 0 means "do not alert". One list for the window, the tray and the per-device dialog, so the
        // choices offered cannot drift apart.
        public static readonly int[] Steps = { 0, 5, 10, 15, 20, 25, 30, 35, 40, 50 };

        public static int Threshold { get; private set; } = 20;

        public static void Load()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                if (key?.GetValue("LowAlert") is int saved)
                {
                    Threshold = Math.Clamp(saved, 0, 99);
                }
            }
            catch
            {
            }
        }

        public static void Save(int percent)
        {
            Threshold = Math.Clamp(percent, 0, 99);
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue("LowAlert", Threshold);
            }
            catch
            {
            }
        }
    }

    internal static class TraySource
    {
        private const string KeyPath = AppInfo.RegistryKey;

        // Empty means "follow whichever device is lowest"; otherwise "p:<name>" or "d:<name>".
        public static string Key { get; private set; } = string.Empty;

        public static void Load()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                Key = key?.GetValue("TraySource") as string ?? string.Empty;
            }
            catch
            {
            }
        }

        public static void Save(string key)
        {
            Key = key;
            try
            {
                using var registry = Registry.CurrentUser.CreateSubKey(KeyPath);
                registry?.SetValue("TraySource", key);
            }
            catch
            {
            }
        }
    }

    internal enum TrayStyle { Auto, Glyph, Percent, Ring, Capsule, Badge }

    internal enum ListSort { Detected, Level, Name, State }

    internal enum CardDensity { Compact, Comfortable }

    // What the notification card shows beside the message. Windows' own balloons only carry the
    // three system glyphs, so the app paints its own card and this is what goes in it.
    internal enum NoticeIcon { Device, App }

    // The full card with a title and a body, or a single line for anyone who wants the alert to
    // take the least room on screen.
    internal enum NoticeStyle { Card, Line }

    // How the card arrives and leaves. Fade and Slide both go through opacity, so the card never
    // flashes in whole; None appears and disappears the instant it is made.
    internal enum NoticeMotion { None, Fade, Slide }

    // The knobs that used to be hard-coded numbers or unconditional toasts. One registry value holds
    // them as name=number pairs, and every reader clamps what it finds, so a hand-edited or half
    // written value falls back to the default instead of taking the whole feature set with it.
    internal static class Options
    {
        private const string KeyPath = AppInfo.RegistryKey;
        private const string ValueName = "Options";

        public static TrayStyle Tray { get; set; } = TrayStyle.Auto;

        // 0 means the tooltip lists every device; Windows only shows 127 characters, so a cap is
        // the honest way to keep the tail from being cut mid-name.
        public static int TooltipLines { get; set; }

        // Devices with no number are counted ("+3") instead of spelled out when true.
        public static bool TooltipQuiet { get; set; } = true;
        public static ListSort Sort { get; set; } = ListSort.Detected;
        public static CardDensity Density { get; set; } = CardDensity.Compact;

        // The window's other room: the same devices as artwork standing on a shelf instead of as
        // rows. It is a view of the same readings, so it lives beside the sort order, not in a
        // store of its own.
        public static bool Shelf { get; set; }

        // 0 lets the grid pick the columns from the window width.
        public static int Columns { get; set; }
        public static int ScanMs { get; set; } = 500;
        public static bool Sound { get; set; }
        public static bool Presence { get; set; } = true;

        // Arrivals and departures answer different questions, so they switch separately: a device
        // that keeps re-pairing is only noise on the departure side, and a device he plugs in on
        // purpose is the one arrival he wants to hear about.
        public static bool AnnounceJoin { get; set; } = true;
        public static bool AnnounceLeave { get; set; } = true;

        // How long a device must stay away before its departure is announced. A receiver that drops
        // one reply, or a pad that re-pairs in a second, is gone for a moment and not news; 0 keeps
        // the old immediate announcement.
        public static int GraceSeconds { get; set; } = 15;
        public static bool ChargingEvents { get; set; }
        public static bool QuietHours { get; set; }
        public static int QuietFrom { get; set; } = 23 * 60;
        public static int QuietTo { get; set; } = 7 * 60;

        // 0 keeps the old behaviour: one toast per discharge episode. Anything above re-announces a
        // device that is still low, which is what a pad left switched on overnight needs.
        public static int RepeatMinutes { get; set; }
        public static bool History { get; set; }

        // The card that carries an alert shows the device it is about; the app icon is the other
        // answer for anyone who wants one mark for every notification.
        public static NoticeIcon NoticeIcon { get; set; } = NoticeIcon.Device;

        public static NoticeStyle NoticeStyle { get; set; } = NoticeStyle.Card;
        public static NoticeMotion NoticeMotion { get; set; } = NoticeMotion.Fade;

        // A model this app has never heard of is asked of its maker's own site. Off means the dialog
        // only ever shows what is already inside the app, and the device's name goes nowhere.
        public static bool Online { get; set; } = true;

        public static event Action? Changed;

        // The quiet window may cross midnight, and a window that starts and ends at the same minute
        // is a request for silence all day, not none.
        public static bool MutedNow
        {
            get
            {
                if (!QuietHours)
                {
                    return false;
                }

                int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
                return QuietFrom == QuietTo
                    || (QuietFrom <= QuietTo
                        ? now >= QuietFrom && now < QuietTo
                        : now >= QuietFrom || now < QuietTo);
            }
        }

        public static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

        public static void Load()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                if (key?.GetValue(ValueName) as string is not string saved || saved.Length == 0)
                {
                    return;
                }

                foreach (string pair in saved.Split(';'))
                {
                    int equals = pair.IndexOf('=');
                    if (equals <= 0 || !int.TryParse(pair.Substring(equals + 1), out int value))
                    {
                        continue;
                    }

                    switch (pair.Substring(0, equals))
                    {
                        case "tray": Tray = (TrayStyle)Math.Clamp(value, 0, 5); break;
                        case "lines": TooltipLines = Math.Clamp(value, 0, 12); break;
                        case "quiet": TooltipQuiet = value != 0; break;
                        case "sort": Sort = (ListSort)Math.Clamp(value, 0, 3); break;
                        case "density": Density = (CardDensity)Math.Clamp(value, 0, 1); break;
                        case "shelf": Shelf = value != 0; break;
                        case "columns": Columns = Math.Clamp(value, 0, 6); break;
                        case "scan": ScanMs = Math.Clamp(value, 250, 30000); break;
                        case "sound": Sound = value != 0; break;
                        case "presence": Presence = value != 0; break;
                        case "join": AnnounceJoin = value != 0; break;
                        case "leave": AnnounceLeave = value != 0; break;
                        case "grace": GraceSeconds = Math.Clamp(value, 0, 120); break;
                        case "charge": ChargingEvents = value != 0; break;
                        case "qhours": QuietHours = value != 0; break;
                        case "qfrom": QuietFrom = Math.Clamp(value, 0, 1439); break;
                        case "qto": QuietTo = Math.Clamp(value, 0, 1439); break;
                        case "repeat": RepeatMinutes = Math.Clamp(value, 0, 720); break;
                        case "history": History = value != 0; break;
                        case "notice": NoticeIcon = (NoticeIcon)Math.Clamp(value, 0, 1); break;
                        case "nstyle": NoticeStyle = (NoticeStyle)Math.Clamp(value, 0, 1); break;
                        case "nmotion": NoticeMotion = (NoticeMotion)Math.Clamp(value, 0, 2); break;
                        case "online": Online = value != 0; break;
                    }
                }
            }
            catch
            {
            }
        }

        public static void Save()
        {
            var text = new StringBuilder();
            void Add(string name, int value) => text.Append(name).Append('=').Append(value).Append(';');

            Add("tray", (int)Tray);
            Add("lines", TooltipLines);
            Add("quiet", TooltipQuiet ? 1 : 0);
            Add("sort", (int)Sort);
            Add("density", (int)Density);
            Add("shelf", Shelf ? 1 : 0);
            Add("columns", Columns);
            Add("scan", ScanMs);
            Add("sound", Sound ? 1 : 0);
            Add("presence", Presence ? 1 : 0);
            Add("join", AnnounceJoin ? 1 : 0);
            Add("leave", AnnounceLeave ? 1 : 0);
            Add("grace", GraceSeconds);
            Add("charge", ChargingEvents ? 1 : 0);
            Add("qhours", QuietHours ? 1 : 0);
            Add("qfrom", QuietFrom);
            Add("qto", QuietTo);
            Add("repeat", RepeatMinutes);
            Add("history", History ? 1 : 0);
            Add("notice", (int)NoticeIcon);
            Add("nstyle", (int)NoticeStyle);
            Add("nmotion", (int)NoticeMotion);
            Add("online", Online ? 1 : 0);

            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue(ValueName, text.ToString());
            }
            catch
            {
            }

            Changed?.Invoke();
        }
    }

    internal sealed class DeviceTuning
    {
        // A name the app prints instead of the one the driver reports. The device itself is not
        // renamed and nothing leaves the machine.
        public string? Label { get; set; }

        public bool Hidden { get; set; }

        // Null keeps the silhouette the app detected; a number forces one, for the pads whose name
        // matches no known pattern.
        public int? Shape { get; set; }

        // Null follows the global threshold, a number overrides it, and Muted silences this device.
        public int? Alert { get; set; }

        public bool Muted { get; set; }

        // A row can stay in the window and still be left out of the tray tooltip.
        public bool TrayLine { get; set; } = true;

        // The card's chip shows the picture he chose for the device; this keeps the device type
        // icon there instead, for the rows where a photo reads worse than the shape.
        public bool IconOnly { get; set; }

        // The program or page that opens this device's own settings, when he linked one himself or
        // when the maker's app is not registered with Windows the way the catalog names it. A file
        // path starts a program; an http(s) or ms-windows-store link opens that page.
        public string? App { get; set; }

        // His page for this device, used for the link row and as the source of an automatic
        // picture. His word outranks the catalog, because that is the page he wants.
        public string? Site { get; set; }

        // Set when he removes the picture the app imported by itself: without it the drawer would
        // put the maker's picture back on the next run, and removing it would mean nothing.
        public bool NoAutoPic { get; set; }

        public bool IsDefault =>
            Label == null && !Hidden && Shape == null && Alert == null && !Muted && TrayLine
            && !IconOnly && App == null && Site == null && !NoAutoPic;
    }

    // Per-device customisation, keyed by the same "p:<name>" / "d:<name>" the tray source already
    // uses. The name is the identity because that is what every reader deduplicates on; a second
    // unit of the same model shares its settings, which is the honest limit of what is readable.
    internal static class PerDevice
    {
        private const string KeyPath = AppInfo.RegistryKey;
        private const string ValueName = "Devices";

        private static readonly Dictionary<string, DeviceTuning> _items =
            new Dictionary<string, DeviceTuning>(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;

        public static event Action? Changed;

        public static string PadKey(PadInfo pad) => "p:" + pad.Name;

        public static string DeviceKey(DeviceBattery device) => "d:" + device.Name;

        public static DeviceTuning Get(string key)
        {
            EnsureLoaded();
            return _items.TryGetValue(key, out DeviceTuning? tuning) ? tuning : new DeviceTuning();
        }

        public static IEnumerable<string> StoredKeys
        {
            get
            {
                EnsureLoaded();
                return _items.Keys.ToList();
            }
        }

        public static string Label(string key, string detected) => Get(key).Label ?? detected;

        public static bool Hidden(string key) => Get(key).Hidden;

        public static DeviceShape Shape(string key, DeviceShape detected)
        {
            int? forced = Get(key).Shape;
            return forced is int value && Enum.IsDefined(typeof(DeviceShape), value)
                ? (DeviceShape)value
                : detected;
        }

        public static int Threshold(string key, int fallback) => Get(key).Alert ?? fallback;

        public static bool AlertsAllowed(string key) => !Get(key).Muted;

        // Read-modify-write in one step, so a dialog cannot drop a field it never touched.
        public static void Edit(string key, Action<DeviceTuning> change)
        {
            DeviceTuning tuning = Get(key);
            change(tuning);
            Update(key, tuning);
        }

        public static void Update(string key, DeviceTuning tuning)
        {
            EnsureLoaded();
            if (tuning.IsDefault)
            {
                _items.Remove(key);
            }
            else
            {
                _items[key] = tuning;
            }

            Write();
        }

        // One write for a whole selection, so ticking five devices does not rewrite the stored
        // map five times and rebuild the tray menu between each.
        public static void Hide(IEnumerable<string> keys)
        {
            EnsureLoaded();
            bool changed = false;
            foreach (string key in keys)
            {
                if (!_items.TryGetValue(key, out DeviceTuning? tuning))
                {
                    tuning = new DeviceTuning();
                    _items[key] = tuning;
                }

                if (!tuning.Hidden)
                {
                    tuning.Hidden = true;
                    changed = true;
                }
            }

            if (changed)
            {
                Write();
            }
        }

        public static void Forget(string key)
        {
            EnsureLoaded();
            if (_items.Remove(key))
            {
                Write();
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                if (key?.GetValue(ValueName) as string is string saved && saved.Length > 0)
                {
                    Dictionary<string, DeviceTuning>? read =
                        JsonSerializer.Deserialize<Dictionary<string, DeviceTuning>>(saved);
                    if (read != null)
                    {
                        foreach (var pair in read)
                        {
                            _items[pair.Key] = pair.Value;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void Write()
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue(ValueName, JsonSerializer.Serialize(_items));
            }
            catch
            {
            }

            Changed?.Invoke();
        }
    }

    // Every device this PC has actually seen, kept past the moment it leaves, so a case can show
    // the pieces it knows while the device is unplugged or asleep. Under the same key PerDevice
    // uses, so the stored name, picture and settings stay attached to the piece.
    internal static class SeenDevices
    {
        private sealed class Entry
        {
            public string Name { get; set; } = string.Empty;
            public int Shape { get; set; }
            public long Last { get; set; }
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Entry> _items = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;
        private static DateTime _written;

        internal sealed record Seen(string Key, string Name, DeviceShape Shape, DateTime Last);

        private static string FilePath => Path.Combine(AppInfo.DataFolder, "seen.json");

        public static void Note(string key, string name, DeviceShape shape)
        {
            lock (Gate)
            {
                EnsureLoaded();
                if (!_items.TryGetValue(key, out Entry? entry))
                {
                    entry = new Entry();
                    _items[key] = entry;
                }

                bool changed = entry.Name != name || entry.Shape != (int)shape;
                entry.Name = name;
                entry.Shape = (int)shape;
                entry.Last = DateTime.Now.Ticks;
                // Presence ticks every second or two; the file is worth rewriting only when what it
                // says changed, or now and then so the last-seen time stays close to the truth.
                if (changed || (DateTime.UtcNow - _written).TotalMinutes >= 15)
                {
                    Write();
                }
            }
        }

        public static List<Seen> All()
        {
            lock (Gate)
            {
                EnsureLoaded();
                var list = new List<Seen>(_items.Count);
                foreach (var pair in _items)
                {
                    DeviceShape shape = Enum.IsDefined(typeof(DeviceShape), pair.Value.Shape)
                        ? (DeviceShape)pair.Value.Shape
                        : DeviceShape.Other;
                    long ticks = Math.Clamp(pair.Value.Last, DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks);
                    list.Add(new Seen(pair.Key, pair.Value.Name, shape, new DateTime(ticks)));
                }

                return list;
            }
        }

        public static void Forget(string key)
        {
            lock (Gate)
            {
                EnsureLoaded();
                if (_items.Remove(key))
                {
                    Write();
                }
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            try
            {
                if (File.ReadAllText(FilePath) is string saved && saved.Length > 0)
                {
                    Dictionary<string, Entry>? read = JsonSerializer.Deserialize<Dictionary<string, Entry>>(saved);
                    if (read != null)
                    {
                        foreach (var pair in read)
                        {
                            _items[pair.Key] = pair.Value;
                        }
                    }
                }
            }
            catch
            {
                // A missing or unreadable file starts the shelf empty, never blocks the scan.
            }

            _written = DateTime.UtcNow;
        }

        private static void Write()
        {
            _written = DateTime.UtcNow;
            try
            {
                Directory.CreateDirectory(AppInfo.DataFolder);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_items));
            }
            catch
            {
            }
        }
    }

    // The readings the app already takes, kept for a day so a card can show where a battery has been
    // instead of only where it is. Only a change is written, so a device that sits at 60% for a week
    // costs one line, and the file is rewritten when it grows past a day of silence.
    internal static class HistoryLog
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, List<Entry>> _series =
            new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _lastSeen =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;

        private const int KeepHours = 30;
        private const int MaxPoints = 400;

        // Bumped when a sample lands, so a view can tell the trend moved without re-reading every
        // series to find out.
        private static int _revision;
        public static int Revision => Volatile.Read(ref _revision);

        private readonly struct Entry
        {
            public Entry(DateTime at, int percent, bool charging)
            {
                At = at;
                Percent = percent;
                Charging = charging;
            }

            public DateTime At { get; }
            public int Percent { get; }
            public bool Charging { get; }
        }

        private static string FilePath => Path.Combine(AppInfo.DataFolder, "history.tsv");

        public static void Record(string key, int? percent, bool charging, bool online)
        {
            if (!Options.History)
            {
                return;
            }

            lock (Gate)
            {
                EnsureLoaded();
                if (online)
                {
                    _lastSeen[key] = DateTime.Now;
                }

                if (!percent.HasValue)
                {
                    return;
                }

                if (_series.TryGetValue(key, out List<Entry>? points)
                    && points.Count > 0
                    && points[^1].Percent == percent.Value
                    && points[^1].Charging == charging)
                {
                    return;
                }

                Append(key, percent.Value, charging);
            }
        }

        // Oldest first, at most `points` samples, for the sparkline.
        public static List<int> Series(string key, int points)
        {
            lock (Gate)
            {
                EnsureLoaded();
                if (!_series.TryGetValue(key, out List<Entry>? stored) || stored.Count == 0)
                {
                    return new List<int>();
                }

                var values = new List<int>(Math.Min(points, stored.Count));
                foreach (Entry entry in stored.Skip(Math.Max(0, stored.Count - points)))
                {
                    values.Add(entry.Percent);
                }

                return values;
            }
        }

        public static DateTime? LastSeen(string key)
        {
            lock (Gate)
            {
                EnsureLoaded();
                return _lastSeen.TryGetValue(key, out DateTime at) ? at : null;
            }
        }

        public static int Count(string key)
        {
            lock (Gate)
            {
                EnsureLoaded();
                return _series.TryGetValue(key, out List<Entry>? stored) ? stored.Count : 0;
            }
        }

        // Samples held across every device, so the options dialog can say what clearing removes
        // instead of leaving that to be guessed.
        public static int Total
        {
            get
            {
                lock (Gate)
                {
                    EnsureLoaded();
                    return _series.Values.Sum(points => points.Count);
                }
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                try
                {
                    if (File.Exists(FilePath))
                    {
                        File.Delete(FilePath);
                    }
                }
                catch
                {
                }

                _series.Clear();
                _lastSeen.Clear();
                _loaded = true;
                Interlocked.Increment(ref _revision);
            }
        }

        private static void Append(string key, int percent, bool charging)
        {
            var line = $"{DateTime.Now.Ticks}\t{key}\t{percent}\t{(charging ? 1 : 0)}";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, line + Environment.NewLine);
                Remember(key, DateTime.Now, percent, charging);
                Interlocked.Increment(ref _revision);

                if (_series.Count > 0 && _series.Values.Sum(points => points.Count) > 6000)
                {
                    Trim();
                }
            }
            catch
            {
            }
        }

        private static void Remember(string key, DateTime at, int percent, bool charging)
        {
            if (!_series.TryGetValue(key, out List<Entry>? points))
            {
                points = new List<Entry>();
                _series[key] = points;
            }

            points.Add(new Entry(at, percent, charging));
            if (points.Count > MaxPoints)
            {
                points.RemoveRange(0, points.Count - MaxPoints);
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                DateTime floor = DateTime.Now.AddHours(-KeepHours);
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string[] parts = raw.Split('\t');
                    if (parts.Length < 4
                        || !long.TryParse(parts[0], out long ticks)
                        || !int.TryParse(parts[2], out int percent))
                    {
                        continue;
                    }

                    var at = new DateTime(ticks);
                    if (at < floor)
                    {
                        continue;
                    }

                    Remember(parts[1], at, percent, parts[3] == "1");
                    _lastSeen[parts[1]] = _lastSeen.TryGetValue(parts[1], out DateTime known) && known > at
                        ? known
                        : at;
                }
            }
            catch
            {
            }
        }

        private static void Trim()
        {
            DateTime floor = DateTime.Now.AddHours(-KeepHours);
            var kept = new List<string>();
            foreach (KeyValuePair<string, List<Entry>> pair in _series)
            {
                pair.Value.RemoveAll(entry => entry.At < floor);
                if (pair.Value.Count == 0)
                {
                    continue;
                }

                foreach (Entry entry in pair.Value)
                {
                    kept.Add($"{entry.At.Ticks}\t{pair.Key}\t{entry.Percent}\t{(entry.Charging ? 1 : 0)}");
                }
            }

            try
            {
                File.WriteAllLines(FilePath, kept);
            }
            catch
            {
            }
        }
    }

    internal static class IconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        // The tray asks for the small-icon metric, which Windows scales with the display: 48px on
        // his 300% monitor. Drawing at that size is what keeps the glyph sharp there; the old 32px
        // bitmap was stretched by the shell, which is what made it look soft and dated.
        private const int SmCxSmIcon = 49;

        public static int TraySize()
        {
            int size = GetSystemMetrics(SmCxSmIcon);
            return size >= 16 && size <= 128 ? size : 32;
        }

        public static Icon CreateLive(int? percent, bool charging, BattKind kind, bool dark)
        {
            using var bmp = DrawLive(percent, charging, kind, TraySize(), dark);
            IntPtr handle = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(handle);
                return (Icon)temp.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        private static readonly Color Charging = Color.FromArgb(90, 170, 255);

        // The tray glyph follows one device. Number prints the percent above a slim gauge; Capsule
        // keeps the battery silhouette and washes the level behind the digits; Badge is the tinted
        // squircle; Percent prints the number alone; Ring draws charge as an arc; Glyph leaves the
        // number out. None of them invent a number: with nothing reported they all fall back to the
        // state glyph.
        public static Bitmap DrawLive(int? percent, bool charging, BattKind kind, int size, bool dark)
        {
            Color edge = dark ? Color.FromArgb(235, 235, 235) : Color.FromArgb(80, 80, 80);
            if (percent == null)
            {
                return Draw(kind, size, edge);
            }

            TrayStyle style = Options.Tray;
            var bmp = new Bitmap(size, size);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float s = size / 32f;
            Color level = Theme.Battery(percent.Value);
            Color ink = charging ? Charging : level;
            int value = Math.Clamp(percent.Value, 0, 100);
            string digits = value.ToString();

            switch (style)
            {
                case TrayStyle.Ring:
                    Ring(g, s, dark, ink, value, digits, edge);
                    break;

                case TrayStyle.Glyph:
                    Capsule(g, s, edge, ink, value, false);
                    break;

                case TrayStyle.Capsule:
                    Capsule(g, s, edge, ink, value, true);
                    Digits(g, digits, 13f * s, 6.5f * s, edge, new RectangleF(3.4f * s, 9.4f * s, 22f * s, 13.4f * s), 20f * s);
                    break;

                case TrayStyle.Badge:
                    Badge(g, s, ink, value, digits, edge, dark);
                    break;

                case TrayStyle.Percent:
                    Digits(g, digits, 22f * s, 9f * s, dark ? ink : Shade(ink), new RectangleF(0f, 0.5f * s, 32f * s, 28f * s), 30f * s);
                    break;

                default:
                    Digits(g, digits, 16.5f * s, 7f * s, edge, new RectangleF(0f, -1.5f * s, 30f * s, 23.5f * s), 26f * s);
                    Gauge(g, 3f * s, 23f * s, 26f * s, 4.2f * s, ink, value, edge);
                    break;
            }

            // The badge rides the top corner wherever the digits leave it free. Percent prints a
            // number that fills the whole square, so there the colour change is the charging cue.
            if (charging && style != TrayStyle.Glyph && style != TrayStyle.Percent)
            {
                Bolt(g, s, dark);
            }

            return bmp;
        }

        // A number over a slim gauge: no outline to fight the digits, and the level never hides
        // the number the way a fill behind same-coloured text used to.
        private static void Gauge(Graphics g, float x, float y, float width, float height, Color ink, int value, Color edge)
        {
            using (var track = new SolidBrush(Color.FromArgb(95, edge)))
            using (var path = Rounded(new RectangleF(x, y, width, height), height / 2f))
            {
                g.FillPath(track, path);
            }

            float fill = Math.Max(height, width * value / 100f);
            using var brush = new SolidBrush(ink);
            using var bar = Rounded(new RectangleF(x, y, fill, height), height / 2f);
            g.FillPath(brush, bar);
        }

        // The battery silhouette, modernised: one capsule with no squared-off body, a small cap, and
        // the level washed behind the digits so the number stays readable at any percentage.
        private static void Capsule(Graphics g, float s, Color edge, Color ink, int value, bool digits)
        {
            var body = new RectangleF(1.2f * s, 7.5f * s, 26.4f * s, 17f * s);
            using (var pen = new Pen(edge, Math.Max(1.6f, 1.9f * s)))
            using (var path = Rounded(body, 8.5f * s))
            {
                g.DrawPath(pen, path);
            }

            using (var nub = new SolidBrush(edge))
            using (var cap = Rounded(new RectangleF(28f * s, 13f * s, 2.6f * s, 6f * s), 1.3f * s))
            {
                g.FillPath(nub, cap);
            }

            var inner = new RectangleF(3.4f * s, 9.6f * s, 22f * s, 12.8f * s);
            float fill = inner.Width * value / 100f;
            if (fill > 0.5f)
            {
                using var brush = new SolidBrush(digits ? Color.FromArgb(120, ink) : ink);
                using var path = Rounded(new RectangleF(inner.X, inner.Y, fill, inner.Height), 6.4f * s);
                g.FillPath(brush, path);
            }
        }

        private static void Ring(Graphics g, float s, bool dark, Color ink, int value, string digits, Color edge)
        {
            var circle = new RectangleF(4f * s, 4f * s, 24f * s, 24f * s);
            float width = Math.Max(2f, 4f * s);
            using (var track = new Pen(dark ? Color.FromArgb(72, 72, 72) : Color.FromArgb(216, 216, 216), width))
            {
                track.StartCap = LineCap.Round;
                track.EndCap = LineCap.Round;
                g.DrawArc(track, circle, 0f, 360f);
            }

            using (var sweep = new Pen(ink, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(sweep, circle, -90f, Math.Max(9f, 360f * value / 100f));
            }

            Digits(g, digits, 11.5f * s, 6f * s, edge, new RectangleF(6f * s, 10f * s, 20f * s, 13f * s), 15f * s);
        }

        // The squircle badge: tinted plate, level-coloured number, and the gauge along its foot.
        private static void Badge(Graphics g, float s, Color ink, int value, string digits, Color edge, bool dark)
        {
            var plate = new RectangleF(2f * s, 2f * s, 28f * s, 28f * s);
            using (var fill = new SolidBrush(Color.FromArgb(dark ? 52 : 40, ink)))
            using (var path = Rounded(plate, 8f * s))
            {
                g.FillPath(fill, path);
            }

            using (var pen = new Pen(Color.FromArgb(95, ink), Math.Max(1.2f, 1.4f * s)))
            using (var path = Rounded(plate, 8f * s))
            {
                g.DrawPath(pen, path);
            }

            Digits(g, digits, 16.5f * s, 7f * s, dark ? ink : Shade(ink), new RectangleF(2f * s, 1.4f * s, 28f * s, 21f * s), 23f * s);
            Gauge(g, 6.5f * s, 23.4f * s, 19f * s, 3.4f * s, ink, value, edge);
        }

        private static void Digits(Graphics g, string text, float em, float minimum, Color ink, RectangleF box, float maxWidth)
        {
            using Font probe = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
            SizeF measured = g.MeasureString(text, probe);
            float fitted = measured.Width > maxWidth ? Math.Max(minimum, em * maxWidth / measured.Width) : em;
            using Font font = fitted == em ? probe : new Font("Segoe UI", fitted, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(ink);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, brush, box, format);
        }

        // Light backgrounds need the level colour darkened before it is used as ink: the light
        // taskbar is nearly white, and the pastel level colours all but vanish on it.
        private static Color Shade(Color color) =>
            Color.FromArgb(color.A, (int)(color.R * 0.72f), (int)(color.G * 0.72f), (int)(color.B * 0.72f));

        private static void Bolt(Graphics g, float s, bool dark)
        {
            float cx = 27.2f * s;
            float cy = 5.4f * s;
            float r = 4.6f * s;
            using (var ring = new SolidBrush(dark ? Color.FromArgb(255, 30, 30, 30) : Color.FromArgb(255, 246, 246, 246)))
            {
                g.FillEllipse(ring, cx - r - 1.3f * s, cy - r - 1.3f * s, 2f * (r + 1.3f * s), 2f * (r + 1.3f * s));
            }

            using (var disc = new SolidBrush(Charging))
            {
                g.FillEllipse(disc, cx - r, cy - r, 2f * r, 2f * r);
            }

            using var white = new SolidBrush(Color.White);
            g.FillPolygon(white, new[]
            {
                new PointF(cx + 1.2f * s, cy - 3.2f * s),
                new PointF(cx - 2.0f * s, cy + 0.6f * s),
                new PointF(cx - 0.2f * s, cy + 0.6f * s),
                new PointF(cx - 1.1f * s, cy + 3.2f * s),
                new PointF(cx + 2.0f * s, cy - 0.6f * s),
                new PointF(cx + 0.2f * s, cy - 0.6f * s),
            });
        }

        public static Bitmap Draw(BattKind kind, int size, Color? outline = null)
        {
            var bmp = new Bitmap(size, size);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float s = size / 32f;
            var edge = kind == BattKind.None || kind == BattKind.Off
                ? Color.FromArgb(150, 150, 150)
                : outline ?? Color.FromArgb(240, 240, 240);

            var body = new RectangleF(1.2f * s, 7.5f * s, 26.4f * s, 17f * s);
            using (var pen = new Pen(edge, Math.Max(1.6f, 1.9f * s)))
            using (var path = Rounded(body, 8.5f * s))
            {
                g.DrawPath(pen, path);
            }

            using (var nub = new SolidBrush(edge))
            using (var cap = Rounded(new RectangleF(28f * s, 13f * s, 2.6f * s, 6f * s), 1.3f * s))
            {
                g.FillPath(nub, cap);
            }

            switch (kind)
            {
                case BattKind.Wired:
                    using (var bolt = new SolidBrush(Charging))
                    {
                        g.FillPolygon(bolt, new[]
                        {
                            new PointF(17.2f * s, 9.2f * s),
                            new PointF(11.2f * s, 17.8f * s),
                            new PointF(15.1f * s, 17.8f * s),
                            new PointF(13.6f * s, 23.2f * s),
                            new PointF(21.2f * s, 14.8f * s),
                            new PointF(17.2f * s, 14.8f * s),
                            new PointF(19.6f * s, 9.2f * s),
                        });
                    }

                    break;

                case BattKind.Wireless:
                    using (var signalColor = new SolidBrush(Charging))
                    using (var signal = new Pen(signalColor, Math.Max(1.4f, 1.9f * s)))
                    {
                        signal.StartCap = LineCap.Round;
                        signal.EndCap = LineCap.Round;
                        var center = new PointF(12.6f * s, 20.4f * s);
                        for (int ring = 1; ring <= 3; ring++)
                        {
                            float radius = ring * 3.1f * s;
                            g.DrawArc(signal, center.X - radius, center.Y - radius, radius * 2, radius * 2, 225, 90);
                        }

                        g.FillEllipse(signalColor, center.X - 1.4f * s, center.Y - 1.4f * s, 2.8f * s, 2.8f * s);
                    }

                    break;

                case BattKind.None:
                    using (var font = new Font("Segoe UI", 12f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(Color.FromArgb(170, 170, 170)))
                    using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString("?", font, brush, new RectangleF(2f * s, 8.5f * s, 25f * s, 15f * s), format);
                    }

                    break;

                case BattKind.Off:
                    using (var font = new Font("Segoe UI", 11f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var brush = new SolidBrush(Color.FromArgb(130, 130, 130)))
                    using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString("–", font, brush, new RectangleF(2f * s, 8.5f * s, 25f * s, 15f * s), format);
                    }

                    break;

                default:
                    float ratio;
                    Color fill;
                    switch (kind)
                    {
                        case BattKind.Full: ratio = 1f; fill = Color.FromArgb(80, 200, 120); break;
                        case BattKind.Medium: ratio = 0.66f; fill = Color.FromArgb(240, 190, 60); break;
                        case BattKind.Low: ratio = 0.33f; fill = Color.FromArgb(238, 130, 55); break;
                        case BattKind.Empty: ratio = 0.08f; fill = Color.FromArgb(220, 65, 65); break;
                        default: ratio = 0f; fill = Color.Transparent; break;
                    }

                    var inner = new RectangleF(3.4f * s, 9.6f * s, 22f * s, 12.8f * s);
                    float innerW = inner.Width * ratio;
                    if (innerW > 0.5f)
                    {
                        using var brush = new SolidBrush(fill);
                        using var path = Rounded(new RectangleF(inner.X, inner.Y, innerW, inner.Height), 6.4f * s);
                        g.FillPath(brush, path);
                    }

                    break;
            }

            return bmp;
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            if (d <= 0f || d > r.Width || d > r.Height)
            {
                path.AddRectangle(r);
                return path;
            }

            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // New shapes are appended so the numbers already stored in the per-device settings keep
    // their meaning.
    internal enum DeviceShape { Gamepad, Mouse, Keyboard, Headset, Other, Mic, Camera, Drive, Scanner, Hub }

    internal static class Shapes
    {
        private static readonly Dictionary<(DeviceShape Shape, int Size, Color Ink), Bitmap> Cache =
            new Dictionary<(DeviceShape, int, Color), Bitmap>();

        // A radio slot only ever tells us its name, so the distinctive model words have to be
        // checked before the generic ones (G Pro X Superlight is a mouse, G Pro X is a headset).
        public static DeviceShape Of(string name)
        {
            string n = name.ToLowerInvariant();
            if (IsMic(n))
            {
                return DeviceShape.Mic;
            }

            if (Has(n, "camera", "webcam", "camcorder"))
            {
                return DeviceShape.Camera;
            }

            if (Has(n, "scanner", "scanjet", "scansnap"))
            {
                return DeviceShape.Scanner;
            }

            if (Has(n, "usb hub", "usb 3.0 hub", "usb 2.0 hub"))
            {
                return DeviceShape.Hub;
            }

            if (Has(n, "headset", "headphone", "earbud", "earphone", "airpod", "wh-1", "wh-ch"))
            {
                return DeviceShape.Headset;
            }

            if (Has(n, "keyboard", "keypad", "k400", "k380", "k580", "k780", "mx keys", "azoth", "originc", "keychron", "pop icon"))
            {
                return DeviceShape.Keyboard;
            }

            if (Has(n, "mouse", "trackball", "touch pad mouse", "m585", "m590", "m720", "m750", "m330", "m275", "mx master", "anywhere", "superlight", "g304", "g502", "g903", "g505", "keris", "gladius", "pulsar", "deathadder", "viper mini"))
            {
                return DeviceShape.Mouse;
            }

            if (Has(n, "controller", "gamepad", "joystick", "raikiri", "xbox", "playstation", "dualsense", "dualshock", "joy-con", "joycon", "8bitdo", "flydigi", "rapture", "g pro"))
            {
                return DeviceShape.Gamepad;
            }

            return DeviceShape.Other;
        }

        // A microphone's HID top-level collection is the same telephony usage a headset uses, so the
        // name has to correct it: these are the maker's own ways of spelling a stand-alone mic.
        public static bool IsMic(string name)
        {
            string n = name.ToLowerInvariant();
            return Has(n, "microphone", "seiren", "yeti", "quadcast", "solocast", "mic-", " mic ");
        }

        private static bool Has(string text, params string[] hints)
        {
            foreach (string hint in hints)
            {
                if (text.Contains(hint, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static Bitmap Get(DeviceShape shape, int size, bool dark)
        {
            // Menu rows are disabled, and a disabled image is painted at low strength, so the
            // ink goes brighter than body text to keep the silhouette readable.
            return Get(shape, size, dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(40, 40, 40));
        }

        public static Bitmap Get(DeviceShape shape, int size, Color ink)
        {
            var key = (shape, size, ink);
            if (Cache.TryGetValue(key, out Bitmap? cached))
            {
                return cached;
            }

            Bitmap bmp = Draw(shape, size, ink);
            Cache[key] = bmp;
            return bmp;
        }

        private static Bitmap Draw(DeviceShape shape, int size, Color ink)
        {
            var bmp = new Bitmap(size, size);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            float s = size / 32f;
            using var pen = new Pen(ink, Math.Max(1.2f, 2.4f * s))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            using var fill = new SolidBrush(ink);

            switch (shape)
            {
                case DeviceShape.Gamepad:
                    using (var body = Round.Path(new RectangleF(2 * s, 10 * s, 28 * s, 13 * s), 6.5f * s))
                    {
                        g.DrawPath(pen, body);
                    }

                    g.DrawLine(pen, 8.5f * s, 16.5f * s, 15.5f * s, 16.5f * s);
                    g.DrawLine(pen, 12 * s, 13 * s, 12 * s, 20 * s);
                    g.FillEllipse(fill, 19 * s, 13.5f * s, 3.2f * s, 3.2f * s);
                    g.FillEllipse(fill, 23.4f * s, 17.2f * s, 3.2f * s, 3.2f * s);
                    break;

                case DeviceShape.Mouse:
                    using (var body = new GraphicsPath())
                    {
                        body.AddArc(9 * s, 3 * s, 14 * s, 14 * s, 180, 180);
                        body.AddArc(9 * s, 15 * s, 14 * s, 14 * s, 0, 180);
                        body.CloseFigure();
                        g.DrawPath(pen, body);
                    }

                    g.DrawLine(pen, 16 * s, 3.5f * s, 16 * s, 9 * s);
                    using (var wheel = Round.Path(new RectangleF(14.8f * s, 6 * s, 2.4f * s, 5 * s), 1.2f * s))
                    {
                        g.FillPath(fill, wheel);
                    }

                    break;

                case DeviceShape.Keyboard:
                    using (var frame = Round.Path(new RectangleF(1.5f * s, 8 * s, 29 * s, 16 * s), 3 * s))
                    {
                        g.DrawPath(pen, frame);
                    }

                    for (int row = 0; row < 2; row++)
                    {
                        for (int key = 0; key < 4; key++)
                        {
                            g.FillRectangle(fill, (5 + (key * 6)) * s, (11.5f + (row * 3.4f)) * s, 3.6f * s, 1.8f * s);
                        }
                    }

                    g.FillRectangle(fill, 11 * s, 19.6f * s, 10 * s, 1.8f * s);
                    break;

                case DeviceShape.Headset:
                    g.DrawArc(pen, 6 * s, 5 * s, 20 * s, 20 * s, 180, 180);
                    using (var left = Round.Path(new RectangleF(2.5f * s, 15 * s, 7 * s, 12 * s), 3 * s))
                    using (var right = Round.Path(new RectangleF(22.5f * s, 15 * s, 7 * s, 12 * s), 3 * s))
                    {
                        g.DrawPath(pen, left);
                        g.DrawPath(pen, right);
                    }

                    break;

                case DeviceShape.Mic:
                    using (var head = Round.Path(new RectangleF(11.5f * s, 2.5f * s, 9 * s, 14.5f * s), 4.5f * s))
                    {
                        g.DrawPath(pen, head);
                    }

                    g.DrawLine(pen, 13.5f * s, 8 * s, 18.5f * s, 8 * s);
                    g.DrawLine(pen, 13.5f * s, 11.5f * s, 18.5f * s, 11.5f * s);
                    g.DrawArc(pen, 8 * s, 6 * s, 16 * s, 15 * s, 15, 150);
                    g.DrawLine(pen, 16 * s, 21.2f * s, 16 * s, 26.5f * s);
                    g.DrawLine(pen, 11 * s, 26.8f * s, 21 * s, 26.8f * s);
                    break;

                case DeviceShape.Camera:
                    using (var body = Round.Path(new RectangleF(2.5f * s, 9 * s, 27 * s, 17 * s), 4 * s))
                    {
                        g.DrawPath(pen, body);
                    }

                    using (var hump = new GraphicsPath())
                    {
                        hump.AddLine(10.5f * s, 9.5f * s, 12.5f * s, 5.5f * s);
                        hump.AddLine(12.5f * s, 5.5f * s, 19.5f * s, 5.5f * s);
                        hump.AddLine(19.5f * s, 5.5f * s, 21.5f * s, 9.5f * s);
                        g.DrawPath(pen, hump);
                    }

                    g.DrawEllipse(pen, 11 * s, 12.5f * s, 10 * s, 10 * s);
                    g.FillEllipse(fill, 14.5f * s, 16 * s, 3 * s, 3 * s);
                    break;

                case DeviceShape.Drive:
                    g.DrawEllipse(pen, 6 * s, 5 * s, 20 * s, 6.5f * s);
                    g.DrawEllipse(pen, 6 * s, 20 * s, 20 * s, 6.5f * s);
                    g.DrawLine(pen, 6 * s, 8.2f * s, 6 * s, 23.2f * s);
                    g.DrawLine(pen, 26 * s, 8.2f * s, 26 * s, 23.2f * s);
                    g.FillEllipse(fill, 14.5f * s, 6.7f * s, 3 * s, 3 * s);
                    break;

                case DeviceShape.Scanner:
                    using (var baseBox = Round.Path(new RectangleF(3.5f * s, 16 * s, 25 * s, 10 * s), 2.5f * s))
                    {
                        g.DrawPath(pen, baseBox);
                    }

                    using (var lid = new GraphicsPath())
                    {
                        lid.AddLine(6 * s, 16 * s, 9 * s, 8 * s);
                        lid.AddLine(9 * s, 8 * s, 24 * s, 8 * s);
                        lid.AddLine(24 * s, 8 * s, 28 * s, 16 * s);
                        g.DrawPath(pen, lid);
                    }

                    g.FillEllipse(fill, 22.5f * s, 19.5f * s, 2.4f * s, 2.4f * s);
                    break;

                case DeviceShape.Hub:
                    g.DrawLine(pen, 16 * s, 26.5f * s, 16 * s, 8f * s);
                    using (var head = new GraphicsPath())
                    {
                        head.AddPolygon(new[]
                        {
                            new PointF(16 * s, 3 * s),
                            new PointF(13.2f * s, 7.8f * s),
                            new PointF(18.8f * s, 7.8f * s),
                        });
                        g.FillPath(fill, head);
                    }

                    g.DrawLine(pen, 16 * s, 18.5f * s, 9.5f * s, 14.5f * s);
                    g.DrawLine(pen, 9.5f * s, 14.5f * s, 9.5f * s, 11.8f * s);
                    g.DrawEllipse(pen, 7.4f * s, 7.6f * s, 4.2f * s, 4.2f * s);
                    g.DrawLine(pen, 16 * s, 15.5f * s, 22.5f * s, 11.5f * s);
                    g.DrawLine(pen, 22.5f * s, 11.5f * s, 22.5f * s, 9.6f * s);
                    g.FillRectangle(fill, 20.9f * s, 6.3f * s, 3.2f * s, 3.2f * s);
                    break;

                default:
                    using (var frame = Round.Path(new RectangleF(6 * s, 6 * s, 20 * s, 20 * s), 5 * s))
                    {
                        g.DrawPath(pen, frame);
                    }

                    g.FillEllipse(fill, 13 * s, 13 * s, 6 * s, 6 * s);
                    break;
            }

            return bmp;
        }
    }

    // Unplugging a receiver or pairing a pad away is the one moment Windows knows before our
    // next scan does, so ask it. A device flipping its own switch raises no event at all, which
    // is why the scan loop stays in charge of radio slots.
    internal static class DeviceWatcher
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint NotifyCallback(IntPtr notification, IntPtr context, uint action, IntPtr data, uint dataSize);

        // cbSize is checked against sizeof(CM_NOTIFY_FILTER), and that is 16 header bytes plus the
        // union's widest member (WCHAR InstanceId[200] = 400 bytes).  A smaller size is not a
        // shorthand: the call answers CR_INVALID_DATA and nothing is ever registered.
        [StructLayout(LayoutKind.Sequential, Size = 416)]
        private struct NotifyFilter
        {
            public uint Size;
            public uint Flags;
            public uint FilterType;
            public uint Reserved;
            public Guid ClassGuid;
        }

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Register_Notification(ref NotifyFilter filter, IntPtr context, NotifyCallback callback, out IntPtr notification);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Unregister_Notification(IntPtr notification);

        private static readonly Guid HidInterfaceClass = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        private static NotifyCallback? _callback;
        private static IntPtr _handle;

        // Raised on a worker thread.
        public static event Action? Changed;

        public static void Start()
        {
            if (_handle != IntPtr.Zero || _callback != null)
            {
                return;
            }

            // Native code keeps calling this back, so the delegate has to stay referenced.
            _callback = OnNotify;

            var filter = new NotifyFilter
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyFilter)),
                Flags = 0,
                FilterType = 0,
                Reserved = 0,
                ClassGuid = HidInterfaceClass,
            };

            if (CM_Register_Notification(ref filter, IntPtr.Zero, _callback, out IntPtr handle) != 0)
            {
                _callback = null;
                _handle = IntPtr.Zero;
            }
            else
            {
                _handle = handle;
            }
        }

        public static void Stop()
        {
            if (_handle != IntPtr.Zero)
            {
                CM_Unregister_Notification(_handle);
                _handle = IntPtr.Zero;
            }
        }

        private static uint OnNotify(IntPtr notification, IntPtr context, uint action, IntPtr data, uint dataSize)
        {
            // For an interface-class filter there are only two actions: 0 arrival, 1 removal.
            if (action <= 1)
            {
                Changed?.Invoke();
            }

            return 0;
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly Timer _timer;
        private readonly Dictionary<string, Icon> _liveIcons = new Dictionary<string, Icon>();
        private List<PadInfo> _pads = new List<PadInfo>();
        private List<DeviceBattery> _devices = new List<DeviceBattery>();
        private string _shownKey = string.Empty;
        private StatusForm? _form;
        private AboutForm? _about;
        private bool _disposed;
        private readonly HashSet<string> _present = new HashSet<string>();
        private readonly HashSet<string> _lowAlerted = new HashSet<string>();

        // When a device last earned a low-battery toast, so the repeat delay can hand it another one
        // while it is still sitting low.
        private readonly Dictionary<string, DateTime> _lowAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        // Last charging state seen per device key, so a transition can be named rather than the
        // level being diffed (a pad can start charging without its percentage moving).
        private readonly Dictionary<string, bool> _charging = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // What each device was last seen as, kept between ticks because the tick that reports a
        // removal no longer has a row for the device that left: the label and the setting key are
        // needed to name it, the link to decide whether it really left, and the last reading to tell
        // a battery shutdown from a doze.
        private readonly Dictionary<string, string> _labelOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _settingOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _linkOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (int Percent, bool Charging)> _lastAnswer =
            new Dictionary<string, (int Percent, bool Charging)>(StringComparer.OrdinalIgnoreCase);

        // One toast per shutdown episode: held until the device answers again, so a pad that stays
        // asleep on a dead battery is not re-announced on every tick.
        private readonly HashSet<string> _shutdownAlerted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _presenceReady;

        // A key that fell out of one scan but is back in the next. A single miss is a dropped radio
        // reply or a receiver busy with another reader, not a device leaving the machine, and
        // announcing it anyway is what kept the tray saying devices were reconnecting.
        private readonly Dictionary<string, int> _missed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // When a key last stopped appearing, so the wait he chose is measured on the clock rather
        // than in ticks: the scan interval is not the same at every moment or on every PC.
        private readonly Dictionary<string, DateTime> _awaySince = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly SynchronizationContext _ui;
        private readonly int _uiThread;
        private OptionsForm? _options;
        private DeviceForm? _device;

        // The notification currently on screen. One card at a time, like a balloon: a second
        // alert replaces the first rather than stacking behind it.
        private ToastForm? _toast;

        public TrayContext()
        {
            // Not SynchronizationContext.Current: this object is built before Application.Run
            // installs the WinForms context, so Current is the thread-pool default. Posting device
            // events there created windows on a worker that never pumps, which is what froze the
            // app. A WinForms context made here is bound to the thread that owns the tray.
            _ui = new WindowsFormsSynchronizationContext();
            _uiThread = Environment.CurrentManagedThreadId;
            Icon initial = IconFactory.CreateLive(null, false, BattKind.None, Theme.Dark);
            _liveIcons["init"] = initial;
            _shownKey = "init";

            _tray = new NotifyIcon
            {
                ContextMenuStrip = CreateMenu(),
                Text = Loc.Title,
                Icon = initial,
                Visible = true,
            };
            // The right button shows the menu; Windows does that itself from ContextMenuStrip.
            // The left button is the window, the way every tray app is expected to behave.
            _tray.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ShowWindow();
                }
            };

            // With no window open the loop is deliberately calm, so a hover pulls a fresh reading
            // before the tooltip is read rather than showing one up to two scans old.
            DateTime hovered = DateTime.MinValue;
            _tray.MouseMove += (_, _) =>
            {
                if ((DateTime.Now - hovered).TotalMilliseconds < 1000)
                {
                    return;
                }

                hovered = DateTime.Now;
                RefreshState();
            };

            // The tick is never slower than the radio's own round trip while a window shows the
            // numbers, and never faster than a calm floor while nothing is open. Every change
            // Windows announces or a scan discovers repaints on its own either way.
            _timer = new Timer { Interval = Options.ScanMs };
            _timer.Tick += (_, _) => RefreshState();
            _timer.Start();
            Pace();

            Theme.Changed += OnThemeChanged;
            Options.Changed += OnSettingsChanged;
            PerDevice.Changed += OnSettingsChanged;

            // Whatever Windows announces (a receiver pulled, a pad paired away) and whatever a
            // scan finds first (a switch flipped) repaints on the spot instead of on the next
            // tick, which is what makes the row feel immediate.
            DeviceWatcher.Changed += OnExternalChange;
            LogitechBattery.PresenceChanged += OnExternalChange;
            DeviceWatcher.Start();

            RefreshState();
            RebuildMenu();
        }

        // A window of this app is the only place the numbers are on screen, so the loop runs at his
        // chosen pace while one is open and settles to a calm floor otherwise. Windows' own
        // arrival and removal events still repaint on the spot, and hovering the icon pulls a
        // fresh reading, so nothing is lost by the quieter cadence.
        private void Pace()
        {
            bool watching = (_form is { IsDisposed: false }) || (_device is { IsDisposed: false });
            int want = watching ? Options.ScanMs : Math.Max(Options.ScanMs, 2000);
            if (_timer.Interval != want)
            {
                _timer.Interval = want;
            }
        }

        // A renamed, hidden or re-sorted device changes what the tray, the menu and the window say,
        // so every one of them repaints on the same signal instead of waiting for the next tick.
        private void OnSettingsChanged()
        {
            if (_disposed)
            {
                return;
            }

            // A hidden row leaves the scan, which without this reset would read as a disconnect and
            // toast a device the user just chose to stop looking at.
            _presenceReady = false;
            Pace();
            RefreshState();
            RebuildMenu();
            _form?.RefreshTexts();
        }

        // What the user made of a device: hidden rows leave every view and every alert, and a label
        // override replaces the name the driver reported everywhere it is printed.
        private static bool Shown(string key) => !PerDevice.Hidden(key);

        internal static string PadLabel(PadInfo pad) => PerDevice.Label(PerDevice.PadKey(pad), pad.Name);

        internal static string DeviceLabel(DeviceBattery device) => PerDevice.Label(PerDevice.DeviceKey(device), device.Name);

        internal static DeviceShape PadShape(PadInfo pad) => PerDevice.Shape(PerDevice.PadKey(pad), Shapes.Of(pad.Name));

        internal static DeviceShape DeviceShapeOf(DeviceBattery device) => PerDevice.Shape(PerDevice.DeviceKey(device), device.Shape);

        private List<PadInfo> VisiblePads(List<PadInfo> pads) =>
            pads.Where(pad => Shown(PerDevice.PadKey(pad))).ToList();

        private static List<DeviceBattery> VisibleDevices(List<DeviceBattery> devices) =>
            devices.Where(device => Shown(PerDevice.DeviceKey(device))).ToList();

        private ContextMenuStrip CreateMenu()
        {
            var menu = new ContextMenuStrip
            {
                RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No,
                ShowImageMargin = true,
            };
            menu.Opening += (_, _) => RebuildMenu();
            return menu;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        // The menu opens on the monitor holding the tray icon, and with a 300% and a 150%
        // screen side by side that monitor's DPI is the only honest basis for glyph sizes.
        private static float MenuScale()
        {
            try
            {
                POINT where = new POINT { X = Cursor.Position.X, Y = Cursor.Position.Y };
                IntPtr monitor = MonitorFromPoint(where, 2);
                if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0)
                {
                    return dpiX / 96f;
                }
            }
            catch (EntryPointNotFoundException)
            {
            }

            return 1f;
        }

        private void OnExternalChange()
        {
            if (_disposed)
            {
                return;
            }

            // Windows announces arrivals and removals on whatever thread raised the event; every
            // window this handler touches lives on the tray's own thread.
            if (Environment.CurrentManagedThreadId != _uiThread)
            {
                _ui.Post(_ => OnExternalChange(), null);
                return;
            }

            DeviceBatteries.Invalidate();
            LogitechBattery.Invalidate();
            RefreshState();
        }

        private void OnThemeChanged()
        {
            if (_disposed)
            {
                return;
            }

            // The colour mode only reaches a dropdown that is built after it changes.
            ContextMenuStrip? old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = CreateMenu();
            old?.Dispose();

            RebuildMenu();
            _form?.ApplyTheme();
        }

        internal void RefreshNow() => RefreshState();

        // Which device the tray glyph follows: the user's pick, or the lowest battery alive.
        private static (int? Percent, bool Charging, BattKind Kind) TraySnapshot(List<PadInfo> pads, List<DeviceBattery> devices)
        {
            string key = TraySource.Key;
            if (key.Length > 0 && PerDevice.Hidden(key))
            {
                // The follower was hidden: fall back to the lowest live battery instead of
                // parking a grey glyph on a device the user just put away.
                key = string.Empty;
            }

            if (key.Length > 0)
            {
                foreach (var pad in pads)
                {
                    if ("p:" + pad.Name == key)
                    {
                        return (pad.Percent, pad.Charging, pad.Connected ? pad.Kind : BattKind.Off);
                    }
                }

                foreach (var device in devices)
                {
                    if ("d:" + device.Name == key)
                    {
                        if (device.Online)
                        {
                            return (device.Percent, device.Charging, DeviceBatteries.KindFor(device.Percent, device.Charging));
                        }

                        return (null, false, BattKind.Off);
                    }
                }

                return (null, false, BattKind.Off);
            }

            (int? Percent, bool Charging, BattKind Kind) best = (null, false, BattKind.None);
            int lowest = int.MaxValue;
            foreach (var pad in pads)
            {
                if (pad.Connected && pad.Percent.HasValue && pad.Percent.Value < lowest)
                {
                    lowest = pad.Percent.Value;
                    best = (pad.Percent, pad.Charging, pad.Kind);
                }
            }

            foreach (var device in devices)
            {
                if (device.Online && device.Percent is int percent && percent < lowest)
                {
                    lowest = percent;
                    best = (percent, device.Charging, DeviceBatteries.KindFor(percent, device.Charging));
                }
            }

            if (lowest < int.MaxValue)
            {
                return best;
            }

            foreach (var pad in pads)
            {
                if (pad.Connected)
                {
                    return (pad.Percent, pad.Charging, pad.Kind);
                }
            }

            foreach (var device in devices)
            {
                // A driver-only row has no number, and its grey glyph would look like a dead
                // battery; only a row that reports a level or a charger is worth following.
                if (device.Online && (device.Percent != null || device.Charging))
                {
                    return (device.Percent, device.Charging, DeviceBatteries.KindFor(device.Percent, device.Charging));
                }
            }

            return (null, false, BattKind.None);
        }

        private void RefreshState()
        {
            _pads = VisiblePads(XInputReader.Read());
            List<DeviceBattery> devices = VisibleDevices(DeviceBatteries.Read());
            _devices = devices;

            RecordHistory(_pads, devices);
            RememberSeen(_pads, devices);

            var view = TraySnapshot(_pads, devices);
            string iconKey = $"{(int)Options.Tray}|{TraySource.Key}|{view.Percent}|{view.Charging}|{(int)view.Kind}|{Theme.Dark}|{IconFactory.TraySize()}";
            if (iconKey != _shownKey)
            {
                if (!_liveIcons.TryGetValue(iconKey, out Icon? icon))
                {
                    icon = IconFactory.CreateLive(view.Percent, view.Charging, view.Kind, Theme.Dark);
                    if (_liveIcons.Count >= 64)
                    {
                        foreach (var old in _liveIcons.Values)
                        {
                            old.Dispose();
                        }

                        _liveIcons.Clear();
                    }

                    _liveIcons[iconKey] = icon;
                }

                _tray.Icon = icon;
                _shownKey = iconKey;
            }

            if (_pads.Count == 0 && devices.Count == 0)
            {
                SetTrayText(Loc.NoDevice);
            }
            else
            {
                var parts = new List<string>(_pads.Count + devices.Count);
                foreach (var pad in _pads)
                {
                    if (PerDevice.Get(PerDevice.PadKey(pad)).TrayLine)
                    {
                        parts.Add(XInputReader.Text(pad, PadLabel(pad)));
                    }
                }

                // Windows shows 127 characters of tooltip, so the driver-only rows that carry no
                // number are counted instead of spelled out; their cards hold the detail.
                int quiet = 0;
                foreach (var device in devices)
                {
                    if (!PerDevice.Get(PerDevice.DeviceKey(device)).TrayLine)
                    {
                        continue;
                    }

                    if (device.Online && device.Percent == null)
                    {
                        if (Options.TooltipQuiet)
                        {
                            quiet++;
                            continue;
                        }
                    }

                    parts.Add(Text(device, DeviceLabel(device)));
                }

                if (quiet > 0)
                {
                    parts.Add($"+{quiet}");
                }

                // A cap the user set is kept even when the tail would have fitted: 127 characters is
                // the window limit, but a long device list reads better cut at a row than at a letter.
                if (Options.TooltipLines > 0 && parts.Count > Options.TooltipLines)
                {
                    int rest = parts.Count - Options.TooltipLines;
                    parts.RemoveRange(Options.TooltipLines, rest);
                    parts.Add($"+{rest}");
                }

                SetTrayText(string.Join(" | ", parts));
            }

            DetectPresenceChanges(devices);
            CheckCharging(devices);
            CheckLowBattery(devices);
        }

        // A piece the case keeps after the device leaves: the name and type it was last seen with
        // are what its plaque says while it is away, and its key is what the picture was stored
        // under, so an unplugged device still stands on its own shelf.
        private static void RememberSeen(List<PadInfo> pads, List<DeviceBattery> devices)
        {
            foreach (var pad in pads)
            {
                if (pad.Connected)
                {
                    SeenDevices.Note(PerDevice.PadKey(pad), PadLabel(pad), PadShape(pad));
                }
            }

            foreach (var device in devices)
            {
                if (device.Online)
                {
                    SeenDevices.Note(PerDevice.DeviceKey(device), DeviceLabel(device), DeviceShapeOf(device));
                }
            }
        }

        // One row per device that answered, so the sparkline and the diagnostics show the same
        // numbers the views showed rather than a second, differently timed reading.
        private static void RecordHistory(List<PadInfo> pads, List<DeviceBattery> devices)
        {
            if (!Options.History)
            {
                return;
            }

            foreach (var pad in pads)
            {
                HistoryLog.Record(PerDevice.PadKey(pad), pad.Percent, pad.Charging, pad.Connected);
            }

            foreach (var device in devices)
            {
                HistoryLog.Record(PerDevice.DeviceKey(device), device.Percent, device.Charging, device.Online);
            }
        }

        // Balloons are raised for hardware events only: something appeared on the bus or left it.
        // A device that stops answering while its own devnode — or the receiver carrying it — is
        // still enumerated has gone to sleep, and a doze is not news. Announcing every sleep as a
        // removal is what made the tray talk all day.
        private void DetectPresenceChanges(List<DeviceBattery> devices)
        {
            var enumerated = new HashSet<string>();
            var answering = new HashSet<string>();
            foreach (AlertRow row in Rows(devices))
            {
                enumerated.Add(row.PresenceKey);
                _labelOf[row.PresenceKey] = row.Label;
                _settingOf[row.PresenceKey] = row.SettingKey;
                if (row.Bus != null)
                {
                    _linkOf[row.PresenceKey] = row.Bus;
                }

                if (row.Alive)
                {
                    answering.Add(row.PresenceKey);
                    if (row.Percent is int percent)
                    {
                        _lastAnswer[row.PresenceKey] = (percent, row.Charging);
                    }
                }
            }

            // A key that dropped out of the list is still present while the link that carried it is
            // on the bus: that pad is asleep or its slot stopped reporting, it is not unplugged.
            // A peripheral's HID collection can be reloaded underneath a plugged-in USB device, so
            // its parent pair counts as bus here too.
            var now = new HashSet<string>(enumerated);
            foreach (string key in _present)
            {
                if (!now.Contains(key) && _linkOf.TryGetValue(key, out string? bus)
                    && (HidGamepads.OnBus(bus) || HidGamepads.OnUsb(bus)))
                {
                    now.Add(key);
                }
            }

            // Two gates before a departure counts. A single miss is not a removal: the receiver
            // drops a reply while another reader holds it, and a slot can skip one scan and answer
            // the next, so a key has to be gone from two scans in a row. After that it still has to
            // stay away for the wait he chose — a pad that blinks out and answers a moment later
            // never leaves at all.
            DateTime tick = DateTime.Now;
            int grace = Math.Max(0, Options.GraceSeconds);
            foreach (string key in _present)
            {
                if (now.Contains(key))
                {
                    _missed.Remove(key);
                    _awaySince.Remove(key);
                    continue;
                }

                int missed = (_missed.TryGetValue(key, out int count) ? count : 0) + 1;
                _missed[key] = missed;
                if (missed < 2)
                {
                    now.Add(key);
                    continue;
                }

                if (!_awaySince.TryGetValue(key, out DateTime since))
                {
                    _awaySince[key] = tick;
                    since = tick;
                }

                if ((tick - since).TotalSeconds < grace)
                {
                    now.Add(key);
                }
            }

            if (!_presenceReady)
            {
                // Seeding: nothing that happened while the app was not looking is announced, and no
                // reading from before is blamed for a shutdown. What is already here is still asked
                // about once, since a device plugged in before this app started has never been.
                _presenceReady = true;
                _lastAnswer.Clear();
                _shutdownAlerted.Clear();
                _missed.Clear();
                _awaySince.Clear();
                foreach (string key in now)
                {
                    LookUp(key);
                    FetchPicture(key);
                }

                Replace(_present, now);
                return;
            }

            var joined = new List<string>();
            foreach (string key in now)
            {
                if (!_present.Contains(key))
                {
                    // The arrival is the moment to ask, not the moment he opens a dialog: by then
                    // the maker's answer — page and picture both — is already on disk.
                    LookUp(key);
                    FetchPicture(key);
                    joined.Add(key);
                }
            }

            var gone = new List<string>();
            foreach (string key in _present)
            {
                if (!now.Contains(key))
                {
                    gone.Add(key);
                }
            }

            AnnounceLowShutdown(now, answering);

            // Arrivals and departures answer different questions, so each has its own switch. A
            // departure the low-battery rule just explained is not repeated as a plain disconnect:
            // the pad did not fall off the bus, its battery died, and that toast already said so.
            var changes = new List<(string Name, bool Connected, string SettingKey)>();
            if (Options.Presence && Options.AnnounceJoin)
            {
                foreach (string key in joined)
                {
                    changes.Add((LabelOf(key), true, SettingKeyOf(key)));
                }
            }

            if (Options.Presence && Options.AnnounceLeave)
            {
                foreach (string key in gone)
                {
                    if (!_shutdownAlerted.Contains(key))
                    {
                        changes.Add((LabelOf(key), false, SettingKeyOf(key)));
                    }
                }
            }

            Replace(_present, now);
            foreach (string key in gone)
            {
                // A device that really left the bus forgets everything, so pairing it again starts
                // clean instead of resuming an old episode.
                _linkOf.Remove(key);
                _labelOf.Remove(key);
                _settingOf.Remove(key);
                _lastAnswer.Remove(key);
                _shutdownAlerted.Remove(key);
                _missed.Remove(key);
                _awaySince.Remove(key);
            }

            if (changes.Count == 0)
            {
                return;
            }

            if (changes.Count == 1)
            {
                Toast(changes[0].Name, changes[0].Connected ? Loc.ConnectedEvent : Loc.DisconnectedEvent,
                    ToolTipIcon.Info, false, changes[0].SettingKey);
                return;
            }

            string text = string.Join("\n", changes.Take(4).Select(c => Line(c.Name, c.Connected)));
            Toast(Loc.Title, changes.Count > 4 ? $"{text}\n+{changes.Count - 4}" : text, ToolTipIcon.Info, false);
        }

        // One arriving device, one question: its reported name and the id Windows gave it, sent to
        // its maker's own site and to no other address. Nothing here waits for the answer, nothing
        // here can move a battery reading, and a device this app already has pages for is not asked
        // about at all. A maker's answer that names a page also hands the picture on at once.
        private void LookUp(string key)
        {
            string detected = KeyName(key);
            DeviceIdentity? identity = DeviceIdentities.For(detected, DeviceBatteries.BusOf(detected));
            DeviceCatalog.Entry? entry = DeviceCatalog.For(identity, detected);
            DeviceCatalog.Maker? maker = DeviceCatalog.Source(identity, entry);
            if (maker == null || !WebLookup.Channel(maker)
                || entry?.Product != null || entry?.Support != null)
            {
                return;
            }

            WebLookup.Prefetch(maker, DeviceCatalog.AskKey(identity, detected), detected, found =>
            {
                string? page = found?.Product ?? found?.Support;
                if (page != null)
                {
                    FetchPicture(page, maker.Site, PictureKeyOf(key));
                }
            });
        }

        // One attempt per device per run, so a page that names no picture is not asked again every
        // second. This is the tray side of the same rule the status window follows: a device that
        // arrives asks for its picture now, whether or not the window is ever opened, and a picture
        // already stored or already removed by hand is left alone.
        private readonly HashSet<string> _pictureTried = new(StringComparer.OrdinalIgnoreCase);

        // A presence key names a pad by slot ("p:2:name"), while a picture is filed under the name
        // alone — the same key the cards and the dialog use, so the tray and the window agree.
        private static string PictureKeyOf(string presenceKey) =>
            (presenceKey.StartsWith("p:", StringComparison.Ordinal) ? "p:" : "d:") + KeyName(presenceKey);

        private void FetchPicture(string key)
        {
            string pictureKey = PictureKeyOf(key);
            if (!AutoPicture.Wanted(pictureKey))
            {
                return;
            }

            // The attempt is recorded by the overload below, which every path goes through, so a
            // page resolved from the cache and one that arrives from the maker's site cost one try.
            if (ImagePageOf(pictureKey, out string? site) is string page)
            {
                FetchPicture(page, site, pictureKey);
            }
        }

        private void FetchPicture(string page, string? site, string key)
        {
            if (!_pictureTried.Add(key))
            {
                return;
            }

            ProductImage.Load(page, site, file =>
            {
                if (file != null)
                {
                    AutoPicture.Keep(key, file);
                }
            });
        }

        // The one silence that is news: a device that stopped answering while the last number it
        // reported was at or below the level he set for it. Anything else going quiet is a doze or a
        // switch flipped by hand, and the app has no evidence to call that a battery.
        private void AnnounceLowShutdown(HashSet<string> present, HashSet<string> answering)
        {
            var dead = new List<(string SettingKey, string Text)>();
            foreach (string key in present)
            {
                if (answering.Contains(key))
                {
                    _shutdownAlerted.Remove(key);
                    continue;
                }

                if (!_lastAnswer.TryGetValue(key, out (int Percent, bool Charging) last)
                    || last.Charging
                    || last.Percent > PerDevice.Threshold(
                        _settingOf.TryGetValue(key, out string? setting) ? setting : string.Empty,
                        LowAlert.Threshold))
                {
                    continue;
                }

                if (!_shutdownAlerted.Add(key))
                {
                    continue;
                }

                string allowed = _settingOf.TryGetValue(key, out string? alerts) ? alerts : string.Empty;
                if (PerDevice.AlertsAllowed(allowed))
                {
                    dead.Add((allowed, $"{LabelOf(key)}: {last.Percent}%"));
                }
            }

            if (dead.Count == 0)
            {
                return;
            }

            string text = string.Join("\n", dead.Take(4).Select(d => d.Text));
            Toast(Loc.LowShutdown, dead.Count > 4 ? $"{text}\n+{dead.Count - 4}" : text,
                ToolTipIcon.Warning, true, dead.Count == 1 ? dead[0].SettingKey : null);
        }

        private string LabelOf(string key) =>
            _labelOf.TryGetValue(key, out string? label) ? label : KeyName(key);

        private string SettingKeyOf(string key) =>
            _settingOf.TryGetValue(key, out string? setting) ? setting : string.Empty;

        private static void Replace(HashSet<string> target, HashSet<string> values)
        {
            target.Clear();
            foreach (string value in values)
            {
                target.Add(value);
            }
        }

        // Charging starts and stops are the events that actually change what a player does next, so
        // they get their own switch. The latch is seeded on the first reading of a device: a pad that
        // was already plugged in when the app started is not announced as having just started.
        private void CheckCharging(List<DeviceBattery> devices)
        {
            var seen = new HashSet<string>();
            var events = new List<(string SettingKey, string Text)>();
            foreach (AlertRow row in Rows(devices))
            {
                if (!row.Alive)
                {
                    continue;
                }

                seen.Add(row.SettingKey);
                if (_charging.TryGetValue(row.SettingKey, out bool was) && was != row.Charging
                    && PerDevice.AlertsAllowed(row.SettingKey))
                {
                    events.Add((row.SettingKey, $"{row.Label}: {Loc.ChargingOf(row.Charging)}"));
                }

                _charging[row.SettingKey] = row.Charging;
            }

            foreach (string key in _charging.Keys.ToList())
            {
                if (!seen.Contains(key))
                {
                    _charging.Remove(key);
                }
            }

            if (events.Count == 0 || !Options.ChargingEvents)
            {
                return;
            }

            string text = string.Join("\n", events.Take(4).Select(e => e.Text));
            Toast(Loc.Charging, events.Count > 4 ? $"{text}\n+{events.Count - 4}" : text,
                ToolTipIcon.Info, false, events.Count == 1 ? events[0].SettingKey : null);
        }

        // One toast per discharge episode: the key stays until the battery climbs back above the
        // threshold (or the device charges or goes away), so a device sitting low is not
        // re-announced on every tick. A repeat delay hands it another one if it is still low.
        private void CheckLowBattery(List<DeviceBattery> devices)
        {
            DateTime now = DateTime.Now;
            var repeat = TimeSpan.FromMinutes(Math.Max(1, Options.RepeatMinutes));
            var low = new List<(string SettingKey, string Text)>();
            var seen = new HashSet<string>();

            foreach (AlertRow row in Rows(devices))
            {
                seen.Add(row.PresenceKey);
                int limit = PerDevice.Threshold(row.SettingKey, LowAlert.Threshold);
                bool under = limit > 0 && row.Alive && !row.Charging && row.Percent is int percent && percent <= limit;
                if (!under)
                {
                    _lowAlerted.Remove(row.PresenceKey);
                    _lowAt.Remove(row.PresenceKey);
                    continue;
                }

                bool first = _lowAlerted.Add(row.PresenceKey);
                bool due = first || (Options.RepeatMinutes > 0
                    && (!(_lowAt.TryGetValue(row.PresenceKey, out DateTime last) && now - last < repeat)));
                _lowAt[row.PresenceKey] = now;
                if (due && PerDevice.AlertsAllowed(row.SettingKey))
                {
                    low.Add((row.SettingKey, $"{row.Label}: {row.Percent ?? 0}%"));
                }
            }

            // A device that vanished mid-episode must not keep its latch, or it would come back
            // silent on the next pairing.
            foreach (string key in _lowAlerted.ToList())
            {
                if (!seen.Contains(key))
                {
                    _lowAlerted.Remove(key);
                    _lowAt.Remove(key);
                }
            }

            if (low.Count == 0)
            {
                return;
            }

            string text = string.Join("\n", low.Take(4).Select(l => l.Text));
            Toast(Loc.LowBattery, low.Count > 4 ? $"{text}\n+{low.Count - 4}" : text,
                ToolTipIcon.Warning, true, low.Count == 1 ? low[0].SettingKey : null);
        }

        // Quiet hours and the sound switch are decided here, once, so every alert rule reads the
        // same clock instead of each carrying its own copy of the window test. key names the one
        // device the alert is about, which is what the card can draw; a toast about several
        // devices passes nothing and gets the app's own mark.
        private void Toast(string title, string text, ToolTipIcon icon, bool sound, string? key = null)
        {
            if (Options.MutedNow)
            {
                return;
            }

            if (Environment.CurrentManagedThreadId != _uiThread)
            {
                _ui.Post(_ =>
                {
                    if (!_disposed)
                    {
                        Toast(title, text, icon, sound, key);
                    }
                }, null);
                return;
            }

            void Show(Image? own, DeviceShape? mark)
            {
                _toast?.Close();
                var toast = new ToastForm(title, text, icon == ToolTipIcon.Warning, own, mark,
                    Options.NoticeStyle, Options.NoticeMotion);
                toast.Clicked += (_, _) =>
                {
                    toast.Dismiss();
                    ShowWindow();
                };
                toast.FormClosed += (_, _) =>
                {
                    if (ReferenceEquals(_toast, toast))
                    {
                        _toast = null;
                    }
                };
                _toast = toast;
                toast.Show();
            }

            bool own = Options.NoticeIcon == NoticeIcon.Device && key is { Length: > 0 };
            try
            {
                // Reading the identity and the stored picture can fail on a device that has just
                // left; that must cost the picture, not the alert.
                Show(own ? PhotoOf(key!) : null, own ? ShapeOfSetting(key!) : null);
            }
            catch
            {
                // The blue system balloon is deleted for good. If the device's own mark cannot be
                // drawn, the same card is built again with the app mark; if even that fails the
                // alert is dropped rather than bring the old glyph back.
                try
                {
                    Show(null, null);
                }
                catch
                {
                }
            }

            if (sound && Options.Sound)
            {
                MessageBeep(0x00000030);
            }
        }

        // The row the alert is about may already be gone (a departure), so the live list is asked
        // first and the name itself is the fallback — the same guess the cards make for a row that
        // has never carried a type.
        private DeviceShape ShapeOfSetting(string key)
        {
            foreach (PadInfo pad in _pads)
            {
                if (string.Equals(PerDevice.PadKey(pad), key, StringComparison.OrdinalIgnoreCase))
                {
                    return PadShape(pad);
                }
            }

            foreach (DeviceBattery device in _devices)
            {
                if (string.Equals(PerDevice.DeviceKey(device), key, StringComparison.OrdinalIgnoreCase))
                {
                    return DeviceShapeOf(device);
                }
            }

            return PerDevice.Shape(key, Shapes.Of(KeyName(key)));
        }

        // Only a picture already on disk is used: a notification lives seconds, and fetching a
        // maker's page for it would be traffic he never asked for. His own picture comes first,
        // because that is the one he chose for this device.
        private static Image? PhotoOf(string key)
        {
            string? mine = UserPicture.Cached(key);
            if (mine != null && ProductImage.Read(mine) is Image chosen)
            {
                return chosen;
            }

            string? file = ProductImage.Cached(ImagePageOf(key, out _));
            return file == null ? null : ProductImage.Read(file);
        }

        // The maker's own page this app knows for the device: the page he set himself first, then
        // the verified catalog, then what the online lookup already found and cached. Nothing is
        // asked of the network here.
        internal static string? ImagePageOf(string key, out string? site)
        {
            string? mine = PerDevice.Get(key).Site;
            if (!string.IsNullOrWhiteSpace(mine))
            {
                // The origin is what relative image addresses on that page are resolved against.
                site = Uri.TryCreate(mine, UriKind.Absolute, out Uri? own)
                    ? own.GetLeftPart(UriPartial.Authority)
                    : null;
                return mine;
            }

            string detected = KeyName(key);
            DeviceIdentity? identity = DeviceIdentities.For(detected, DeviceBatteries.BusOf(detected));
            DeviceCatalog.Entry? entry = DeviceCatalog.For(identity, detected);
            site = entry?.Site;
            string? page = entry?.ImagePage;
            if (page == null)
            {
                WebLookup.Found? found = WebLookup.Cached(DeviceCatalog.AskKey(identity, detected));
                page = found?.Product ?? found?.Support;
            }

            return page;
        }

        [DllImport("user32.dll")]
        private static extern bool MessageBeep(uint type);

        // Pads and HID devices share one row shape so every rule (threshold, mute, quiet hours)
        // is written once instead of duplicated per reader.
        private IEnumerable<AlertRow> Rows(List<DeviceBattery> devices)
        {
            foreach (PadInfo pad in _pads)
            {
                yield return new AlertRow(
                    "p:" + pad.Slot + ":" + pad.Name,
                    PerDevice.PadKey(pad),
                    PadLabel(pad),
                    pad.Percent,
                    pad.Charging,
                    pad.Connected,
                    pad.Bus);
            }

            foreach (DeviceBattery device in devices)
            {
                yield return new AlertRow(
                    "d:" + device.Name,
                    PerDevice.DeviceKey(device),
                    DeviceLabel(device),
                    device.Online ? device.Percent : null,
                    device.Online && device.Charging,
                    device.Detail != "Logitech" || device.Online,
                    device.Bus);
            }
        }

        private readonly record struct AlertRow(
            string PresenceKey,
            string SettingKey,
            string Label,
            int? Percent,
            bool Charging,
            bool Alive,

            // The VID:PID whose presence proves the hardware is still plugged in: a pad's own HID
            // link or its receiver, or the USB device behind a peripheral row. A Logitech row is
            // itself its own enumeration and carries none.
            string? Bus);

        // A key is "d:name", "p:name", or a presence key "p:<slot>:name". Only the prefix is cut
        // here: a hub's own name carries a colon ("USB Hub 2109:2812"), and cutting at the last
        // separator would leave him with "2812" wherever the name is reported.
        internal static string KeyName(string key)
        {
            int at = key.IndexOf(':');
            if (at < 0)
            {
                return key;
            }

            int name = at + 1;
            if (key[0] == 'p')
            {
                int slot = name;
                while (slot < key.Length && char.IsDigit(key[slot]))
                {
                    slot++;
                }

                if (slot > name && slot < key.Length && key[slot] == ':')
                {
                    name = slot + 1;
                }
            }

            return key[name..];
        }

        // A driver-only row proves the link, not a charge level, so it reads "connected" instead
        // of the 0% an empty number field would print. The label comes from outside so a rename
        // lands in the tooltip, the menu and the cards from one place.
        private static string Text(DeviceBattery device, string label)
        {
            if (!device.Online)
            {
                return $"{label}: {Loc.Describe(BattKind.Off)}";
            }

            return device.Percent is int percent
                ? $"{label}: {percent}%"
                : $"{label}: {Loc.Connected}";
        }

        private static string Line(string name, bool connected) =>
            Loc.IsArabic
                ? $"{(connected ? Loc.ConnectedEvent : Loc.DisconnectedEvent)} — {name}"
                : $"{name} — {(connected ? Loc.ConnectedEvent : Loc.DisconnectedEvent)}";

        private void SetTrayText(string text)
        {
            try
            {
                _tray.Text = text.Length > 127 ? text.Substring(0, 127) : text;
            }
            catch (ArgumentException)
            {
                _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
            }
        }

        // A device row only reports, so it carries a silhouette of the hardware rather than a command.
        private static ToolStripMenuItem Row(string label, DeviceShape shape, int glyph) =>
            new ToolStripMenuItem(label)
            {
                Enabled = false,
                Image = Shapes.Get(shape, glyph, Theme.Dark),
            };

        private void RebuildMenu()
        {
            var menu = _tray.ContextMenuStrip;
            if (menu == null)
            {
                return;
            }

            menu.Items.Clear();

            float scale = MenuScale();
            int glyph = Math.Max(12, (int)Math.Round(15 * scale));
            menu.ImageScalingSize = new Size(glyph, glyph);

            // The first item is the window, so nothing depends on knowing which button opens it.
            var open = new ToolStripMenuItem(Loc.OpenWindow);
            open.Click += (_, _) => ShowWindow();
            menu.Items.Add(open);
            menu.Items.Add(new ToolStripSeparator());

            // Hidden hardware is out of the tray too, not just out of the window.
            List<DeviceBattery> devices = SortDevices(VisibleDevices(DeviceBatteries.Read()));
            if (_pads.Count == 0 && devices.Count == 0)
            {
                menu.Items.Add(new ToolStripMenuItem(Loc.NoDevice) { Enabled = false });
            }
            else
            {
                foreach (var pad in SortPads(_pads))
                {
                    // A controller the HID driver reports without an XInput slot has no slot
                    // number to name it by, so its bus goes in the brackets instead.
                    string tag = pad.Link ?? (pad.Slot + 1).ToString();
                    string label = $"{XInputReader.Text(pad, PadLabel(pad))} ({tag})";
                    menu.Items.Add(Row(label, PadShape(pad), glyph));
                }

                foreach (var device in devices)
                {
                    menu.Items.Add(Row(Text(device, DeviceLabel(device)), DeviceShapeOf(device), glyph));
                }
            }

            menu.Items.Add(new ToolStripSeparator());

            bool startWithWindows = Startup.IsEnabled();
            var startup = new ToolStripMenuItem((startWithWindows ? "✅ " : string.Empty) + Loc.StartWithWindows);
            startup.Click += (_, _) =>
            {
                Startup.SetEnabled(!Startup.IsEnabled());
                RebuildMenu();
            };
            menu.Items.Add(startup);

            var language = new ToolStripMenuItem(Loc.Language);
            var english = new ToolStripMenuItem(Loc.English) { Checked = !Loc.IsArabic };
            english.Click += (_, _) => SetLanguage(Lang.En);
            var arabic = new ToolStripMenuItem(Loc.Arabic) { Checked = Loc.IsArabic };
            arabic.Click += (_, _) => SetLanguage(Lang.Ar);
            language.DropDownItems.Add(english);
            language.DropDownItems.Add(arabic);
            menu.Items.Add(language);

            var appearance = new ToolStripMenuItem(Loc.Appearance);
            var follow = new ToolStripMenuItem(Loc.FollowSystem) { Checked = Theme.Mode == ThemeMode.System };
            follow.Click += (_, _) => Theme.SetMode(ThemeMode.System);
            var dark = new ToolStripMenuItem(Loc.DarkMode) { Checked = Theme.Mode == ThemeMode.Dark };
            dark.Click += (_, _) => Theme.SetMode(ThemeMode.Dark);
            var light = new ToolStripMenuItem(Loc.LightMode) { Checked = Theme.Mode == ThemeMode.Light };
            light.Click += (_, _) => Theme.SetMode(ThemeMode.Light);
            appearance.DropDownItems.Add(follow);
            appearance.DropDownItems.Add(dark);
            appearance.DropDownItems.Add(light);
            menu.Items.Add(appearance);

            var refresh = new ToolStripMenuItem(Loc.RefreshNow);
            refresh.Click += (_, _) => RefreshState();
            menu.Items.Add(refresh);

            // The window's other room: switching here also opens the window, because a checkmark
            // nobody can see is not a way to reach the shelf.
            var shelf = new ToolStripMenuItem(Loc.ShelfView) { Checked = Options.Shelf };
            shelf.Click += (_, _) =>
            {
                Options.Shelf = !Options.Shelf;
                Options.Save();
                ShowWindow();
                _form?.RefreshTexts();
            };
            menu.Items.Add(shelf);

            var options = new ToolStripMenuItem(Loc.OptionsTitle + "…");
            options.Click += (_, _) => ShowOptions();
            menu.Items.Add(options);

            var about = new ToolStripMenuItem(Loc.About);
            about.Click += (_, _) => ShowAbout();
            menu.Items.Add(about);

            var exit = new ToolStripMenuItem(Loc.Exit);
            exit.Click += (_, _) => ExitApp();
            menu.Items.Add(exit);
        }

        private void ShowWindow()
        {
            if (_form != null && !_form.IsDisposed)
            {
                if (_form.WindowState == FormWindowState.Minimized)
                {
                    _form.WindowState = FormWindowState.Normal;
                }

                _form.Activate();
                _form.BringToFront();
                return;
            }

            _form = new StatusForm(this);
            _form.FormClosed += (_, _) =>
            {
                _form = null;
                Pace();
            };

            _form.Show();
            Pace();
        }

        internal void ShowAbout()
        {
            if (_about != null && !_about.IsDisposed)
            {
                _about.Activate();
                _about.BringToFront();
                return;
            }

            _about = new AboutForm();
            _about.FormClosed += (_, _) => _about = null;
            _about.Show();
        }

        internal void ShowOptions()
        {
            if (_options != null && !_options.IsDisposed)
            {
                _options.Activate();
                _options.BringToFront();
                return;
            }

            _options = new OptionsForm(this);
            _options.FormClosed += (_, _) => _options = null;
            _options.Show();
        }

        // One dialog for the whole device list, opened on the row the user clicked. A key that is no
        // longer connected still resolves: a hidden device has to stay reachable to be shown again.
        internal void ShowDevice(string key)
        {
            if (_device != null && !_device.IsDisposed)
            {
                _device.Select(key);
                _device.Activate();
                _device.BringToFront();
                return;
            }

            _device = new DeviceForm(this, key);
            _device.FormClosed += (_, _) =>
            {
                _device = null;
                Pace();
            };

            _device.Show();
            Pace();
        }

        // Every device the app knows, connected or not, so the panel can reopen a row that is
        // switched off right now and would otherwise be unreachable.
        internal List<DeviceEntry> KnownDevices()
        {
            var list = new List<DeviceEntry>();
            // A picker, not a live read-out: alphabetical order, so a level that ticks over never
            // swaps two rows under the pointer. The tray and the window keep his chosen sort.
            foreach (PadInfo pad in _pads.OrderBy(PadLabel, StringComparer.OrdinalIgnoreCase))
            {
                string key = PerDevice.PadKey(pad);
                list.Add(new DeviceEntry(
                    key, PadLabel(pad), pad.Percent, pad.Charging, pad.Connected,
                    PadShape(pad), HistoryLog.LastSeen(key), pad.Bus) { Hidden = PerDevice.Hidden(key) });
            }

            foreach (DeviceBattery device in DeviceBatteries.Read().OrderBy(DeviceLabel, StringComparer.OrdinalIgnoreCase))
            {
                string key = PerDevice.DeviceKey(device);
                list.Add(new DeviceEntry(
                    key, DeviceLabel(device), device.Online ? device.Percent : null, device.Charging, device.Online,
                    PerDevice.Shape(key, device.Shape), HistoryLog.LastSeen(key), device.Bus) { Hidden = PerDevice.Hidden(key) });
            }

            var rest = new List<DeviceEntry>();
            foreach (string key in PerDevice.StoredKeys)
            {
                if (list.Any(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string name = KeyName(key);
                rest.Add(new DeviceEntry(
                    key, PerDevice.Label(key, name), null, false, false,
                    PerDevice.Shape(key, Shapes.Of(name)), HistoryLog.LastSeen(key)) { Hidden = PerDevice.Hidden(key) });
            }

            // A device with no tuning at all is still one the case knows, so it keeps a row here
            // and its details open while it sits in a drawer.
            foreach (SeenDevices.Seen seen in SeenDevices.All())
            {
                if (list.Any(entry => string.Equals(entry.Key, seen.Key, StringComparison.OrdinalIgnoreCase))
                    || rest.Any(entry => string.Equals(entry.Key, seen.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                rest.Add(new DeviceEntry(
                    seen.Key, PerDevice.Label(seen.Key, seen.Name), null, false, false,
                    PerDevice.Shape(seen.Key, seen.Shape), seen.Last) { Hidden = PerDevice.Hidden(seen.Key) });
            }

            list.AddRange(rest.OrderBy(entry => entry.Label, StringComparer.OrdinalIgnoreCase));
            return list;
        }

        internal DeviceEntry? FindDevice(string key) =>
            KnownDevices().FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase));

        internal sealed record DeviceEntry(string Key, string Label, int? Percent, bool Charging, bool Online, DeviceShape Shape, DateTime? LastSeen, string? Bus = null)
        {
            public bool Hidden { get; init; }

            // The list in the per-device dialog is one row per device, and a device that is not
            // answering says so rather than showing a blank level. A hidden row keeps its tag in
            // front of the name so it is told apart when the filter shows it among the rest.
            public override string ToString()
            {
                string tag = Hidden ? "[" + Loc.HiddenRow + "] " : string.Empty;
                return tag + (Online
                    ? $"{Label} · {(Charging ? "⚡ " : string.Empty)}{(Percent is int percent ? percent + "%" : Loc.Connected)}"
                    : $"{Label} · {Loc.Describe(BattKind.Off)}");
            }
        }

        // The window reads on its own tick, so with history on it takes a fresh pass: a sample is
        // recorded per window too, which is what keeps the trend lines moving while the tray sits idle.
        internal List<PadInfo> WindowPads() =>
            Options.History ? SortPads(VisiblePads(XInputReader.Read())) : SortPads(_pads);

        internal List<DeviceBattery> WindowDevices() =>
            Options.History ? SortDevices(VisibleDevices(DeviceBatteries.Read())) : SortDevices(_devices);

        // The order the user asked for, applied to both readers so the window and the tray menu agree.
        internal List<PadInfo> SortPads(List<PadInfo> pads) => Options.Sort switch
        {
            ListSort.Level => pads
                .OrderBy(pad => pad.Percent ?? int.MaxValue)
                .ThenBy(PadLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            ListSort.Name => pads.OrderBy(PadLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            ListSort.State => pads
                .OrderBy(pad => StateOf(pad.Connected, pad.Charging, pad.Percent, PerDevice.PadKey(pad)))
                .ThenBy(PadLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => pads,
        };

        internal List<DeviceBattery> SortDevices(List<DeviceBattery> devices) => Options.Sort switch
        {
            ListSort.Level => devices
                .OrderBy(device => (device.Online ? device.Percent : null) ?? int.MaxValue)
                .ThenBy(DeviceLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            ListSort.Name => devices.OrderBy(DeviceLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            ListSort.State => devices
                .OrderBy(device => StateOf(device.Online, device.Charging, device.Online ? device.Percent : null, PerDevice.DeviceKey(device)))
                .ThenBy(DeviceLabel, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => devices,
        };

        // Charging first, then what is actually running low, then the rest: the rows that need
        // attention rise, and a device with no number still beats one that is switched off.
        private static int StateOf(bool online, bool charging, int? percent, string key)
        {
            if (!online)
            {
                return 3;
            }

            if (charging)
            {
                return 0;
            }

            int limit = PerDevice.Threshold(key, LowAlert.Threshold);
            return percent is int value && limit > 0 && value <= limit ? 1 : 2;
        }

        private void SetLanguage(Lang lang)
        {
            ApplyLanguage(lang);
            _form?.RefreshTexts();
            if (_about != null && !_about.IsDisposed)
            {
                _about.RefreshTexts();
            }
        }

        internal void ApplyLanguage(Lang lang)
        {
            Loc.Set(lang);

            var menu = _tray.ContextMenuStrip;
            if (menu != null)
            {
                menu.RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            }

            RefreshState();
            RebuildMenu();
            _options?.RefreshTexts();
            _device?.RefreshTexts();
        }

        private void ExitApp()
        {
            _timer.Stop();
            _tray.Visible = false;
            if (_form != null && !_form.IsDisposed)
            {
                _form.Close();
            }

            if (_about != null && !_about.IsDisposed)
            {
                _about.Close();
            }

            _options?.Close();
            _device?.Close();
            _toast?.Close();

            Dispose(true);
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                Theme.Changed -= OnThemeChanged;
                Options.Changed -= OnSettingsChanged;
                PerDevice.Changed -= OnSettingsChanged;
                DeviceWatcher.Changed -= OnExternalChange;
                LogitechBattery.PresenceChanged -= OnExternalChange;
                DeviceWatcher.Stop();
                _tray.Dispose();
                _timer.Dispose();
                foreach (var icon in _liveIcons.Values)
                {
                    icon.Dispose();
                }

                _liveIcons.Clear();
            }

            base.Dispose(disposing);
        }
    }

    internal static class Theme
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static bool Dark { get; private set; }
        public static ThemeMode Mode { get; private set; } = ThemeMode.System;

        // Raised after the palette changes so open windows and the tray menu can repaint.
        public static event Action? Changed;

        public static Color Window { get; private set; }
        public static Color Card { get; private set; }
        public static Color CardHover { get; private set; }
        public static Color Text { get; private set; }
        public static Color Secondary { get; private set; }
        public static Color Track { get; private set; }
        public static Color Accent { get; private set; }
        public static Color OnAccent { get; private set; }
        public static Color Good { get; private set; }
        public static Color Warn { get; private set; }
        public static Color Bad { get; private set; }

        public static readonly string TextFamily = PickFamily("Segoe UI Variable Text", "Segoe UI");
        public static readonly string DisplayFamily = PickFamily("Segoe UI Variable Display", "Segoe UI Variable Text", "Segoe UI");

        static Theme()
        {
            LoadMode();
            Load();
        }

        public static void SetMode(ThemeMode mode)
        {
            Mode = mode;
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(AppInfo.RegistryKey);
                key?.SetValue("ThemeMode", mode.ToString().ToLowerInvariant());
            }
            catch
            {
            }

            Reload();
        }

        // Called when Windows reports a theme flip while following the system.
        public static void Reload()
        {
            Load();
            SyncColorMode();
            Changed?.Invoke();
        }

        // WinForms paints the tray menu with the OS renderer, so the app-wide colour mode has to
        // move with our palette or the menu stays light inside a dark app (and vice versa).
        public static void SyncColorMode()
        {
#pragma warning disable WFO5001 // The dark-mode API is still flagged experimental by WinForms.
            Application.SetColorMode(Dark ? SystemColorMode.Dark : SystemColorMode.Classic);
#pragma warning restore WFO5001
        }

        private static void LoadMode()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(AppInfo.RegistryKey);
                string? saved = key?.GetValue("ThemeMode") as string;
                Mode = saved switch
                {
                    "dark" => ThemeMode.Dark,
                    "light" => ThemeMode.Light,
                    _ => ThemeMode.System,
                };
            }
            catch
            {
                Mode = ThemeMode.System;
            }
        }

        public static Font Display(float size, FontStyle style = FontStyle.Bold) => new Font(DisplayFamily, size, style);

        public static Font Body(float size, FontStyle style = FontStyle.Regular) => new Font(TextFamily, size, style);

        // GDI renders point sizes using the system DPI, while the window can live on a monitor
        // with a different DPI. Pixel sizes derived from the form keep paint and layout in sync.
        public static float ScaleOf(Control control)
        {
            Form? form = control.FindForm();
            int dpi = form != null && form.IsHandleCreated ? form.DeviceDpi : control.DeviceDpi;
            return dpi / 96f;
        }

        public static Font BodyPx(float pointSize, FontStyle style, float scale) =>
            new Font(TextFamily, pointSize * 4f / 3f * scale, style, GraphicsUnit.Pixel);

        public static Font DisplayPx(float pointSize, FontStyle style, float scale) =>
            new Font(DisplayFamily, pointSize * 4f / 3f * scale, style, GraphicsUnit.Pixel);

        public static Color Battery(int percent) => percent < 15 ? Bad : percent < 35 ? Warn : Good;

        public static Color Kind(BattKind kind)
        {
            switch (kind)
            {
                case BattKind.Empty: return Bad;
                case BattKind.Low: return Warn;
                case BattKind.Medium: return Color.FromArgb(Dark ? 255 : 157, Dark ? 196 : 131, Dark ? 0 : 0);
                case BattKind.Full:
                case BattKind.Wired:
                case BattKind.Wireless: return Accent;
                default: return Secondary;
            }
        }

        public static void ApplyWindow(Form form)
        {
            int rounded = 2;
            DwmSetWindowAttribute(form.Handle, 33, ref rounded, sizeof(int));
            int dark = Dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
        }

        private static void Load()
        {
            Dark = Mode == ThemeMode.Dark || (Mode == ThemeMode.System && !AppsLight());
            if (Dark)
            {
                Window = Color.FromArgb(32, 32, 32);
                Card = Color.FromArgb(45, 45, 45);
                CardHover = Color.FromArgb(56, 56, 56);
                Text = Color.FromArgb(255, 255, 255);
                Secondary = Color.FromArgb(178, 178, 178);
                Track = Color.FromArgb(66, 66, 66);
                Accent = Color.FromArgb(76, 194, 255);
                OnAccent = Color.FromArgb(0, 30, 48);
                Good = Color.FromArgb(108, 203, 95);
                Warn = Color.FromArgb(252, 225, 0);
                Bad = Color.FromArgb(255, 120, 100);
            }
            else
            {
                Window = Color.FromArgb(243, 243, 243);
                Card = Color.FromArgb(255, 255, 255);
                CardHover = Color.FromArgb(250, 250, 250);
                Text = Color.FromArgb(27, 27, 27);
                Secondary = Color.FromArgb(95, 95, 95);
                Track = Color.FromArgb(229, 229, 229);
                Accent = Color.FromArgb(0, 103, 192);
                OnAccent = Color.White;
                Good = Color.FromArgb(15, 123, 15);
                Warn = Color.FromArgb(157, 93, 0);
                Bad = Color.FromArgb(196, 43, 28);
            }
        }

        private static bool AppsLight()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
            }
            catch
            {
                return true;
            }
        }

        private static string PickFamily(params string[] names)
        {
            try
            {
                var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FontFamily family in FontFamily.Families)
                {
                    installed.Add(family.Name);
                }

                foreach (string name in names)
                {
                    if (installed.Contains(name))
                    {
                        return name;
                    }
                }
            }
            catch
            {
            }

            return "Segoe UI";
        }
    }

    internal static class Round
    {
        public static GraphicsPath Path(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0f, radius * 2f);
            if (d <= 0f || d > bounds.Width || d > bounds.Height)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Windows balloons carry only the three system glyphs, and the blue (i) is not the mark for a
    // gamepad dropping off. So the app paints its own card: the device's own silhouette, or the
    // picture already stored for it, on the same surface as the status window. It never takes
    // focus, never shows in the taskbar, and closes itself the way a balloon does.
    internal sealed class ToastForm : Form
    {
        private const int WsExNoActivate = 0x08000000;
        private const int WsExToolWindow = 0x00000080;
        private const int CsDropShadow = 0x00020000;

        private readonly string _title;
        private readonly string _text;
        private readonly bool _warning;
        private readonly Image? _photo;
        private readonly DeviceShape? _shape;
        private readonly NoticeStyle _style;
        private readonly NoticeMotion _motion;
        private readonly Timer _timer;
        private readonly Timer? _motionTick;
        private Font? _titleFont;
        private Font? _bodyFont;
        private Bitmap? _face;
        private bool _ownFace;
        private bool _hover;
        private bool _placed;
        private bool _closing;
        private int _pad;
        private int _icon;
        private int _gap;
        private int _lineGap;
        private int _restTop;
        private int _slide;
        private double _phase = 1.0;
        private string _squashed = string.Empty;
        private Size _titleSize;
        private Size _textSize;

        public event EventHandler? Clicked;

        // photo is the picture stored for this device (owned and disposed here), shape its type.
        // A null shape means the app's own mark: a toast naming several devices has no single
        // silhouette to show.
        public ToastForm(string title, string text, bool warning, Image? photo, DeviceShape? shape,
            NoticeStyle style, NoticeMotion motion)
        {
            _title = title;
            _text = text;
            _warning = warning;
            _photo = photo;
            _shape = shape;
            _style = style;
            _motion = motion;
            _squashed = text.Length == 0
                ? title
                : title.Length == 0 ? text : title + " — " + text.Replace("\n", " · ");

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;

            // The handle has to be born on the monitor the card will live on: Windows picks a
            // creation monitor on its own, and a card measured at one DPI and then moved to a
            // monitor with another stays the size of the first. The corner is set again once the
            // card's own width is known.
            Rectangle home = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 800, 600);
            Location = new Point(home.Left + 80, home.Top + 80);

            _timer = new Timer { Interval = warning ? 8000 : 5000 };
            _timer.Tick += (_, _) => Dismiss();
            if (motion != NoticeMotion.None)
            {
                _motionTick = new Timer { Interval = 16 };
                _motionTick.Tick += (_, _) => Animate();
                Opacity = 0;
            }

            MouseEnter += (_, _) =>
            {
                _hover = true;
                _timer.Stop();
                Invalidate();
            };
            MouseLeave += (_, _) =>
            {
                _hover = false;
                // Reading it is a reason to keep it: the clock only runs while the pointer is away.
                if (!_closing)
                {
                    _timer.Start();
                }

                Invalidate();
            };
            Click += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= WsExNoActivate | WsExToolWindow;
                parameters.ClassStyle |= CsDropShadow;
                return parameters;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // The card is measured from the DPI of the monitor it lands on, which is only known
            // once the handle exists.
            float s = Theme.ScaleOf(this);
            int width = (int)Math.Round(360f * s);
            const TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;

            if (_style == NoticeStyle.Line)
            {
                _pad = (int)Math.Round(10f * s);
                _icon = (int)Math.Round(30f * s);
                _gap = (int)Math.Round(10f * s);
                _lineGap = 0;
                _bodyFont = Theme.BodyPx(9.75f, FontStyle.Bold, s);
                int textWidth = width - (_pad * 2) - _icon - _gap;
                _textSize = TextRenderer.MeasureText(_squashed, _bodyFont, new Size(textWidth, 20000), wrap);
                _titleSize = Size.Empty;
                ClientSize = new Size(width, (_pad * 2) + Math.Max(_icon, _textSize.Height));
            }
            else
            {
                _pad = (int)Math.Round(14f * s);
                _icon = (int)Math.Round(44f * s);
                _gap = (int)Math.Round(12f * s);
                _lineGap = (int)Math.Round(4f * s);
                _titleFont = Theme.DisplayPx(10f, FontStyle.Bold, s);
                _bodyFont = Theme.BodyPx(9.5f, FontStyle.Regular, s);

                int textWidth = width - (_pad * 2) - _icon - _gap;
                _titleSize = TextRenderer.MeasureText(_title, _titleFont, new Size(textWidth, 20000), wrap);
                _textSize = TextRenderer.MeasureText(_text, _bodyFont, new Size(textWidth, 20000), wrap);

                int body = _titleSize.Height + _lineGap + _textSize.Height;
                ClientSize = new Size(width, (_pad * 2) + Math.Max(_icon, body));
            }

            _face = BuildFace(_icon);
            Place();
            _restTop = Top;

            if (_motionTick != null)
            {
                _slide = _motion == NoticeMotion.Slide ? (int)Math.Round(12f * s) : 0;
                _phase = 0;
                ApplyPhase();
                _motionTick.Start();
            }

            _timer.Start();
        }

        // Out is the same curve backwards, so a card never jumps off the screen. Opacity alone
        // carries the fade; the slide case also walks the card the last few pixels into place.
        private void Animate()
        {
            const double step = 1.0 / 11.0;
            _phase = Math.Clamp(_phase + (_closing ? -step : step), 0.0, 1.0);
            ApplyPhase();

            if (!_closing && _phase >= 1.0)
            {
                _motionTick?.Stop();
                Top = _restTop;
                Opacity = 1;
            }
            else if (_closing && _phase <= 0.0)
            {
                _motionTick?.Stop();
                Close();
            }
        }

        private void ApplyPhase()
        {
            double eased = _closing ? _phase * _phase : 1.0 - ((1.0 - _phase) * (1.0 - _phase));
            Opacity = Math.Clamp(eased, 0.02, 1.0);
            if (_slide != 0)
            {
                Top = _restTop + (int)Math.Round(_slide * (1.0 - eased));
            }
        }

        // Closing by hand (the clock, a click, ExitApp) still honours the chosen motion; a card
        // replaced by a newer one is closed outright so the two never overlap.
        public void Dismiss()
        {
            if (_closing || IsDisposed)
            {
                return;
            }

            _timer.Stop();
            if (_motionTick == null)
            {
                Close();
                return;
            }

            _closing = true;
            _phase = 1.0;
            _motionTick.Start();
        }

        // Bottom corner of the working area, which already has the taskbar cut out of it.
        private void Place()
        {
            if (_placed)
            {
                return;
            }

            _placed = true;
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Cursor.Position);
            int margin = (int)Math.Round(12f * Theme.ScaleOf(this));
            Location = new Point(area.Right - Width - margin, area.Bottom - Height - margin);
        }

        private Bitmap? BuildFace(int size)
        {
            if (_photo != null)
            {
                try
                {
                    var box = new Bitmap(size, size);
                    using var g = Graphics.FromImage(box);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    float radius = size * 0.16f;
                    using (var back = Round.Path(new RectangleF(0f, 0f, size, size), radius))
                    using (var fill = new SolidBrush(Theme.Window))
                    {
                        g.FillPath(fill, back);
                    }

                    float k = Math.Min((float)size / _photo.Width, (float)size / _photo.Height);
                    int w = Math.Max(1, (int)Math.Round(_photo.Width * k));
                    int h = Math.Max(1, (int)Math.Round(_photo.Height * k));
                    using (var clip = Round.Path(new RectangleF(0f, 0f, size, size), radius))
                    {
                        g.SetClip(clip);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_photo, (size - w) / 2f, (size - h) / 2f, w, h);
                    }

                    _ownFace = true;
                    return box;
                }
                catch
                {
                    // A picture that will not draw falls back to the type glyph below.
                }
            }

            if (_shape is DeviceShape shape)
            {
                return Shapes.Get(shape, size, Theme.Text);
            }

            _ownFace = true;
            return AppMark(size);
        }

        // The app's own mark for the "app icon" answer: the same logo the exe and the Store page
        // carry, read from the resource so the 128 px frame can be picked instead of the 32 px
        // one the compiled Win32 icon exposes. Clipped to the photo's rounded box, since a bare
        // square tile sits hard against the card.
        private static Bitmap AppMark(int size)
        {
            Bitmap? raw = null;
            try
            {
                using Stream? stream = typeof(ToastForm).Assembly
                    .GetManifestResourceStream("ControllerBattery.app.ico");
                if (stream != null)
                {
                    using var icon = new Icon(stream, new Size(size, size));
                    raw = icon.ToBitmap();
                }
            }
            catch
            {
                // Falls through to the tray glyph, which always exists.
            }

            if (raw == null)
            {
                return IconFactory.DrawLive(null, false, BattKind.None, size, Theme.Dark);
            }

            using (raw)
            {
                var bmp = new Bitmap(size, size);
                using var g = Graphics.FromImage(bmp);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var clip = Round.Path(new RectangleF(0f, 0f, size, size), size * 0.16f))
                {
                    g.SetClip(clip);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(raw, 0, 0, size, size);
                }

                return bmp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (var fill = new SolidBrush(_hover ? Theme.CardHover : Theme.Card))
            {
                g.FillRectangle(fill, ClientRectangle);
            }

            float radius = Math.Max(4f, 10f * Theme.ScaleOf(this));
            using (var outline = Round.Path(new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), radius))
            using (var edge = new Pen(Theme.Track))
            {
                g.DrawPath(edge, outline);
            }

            bool rtl = RightToLeft == RightToLeft.Yes;
            int top = _style == NoticeStyle.Line ? (ClientSize.Height - _icon) / 2 : _pad;
            var icon = rtl
                ? new Rectangle(ClientSize.Width - _pad - _icon, top, _icon, _icon)
                : new Rectangle(_pad, top, _icon, _icon);
            if (_face != null)
            {
                g.DrawImage(_face, icon);
            }

            if (_bodyFont == null)
            {
                return;
            }

            int left = rtl ? _pad : _pad + _icon + _gap;
            int width = ClientSize.Width - (_pad * 2) - _icon - _gap;

            if (_style == NoticeStyle.Line)
            {
                TextFormatFlags one = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                    | TextFormatFlags.EndEllipsis
                    | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
                int y = (ClientSize.Height - _textSize.Height) / 2;
                TextRenderer.DrawText(g, _squashed, _bodyFont, new Rectangle(left, y, width, _textSize.Height),
                    _warning ? Theme.Warn : Theme.Text, one);
                return;
            }

            if (_titleFont == null)
            {
                return;
            }

            TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding
                | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);

            // The severity is carried by the title's ink: the icon slot belongs to the device.
            TextRenderer.DrawText(g, _title, _titleFont, new Rectangle(left, _pad, width, _titleSize.Height),
                _warning ? Theme.Warn : Theme.Text, flags);
            TextRenderer.DrawText(g, _text, _bodyFont,
                new Rectangle(left, _pad + _titleSize.Height + _lineGap, width, _textSize.Height),
                Theme.Secondary, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _motionTick?.Dispose();
                _titleFont?.Dispose();
                _bodyFont?.Dispose();
                if (_ownFace)
                {
                    _face?.Dispose();
                }

                _photo?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    internal sealed class Segmented : Control
    {
        private string[] _items = Array.Empty<string>();
        private int _selected;
        private int _hover = -1;

        public event EventHandler? SelectionChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public int Count => _items.Length;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int SelectedIndex
        {
            get => _selected;
            set
            {
                if (value < 0 || value >= _items.Length || value == _selected)
                {
                    return;
                }

                _selected = value;
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetItems(params string[] items)
        {
            _items = items ?? Array.Empty<string>();
            if (_selected >= _items.Length)
            {
                _selected = Math.Max(0, _items.Length - 1);
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0 || _items.Length == 0)
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Theme.Window);
            float s = Theme.ScaleOf(this);

            var whole = new RectangleF(0, 0, Width, Height);
            using (var track = Round.Path(whole, Height / 2f))
            using (var fill = new SolidBrush(Theme.Track))
            {
                g.FillPath(fill, track);
            }

            float segment = Width / (float)_items.Length;
            bool rtl = RightToLeft == RightToLeft.Yes;
            for (int i = 0; i < _items.Length; i++)
            {
                float left = rtl ? Width - (i + 1) * segment : i * segment;
                var cell = new RectangleF(left, 0, segment, Height);

                if (i == _selected)
                {
                    var pill = new RectangleF(cell.X + 3f * s, 3f * s, cell.Width - 6f * s, Height - 6f * s);
                    using var path = Round.Path(pill, pill.Height / 2f);
                    using var brush = new SolidBrush(Theme.Accent);
                    g.FillPath(brush, path);
                }
                else if (i == _hover)
                {
                    var pill = new RectangleF(cell.X + 3f * s, 3f * s, cell.Width - 6f * s, Height - 6f * s);
                    using var path = Round.Path(pill, pill.Height / 2f);
                    using var brush = new SolidBrush(Theme.Dark ? Theme.CardHover : Theme.Card);
                    g.FillPath(brush, path);
                }

                using var font = Theme.BodyPx(9.5f, i == _selected ? FontStyle.Bold : FontStyle.Regular, s);
                using var text = new SolidBrush(i == _selected ? Theme.OnAccent : Theme.Text);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(_items[i], font, text, cell, format);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.X);
            if (index != _hover)
            {
                _hover = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            SelectedIndex = IndexAt(e.X);
        }

        private int IndexAt(int x)
        {
            if (_items.Length == 0)
            {
                return -1;
            }

            float segment = Width / (float)_items.Length;
            int index = Math.Clamp((int)(x / Math.Max(1f, segment)), 0, _items.Length - 1);
            return RightToLeft == RightToLeft.Yes ? _items.Length - 1 - index : index;
        }
    }

    // A single line of tabs that scrolls along itself. A window narrow enough for one column of
    // cards cannot lay ten Arabic captions out on one line, and wrapping them would cost four
    // rows of the room the cards need: the wheel, a sideways drag, or picking a tab off the edge
    // slides the strip instead, so the tabs always cost exactly one row.
    internal sealed class TabStrip : Control
    {
        private sealed class Item
        {
            public string Text = string.Empty;
            public object? Tag;
            public bool On;
            public bool Hidden;
            public float Width;
            public RectangleF Cell;
        }

        private readonly List<Item> _items = new List<Item>();
        private bool _laidOut;
        private float _offset;
        private int _hover = -1;
        private bool _pressed;
        private bool _dragged;
        private int _dragFromX;
        private float _dragFromOffset;

        public TabStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public event Action<object?>? Picked;

        public int Count => _items.Count;

        public void SetItems(params (string Text, object? Tag)[] items)
        {
            _items.Clear();
            foreach ((string text, object? tag) in items)
            {
                _items.Add(new Item { Text = text, Tag = tag });
            }

            _offset = 0;
            _laidOut = false;
            Invalidate();
        }

        public void SetText(int index, string text)
        {
            if (index < 0 || index >= _items.Count || _items[index].Text == text)
            {
                return;
            }

            _items[index].Text = text;
            _laidOut = false;
            Invalidate();
        }

        public void SetOn(int index, bool on)
        {
            if (index < 0 || index >= _items.Count || _items[index].On == on)
            {
                return;
            }

            _items[index].On = on;
            if (on)
            {
                Reveal(index);
            }

            Invalidate();
        }

        public void SetHidden(int index, bool hidden)
        {
            if (index < 0 || index >= _items.Count || _items[index].Hidden == hidden)
            {
                return;
            }

            _items[index].Hidden = hidden;
            _laidOut = false;
            _offset = Math.Min(_offset, MaxOffset());
            Invalidate();
        }

        // What a click on the tab does, for a caller that cannot move a mouse (the capture
        // harness). The tag is what would have come back through Picked.
        public void Press(int index)
        {
            if (index < 0 || index >= _items.Count || _items[index].Hidden)
            {
                return;
            }

            Picked?.Invoke(_items[index].Tag);
        }

        private float S => Theme.ScaleOf(this);

        private float Gap => 6f * S;

        private float Pad => 14f * S;

        private float MaxOffset()
        {
            float total = -Gap;
            foreach (Item item in _items)
            {
                if (!item.Hidden)
                {
                    total += item.Width + Gap;
                }
            }

            return Math.Max(0f, total - Width);
        }

        private void Measure()
        {
            using var font = Theme.BodyPx(9.5f, FontStyle.Bold, S);
            foreach (Item item in _items)
            {
                item.Width = TextRenderer.MeasureText(item.Text, font, Size.Empty, TextFormatFlags.NoPadding).Width + Pad * 2f;
            }

            _laidOut = true;
        }

        private void Place()
        {
            if (!_laidOut)
            {
                Measure();
            }

            float max = MaxOffset();
            if (_offset > max)
            {
                _offset = max;
            }

            bool rtl = RightToLeft == RightToLeft.Yes;
            float x = rtl ? Width + _offset : -_offset;
            foreach (Item item in _items)
            {
                if (item.Hidden)
                {
                    item.Cell = RectangleF.Empty;
                    continue;
                }

                item.Cell = new RectangleF(rtl ? x - item.Width : x, 0, item.Width, Height);
                x += rtl ? -(item.Width + Gap) : (item.Width + Gap);
            }
        }

        private void Reveal(int index)
        {
            if (!_laidOut)
            {
                Measure();
            }

            float start = 0f;
            for (int i = 0; i < index; i++)
            {
                if (!_items[i].Hidden)
                {
                    start += _items[i].Width + Gap;
                }
            }

            float end = start + _items[index].Width;
            if (start < _offset)
            {
                _offset = start;
            }
            else if (end > _offset + Width)
            {
                _offset = end - Width;
            }

            _offset = Math.Clamp(_offset, 0f, MaxOffset());
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0 || _items.Count == 0)
            {
                return;
            }

            Place();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Theme.Window);
            float s = S;

            using var font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            for (int i = 0; i < _items.Count; i++)
            {
                Item item = _items[i];
                if (item.Hidden || !item.Cell.IntersectsWith(new RectangleF(0, 0, Width, Height)))
                {
                    continue;
                }

                // A pill that is half out of the window still paints, and is clipped by the
                // control: a half-visible tab is what tells the eye the strip goes on.
                var pill = new RectangleF(item.Cell.X + 1f * s, 3f * s, item.Cell.Width - 2f * s, Height - 6f * s);
                if (pill.Width <= 0)
                {
                    continue;
                }

                using (var path = Round.Path(pill, pill.Height / 2f))
                using (var brush = new SolidBrush(item.On
                    ? Theme.Accent
                    : i == _hover ? (Theme.Dark ? Theme.CardHover : Theme.Card) : Theme.Card))
                {
                    g.FillPath(brush, path);
                }

                using var text = new SolidBrush(item.On ? Theme.OnAccent : Theme.Text);
                g.DrawString(item.Text, font, text, item.Cell, format);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed && (e.Button & MouseButtons.Left) != 0)
            {
                int moved = e.X - _dragFromX;
                if (!_dragged && Math.Abs(moved) > (int)(4 * S))
                {
                    _dragged = true;
                }

                if (_dragged)
                {
                    _offset = Math.Clamp(_dragFromOffset - moved, 0f, MaxOffset());
                    Invalidate();
                }

                return;
            }

            int hover = IndexAt(e.Location);
            if (hover != _hover)
            {
                _hover = hover;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            _pressed = true;
            _dragged = false;
            _dragFromX = e.X;
            _dragFromOffset = _offset;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_pressed)
            {
                return;
            }

            _pressed = false;
            if (_dragged)
            {
                return;
            }

            int index = IndexAt(e.Location);
            if (index >= 0)
            {
                Picked?.Invoke(_items[index].Tag);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float max = MaxOffset();
            if (max <= 0f)
            {
                return;
            }

            // The wheel walks the strip; a notch is a third of a visible window, so the tabs
            // move in readable steps instead of jumping a page at a time.
            float step = Math.Max(1f, Width / 3f);
            int notches = Math.Max(1, Math.Abs(e.Delta) / 120);
            float delta = (e.Delta > 0 ? -1f : 1f) * step * notches;
            _offset = Math.Clamp(_offset + delta, 0f, max);
            Invalidate();
        }

        private int IndexAt(Point point)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].Hidden && _items[i].Cell.Contains(point))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    internal sealed class PillButton : Button
    {
        private bool _hover;

        public PillButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            TabStop = true;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Primary { get; set; }

        // The colour behind the rounded corners. A pill on a card sits on the card's own paint,
        // not on the control's BackColor, so the card hands its face colour in here; empty keeps
        // the old behaviour of following the parent.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color Backdrop { get; set; } = Color.Empty;

        // The caption is painted with a font of the pill's own, so the room it needs is measured with
        // that same font. The control's font belongs to the rest of the dialog and is a different
        // size, and a pill that clips its own wording is not a pill.
        public void FitWidth(int min, int pad)
        {
            using var font = Theme.BodyPx(9.75f, FontStyle.Bold, Theme.ScaleOf(this));
            Width = Math.Max(min, TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.NoPadding).Width + pad);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop.IsEmpty ? (Parent?.BackColor ?? Theme.Window) : Backdrop);
            float s = Theme.ScaleOf(this);

            Color fill;
            Color ink;
            if (Primary)
            {
                fill = Enabled ? Theme.Accent : Theme.Track;
                ink = Enabled ? Theme.OnAccent : Theme.Secondary;
            }
            else
            {
                // On a card the pill is darker than the face it sits on (the window tone over the
                // white card); in a dialog the card tone already reads as a pill on the window.
                bool onCard = !Backdrop.IsEmpty;
                fill = onCard
                    ? (Enabled ? (_hover ? Theme.Window : Theme.Track) : Theme.Track)
                    : (_hover && Enabled ? Theme.CardHover : Theme.Card);
                ink = Enabled ? Theme.Text : Theme.Secondary;
            }

            var pill = new RectangleF(0, 0, Width, Height);
            using (var path = Round.Path(pill, Height / 2f))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            using var font = Theme.BodyPx(9.75f, FontStyle.Bold, s);
            using var text = new SolidBrush(ink);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(Text, font, text, pill, format);
        }
    }

    // A heading between two groups of cards, taking a whole row of the flow so the pieces that
    // are away are told apart from the ones answering right now.
    // A heading line that takes the whole flow row. It paints itself so the side the words start
    // from is the one the language reads from, instead of depending on how a Label mirrors its
    // alignment inside a right-to-left parent.
    internal sealed class SectionLabel : Control
    {
        public SectionLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Margin = new Padding(0);
            BackColor = Theme.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Window);
            using var font = Theme.BodyPx(9f, FontStyle.Bold, Theme.ScaleOf(this));
            using var ink = new SolidBrush(Theme.Secondary);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                FormatFlags = Loc.IsArabic ? StringFormatFlags.DirectionRightToLeft : 0,
                Trimming = StringTrimming.EllipsisCharacter,
            };
            e.Graphics.DrawString(Text, font, ink, new RectangleF(Padding.Left, 0, Math.Max(0, Width - Padding.Horizontal), Height), format);
        }
    }

    internal sealed class DeviceCard : Control
    {
        private bool _hover;
        private bool _picked;
        private bool _pickHot;
        private string _pictureKey = string.Empty;
        private Image? _photo;
        private readonly PillButton _details = new() { AutoSize = false };
        private readonly PillButton _windows = new() { AutoSize = false };

        public DeviceCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            // The pills paint their rounded corners over their parent's colour, so the card has to
            // carry the window colour itself.
            BackColor = Theme.Window;
            _details.Click += (_, _) => Details?.Invoke(this, EventArgs.Empty);
            _windows.Click += (_, _) => WindowsOpen?.Invoke(this, EventArgs.Empty);
            Controls.Add(_details);
            Controls.Add(_windows);
            TintPills();
        }

        // The card's body is painted in Theme.Card (or its hover shade), which is not the control's
        // BackColor, so the pills are told the surface they sit on or their corners leave a square.
        private void TintPills()
        {
            Color face = _hover ? Theme.CardHover : Theme.Card;
            foreach (PillButton button in new[] { _details, _windows })
            {
                button.Backdrop = face;
                button.Invalidate();
            }
        }

        // One button per action, on the card itself: the card no longer hides a different meaning
        // behind the left and the right mouse button, so nothing here depends on knowing that.
        public event EventHandler? Details;
        public event EventHandler? WindowsOpen;

        // The tick at the foot of the card: one card per piece, so a selection can cross kinds and
        // a whole set is hidden with the one action the window then offers.
        public event EventHandler? PickToggled;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Picked
        {
            get => _picked;
            set
            {
                if (_picked == value)
                {
                    return;
                }

                _picked = value;
                Invalidate();
            }
        }

        // The hidden room has nothing to select, so its cards keep the foot of the card clear.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowPick { get; set; } = true;

        private const float PickSize = 22f;

        private RectangleF PickRect(float s)
        {
            int pad = (int)Math.Round(12f * s);
            int size = (int)Math.Round(PickSize * s);
            int top = Height - size - (int)Math.Round(7f * s);
            float x = RightToLeft == RightToLeft.Yes ? pad : Width - pad - size;
            return new RectangleF(x, top, size, size);
        }

        // A ticked card is filled in the accent and carries a check; an empty one is a quiet square
        // that only darkens under the pointer, so a gallery at rest stays as calm as it was.
        private void DrawPick(Graphics g, float s)
        {
            if (!ShowPick)
            {
                return;
            }

            RectangleF box = PickRect(s);
            using var path = Round.Path(box, 6f * s);
            if (_picked)
            {
                using var fill = new SolidBrush(Theme.Accent);
                g.FillPath(fill, path);
                using var ink = new Pen(Theme.OnAccent, Math.Max(1.5f, 2f * s))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                };
                var check = new[]
                {
                    new PointF(box.X + box.Width * 0.26f, box.Y + box.Height * 0.52f),
                    new PointF(box.X + box.Width * 0.44f, box.Y + box.Height * 0.70f),
                    new PointF(box.X + box.Width * 0.75f, box.Y + box.Height * 0.31f),
                };
                g.DrawLines(ink, check);
            }
            else
            {
                Color edge = _pickHot
                    ? Theme.Text
                    : (Theme.Dark ? Color.FromArgb(112, 112, 112) : Color.FromArgb(176, 176, 176));
                using var stroke = new Pen(edge, Math.Max(1f, 1.6f * s));
                g.DrawPath(stroke, path);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (ShowPick && e.Button == MouseButtons.Left && PickRect(Theme.ScaleOf(this)).Contains(e.Location))
            {
                _picked = !_picked;
                Invalidate();
                PickToggled?.Invoke(this, EventArgs.Empty);
                return;
            }

            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hot = ShowPick && PickRect(Theme.ScaleOf(this)).Contains(e.Location);
            if (hot != _pickHot)
            {
                _pickHot = hot;
                Cursor = hot ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        public void SetActions(string details, string windows)
        {
            _details.Text = details;
            _windows.Text = windows;
            PlaceActions();
        }

        private static float Strip(float scale) => 34f * scale;

        private void PlaceActions()
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            float s = Theme.ScaleOf(this);
            int pad = (int)Math.Round(12f * s);
            int gap = (int)Math.Round(8f * s);
            int height = (int)Math.Round(24f * s);
            int top = Height - height - (int)Math.Round(6f * s);
            foreach (PillButton button in new[] { _details, _windows })
            {
                button.Height = height;
                button.FitWidth((int)Math.Round(64f * s), (int)Math.Round(26f * s));
            }

            // Leading edge first, mirrored for Arabic: the app's own page is the main action.
            if (RightToLeft == RightToLeft.Yes)
            {
                _details.Location = new Point(Width - pad - _details.Width, top);
                _windows.Location = new Point(_details.Left - gap - _windows.Width, top);
            }
            else
            {
                _details.Location = new Point(pad, top);
                _windows.Location = new Point(_details.Right + gap, top);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceActions();
        }

        protected override void OnRightToLeftChanged(EventArgs e)
        {
            base.OnRightToLeftChanged(e);
            PlaceActions();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string TitleText { get; set; } = string.Empty;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SubText { get; set; } = string.Empty;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public BattKind Kind { get; set; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DeviceShape Shape { get; set; } = DeviceShape.Other;

        // A plugged receiver with its pad switched off is «Receiver ready», not «Off»; the dropdown
        // already says so, so the caller passes that wording in and the two views cannot drift.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string? StateLabel { get; set; }

        // XInput reports only four battery buckets, so a pad's number is an estimate; the dropdown
        // prints it with a tilde and the card must not imply more precision than the radio gives.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Approximate { get; set; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int? Percent { get; set; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Charging { get; set; }

        // Recent readings, oldest first. Empty or short when history is off or the device just
        // appeared, and the card then lays out exactly as it used to.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IReadOnlyList<int>? History { get; set; }

        // The picture he chose for this device, looked up by the same key the dialog and the
        // notification use. It takes the chip square's place; with none stored the card draws the
        // device glyph it always did.
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string PictureKey
        {
            get => _pictureKey;
            set
            {
                string next = value ?? string.Empty;
                _pictureKey = next;
                Image? old = _photo;
                _photo = next.Length > 0 ? UserPicture.Thumb(next) : null;
                old?.Dispose();
                Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Image? photo = _photo;
                _photo = null;
                photo?.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            TintPills();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pickHot = false;
            Cursor = Cursors.Default;
            TintPills();
            Invalidate();
        }

        // The card itself is only a display now: the two actions it used to hide behind the mouse
        // buttons are the two pills at its foot.

        // OnPaint lays text out with GDI+, which packs glyphs a little looser than the GDI measure
        // used here, so the box is shortened first: a name that still measures as one line is certain
        // to fit one line, and one that does not gets a taller card instead of an ellipsis.
        // The line count is the wrapped height over the same text measured on a single line, because
        // GDI and GDI+ disagree about a pixel-sized font's height as soon as the display is scaled.
        private const int MaxTitleLines = 3;

        private static int LinesOf(string? text, Font font, float width, float scale)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 1;
            }

            var box = new Size(Math.Max(1, (int)(width - 6f * scale)), 4096);
            int wrapped = TextRenderer.MeasureText(text, font, box, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            int single = TextRenderer.MeasureText(text, font, box, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
            return Math.Clamp((int)Math.Round(wrapped / (double)Math.Max(1, single)), 1, MaxTitleLines);
        }

        // The chip keeps the room it always had and takes the picture's shape: a wide photo makes a
        // wide, low chip; a tall one a narrow, tall chip; and every shape costs the device name the
        // same width, so no picture can push the reading off the card. The bounds keep an extreme
        // banner or strip from collapsing into a sliver.
        private const float ChipHeight = 40f;
        private const float ChipNarrowest = 0.62f;
        private const float ChipWidest = 1.7f;

        // The exponent is the square root of the photo's aspect: width grows and height shrinks by
        // the same factor, so the chip's area stays what the square was.
        private float ChipShape()
        {
            if (_photo is not Image photo || photo.Width <= 0 || photo.Height <= 0)
            {
                return 1f;
            }

            return Math.Clamp(MathF.Sqrt(photo.Width / (float)photo.Height), ChipNarrowest, ChipWidest);
        }

        // The shape factor alone would let a very wide photo take the room the device name needs,
        // so the chip is also held to what the card can spare: the name keeps at least the width it
        // had beside the square chip. The picture is cropped to what is left rather than squeezed.
        private const float LeastText = 70f;

        private float ChipWidth(float scale, float column)
        {
            float plain = ChipHeight * scale;
            if (_photo is not Image photo || photo.Width <= 0 || photo.Height <= 0)
            {
                return plain;
            }

            float want = plain * ChipShape();
            float room = Width - (24f + 12f + 10f + LeastText) * scale - column;
            return Math.Min(want, Math.Max(plain, room));
        }

        // The same area the square chip had, so a picture never enlarges the band and pushes the
        // name into fewer columns than it had before.
        private float ChipTall(float scale, float width) =>
            Width <= 0 || width <= 0 ? ChipHeight * scale : ChipHeight * scale * ChipHeight * scale / width;

        // The grid decides card heights before anything is drawn, so a card that needs extra lines has
        // to report its own height; the numbers below are the ones OnPaint lays out with.
        public int DesiredHeight()
        {
            float s = Theme.ScaleOf(this);
            float column = RightColumnWidth(s);
            float textWidth = Math.Max(20f, Width - 24f * s - ChipWidth(s, column) - 12f * s - column - 10f * s);

            using var titleFont = Theme.BodyPx(10.75f, FontStyle.Bold, s);
            int lines = LinesOf(TitleText, titleFont, textWidth, s);
            int comfort = Options.Density == CardDensity.Comfortable ? (int)Math.Round(8f * s) : 0;
            int textBlock = (int)Math.Round(11f * s + lines * titleFont.Height + 3f + 18f * s + 12f * s) + comfort + (int)Math.Round(Strip(s));
            int trend = (int)Math.Round(HistoryHeight(s));
            return Math.Max((int)Math.Round(CardFloor(s)) + trend, textBlock + trend);
        }

        // A trend line sits under the bar, so a card that has one is that much taller.
        private float HistoryHeight(float scale) => HasHistory ? 22f * scale : 0f;

        private bool HasHistory => History is { Count: >= 3 } && Percent.HasValue;

        // The floor holds the reading band plus the two pills at the foot.
        private static float CardFloor(float scale) =>
            ((Options.Density == CardDensity.Comfortable ? 76f : 68f) * scale) + Strip(scale);

        // The right column is either a battery bar or a state word. It used to be a fixed 90px,
        // narrower than "Receiver ready", which is why that label came out cropped; now it takes the
        // width the label needs, but never so much that the device name loses half the card.
        private float RightColumnWidth(float scale)
        {
            if (Percent.HasValue)
            {
                return 112f * scale;
            }

            float min = 90f * scale;
            using var font = Theme.BodyPx(9.5f, FontStyle.Bold, scale);
            int need = TextRenderer.MeasureText(
                StateLabel ?? Loc.Describe(Kind),
                font,
                new Size(int.MaxValue / 8, int.MaxValue / 8),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
            return Math.Min(Math.Max(min, Width * 0.42f), Math.Max(min, need + 12f * scale));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent?.BackColor ?? Theme.Window);

            float s = Theme.ScaleOf(this);
            bool rtl = RightToLeft == RightToLeft.Yes;
            var card = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Round.Path(card, 10f * s))
            using (var fill = new SolidBrush(_hover ? Theme.CardHover : Theme.Card))
            using (var stroke = new Pen(Theme.Dark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(236, 236, 236)))
            {
                g.FillPath(fill, path);
                g.DrawPath(stroke, path);
            }

            // The pills at the foot own the bottom strip; everything the card draws lives above it.
            float content = Math.Max(1f, Height - Strip(s));
            float pad = 12f * s;
            float percentWidth = RightColumnWidth(s);
            float chipWidth = ChipWidth(s, percentWidth);
            float chipTall = ChipTall(s, chipWidth);
            float iconX = rtl ? Width - pad - chipWidth : pad;
            var iconBox = new RectangleF(iconX, (content - chipTall) / 2f, chipWidth, chipTall);
            using (var path = Round.Path(iconBox, 10f * s))
            using (var fill = new SolidBrush(Color.FromArgb(Theme.Dark ? 26 : 18, Theme.Kind(Kind))))
            {
                g.FillPath(fill, path);

                if (_photo is Image photo && photo.Width > 0 && photo.Height > 0)
                {
                    // His own picture fills the chip. The chip has the picture's shape, and the
                    // source rectangle gives it the same shape again, so nothing is squeezed.
                    float want = iconBox.Width / iconBox.Height;
                    float have = photo.Width / (float)photo.Height;
                    RectangleF source = have > want
                        ? new RectangleF((photo.Width - photo.Height * want) / 2f, 0f, photo.Height * want, photo.Height)
                        : new RectangleF(0f, (photo.Height - photo.Width / want) / 2f, photo.Width, photo.Width / want);
                    GraphicsState state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    g.DrawImage(photo, iconBox, source, GraphicsUnit.Pixel);
                    g.Restore(state);
                }
                else
                {
                    // The chip silhouette names the device (pad, mouse, keyboard) and its ink carries
                    // the battery state, so an off slot reads grey. Shapes.Get returns a cached bitmap.
                    Bitmap typeGlyph = Shapes.Get(Shape, (int)Math.Round(26f * s), Theme.Kind(Kind));
                    g.DrawImage(
                        typeGlyph,
                        (int)Math.Round(iconBox.X + (iconBox.Width - typeGlyph.Width) / 2f),
                        (int)Math.Round(iconBox.Y + (iconBox.Height - typeGlyph.Height) / 2f),
                        typeGlyph.Width,
                        typeGlyph.Height);
                }
            }

            float textX = rtl ? pad + percentWidth + 10f * s : pad + chipWidth + 12f * s;
            float textWidth = Math.Max(20f, Width - pad * 2 - chipWidth - 12f * s - percentWidth - 10f * s);
            var rtlFlag = rtl ? StringFormatFlags.DirectionRightToLeft : 0;

            using (var titleFont = Theme.BodyPx(10.75f, FontStyle.Bold, s))
            {
                int titleLines = LinesOf(TitleText, titleFont, textWidth, s);
                using var titleBrush = new SolidBrush(Theme.Text);
                using var titleFormat = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Near,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = rtlFlag | (titleLines > 1 ? 0 : StringFormatFlags.NoWrap),
                };
                // The title font carries the display scale already, so its own line height is what
                // both the band below and DesiredHeight() count in.
                float titleTop = 11f * s;
                float titleBlock = titleLines * titleFont.Height;
                g.DrawString(TitleText, titleFont, titleBrush,
                    new RectangleF(textX, titleTop, textWidth, titleBlock + 4f * s), titleFormat);

                using var subFont = Theme.BodyPx(8.75f, FontStyle.Regular, s);
                using var subBrush = new SolidBrush(Theme.Secondary);
                using var subFormat = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Near,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = rtlFlag | StringFormatFlags.NoWrap,
                };
                g.DrawString(SubText, subFont, subBrush,
                    new RectangleF(textX, titleTop + titleBlock + 3f * s, textWidth, 18f * s), subFormat);
            }

            float rightX = rtl ? pad : Width - pad - percentWidth;
            var right = new RectangleF(rightX, 0, percentWidth, content);

            if (Percent.HasValue)
            {
                int percent = Math.Clamp(Percent.Value, 0, 100);
                using (var percentFont = Theme.BodyPx(14f, FontStyle.Bold, s))
                using (var percentBrush = new SolidBrush(Percent.Value >= 100 && !Charging ? Theme.Text : Theme.Battery(percent)))
                using (var format = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                {
                    var label = (Charging ? "⚡ " : string.Empty) + (Approximate ? "~" : string.Empty) + $"{percent}%";
                    g.DrawString(label, percentFont, percentBrush, new RectangleF(right.X, 8f * s, right.Width, 22f * s), format);
                }

                var bar = new RectangleF(right.X, 38f * s, right.Width, 6f * s);
                using (var track = Round.Path(bar, 3f * s))
                using (var brush = new SolidBrush(Theme.Track))
                {
                    g.FillPath(brush, track);
                }

                float ratio = percent / 100f;
                if (ratio > 0.02f)
                {
                    float width = Math.Max(6f * s, bar.Width * ratio);
                    var fill = rtl
                        ? new RectangleF(bar.Right - width, bar.Y, width, bar.Height)
                        : new RectangleF(bar.X, bar.Y, width, bar.Height);
                    using var path = Round.Path(fill, 3f * s);
                    using var brush = new SolidBrush(Charging ? Theme.Accent : Theme.Battery(percent));
                    g.FillPath(brush, path);
                }

                if (HasHistory)
                {
                    DrawHistory(g, new RectangleF(right.X, 50f * s, right.Width, 14f * s), s, rtl);
                }
            }
            else
            {
                string stateText = StateLabel ?? Loc.Describe(Kind);
                Color ink = Theme.Kind(Kind);
                using (var stateFont = Theme.BodyPx(9.5f, FontStyle.Bold, s))
                using (var brush = new SolidBrush(ink))
                using (var format = new StringFormat
                {
                    Alignment = rtl ? StringAlignment.Near : StringAlignment.Far,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                    // No NoWrap here: "Receiver ready" is wider than the column and would come out
                    // as "Receiver re…", so it takes the second line instead.
                    FormatFlags = rtlFlag,
                })
                {
                    g.DrawString(stateText, stateFont, brush, right, format);
                }
            }

            DrawPick(g, s);
        }
        // A single number cannot say whether a device is draining or recovering, and that is what
        // decides a swap, so the recent readings go under the bar. Oldest on the far side in Arabic,
        // where the card reads right to left.
        private void DrawHistory(Graphics g, RectangleF box, float s, bool rtl)
        {
            IReadOnlyList<int> samples = History!;
            Sparks.Draw(g, box, samples, Charging ? Theme.Accent : Theme.Battery(Math.Clamp(samples[^1], 0, 100)), rtl, s);
        }
    }

    // Recent readings, oldest first, drawn as one line inside a box. The card and the diagnostics
    // dialog share it so the same samples cannot look like two different stories.
    internal static class Sparks
    {
        public static void Draw(Graphics g, RectangleF box, IReadOnlyList<int> samples, Color ink, bool rtl, float scale)
        {
            if (samples.Count < 3 || box.Width < 30f * scale)
            {
                return;
            }

            int min = Math.Min(samples.Min(), 0);
            int max = Math.Max(samples.Max(), 1);

            using var track = new Pen(Color.FromArgb(Theme.Dark ? 40 : 28, ink), Math.Max(1f, scale));
            g.DrawLine(track, box.Left, box.Bottom, box.Right, box.Bottom);

            using var pen = new Pen(ink, Math.Max(1.2f, 1.5f * scale));
            var points = new PointF[samples.Count];
            for (int i = 0; i < samples.Count; i++)
            {
                double t = (double)i / (samples.Count - 1);
                float x = box.X + (float)(box.Width * (rtl ? 1d - t : t));
                double v = (samples[i] - (double)min) / Math.Max(1, max - min);
                points[i] = new PointF(x, box.Bottom - (float)(v * box.Height));
            }

            g.DrawLines(pen, points);
            using var dot = new SolidBrush(ink);
            float r = Math.Max(1.5f, 2f * scale);
            g.FillEllipse(dot, points[^1].X - r, points[^1].Y - r, r * 2f, r * 2f);
        }
    }

    // What one shelf slot needs from a device: the picture or silhouette it stands on the plank,
    // the name and reading for its plaque, and the battery colour its light takes.
    internal sealed class ShelfItem
    {
        public string Key { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string State { get; init; } = string.Empty;
        public string PictureKey { get; init; } = string.Empty;
        public DeviceShape Shape { get; init; }
        public BattKind Kind { get; init; }
        public int? Percent { get; init; }
        public bool Charging { get; init; }
        public bool Approximate { get; init; }
        public bool Offline { get; init; }
    }

    // The same devices as artwork on a shelf: every stored picture stands as a lit print on a
    // wooden plank, mirrored by a faint reflection, lit by its own battery colour, with a brass
    // plaque naming it and its reading. A hover lifts the piece and brightens its light; a click
    // opens the device. Painted by hand — no library — and scrollable, so a case of twenty
    // devices is one surface rather than twenty windows.
    internal sealed class ShelfView : ScrollableControl
    {
        // The turning tier a brought mesh is drawn from: its triangles cost several times a lifted
        // photo's, so it turns at a smaller size and the settled frame supplies the detail.
        private const int HeavyQuick = 176;

        private sealed class Slot
        {
            public ShelfItem Item = null!;
            public Image? Art;
            public bool Cut;
            // A piece standing on a mesh he brought himself. It renders far slower than a lifted
            // photograph, so it is drawn from a coarser turning tier and turns a wider step at a time.
            public bool Heavy;
            public double Yaw;
            public double Pitch;
            // How far a picture has been pulled from its mark under the pointer, in pixels; it
            // slides back to nothing as soon as it is let go.
            public float NudgeX;
            public float NudgeY;
            // The last frame drawn for this piece, for the harness to look at. The renderer owns
            // these frames; the slot must never dispose one.
            public Bitmap? Frame;
            // The last frame this piece actually showed. A turn keeps showing it until the frame
            // for the new angle is ready, so the piece never drops back to its flat picture.
            public Bitmap? LastFrame;
            public RectangleF Cell;
            public int Row;
            public float Lift;
        }

        private readonly List<Slot> _slots = new List<Slot>();
        private readonly Timer _motion;
        private readonly Timer _padPoll;
        private int _hover = -1;

        // The piece the shelf is standing on: the mouse moves it, the arrows walk it along the
        // planks and a pad's stick does the same. It is drawn pulled out and lit, the way a case
        // on a shelf is picked up to be looked at.
        private int _focus = -1;
        private int _padDir;
        private DateTime _padNext;
        private ushort _padHeld;
        private int _turn = -1;
        private double _turnFrom;
        private double _turnTo;
        private DateTime _turnAt;
        private int _spin = -1;
        private int _spinFromX;
        private int _spinFromY;
        private double _spinYaw;
        private bool _spinMoved;
        private readonly Dictionary<string, (double Yaw, double Pitch)> _angles =
            new Dictionary<string, (double Yaw, double Pitch)>(StringComparer.Ordinal);
        private float _s = 1f;
        private float _content;
        private float _pad;
        private float _rowHeight;
        private float _rowUsed;
        private float _fit = 1f;
        private float _face;
        private float _deck;
        private float _top;
        private float _bottom;
        private float _layoutWidth;
        private float _arrangedWidth;
        private float _arrangedHeight;
        private float _scrollY;
        private bool _scrollAnim;
        private float _scrollFrom;
        private float _scrollTo;
        private DateTime _scrollAt;
        private bool _drag;
        private int _dragFrom;
        private float _dragBase;
        private int _cols = 1;
        private int _rows;
        private int _firstOffline = -1;
        private int _sectionRow = -1;
        private float _sectionGap;

        public ShelfView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            // The room scrolls by its own brass rail: the system bar would hang over the case's
            // wooden post and cut the frame in two.
            AutoScroll = false;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            TabStop = true;

            // Only a hover animates, and only for a third of a second; the timer stops itself the
            // moment everything has settled.
            _motion = new Timer { Interval = 16 };
            _motion.Tick += (_, _) => Step();

            // A pad only speaks while the shelf is on screen, so nothing is polled when the cards
            // are showing.
            _padPoll = new Timer { Interval = 40 };
            _padPoll.Tick += (_, _) => PadStep();
            VisibleChanged += (_, _) => PadListen();
        }

        private void PadListen()
        {
            if (Visible && !_padPoll.Enabled)
            {
                _padPoll.Start();
            }
            else if (!Visible)
            {
                _padPoll.Stop();
                _padDir = 0;
                _padHeld = 0;
            }
        }

        // D-pad or left stick walks the shelf, A plays the focused device and Y turns its back to
        // the room — the three things a case on a sofa-side shelf is asked for.
        private void PadStep()
        {
            if (!XInputReader.TryInput(out ushort buttons, out float sx, out float sy))
            {
                _padDir = 0;
                _padHeld = 0;
                return;
            }

            const float Dead = 0.55f;
            int dir = 0;
            if ((buttons & 0x0008) != 0 || sx > Dead)
            {
                dir = 1;
            }
            else if ((buttons & 0x0004) != 0 || sx < -Dead)
            {
                dir = 2;
            }
            else if ((buttons & 0x0002) != 0 || sy < -Dead)
            {
                dir = 3;
            }
            else if ((buttons & 0x0001) != 0 || sy > Dead)
            {
                dir = 4;
            }

            DateTime now = DateTime.UtcNow;
            if (dir != _padDir)
            {
                _padDir = dir;
                _padNext = now.AddMilliseconds(280);
            }

            if (dir != 0 && now >= _padNext)
            {
                (int row, int col) = dir switch
                {
                    1 => (0, 1),
                    2 => (0, -1),
                    3 => (1, 0),
                    _ => (-1, 0),
                };
                Walk(row, col);
                _padNext = now.AddMilliseconds(150);
            }

            ushort pressed = (ushort)(buttons & ~_padHeld);
            _padHeld = buttons;
            if ((pressed & 0x1000) != 0)
            {
                Play();
            }

            if ((pressed & 0x8000) != 0)
            {
                Flip();
            }
        }

        private void Play()
        {
            if (_focus >= 0 && _focus < _slots.Count)
            {
                Activated?.Invoke(_slots[_focus].Item.Key);
            }
        }

        // Turning a mesh over: it swings round over a third of a second instead of jumping, so the
        // eye can follow which face it landed on. A photograph has no other face to turn to.
        private void Flip()
        {
            if (_focus < 0 || _focus >= _slots.Count || !_slots[_focus].Heavy)
            {
                return;
            }

            Slot slot = _slots[_focus];
            _turn = _focus;
            _turnFrom = slot.Yaw;
            _turnTo = slot.Yaw + Math.PI;
            _turnAt = DateTime.UtcNow;
            _motion.Start();
        }

        // One step along the shelf, in the direction the picture reads: in Arabic the right-hand
        // arrow walks towards the start of the row.
        private void Walk(int stepRow, int stepCol)
        {
            if (_slots.Count == 0)
            {
                return;
            }

            if (_focus < 0)
            {
                SetFocus(0);
                return;
            }

            int row = _focus / _cols;
            int col = _focus % _cols;
            if (RightToLeft == RightToLeft.Yes)
            {
                stepCol = -stepCol;
            }

            int nextRow = row + stepRow;
            int nextCol = col + stepCol;
            if (nextCol < 0 || nextCol >= _cols || nextRow < 0)
            {
                return;
            }

            int next = nextRow * _cols + nextCol;
            if (next < _slots.Count)
            {
                SetFocus(next);
            }
        }

        private void SetFocus(int index)
        {
            if (index < 0 || index >= _slots.Count || index == _focus)
            {
                return;
            }

            int was = _focus;
            _focus = index;
            if (was >= 0 && was < _slots.Count)
            {
                InvalidateSlot(_slots[was]);
            }

            InvalidateSlot(_slots[index]);
            Show(_slots[index]);
            _motion.Start();
        }

        // A focus walked off the bottom of the case brings its plank up with it.
        private void Show(Slot slot)
        {
            if (MaxScroll <= 0f)
            {
                return;
            }

            float top = slot.Cell.Top + _top;
            float bottom = slot.Cell.Bottom - _bottom;
            if (top < _scrollY)
            {
                _scrollY = Math.Max(0f, top);
            }
            else if (bottom > _scrollY + ClientSize.Height)
            {
                _scrollY = Math.Min(MaxScroll, bottom - ClientSize.Height);
            }
            else
            {
                return;
            }

            Invalidate();
        }

        protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(key);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Right:
                    Walk(0, 1);
                    break;
                case Keys.Left:
                    Walk(0, -1);
                    break;
                case Keys.Down:
                    Walk(1, 0);
                    break;
                case Keys.Up:
                    Walk(-1, 0);
                    break;
                case Keys.Home:
                    SetFocus(0);
                    break;
                case Keys.End:
                    SetFocus(_slots.Count - 1);
                    break;
                case Keys.Enter:
                case Keys.Space:
                    Play();
                    break;
                case Keys.Y:
                    Flip();
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        // The key of the device whose piece was clicked.
        public event Action<string>? Activated;

        public int ContentHeight => _rows == 0
            ? (int)Math.Round(130f * _s)
            : (int)Math.Ceiling(_content);

        // What one full row wants, used when the window sizes itself to the shelf. The viewport
        // may later be shorter than this (a user drag), and Arrange then squeezes the row instead
        // of hiding the pieces below the fold.
        public int FitHeight => _rows == 0 ? ContentHeight : (int)Math.Ceiling(_top + _rows * _rowHeight + _sectionGap + _bottom);

        // The height a single whole piece needs, from its wall to its plaque. Switching to the case
        // asks the window for at least this much: a window sized for one card is a slit for a piece.
        public int OneRowHeight
        {
            get
            {
                float s = Theme.ScaleOf(this);
                float top = _top > 0 ? _top : 12f * s;
                float bottom = _bottom > 0 ? _bottom : 14f * s;
                return (int)Math.Ceiling(top + 260f * s + bottom);
            }
        }

        private float MaxScroll => Math.Max(0f, _content - ClientSize.Height);

        private float RowTop(int row)
        {
            return _top + row * _rowUsed + (row >= _sectionRow && _sectionRow >= 0 ? _sectionGap : 0f);
        }

        // The rail lives on the case's post, centred in the wood rather than laid over its edge.
        private RectangleF ThumbBox()
        {
            float barW = 5f * _s;
            float x = _layoutWidth - _pad / 2f - barW / 2f;
            float track = Math.Max(1f, ClientSize.Height - _top * 2f);
            float view = Math.Max(1f, ClientSize.Height);
            float thumb = Math.Max(40f * _s, track * Math.Min(1f, view / Math.Max(view, _content)));
            float travel = Math.Max(0f, track - thumb);
            float y = _top + (MaxScroll > 0f ? travel * (_scrollY / MaxScroll) : 0f);
            return new RectangleF(x, y, barW, thumb);
        }

        public void SetItems(IEnumerable<ShelfItem> items)
        {
            _hover = -1;
            _focus = -1;
            _turn = -1;
            _padDir = 0;
            _padHeld = 0;
            _motion.Stop();
            foreach (Slot old in _slots)
            {
                old.Art?.Dispose();
            }

            _slots.Clear();
            foreach (ShelfItem item in items)
            {
                Bitmap? cut = item.PictureKey.Length > 0 ? Cutout.Get(item.PictureKey) : null;
                bool seen = _angles.TryGetValue(item.Key, out var angle);
                bool heavy = UserModel.Has(item.Key);
                _slots.Add(new Slot
                {
                    Item = item,
                    Art = cut ?? (item.PictureKey.Length > 0 ? UserPicture.Art(item.PictureKey) : null),
                    Cut = cut != null,
                    Heavy = heavy,
                    // A mesh he has never turned is shown a little off the axis: a face-on render of a
                    // solid reads as a picture, and the quarter turn is what shows it has depth.
                    Yaw = seen ? angle.Yaw : heavy ? -18.0 * Math.PI / 180.0 : 0.0,
                    // A brought mesh is turned around the vertical only, the way a product viewer
                    // on the maker's own site turns it.
                    Pitch = seen && !heavy ? angle.Pitch : 0.0,
                });
            }

            Arrange();
            _focus = _slots.Count > 0 ? 0 : -1;
            _motion.Start();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _motion.Stop();
                _motion.Dispose();
                _padPoll.Stop();
                _padPoll.Dispose();
                foreach (Slot slot in _slots)
                {
                    slot.Art?.Dispose();
                }

                _slots.Clear();
            }

            base.Dispose(disposing);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
            Invalidate();
        }

        protected override void OnRightToLeftChanged(EventArgs e)
        {
            base.OnRightToLeftChanged(e);
            Arrange();
            Invalidate();
        }

        // Columns are the width's business and rows are the device count's; the case's own
        // proportions (plank depth, face height, side posts) scale with the display like the rest
        // of the window.
        private void Arrange()
        {
            float s = Theme.ScaleOf(this);
            _s = s;
            int width = ClientSize.Width;
            if (width <= 0)
            {
                width = Parent?.ClientSize.Width ?? 400;
            }

            _layoutWidth = Math.Max(1, width);
            _pad = 26f * s;
            _rowHeight = 260f * s;
            _top = 12f * s;
            _bottom = 14f * s;

            // A plank never stands taller than the case's window: the row takes the room there is,
            // so a piece, its deck and its plaque are whole rather than sliced by the window edge,
            // and the remaining planks are reached by the rail. In a window tall enough for the
            // full row the plank keeps its own height.
            float rowHeight = _rowHeight;
            if (ClientSize.Height > 0)
            {
                rowHeight = Math.Min(_rowHeight, Math.Max(1f, ClientSize.Height - _top - _bottom));
            }

            // The case's own proportions follow the plank: in a short window the deck and face
            // thin out with the row instead of growing past it and pushing the pieces out of the
            // glass.
            _fit = rowHeight / _rowHeight;
            _face = 24f * s * _fit;
            _deck = 34f * s * _fit;

            float inside = Math.Max(1f, _layoutWidth - _pad * 2f);
            float gutter = 16f * s;
            float minTile = 196f * s;
            _cols = Math.Clamp((int)((inside + gutter) / (minTile + gutter)), 1, 4);
            float tile = Math.Max(1f, (inside - gutter * (_cols - 1)) / _cols);

            // The pieces that are away start on a plank of their own, under a heading line, so a
            // live piece and an absent one can never share a board.
            _firstOffline = _slots.FindIndex(slot => slot.Item.Offline);
            int live = _firstOffline < 0 ? _slots.Count : _firstOffline;
            int liveRows = (live + _cols - 1) / _cols;
            int offRows = _firstOffline < 0 ? 0 : (_slots.Count - _firstOffline + _cols - 1) / _cols;
            // A room holding nothing but the absent pieces has no live plank to separate them
            // from, so no heading band either: the pieces take the first deck and the chip
            // already says which room this is.
            _sectionRow = _firstOffline > 0 ? liveRows : -1;
            _sectionGap = _sectionRow >= 0 ? 42f * s * _fit : 0f;
            _rows = liveRows + offRows;

            bool rtl = RightToLeft == RightToLeft.Yes;

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                int row = _sectionRow >= 0 && i >= _firstOffline
                    ? _sectionRow + (i - _firstOffline) / _cols
                    : i / _cols;
                int col = i % _cols;
                if (rtl)
                {
                    col = _cols - 1 - col;
                }

                slot.Row = row;
                slot.Cell = new RectangleF(_pad + col * (tile + gutter), _top + row * rowHeight + (row >= _sectionRow && _sectionRow >= 0 ? _sectionGap : 0f), tile, rowHeight);
            }

            _content = _top + _rows * rowHeight + _sectionGap + _bottom;
            _rowUsed = rowHeight;
            _scrollY = Math.Clamp(_scrollY, 0f, MaxScroll);
            _arrangedWidth = ClientSize.Width;
            _arrangedHeight = ClientSize.Height;
        }

        private void Step()
        {
            bool moving = false;

            if (_scrollAnim)
            {
                double t = Math.Clamp((DateTime.UtcNow - _scrollAt).TotalMilliseconds / 220.0, 0, 1);
                double ease = t * t * (3 - 2 * t);
                _scrollY = _scrollFrom + (_scrollTo - _scrollFrom) * (float)ease;
                if (t >= 1)
                {
                    _scrollY = _scrollTo;
                    _scrollAnim = false;
                }

                Invalidate();
                moving = true;
            }

            if (_turn >= 0 && _turn < _slots.Count)
            {
                Slot turned = _slots[_turn];
                double t = Math.Clamp((DateTime.UtcNow - _turnAt).TotalMilliseconds / 340.0, 0, 1);
                double ease = t * t * (3 - 2 * t);
                turned.Yaw = _turnFrom + (_turnTo - _turnFrom) * ease;
                _angles[turned.Item.Key] = (turned.Yaw, turned.Pitch);
                InvalidateSlot(turned);
                if (t >= 1)
                {
                    _turn = -1;
                }

                moving = true;
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];

                // A picture let go glides back onto its mark instead of snapping there.
                bool held = _spin == i && (MouseButtons & MouseButtons.Left) != 0;
                if (!held && (slot.NudgeX != 0f || slot.NudgeY != 0f))
                {
                    slot.NudgeX *= 0.78f;
                    slot.NudgeY *= 0.78f;
                    if (Math.Abs(slot.NudgeX) < 0.4f)
                    {
                        slot.NudgeX = 0f;
                    }

                    if (Math.Abs(slot.NudgeY) < 0.4f)
                    {
                        slot.NudgeY = 0f;
                    }

                    InvalidateSlot(slot);
                    moving = true;
                }

                // Hover leans the piece out; the focused one is pulled right up to the front.
                float want = i == _focus ? 1f : i == _hover ? 0.55f : 0f;
                if (Math.Abs(slot.Lift - want) < 0.02f)
                {
                    if (slot.Lift != want)
                    {
                        slot.Lift = want;
                        moving = true;
                    }

                    continue;
                }

                slot.Lift += (want - slot.Lift) * 0.22f;
                moving = true;
                InvalidateSlot(slot);
            }

            if (!moving)
            {
                _motion.Stop();
            }
        }

        private void InvalidateSlot(Slot slot)
        {
            RectangleF view = slot.Cell;
            view.Offset(0, -_scrollY);
            view.Inflate(24f * _s, 16f * _s);
            Invalidate(Rectangle.Round(view));
        }

        // Content coordinates for a point on the control, so hit-testing survives scrolling.
        private int IndexAt(Point where)
        {
            var at = new PointF(where.X, where.Y + _scrollY);
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Cell.Contains(at))
                {
                    return i;
                }
            }

            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag)
            {
                float track = Math.Max(1f, ClientSize.Height - _top * 2f);
                float travel = Math.Max(1f, track - ThumbBox().Height);
                _scrollY = Math.Clamp(_dragBase + (e.Y - _dragFrom) * (MaxScroll / travel), 0f, MaxScroll);
                Invalidate();
                return;
            }

            // A drag across a piece turns a brought mesh in place (right and left spin it, up and
            // down lean it) and pulls a picture a little. A press that never travels is still the
            // click that opens the device.
            if (_spin >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Slot slot = _slots[_spin];
                int dx = e.X - _spinFromX;
                int dy = e.Y - _spinFromY;
                // At 300% a hand that is only clicking still travels a few device pixels, so the
                // line between "a click" and "a turn" is measured in the screen's own units.
                if (Math.Abs(dx) + Math.Abs(dy) > 7 * _s)
                {
                    _spinMoved = true;
                }

                if (_spinMoved)
                {
                    if (slot.Heavy)
                    {
                        // One axis, no tilt: the turn circle is drawn level, so the hand turns the
                        // piece the way a product viewer does and never tips it out of its frames.
                        slot.Yaw = _spinYaw + dx * 0.011;
                        slot.Pitch = 0;
                        _angles[slot.Item.Key] = (slot.Yaw, 0.0);
                    }
                    else
                    {
                        // A flat print is not something to spin: it slides a few pixels the way it
                        // would if the plank's lip let it, and settles back when it is let go.
                        slot.NudgeX = Math.Clamp(dx * 0.4f, -12f * _s, 12f * _s);
                        slot.NudgeY = Math.Clamp(dy * 0.3f, -7f * _s, 7f * _s);
                    }

                    InvalidateSlot(slot);
                }

                return;
            }

            int index = IndexAt(e.Location);
            if (index != _hover)
            {
                _hover = index;
                if (index >= 0)
                {
                    SetFocus(index);
                }

                Cursor = index >= 0 ? (IsRotatable(index) ? Cursors.SizeWE : Cursors.Hand) : Cursors.Default;
                _motion.Start();
                for (int i = 0; i < _slots.Count; i++)
                {
                    if (i == index || _slots[i].Lift > 0f)
                    {
                        InvalidateSlot(_slots[i]);
                    }
                }
            }
        }

        // Only a mesh he brought can really be turned. A photograph is a flat print, and spinning
        // one round showed its paper edge; a picture only slides a little under the hand.
        private bool IsRotatable(int index) => index >= 0 && _slots[index].Heavy;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0f)
            {
                return;
            }

            // One notch brings the next plank up whole instead of leaving two pieces sliced by the
            // window edge, and the move is eased so the case slides rather than jumps.
            float from = _scrollAnim ? _scrollTo : _scrollY;
            bool up = e.Delta > 0;
            float target = up ? 0f : MaxScroll;
            for (int row = 0; row < _rows; row++)
            {
                float top = RowTop(row);
                if (up && top < from - 1f)
                {
                    target = top;
                }
                else if (!up && top > from + 1f)
                {
                    target = top;
                    break;
                }
            }

            _scrollFrom = _scrollY;
            _scrollTo = Math.Clamp(target, 0f, MaxScroll);
            _scrollAt = DateTime.UtcNow;
            _scrollAnim = true;
            _motion.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0)
            {
                _hover = -1;
                Cursor = Cursors.Default;
                _motion.Start();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (MaxScroll > 0f && ThumbBox().Contains(e.Location))
            {
                _scrollAnim = false;
                _drag = true;
                _dragFrom = e.Y;
                _dragBase = _scrollY;
                Cursor = Cursors.SizeNS;
                return;
            }

            int index = IndexAt(e.Location);
            if (index >= 0)
            {
                // Press on a piece and it is ready to turn (a mesh) or to be pulled a little (a
                // picture); a press that ends where it began is still the click that opens the
                // device.
                _spin = index;
                _spinFromX = e.X;
                _spinFromY = e.Y;
                _spinYaw = _slots[index].Yaw;
                _spinMoved = false;
                Capture = true;
                Cursor = _slots[index].Heavy ? Cursors.SizeWE : Cursors.Hand;

                return;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_spin >= 0)
            {
                Slot slot = _slots[_spin];
                if (!_spinMoved)
                {
                    Activated?.Invoke(slot.Item.Key);
                }

                _spin = -1;
                Capture = false;
                Cursor = slot.Heavy ? Cursors.SizeWE : Cursors.Hand;
                if (slot.NudgeX != 0f || slot.NudgeY != 0f)
                {
                    _motion.Start();
                }
            }

            if (_drag)
            {
                _drag = false;
                Cursor = Cursors.Hand;
            }
        }

        private static Color Glow(ShelfItem item) => item.Charging
            ? Theme.Accent
            : item.Percent is int percent ? Theme.Battery(Math.Clamp(percent, 0, 100)) : Theme.Secondary;

        protected override void OnPaint(PaintEventArgs e)
        {
            // The window can hand the shelf a new height after the shelf has already arranged
            // itself, and a plank measured for the old height would run off the bottom of the
            // case. Measuring again here means what is drawn always matches the room there is.
            if (_arrangedWidth != ClientSize.Width || _arrangedHeight != ClientSize.Height)
            {
                Arrange();
            }

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Window);

            if (_rows == 0)
            {
                using var emptyFont = Theme.BodyPx(9.75f, FontStyle.Regular, _s);
                using var emptyInk = new SolidBrush(Theme.Secondary);
                using var emptyFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Loc.NoDevice, emptyFont, emptyInk,
                    new RectangleF(0, 0, _layoutWidth, Math.Max(ClientSize.Height, 90f * _s)), emptyFormat);
                return;
            }

            g.TranslateTransform(0, -_scrollY);

            float width = _layoutWidth;
            Color wallTop = Theme.Dark ? Color.FromArgb(38, 38, 41) : Color.FromArgb(249, 244, 236);
            Color wallBottom = Theme.Dark ? Color.FromArgb(24, 24, 26) : Color.FromArgb(232, 224, 212);
            using (var wall = new LinearGradientBrush(
                new RectangleF(0, 0, width, Math.Max(1f, _content)), wallTop, wallBottom, 90f))
            {
                g.FillRectangle(wall, 0, 0, width, _content);
            }

            // The band between the planks: a caption for the pieces that are away, in the wall's
            // own grey rather than on a plate, so it reads as the case's note and not a device.
            if (_sectionRow >= 0)
            {
                float bandTop = _top + _sectionRow * _rowUsed;
                using var headFont = Theme.BodyPx(8.6f, FontStyle.Bold, _s);
                using var headInk = new SolidBrush(Theme.Secondary);
                using var headFormat = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = RightToLeft == RightToLeft.Yes ? StringFormatFlags.DirectionRightToLeft : 0,
                };
                g.DrawString(
                    $"{Loc.OfflineSection} · {_slots.Count - _firstOffline}",
                    headFont, headInk,
                    new RectangleF(_pad, bandTop + _sectionGap * 0.2f, width - _pad * 2f, _sectionGap * 0.6f),
                    headFormat);
            }

            Color woodFar = Theme.Dark ? Color.FromArgb(82, 59, 40) : Color.FromArgb(228, 199, 156);
            Color woodNear = Theme.Dark ? Color.FromArgb(58, 41, 28) : Color.FromArgb(205, 172, 125);
            Color faceLight = Theme.Dark ? Color.FromArgb(48, 34, 24) : Color.FromArgb(192, 158, 114);
            Color faceDark = Theme.Dark ? Color.FromArgb(33, 23, 16) : Color.FromArgb(170, 136, 93);
            Color lip = Theme.Dark ? Color.FromArgb(150, 110, 70) : Color.FromArgb(255, 247, 230);
            Color grain = Theme.Dark ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(34, 120, 90, 55);

            for (int row = 0; row < _rows; row++)
            {
                float rowTop = _top + row * _rowUsed + (row >= _sectionRow && _sectionRow >= 0 ? _sectionGap : 0f);
                float boardFront = rowTop + _rowUsed - _face;
                float stand = boardFront - _deck * 0.72f;

                // The shadow of the shelf above falls on the back wall before anything else does.
                var shadeBox = new RectangleF(0, rowTop, width, 22f * _s);
                using (var shade = new LinearGradientBrush(shadeBox, Color.FromArgb(Theme.Dark ? 90 : 46, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f))
                {
                    g.FillRectangle(shade, shadeBox);
                }

                // Each piece lights the wall behind it, more when it is lifted by the mouse.
                foreach (Slot slot in _slots)
                {
                    // A piece that is away has no lamp over it.
                    if (slot.Row == row && !slot.Item.Offline)
                    {
                        DrawGlow(g, slot, stand);
                    }
                }

                var deckPath = new GraphicsPath();
                float inset = _deck * 0.55f;
                deckPath.AddPolygon(new[]
                {
                    new PointF(_pad, boardFront),
                    new PointF(width - _pad, boardFront),
                    new PointF(width - _pad - inset, boardFront - _deck),
                    new PointF(_pad + inset, boardFront - _deck),
                });

                var deckBox = new RectangleF(_pad, boardFront - _deck, width - _pad * 2f, _deck);
                using (var top = new LinearGradientBrush(deckBox, woodFar, woodNear, 90f))
                {
                    g.FillPath(top, deckPath);
                }

                var faceBox = new RectangleF(_pad, boardFront, width - _pad * 2f, _face);
                using (var face = new LinearGradientBrush(faceBox, faceLight, faceDark, 90f))
                {
                    g.FillRectangle(face, faceBox);
                }

                using (var lipPen = new Pen(Color.FromArgb(Theme.Dark ? 170 : 200, lip), Math.Max(1f, _s)))
                {
                    g.DrawLine(lipPen, _pad, boardFront, width - _pad, boardFront);
                }

                // Two faint runs of grain keep the board from reading as a plastic strip.
                using (var grainPen = new Pen(grain, Math.Max(1f, _s)))
                {
                    for (int line = 1; line <= 2; line++)
                    {
                        float y = boardFront + _face * line / 3f;
                        g.DrawLine(grainPen, _pad + 6f * _s, y, width - _pad - 6f * _s, y);
                    }
                }

                // The lifted piece is drawn last so it stands in front of its neighbours rather
                // than being clipped by the one beside it.
                foreach (Slot slot in RowOrder(row))
                {
                    DrawPiece(g, slot, stand, boardFront, deckPath);
                }

                foreach (Slot slot in RowOrder(row))
                {
                    DrawPlaque(g, slot, stand, boardFront);
                }

                deckPath.Dispose();
            }

            DrawCaseSides(g, width);
            g.ResetTransform();
            if (MaxScroll > 0f)
            {
                using var thumb = Round.Path(ThumbBox(), 2.5f * _s);
                using var fill = new SolidBrush(Theme.Dark
                    ? Color.FromArgb(_drag ? 230 : 150, 186, 148, 96)
                    : Color.FromArgb(_drag ? 220 : 150, 128, 94, 52));
                g.FillPath(fill, thumb);
            }
        }

        private List<Slot> RowOrder(int row)
        {
            var ordered = new List<Slot>();
            foreach (Slot slot in _slots)
            {
                if (slot.Row == row)
                {
                    ordered.Add(slot);
                }
            }

            ordered.Sort((a, b) => a.Lift.CompareTo(b.Lift));
            return ordered;
        }

        // Where the artwork sits on the plank: the picture keeps its own proportion inside the
        // cell, centred and standing at the deck line, and the hover lifts and grows it a little.
        private RectangleF ArtBox(Slot slot, float stand, out float lift)
        {
            lift = slot.Lift;
            bool solid = slot.Cut || slot.Heavy;
            float maxW = slot.Cell.Width * (solid ? 0.90f : 0.78f);
            float maxH = Math.Max(40f * _s * _fit, stand - slot.Cell.Top - 20f * _s * _fit);
            float w;
            float h;
            if (slot.Art is Image art && art.Width > 0 && art.Height > 0)
            {
                float ratio = art.Width / (float)art.Height;
                w = Math.Min(maxW, maxH * ratio);
                h = w / ratio;
                if (h > maxH)
                {
                    h = maxH;
                    w = h * ratio;
                }
            }
            else if (solid)
            {
                // A solid piece is fitted by its own outline inside this box, so the box is the
                // whole cell it is given rather than one picture's proportions.
                w = maxW;
                h = maxH;
            }
            else
            {
                float side = Math.Min(Math.Min(maxW, maxH), 120f * _s * _fit);
                w = side;
                h = side;
            }

            float scale = 1f + lift * 0.08f;
            w *= scale;
            h *= scale;
            // A picked-up piece lifts a finger's width off the wood, not off the planet.
            float bottom = stand - lift * 4f * _s;
            float cx = slot.Cell.X + slot.Cell.Width / 2f + slot.NudgeX;
            return new RectangleF(cx - w / 2f, bottom - h + slot.NudgeY, w, h);
        }

        // The render square is quantized so a resize is the only thing that costs a new render: a
        // hover that grows the box a few pixels redraws the same cached frame.
        private int FrameSide(Slot slot)
        {
            // Both the width and the height of the row bound the render: a short plank needs a
            // small frame, not a wall-sized one it will shrink to a thumbnail.
            float want = Math.Min(Math.Min(slot.Cell.Width * 0.94f, slot.Cell.Height * 0.94f), 768f);
            int px = (int)(Math.Round(want / 64f) * 64f);
            return Math.Clamp(px, 256, 768);
        }

        // The body is fitted to its own outline, not to the square around it, so it stands with
        // its feet on the deck and fills the cell it is given. The outline of the piece facing the
        // glass is the one the square is fitted by, at every angle: a turn changes the silhouette,
        // never the piece's scale or its footing, the way a product viewer holds still.
        private RectangleF SolidBox(Slot slot, float stand, int px)
        {
            RectangleF spare = ArtBox(slot, stand, out _);
            Rectangle home = Relief3D.Home(slot.Item.Key, 0, px);
            if (home.Width <= 0 || home.Height <= 0)
            {
                home = new Rectangle(0, 0, px, px);
            }

            float k = Math.Min(spare.Width / home.Width, spare.Height / home.Height);
            float sidePx = px * k;
            float cx = slot.Cell.X + slot.Cell.Width / 2f;
            return new RectangleF(cx - sidePx / 2f, spare.Bottom - home.Bottom * k, sidePx, sidePx);
        }

        // A finished frame arrives on the renderer's thread; the shelf only ever repaints.
        private void Repaint()
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(Invalidate));
                }
            }
            catch
            {
                // The window closed while the frame was being drawn.
            }
        }

        private void DrawGlow(Graphics g, Slot slot, float stand)
        {
            RectangleF box = ArtBox(slot, stand, out float lift);
            var ellipse = new RectangleF(
                slot.Cell.X + slot.Cell.Width / 2f - box.Width * 0.85f,
                box.Top - box.Height * 0.25f,
                box.Width * 1.7f,
                box.Height * 1.5f);
            using var path = new GraphicsPath();
            path.AddEllipse(ellipse);
            using var brush = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb((int)((Theme.Dark ? 58 : 34) + 40 * lift), Glow(slot.Item)),
                SurroundColors = new[] { Color.FromArgb(0, Glow(slot.Item)) },
            };
            g.FillPath(brush, path);
        }

        private void DrawPiece(Graphics g, Slot slot, float stand, float boardFront, GraphicsPath deckPath)
        {
            // A piece with depth is drawn by the renderer's last finished frame; the angle he is
            // asking for right now is ordered in the background and lands a paint or two later.
            bool solid = slot.Cut || slot.Heavy;
            int px = 0;
            Bitmap? frame = null;
            if (solid)
            {
                px = FrameSide(slot);
                frame = Relief3D.Ready(slot.Item.Key, slot.Yaw, slot.Pitch, px);
                if (frame == null && slot.Heavy)
                {
                    // A heavy piece turns through a circle drawn ahead of the hand, so the frame
                    // under this angle is there at whatever size it was drawn.
                    frame = Relief3D.Ready(slot.Item.Key, slot.Yaw, slot.Pitch, Relief3D.Small);
                }

                if (frame == null && slot.Heavy)
                {
                    frame = slot.LastFrame;
                }

                if (frame != null)
                {
                    slot.LastFrame = frame;
                }

                slot.Frame = frame;
                if (frame == null)
                {
                    // The turning tier is drawn now and the sharp frame is asked for once the
                    // hand stops: a turn stays fluid and the piece sharpens where it is left.
                    int quick = slot.Heavy ? HeavyQuick : Relief3D.Small;
                    Relief3D.Want(slot.Item.Key, slot.Yaw, slot.Pitch, quick, Repaint, px);
                }
                else if (slot.Heavy)
                {
                    // The circle already keeps up with the hand: only the angle he leaves the piece
                    // on is worth a sharp render.
                    Relief3D.WantSettle(slot.Item.Key, slot.Yaw, slot.Pitch, px, Repaint);
                }
            }

            float lift = slot.Lift;
            RectangleF box = solid && frame != null ? SolidBox(slot, stand, frame.Width) : ArtBox(slot, stand, out _);
            float cx = slot.Cell.X + slot.Cell.Width / 2f;
            float bottom = box.Bottom;

            // A piece whose device is away is printed noticeably darker: the same artwork, minus the
            // light the device's own battery colour would give it.
            using System.Drawing.Imaging.ImageAttributes? dim = slot.Item.Offline ? Dimmed() : null;
            void Shot(Image art, RectangleF dest)
            {
                // A turning frame is drawn larger than it was rendered, so it is resampled smooth
                // rather than nearest-neighbour: the piece reads as a turn, not as a slideshow.
                GraphicsState shotState = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (dim == null)
                {
                    g.DrawImage(art, dest);
                }
                else
                {
                    // The parallelogram overload is the only one that takes both a float box and an
                    // ImageAttributes, and rounding the box here would jitter the piece by a pixel.
                    var corners = new[]
                    {
                        new PointF(dest.X, dest.Y),
                        new PointF(dest.Right, dest.Y),
                        new PointF(dest.X, dest.Bottom),
                    };
                    g.DrawImage(art, corners, new RectangleF(0, 0, art.Width, art.Height), GraphicsUnit.Pixel, dim);
                }

                g.Restore(shotState);
            }

            // The contact shadow lies on the deck, so it is drawn over the wood and under the piece.
            var shadow = new RectangleF(cx - box.Width * 0.56f, bottom - 5f * _s, box.Width * 1.12f, 12f * _s);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(shadow);
                using var brush = new PathGradientBrush(path)
                {
                    CenterColor = Color.FromArgb((int)(150 + 60 * lift), 0, 0, 0),
                    SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) },
                };
                g.FillPath(brush, path);
            }

            // The focused piece stands in a pool of the accent on the wood, so the one that will
            // open is never in doubt even when the mouse is far away.
            if (_slots.IndexOf(slot) == _focus)
            {
                GraphicsState spotState = g.Save();
                g.SetClip(deckPath, CombineMode.Intersect);
                var poolBox = new RectangleF(cx - box.Width * 0.46f, bottom - 8f * _s, box.Width * 0.92f, 16f * _s);
                using (var poolPath = new GraphicsPath())
                {
                    poolPath.AddEllipse(poolBox);
                    using var pool = new PathGradientBrush(poolPath)
                    {
                        CenterColor = Color.FromArgb(110, Theme.Accent),
                        SurroundColors = new[] { Color.FromArgb(0, Theme.Accent) },
                    };
                    g.FillPath(pool, poolPath);
                }

                g.Restore(spotState);
            }

            if (solid)
            {
                // The shelf draws the piece itself: the picture is lifted into a relief, a side
                // photograph takes over at the quarter turn, and his own mesh is drawn as it is.
                // The flat picture is only the stand-in until the first frame lands, or the
                // fallback for a machine whose 3D renderer refuses it.
                if (frame != null)
                {
                    Shot(frame, box);
                    DrawReflection(g, frame, box, bottom, deckPath, slot.Item.Offline);
                    return;
                }

                if (slot.Art is Image cutout)
                {
                    Shot(cutout, box);
                    DrawReflection(g, cutout, box, bottom, deckPath, slot.Item.Offline);
                    return;
                }
            }

            if (slot.Art is Image art && art.Width > 0 && art.Height > 0)
            {
                float pad = 7f * _s;
                var card = new RectangleF(box.X - pad, box.Y - pad, box.Width + pad * 2f, box.Height + pad * 2f);
                card.Height = Math.Min(card.Height, boardFront - card.Y - 1f);

                // A lit print: a bright card with a soft halo so the white product shot reads as
                // artwork under a lamp rather than as a pasted rectangle.
                if (Theme.Dark)
                {
                    using var halo = new SolidBrush(Color.FromArgb(12 + (int)(10 * lift), 255, 255, 255));
                    using var haloPath = Round.Path(RectangleF.Inflate(card, 10f * _s, 10f * _s), 16f * _s);
                    g.FillPath(halo, haloPath);
                }

                using (var path = Round.Path(card, 9f * _s))
                using (var fill = new SolidBrush(Theme.Dark ? Color.FromArgb(246, 246, 246) : Color.White))
                using (var edge = new Pen(Color.FromArgb(Theme.Dark ? 60 : 34, 0, 0, 0), Math.Max(1f, _s)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(edge, path);
                }

                GraphicsState state = g.Save();
                using (var clip = Round.Path(new RectangleF(card.X + 2f * _s, card.Y + 2f * _s, card.Width - 4f * _s, card.Height - 4f * _s), 7f * _s))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    Shot(art, box);
                }

                g.Restore(state);
                DrawReflection(g, art, box, bottom, deckPath, slot.Item.Offline);
                return;
            }

            // No picture: the device's own silhouette, standing on the plank in its battery colour.
            int side = (int)Math.Round(Math.Min(box.Width, box.Height));
            Bitmap glyph = Shapes.Get(slot.Item.Shape, Math.Max(12, side), Theme.Kind(slot.Item.Kind));
            g.DrawImage(glyph, (float)Math.Round(box.X + (box.Width - glyph.Width) / 2f), (float)Math.Round(box.Bottom - glyph.Height), glyph.Width, glyph.Height);
        }

        // A mirrored copy clipped to the plank's top face: it can only ever show on the wood in
        // front of the piece, which is exactly where a reflection belongs.
        private void DrawReflection(Graphics g, Image art, RectangleF box, float bottom, GraphicsPath deckPath, bool dim = false)
        {
            GraphicsState state = g.Save();
            g.SetClip(deckPath, CombineMode.Intersect);
            g.TranslateTransform(0, bottom * 2f);
            g.ScaleTransform(1f, -1f);
            var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.20f };
            if (dim)
            {
                matrix.Matrix00 = matrix.Matrix11 = matrix.Matrix22 = 0.66f;
            }

            using var attributes = new System.Drawing.Imaging.ImageAttributes();
            attributes.SetColorMatrix(matrix);
            g.DrawImage(art, Rectangle.Round(box), 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, attributes);
            g.Restore(state);
        }

        private static System.Drawing.Imaging.ImageAttributes Dimmed()
        {
            var matrix = new System.Drawing.Imaging.ColorMatrix
            {
                Matrix00 = 0.66f,
                Matrix11 = 0.66f,
                Matrix22 = 0.66f,
            };
            var attributes = new System.Drawing.Imaging.ImageAttributes();
            attributes.SetColorMatrix(matrix);
            return attributes;
        }

        private void DrawPlaque(Graphics g, Slot slot, float stand, float boardFront)
        {
            ShelfItem item = slot.Item;
            float cx = slot.Cell.X + slot.Cell.Width / 2f;
            float lift = slot.Lift;
            float pad = 9f * _s;
            bool rtl = RightToLeft == RightToLeft.Yes;

            // In a window too short for a full plank the plate shrinks with the row, but not past
            // the size that keeps two lines of readable text.
            float ks = Math.Max(0.6f, _fit);
            using var nameFont = Theme.BodyPx(7.4f * ks, FontStyle.Bold, _s);
            using var valueFont = Theme.BodyPx(7.4f * ks, FontStyle.Bold, _s);
            string value = item.Percent is int percent
                ? (item.Charging ? "⚡ " : string.Empty) + (item.Approximate ? "~" : string.Empty) + percent + "%"
                : item.State.Length > 0 ? item.State : Loc.Describe(item.Kind);

            // The reading is its own line, and an Arabic one is marked left-to-right inside the
            // right-to-left label so "50%" keeps its digits before its sign instead of flipping.
            string reading = (rtl ? "\u200E" : string.Empty) + value;

            // Measured with the very renderer that will draw it: GDI+ is wider than GDI, and a
            // plate sized by the narrower measure cuts its own name to an ellipsis.
            float valueWidth = g.MeasureString(reading, valueFont, int.MaxValue, StringFormat.GenericTypographic).Width + 4f * _s;
            float nameWidth = g.MeasureString(item.Title, nameFont, int.MaxValue, StringFormat.GenericTypographic).Width + 4f * _s;

            // Two lines — the name over its reading — so a long Arabic state can never eat the
            // room the device's own name needs.
            float plateWidth = Math.Min(slot.Cell.Width - 14f * _s, Math.Max(150f * _s, Math.Max(nameWidth, valueWidth) + pad * 2f));
            float line = 7.4f * 4f / 3f * _s * ks;
            var plate = new RectangleF(cx - plateWidth / 2f, boardFront + 1f * _s, plateWidth, Math.Max(line * 2.08f, _face - 4f * _s * _fit));

            using (var path = Round.Path(plate, 3f * _s))
            using (var fill = new SolidBrush(Theme.Dark
                ? Color.FromArgb(230, 30, 22, 17)
                : Color.FromArgb(235, 243, 233, 216)))
            using (var edge = new Pen(Color.FromArgb(Theme.Dark ? 110 : 140, 150, 112, 64), Math.Max(1f, _s)))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }

            float inner = 7f * _s;
            float half = plate.Height / 2f;
            var nameBox = new RectangleF(plate.X + inner, plate.Y, Math.Max(10f, plate.Width - inner * 2f), half);
            var valueBox = new RectangleF(nameBox.X, plate.Y + half, nameBox.Width, half);

            using (var nameInk = new SolidBrush(Theme.Dark ? Color.FromArgb(238, 228, 210) : Color.FromArgb(62, 43, 26)))
            using (var valueInk = new SolidBrush(item.Percent is int p
                ? (item.Charging ? Theme.Accent : Theme.Battery(Math.Clamp(p, 0, 100)))
                : (Theme.Dark ? Color.FromArgb(196, 180, 156) : Color.FromArgb(112, 86, 58))))
            using (var nameFormat = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0),
                Trimming = StringTrimming.EllipsisCharacter,
            })
            using (var valueFormat = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0),
            })
            {
                g.DrawString(item.Title, nameFont, nameInk, nameBox, nameFormat);
                g.DrawString(reading, valueFont, valueInk, valueBox, valueFormat);
            }

            if (lift > 0.05f)
            {
                using var accent = new Pen(Color.FromArgb((int)(160 * lift), Theme.Accent), Math.Max(1.4f, 1.6f * _s));
                using var accentPath = Round.Path(plate, 3f * _s);
                g.DrawPath(accent, accentPath);
            }
        }

        private void DrawCaseSides(Graphics g, float width)
        {
            Color postLight = Theme.Dark ? Color.FromArgb(62, 45, 31) : Color.FromArgb(206, 173, 128);
            Color postDark = Theme.Dark ? Color.FromArgb(37, 26, 18) : Color.FromArgb(176, 142, 99);
            var left = new RectangleF(0, 0, _pad, _content);
            var right = new RectangleF(width - _pad, 0, _pad, _content);
            using (var brush = new LinearGradientBrush(left, postLight, postDark, 0f))
            {
                g.FillRectangle(brush, left);
                g.FillRectangle(brush, right);
            }

            using var edge = new Pen(Color.FromArgb(Theme.Dark ? 90 : 120, 0, 0, 0), Math.Max(1f, _s));
            g.DrawLine(edge, _pad, 0, _pad, _content);
            g.DrawLine(edge, width - _pad, 0, width - _pad, _content);
        }
    }


    // A dropdown entry whose wording is translated while its value stays the number it writes, so no
    // code path compares localised text and a language switch cannot change what is stored.
    internal sealed class Choice
    {
        public Choice(string text, int value)
        {
            Text = text;
            Value = value;
        }

        public string Text { get; }
        public int Value { get; }
        public override string ToString() => Text;
    }

    internal static class Picks
    {
        public static void Fill(ComboBox box, params (string Text, int Value)[] items)
        {
            box.Items.Clear();
            foreach ((string text, int value) in items)
            {
                box.Items.Add(new Choice(text, value));
            }
        }

        public static int ValueOf(ComboBox box, int fallback) => (box.SelectedItem as Choice)?.Value ?? fallback;

        // The wording inside a drop-down is the only thing that may not be cut: an option he cannot
        // read is an option he cannot choose. The box is measured from the items it actually holds,
        // in the font it actually draws with, and the caller adds the room the arrow needs.
        public static int Widest(ComboBox box)
        {
            int widest = 0;
            foreach (object item in box.Items)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(item.ToString(), box.Font, Size.Empty, TextFormatFlags.NoPadding).Width);
            }

            return widest;
        }

        public static void Select(ComboBox box, int value)
        {
            foreach (object item in box.Items)
            {
                if (item is Choice choice && choice.Value == value)
                {
                    box.SelectedItem = choice;
                    return;
                }
            }

            box.SelectedIndex = box.Items.Count > 0 ? 0 : -1;
        }
    }

    // Stored readings at a size a card cannot spare, for the diagnostics side of the device dialog.
    internal sealed class Sparkline : Control
    {
        private IReadOnlyList<int> _samples = Array.Empty<int>();
        private Color _ink = Theme.Accent;

        public Sparkline()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void Set(IReadOnlyList<int>? samples, Color ink)
        {
            _samples = samples ?? Array.Empty<int>();
            _ink = ink;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Window);
            if (_samples.Count < 2)
            {
                // An empty box reads as a bug; the line says what it is, and when logging is off it
                // also says where to turn it on.
                string caption = Options.History ? Loc.NotSeen : Loc.HistoryOff;
                using StringFormat format = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                using var ink = new SolidBrush(Theme.Secondary);
                e.Graphics.DrawString(caption, Theme.BodyPx(9f, FontStyle.Italic, Theme.ScaleOf(this)), ink, new RectangleF(2, 0, Width - 4, Height), format);
                return;
            }

            Sparks.Draw(e.Graphics, new RectangleF(1, 1, Width - 2, Height - 3), _samples, _ink, RightToLeft == RightToLeft.Yes, Theme.ScaleOf(this));
        }
    }

    // The global knobs: how the app looks, when it may speak and whether it remembers. Every row
    // applies the moment it changes, so there is nothing to confirm and nothing to lose on exit.
    internal sealed class OptionsForm : Form
    {
        private readonly TrayContext _owner;
        private readonly TableLayoutPanel _root = new();
        private readonly ComboBox _trayStyle = Combo();
        private readonly ComboBox _lines = Combo();
        private readonly ComboBox _sort = Combo();
        private readonly ComboBox _density = Combo();
        private readonly ComboBox _columns = Combo();
        private readonly ComboBox _scan = Combo();
        private readonly ComboBox _repeat = Combo();
        private readonly ComboBox _notice = Combo();
        private readonly ComboBox _noticeStyle = Combo();
        private readonly ComboBox _noticeMotion = Combo();
        private readonly ComboBox _from = Combo();
        private readonly ComboBox _to = Combo();
        private readonly CheckBox _fold = Check();
        private readonly CheckBox _presence = Check();
        private readonly CheckBox _join = Check();
        private readonly CheckBox _leave = Check();
        private readonly ComboBox _grace = Combo();
        private readonly CheckBox _charging = Check();
        private readonly CheckBox _sound = Check();
        private readonly CheckBox _quiet = Check();
        private readonly CheckBox _history = Check();
        private readonly CheckBox _online = Check();
        private readonly Label _onlineNote = new() { AutoSize = true };
        private readonly Label _noticeNote = new() { AutoSize = true };
        private readonly Label _note = new() { AutoSize = true };
        private readonly PillButton _devices = new() { AutoSize = false };
        private readonly PillButton _clear = new() { AutoSize = false };
        private readonly PillButton _close = new() { AutoSize = false };

        // Headings and row captions are rebuilt whenever the wording or the scale changes; the
        // controls the user touches are created once and moved back into place.
        private readonly List<Control> _generated = new List<Control>();
        private Size _programmed = Size.Empty;
        private bool _loading;
        private int _row;

        public OptionsForm(TrayContext owner)
        {
            _owner = owner;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            MinimumSize = new Size(Scale(340), Scale(260));

            _root.Dock = DockStyle.Fill;
            _root.ColumnCount = 2;
            _root.AutoScroll = true;
            _root.BackColor = Theme.Window;
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Scale(180)));
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(_root);

            Wire();

            Theme.Changed += ApplyTheme;
            FormClosed += (_, _) => Theme.Changed -= ApplyTheme;
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // Every measurement here comes from the window's own DPI, which is only known once the
            // handle exists and the dialog has landed on a monitor.
            Rebuild();
            ApplyTheme();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);

            // Rebuilt through the message queue rather than inline: Windows is still resizing this
            // dialog's own children while the notification arrives, and creating a control handle
            // inside that fails with "Error creating window handle".
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed)
                {
                    Rebuild();
                    ApplyTheme();
                }
            }));
        }

        internal void RefreshTexts()
        {
            Rebuild();
            ApplyTheme();
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private static ComboBox Combo() => new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            AutoSize = false,
        };

        private static CheckBox Check() => new()
        {
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 5, 0, 5),
        };

        // Handlers are attached once, in the constructor, so a rebuild cannot double them up.
        private void Wire()
        {
            _trayStyle.SelectedIndexChanged += (_, _) => Set(() => Options.Tray = (TrayStyle)Picks.ValueOf(_trayStyle, 0));
            _lines.SelectedIndexChanged += (_, _) => Set(() => Options.TooltipLines = Picks.ValueOf(_lines, 0));
            _fold.CheckedChanged += (_, _) => Set(() => Options.TooltipQuiet = _fold.Checked);
            _sort.SelectedIndexChanged += (_, _) => Set(() => Options.Sort = (ListSort)Picks.ValueOf(_sort, 0));
            _density.SelectedIndexChanged += (_, _) => Set(() => Options.Density = (CardDensity)Picks.ValueOf(_density, 0));
            _columns.SelectedIndexChanged += (_, _) => Set(() => Options.Columns = Picks.ValueOf(_columns, 0));
            _scan.SelectedIndexChanged += (_, _) => Set(() => Options.ScanMs = Picks.ValueOf(_scan, 500));
            _presence.CheckedChanged += (_, _) =>
            {
                Set(() => Options.Presence = _presence.Checked);
                UpdatePresence();
            };

            _join.CheckedChanged += (_, _) => Set(() => Options.AnnounceJoin = _join.Checked);
            _leave.CheckedChanged += (_, _) =>
            {
                Set(() => Options.AnnounceLeave = _leave.Checked);
                UpdatePresence();
            };

            _grace.SelectedIndexChanged += (_, _) => Set(() => Options.GraceSeconds = Picks.ValueOf(_grace, 15));
            _charging.CheckedChanged += (_, _) => Set(() => Options.ChargingEvents = _charging.Checked);
            _repeat.SelectedIndexChanged += (_, _) => Set(() => Options.RepeatMinutes = Picks.ValueOf(_repeat, 0));
            _notice.SelectedIndexChanged += (_, _) => Set(() => Options.NoticeIcon = (NoticeIcon)Picks.ValueOf(_notice, 0));
            _noticeStyle.SelectedIndexChanged += (_, _) => Set(() => Options.NoticeStyle = (NoticeStyle)Picks.ValueOf(_noticeStyle, 0));
            _noticeMotion.SelectedIndexChanged += (_, _) => Set(() => Options.NoticeMotion = (NoticeMotion)Picks.ValueOf(_noticeMotion, 1));
            _sound.CheckedChanged += (_, _) => Set(() => Options.Sound = _sound.Checked);
            _quiet.CheckedChanged += (_, _) =>
            {
                Set(() => Options.QuietHours = _quiet.Checked);
                UpdateQuiet();
            };

            _from.SelectedIndexChanged += (_, _) => Set(() => Options.QuietFrom = Picks.ValueOf(_from, 23 * 60));
            _to.SelectedIndexChanged += (_, _) => Set(() => Options.QuietTo = Picks.ValueOf(_to, 7 * 60));
            _history.CheckedChanged += (_, _) =>
            {
                Set(() => Options.History = _history.Checked);
                UpdateNote();
            };

            // The device dialogs listen for this themselves: switching the lookup back on is a
            // request to ask about the device on screen now, not only about the next one.
            _online.CheckedChanged += (_, _) => Set(() => Options.Online = _online.Checked);

            _clear.Click += (_, _) =>
            {
                HistoryLog.Clear();
                UpdateNote();
            };

            _devices.Click += (_, _) => _owner.ShowDevice(string.Empty);
            _close.Click += (_, _) => Close();
        }

        // One write path: ignore the selections a reload makes while the boxes are being filled,
        // then persist, and let Options.Changed repaint everything that reads these numbers.
        private void Set(Action apply)
        {
            if (_loading)
            {
                return;
            }

            apply();
            Options.Save();
        }

        private void Rebuild()
        {
            float s = Theme.ScaleOf(this);
            int width = Scale(170);

            // Filling the boxes moves their selections; nothing may be written back while that runs.
            _loading = true;
            foreach (Control stale in _generated)
            {
                stale.Dispose();
            }

            _generated.Clear();
            _root.Controls.Clear();
            _root.RowStyles.Clear();
            _root.RowCount = 0;
            _root.Padding = new Padding(Scale(16), Scale(8), Scale(16), Scale(10));
            _row = 0;

            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            Text = Loc.OptionsTitle;

            Fill();

            Heading(Loc.Display, s);
            Row(Loc.TrayStyleLabel, _trayStyle, s, width);
            Row(Loc.TooltipRows, _lines, s, width);
            Check(_fold, Loc.TooltipFold, s);
            Row(Loc.SortBy, _sort, s, width);
            Row(Loc.Density, _density, s, width);
            Row(Loc.Columns, _columns, s, width);
            Row(Loc.ScanRate, _scan, s, width);

            Heading(Loc.Notify, s);
            Row(Loc.NoticeIconLabel, _notice, s, width);
            _noticeNote.Text = Loc.NoticeIconNote;
            _noticeNote.Font = Theme.BodyPx(8.75f, FontStyle.Regular, s);
            _noticeNote.Margin = new Padding(0, 0, 0, Scale(6));
            _noticeNote.MaximumSize = new Size(Scale(520), 0);
            Add(_noticeNote, 2);
            Row(Loc.NoticeStyleLabel, _noticeStyle, s, width);
            Row(Loc.NoticeMotionLabel, _noticeMotion, s, width);
            Check(_presence, Loc.PresenceEvents, s);
            Check(_join, Loc.AnnounceJoin, s);
            Check(_leave, Loc.AnnounceLeave, s);
            Row(Loc.LeaveGrace, _grace, s, width);
            Check(_charging, Loc.ChargingEvents, s);
            Row(Loc.RepeatAlerts, _repeat, s, width);
            Check(_sound, Loc.Sound, s);
            Check(_quiet, Loc.Quiet, s);
            // The hour boxes hold digits and a colon, which an RTL paragraph reorders and a flat
            // combo then paints twice. They stay left-to-right in both languages.
            _from.RightToLeft = _to.RightToLeft = RightToLeft.No;
            Row(Loc.From, _from, s, Scale(104));
            Row(Loc.To, _to, s, Scale(104));

            Heading(Loc.LogSection, s);
            Check(_history, Loc.LogOn, s);
            _note.Font = Theme.BodyPx(8.75f, FontStyle.Regular, s);
            _note.Margin = new Padding(0, 0, 0, Scale(6));
            Add(_note, 2);
            UpdateNote();

            // Said where the switch is, because it is the one setting that decides whether anything
            // leaves this machine: a model name and a vendor id, to its maker's own site and nowhere
            // else.
            Heading(Loc.OnlineHeading, s);
            Check(_online, Loc.OnlineLookup, s);
            _onlineNote.Text = Loc.OnlineNote;
            _onlineNote.Font = Theme.BodyPx(8.75f, FontStyle.Regular, s);
            _onlineNote.Margin = new Padding(0, 0, 0, Scale(6));
            _onlineNote.MaximumSize = new Size(Scale(520), 0);
            Add(_onlineNote, 2);

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Margin = new Padding(0, Scale(4), 0, 0),
            };
            _devices.Text = Loc.DevicesTitle;
            _clear.Text = Loc.ClearHistory;
            _close.Text = Loc.Close;
            foreach (PillButton button in new[] { _devices, _clear, _close })
            {
                button.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
                button.Height = Scale(32);
                button.FitWidth(Scale(126), Scale(30));
                button.Margin = new Padding(Scale(6), 0, 0, 0);
                actions.Controls.Add(button);
            }

            Add(actions, 2);

            UpdateQuiet();
            UpdatePresence();
            _loading = false;

            // A box that clips its own longest choice is worse than a slightly wider dialog, so the
            // combos take the width of the wording they hold, the window takes the width of both
            // columns and the height follows the last row actually placed.
            int captions = 0;
            foreach (Control placed in _root.Controls)
            {
                if (_root.GetColumnSpan(placed) == 1 && _root.GetColumn(placed) == 0)
                {
                    captions = Math.Max(captions, placed.PreferredSize.Width + placed.Margin.Right);
                }
            }

            // The caption column is exactly as wide as the widest caption: a squeezed column would
            // wrap a row onto two lines and the height measured below would already be stale.
            _root.ColumnStyles[0].Width = captions;

            ComboBox[] picks = { _trayStyle, _lines, _sort, _density, _columns, _scan, _repeat, _grace, _notice, _noticeStyle, _noticeMotion };
            int widest = 0;
            foreach (ComboBox box in picks)
            {
                widest = Math.Max(widest, Picks.Widest(box));
            }

            // Wide enough for the longest wording, but never so wide that the dialog leaves the
            // monitor it landed on: the screen has the last word over the cap.
            int limit = Screen.GetWorkingArea(this).Width - Scale(24);
            int ceiling = Math.Max(Scale(150), Math.Min(Scale(430), limit - captions - Scale(64)));
            int boxes = Math.Clamp(widest + Scale(34), Scale(150), ceiling);

            int strip = 0;
            foreach (Control placed in _root.Controls)
            {
                if (placed is FlowLayoutPanel panel)
                {
                    strip = Math.Max(strip, panel.PreferredSize.Width);
                }
            }

            // The width is settled before the height is measured, because the width decides how
            // many lines the one long sentence needs.
            int outer = Math.Min(Math.Max(captions + boxes + Scale(64), strip + Scale(56)), limit);

            // Whatever the buttons at the bottom leave over is room the choices can use. A gap
            // after every combo reads as a layout that went wrong, so the column fills the window
            // it was given, never narrower than the wording measured above.
            int fill = Math.Max(boxes, outer - captions - Scale(64));
            foreach (ComboBox box in picks)
            {
                box.Width = fill;
            }

            // The note is the one sentence here longer than both columns together. Left to its own
            // width it would push a horizontal scrollbar under the whole dialog; capped, it wraps.
            _note.MaximumSize = new Size(captions + fill, 0);
            _noticeNote.MaximumSize = new Size(captions + fill, 0);

            _root.PerformLayout();
            int bottom = 0;
            foreach (Control placed in _root.Controls)
            {
                bottom = Math.Max(bottom, placed.Bottom + placed.Margin.Bottom);
            }

            int height = Math.Clamp(bottom + Scale(14), Scale(200), Screen.GetWorkingArea(this).Height - Scale(40));
            Size want = new Size(outer, height);
            if (!want.Equals(_programmed))
            {
                _programmed = want;
                ClientSize = want;
                _root.PerformLayout();
            }
        }

        private void Check(CheckBox box, string text, float s)
        {
            box.Text = text;
            box.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            Add(box, 2);
        }

        private void Heading(string text, float s)
        {
            var label = new Label
            {
                AutoSize = true,
                Text = text,
                Font = Theme.DisplayPx(11f, FontStyle.Bold, s),
                Margin = new Padding(0, Scale(10), 0, Scale(2)),
            };
            _generated.Add(label);
            Add(label, 2);
        }

        // Caption on the leading side, control on the trailing one: the densest row that still reads
        // as a sentence, and it mirrors itself in Arabic without a second layout.
        private void Row(string text, ComboBox box, float s, int width)
        {
            var label = new Label
            {
                AutoSize = true,
                Text = text,
                Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 7, Scale(8), 4),
            };
            _generated.Add(label);

            box.Width = width;
            box.Height = Scale(26);
            box.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            box.Margin = new Padding(0, 3, 0, 3);

            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.Controls.Add(label, 0, _row);
            _root.Controls.Add(box, 1, _row);
            _row++;
        }

        private void Add(Control control, int span)
        {
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.Controls.Add(control, 0, _row);
            if (span > 1)
            {
                _root.SetColumnSpan(control, span);
            }

            _row++;
        }

        // The items carry the numbers they write, and the selection is read back from the settings
        // rather than from what was on screen before the rebuild.
        private void Fill()
        {
            Picks.Fill(_trayStyle,
                (Loc.TrayStyleName(TrayStyle.Auto), (int)TrayStyle.Auto),
                (Loc.TrayStyleName(TrayStyle.Capsule), (int)TrayStyle.Capsule),
                (Loc.TrayStyleName(TrayStyle.Badge), (int)TrayStyle.Badge),
                (Loc.TrayStyleName(TrayStyle.Percent), (int)TrayStyle.Percent),
                (Loc.TrayStyleName(TrayStyle.Ring), (int)TrayStyle.Ring),
                (Loc.TrayStyleName(TrayStyle.Glyph), (int)TrayStyle.Glyph));
            Picks.Select(_trayStyle, (int)Options.Tray);

            var lines = new List<(string Text, int Value)> { (Loc.All, 0) };
            for (int n = 1; n <= 6; n++)
            {
                lines.Add((n.ToString(), n));
            }

            Picks.Fill(_lines, lines.ToArray());
            Picks.Select(_lines, Math.Clamp(Options.TooltipLines, 0, 6));
            _fold.Checked = Options.TooltipQuiet;

            Picks.Fill(_sort,
                (Loc.SortName(ListSort.Detected), (int)ListSort.Detected),
                (Loc.SortName(ListSort.Level), (int)ListSort.Level),
                (Loc.SortName(ListSort.Name), (int)ListSort.Name),
                (Loc.SortName(ListSort.State), (int)ListSort.State));
            Picks.Select(_sort, (int)Options.Sort);

            Picks.Fill(_density,
                (Loc.DensityName(CardDensity.Compact), (int)CardDensity.Compact),
                (Loc.DensityName(CardDensity.Comfortable), (int)CardDensity.Comfortable));
            Picks.Select(_density, (int)Options.Density);

            var columns = new List<(string Text, int Value)> { (Loc.Auto, 0) };
            for (int n = 1; n <= 4; n++)
            {
                columns.Add((n.ToString(), n));
            }

            Picks.Fill(_columns, columns.ToArray());
            Picks.Select(_columns, Math.Clamp(Options.Columns, 0, 4));

            Picks.Fill(_scan,
                (Loc.Seconds(250), 250),
                (Loc.Seconds(500), 500),
                (Loc.Seconds(1000), 1000),
                (Loc.Seconds(2000), 2000),
                (Loc.Seconds(5000), 5000));
            Picks.Select(_scan, Options.ScanMs);

            _presence.Checked = Options.Presence;
            _join.Checked = Options.AnnounceJoin;
            _leave.Checked = Options.AnnounceLeave;
            Picks.Fill(_grace,
                (Loc.GraceOff, 0),
                (Loc.GraceSeconds(5), 5),
                (Loc.GraceSeconds(10), 10),
                (Loc.GraceSeconds(15), 15),
                (Loc.GraceSeconds(30), 30),
                (Loc.GraceSeconds(60), 60));
            Picks.Select(_grace, Options.GraceSeconds);
            _charging.Checked = Options.ChargingEvents;
            _sound.Checked = Options.Sound;

            Picks.Fill(_repeat,
                (Loc.Never, 0),
                (Loc.Minutes(5), 5),
                (Loc.Minutes(15), 15),
                (Loc.Minutes(30), 30),
                (Loc.Minutes(60), 60),
                (Loc.Minutes(180), 180));
            Picks.Select(_repeat, Options.RepeatMinutes);

            Picks.Fill(_notice,
                (Loc.NoticeIconName(NoticeIcon.Device), (int)NoticeIcon.Device),
                (Loc.NoticeIconName(NoticeIcon.App), (int)NoticeIcon.App));
            Picks.Select(_notice, (int)Options.NoticeIcon);

            Picks.Fill(_noticeStyle,
                (Loc.NoticeStyleName(NoticeStyle.Card), (int)NoticeStyle.Card),
                (Loc.NoticeStyleName(NoticeStyle.Line), (int)NoticeStyle.Line));
            Picks.Select(_noticeStyle, (int)Options.NoticeStyle);

            Picks.Fill(_noticeMotion,
                (Loc.NoticeMotionName(NoticeMotion.None), (int)NoticeMotion.None),
                (Loc.NoticeMotionName(NoticeMotion.Fade), (int)NoticeMotion.Fade),
                (Loc.NoticeMotionName(NoticeMotion.Slide), (int)NoticeMotion.Slide));
            Picks.Select(_noticeMotion, (int)Options.NoticeMotion);

            var hours = new (string Text, int Value)[24];
            for (int h = 0; h < 24; h++)
            {
                hours[h] = (Options.Clock(h * 60), h * 60);
            }

            _quiet.Checked = Options.QuietHours;
            Picks.Fill(_from, hours);
            Picks.Select(_from, Options.QuietFrom);
            Picks.Fill(_to, hours);
            Picks.Select(_to, Options.QuietTo);

            _history.Checked = Options.History;
            _online.Checked = Options.Online;
        }

        private void UpdateQuiet()
        {
            // The two hour boxes only mean anything with the switch on; a greyed row says that better
            // than a live one that changes nothing.
            _from.Enabled = Options.QuietHours;
            _to.Enabled = Options.QuietHours;
        }

        private void UpdatePresence()
        {
            // The two switches and the wait only act through the master switch; the wait only
            // through departures.
            _join.Enabled = Options.Presence;
            _leave.Enabled = Options.Presence;
            _grace.Enabled = Options.Presence && Options.AnnounceLeave;
        }

        private void UpdateNote()
        {
            _note.Text = Options.History
                ? $"{Loc.LogNote} · {HistoryLog.Total} {Loc.Samples}"
                : Loc.LogNote;
        }

        private void ApplyTheme()
        {
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            _root.BackColor = Theme.Window;
            foreach (Control control in _root.Controls)
            {
                if (control is ComboBox box)
                {
                    box.BackColor = Theme.Card;
                    box.ForeColor = Theme.Text;
                }
                else if (control is CheckBox check)
                {
                    check.ForeColor = Theme.Text;
                    check.BackColor = Theme.Window;
                }
                else if (control is Label label)
                {
                    label.ForeColor = label == _note || label == _onlineNote || label == _noticeNote
                        ? Theme.Secondary
                        : Theme.Text;
                    label.BackColor = Theme.Window;
                }
                else if (control is FlowLayoutPanel panel)
                {
                    panel.BackColor = Theme.Window;
                }
            }

            Invalidate(true);
        }
    }

    // What this app lets him decide about one device, next to what it actually measured. The list
    // holds every device ever seen, so a row that is hidden or switched off stays reachable here:
    // nowhere else in the app would show it.
    internal sealed class DeviceForm : Form
    {
        // Installing anything stays Windows' decision: this is the page where he picks the driver
        // package the Agent found, in the list the operating system itself keeps.
        private const string UpdateSettings = "ms-settings:windowsupdate-optionalupdates";

        // His last dragged size for this dialog, kept in the app's own registry key.
        private const string SizeValue = "DeviceSize";

        private readonly TrayContext _owner;
        private readonly TableLayoutPanel _root = new();
        private readonly TableLayoutPanel _left = new();
        private readonly ListBox _devices = new();
        private readonly TableLayoutPanel _detail = new();
        private readonly Panel _scroll = new();
        private readonly DetailWheel _wheel;
        private readonly TextBox _label = new();
        private readonly ComboBox _shape = new();
        private readonly ComboBox _cardPic = new();
        private readonly ComboBox _alert = new();
        private readonly CheckBox _mute = new();
        private readonly CheckBox _hide = new();
        private readonly CheckBox _showHidden = new();
        private readonly CheckBox _trayLine = new();
        private readonly Label _detected = new() { AutoSize = true };
        private readonly Label _state = new() { AutoSize = true };
        private readonly TableLayoutPanel _info = new();
        private readonly Label _head = new() { AutoSize = true };
        private readonly PictureBox _picture = new();
        private readonly Label _firmware = new() { AutoSize = true };
        private readonly Label _driver = new() { AutoSize = true };
        private readonly Label _update = new() { AutoSize = true };
        private readonly FlowLayoutPanel _pages = new();
        private readonly FlowLayoutPanel _links = new();
        private readonly LinkLabel _product = new() { AutoSize = true };
        private readonly LinkLabel _support = new() { AutoSize = true };
        private readonly LinkLabel _site = new() { AutoSize = true };
        private readonly LinkLabel _mySite = new() { AutoSize = true };
        private readonly LinkLabel _siteSet = new() { AutoSize = true };
        private readonly LinkLabel _siteClear = new() { AutoSize = true };
        private readonly Label _nopage = new() { AutoSize = true };
        private readonly PillButton _updater = new() { AutoSize = false };
        private readonly PillButton _check = new() { AutoSize = false };
        private readonly PillButton _optional = new() { AutoSize = false };
        private readonly LinkLabel _appEdit = new() { AutoSize = true, Visible = false };
        private readonly Sparkline _spark = new();
        private readonly PillButton _copy = new() { AutoSize = false };
        private readonly PillButton _forget = new() { AutoSize = false };
        private readonly PillButton _close = new() { AutoSize = false };
        private readonly List<Control> _generated = new List<Control>();
        private readonly Timer _timer;
        private string _selected = string.Empty;
        private string _roster = string.Empty;
        private string _fit = string.Empty;
        private bool _userSized;
        private bool _loading;
        private Size _programmed = Size.Empty;
        private int _boxes = 180;
        private int _pic = 96;
        private int _infoWidth = 200;
        private string _pictureFile = string.Empty;
        private string _imagePage = string.Empty;
        private bool _pictureOwned;
        private string _infoKey = string.Empty;
        private string _pendingKey = string.Empty;
        private bool _updateWanted;
        private WindowsUpdate.Result _updateResult;
        private DeviceIdentity? _identity;
        private DeviceCatalog.Entry? _catalog;
        private WebLookup.Found? _online;
        private DeviceCatalog.Maker? _maker;
        private string _model = string.Empty;
        private string _asked = string.Empty;
        private bool _asking;
        private readonly LinkLabel _search = new() { AutoSize = true };
        private readonly Label _looking = new() { AutoSize = true };
        private readonly FlowLayoutPanel _photoBar = new();
        private readonly LinkLabel _picFile = new() { AutoSize = true };
        private readonly LinkLabel _picLink = new() { AutoSize = true };
        private readonly LinkLabel _picModel = new() { AutoSize = true };
        private readonly LinkLabel _picModelOff = new() { AutoSize = true };
        private readonly LinkLabel _picFind = new() { AutoSize = true };
        private readonly LinkLabel _picMaker = new() { AutoSize = true };
        private readonly Label _picNote = new() { AutoSize = true };
        private string _picStatus = string.Empty;
        private string _lastLink = string.Empty;
        private int _row;

        public DeviceForm(TrayContext owner, string key)
        {
            _owner = owner;
            _selected = key;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            MinimumSize = new Size(Scale(520), Scale(300));

            _root.Dock = DockStyle.Fill;
            _root.ColumnCount = 2;
            _root.RowCount = 2;
            _root.BackColor = Theme.Window;
            _root.Padding = new Padding(Scale(14), Scale(10), Scale(14), Scale(10));
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Scale(210)));
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _devices.IntegralHeight = false;
            _devices.BorderStyle = BorderStyle.FixedSingle;
            _devices.Dock = DockStyle.Fill;
            _devices.Margin = new Padding(0);
            _devices.SelectedIndexChanged += (_, _) =>
            {
                if (_devices.SelectedItem is TrayContext.DeviceEntry entry)
                {
                    _selected = entry.Key;
                    _scroll.AutoScrollPosition = Point.Empty;
                    RefreshDetail();
                }
            };

            // The read-out is taller than any monitor at high display scales, so it sits in a
            // scrolling host: the window keeps its screen-height cap and the rest of the settings
            // are reached by scrolling instead of being cut off below the footer.
            _scroll.Dock = DockStyle.Fill;
            _scroll.AutoScroll = true;
            _scroll.Margin = new Padding(0);
            _scroll.BackColor = Theme.Window;

            _detail.Dock = DockStyle.Top;
            _detail.Margin = new Padding(0);
            _detail.ColumnCount = 2;
            _detail.BackColor = Theme.Window;
            _detail.AutoSize = true;
            _detail.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _detail.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Scale(150)));
            _detail.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Scale(180)));

            _label.BorderStyle = BorderStyle.FixedSingle;
            _label.AutoSize = false;

            _shape.DropDownStyle = ComboBoxStyle.DropDownList;
            _shape.FlatStyle = FlatStyle.Flat;
            _shape.AutoSize = false;
            _alert.DropDownStyle = ComboBoxStyle.DropDownList;
            _alert.FlatStyle = FlatStyle.Flat;
            _alert.AutoSize = false;
            _cardPic.DropDownStyle = ComboBoxStyle.DropDownList;
            _cardPic.FlatStyle = FlatStyle.Flat;
            _cardPic.AutoSize = false;

            foreach (CheckBox box in new[] { _mute, _hide, _trayLine })
            {
                box.AutoSize = true;
                box.FlatStyle = FlatStyle.Flat;
                box.Margin = new Padding(0, 5, 0, 5);
            }

            // The list filter sits over the device column: hidden hardware is out of the way
            // unless he asks for it. It is a look, not a setting, so nothing is stored.
            _showHidden.AutoSize = true;
            _showHidden.FlatStyle = FlatStyle.Flat;
            _showHidden.Margin = new Padding(0, 0, 0, Scale(6));
            _showHidden.CheckedChanged += (_, _) =>
            {
                if (!_loading)
                {
                    Refresh(true);
                }
            };

            _mute.CheckedChanged += (_, _) => Edit(tuning => tuning.Muted = _mute.Checked);
            _hide.CheckedChanged += (_, _) => Edit(tuning => tuning.Hidden = _hide.Checked);
            _trayLine.CheckedChanged += (_, _) => Edit(tuning => tuning.TrayLine = _trayLine.Checked);
            _shape.SelectedIndexChanged += (_, _) => Edit(tuning => tuning.Shape = Shape(Picks.ValueOf(_shape, -1)));
            _alert.SelectedIndexChanged += (_, _) => Edit(tuning => tuning.Alert = AlertOf(Picks.ValueOf(_alert, -1)));
            _cardPic.SelectedIndexChanged += (_, _) => Edit(tuning => tuning.IconOnly = Picks.ValueOf(_cardPic, 0) == 1);

            // A rename is committed when the box is left rather than on every keystroke: each write
            // rebuilds the tray menu and re-sorts the cards, which would happen under his hands.
            _label.Leave += (_, _) => CommitLabel();
            _label.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    CommitLabel();
                }
            };

            _copy.Click += (_, _) => CopyReport();
            _forget.Click += (_, _) =>
            {
                if (_selected.Length > 0)
                {
                    PerDevice.Forget(_selected);
                    UserPicture.Clear(_selected);
                    SeenDevices.Forget(_selected);
                    Refresh(true);
                }
            };

            _close.Click += (_, _) => Close();

            // What Windows recorded about this hardware, the maker's own pages, and the two ways to
            // an update — one self-contained unit, so a hidden section takes its heading with it and
            // a picture cannot push the dialog sideways.
            _info.ColumnCount = 1;
            _info.RowCount = 10;
            _info.AutoSize = true;
            _info.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 10; i++)
            {
                _info.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            _picture.SizeMode = PictureBoxSizeMode.Zoom;
            _picture.TabStop = false;
            _picture.Visible = false;
            _picture.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _picture.Margin = new Padding(0, 0, 0, Scale(4));
            _picture.SizeChanged += (_, _) => PictureRow();

            foreach (LinkLabel link in new[] { _mySite, _siteSet, _siteClear, _product, _support, _site, _search })
            {
                link.LinkBehavior = LinkBehavior.HoverUnderline;
                link.Margin = new Padding(0, 2, Scale(10), 2);
                link.Visible = false;
                link.LinkClicked += (_, _) => Open(link);
                _pages.Controls.Add(link);
            }

            _siteSet.LinkClicked += (_, _) => SetWebsite();
            _siteClear.LinkClicked += (_, _) => ClearWebsite();

            _nopage.Visible = false;
            _nopage.Margin = new Padding(0, 2, 0, 2);
            _pages.Controls.Add(_nopage);

            // The one line that has to be honest about what left the machine: it names the site that
            // was asked, and it disappears as soon as that site has answered either way.
            _looking.Visible = false;
            _looking.Margin = new Padding(0, 2, 0, 2);
            _looking.Anchor = AnchorStyles.Left;

            // His own picture sits directly under the one the maker published, with every way of
            // getting one in a single row. The status line under it reports the last attempt.
            _photoBar.AutoSize = true;
            _photoBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _photoBar.WrapContents = true;
            _photoBar.FlowDirection = FlowDirection.LeftToRight;
            _photoBar.Margin = new Padding(0, 0, 0, Scale(2));
            foreach (LinkLabel link in new[] { _picFile, _picLink, _picFind, _picMaker, _picModel, _picModelOff })
            {
                link.LinkBehavior = LinkBehavior.HoverUnderline;
                link.Margin = new Padding(0, 2, Scale(12), 2);
                _photoBar.Controls.Add(link);
            }

            _picNote.AutoSize = true;
            _picNote.Visible = false;
            _picNote.Margin = new Padding(0, 0, 0, Scale(2));
            _picNote.Anchor = AnchorStyles.Left;

            _picFile.LinkClicked += (_, _) => ImportPictureFile();
            _picLink.LinkClicked += (_, _) => ImportPictureLink();
            _picFind.LinkClicked += (_, _) => FindPicture();
            _picMaker.LinkClicked += (_, _) => ResetPicture();
            _picModel.LinkClicked += (_, _) => ImportModel();
            _picModelOff.LinkClicked += (_, _) => RemoveModel();

            _pages.AutoSize = true;
            _pages.WrapContents = true;
            _pages.FlowDirection = FlowDirection.LeftToRight;
            _pages.Margin = new Padding(0, Scale(2), 0, 0);

            foreach (PillButton button in new[] { _updater, _check, _optional })
            {
                button.Margin = new Padding(0, Scale(2), Scale(8), Scale(2));
                button.Visible = false;
                _links.Controls.Add(button);
            }

            _appEdit.LinkBehavior = LinkBehavior.HoverUnderline;
            _appEdit.Margin = new Padding(0, Scale(3), Scale(8), Scale(3));
            _appEdit.Anchor = AnchorStyles.Left;
            _appEdit.LinkClicked += (_, _) => ChooseApp();
            _links.Controls.Add(_appEdit);

            _links.AutoSize = true;
            _links.Margin = new Padding(0, Scale(3), 0, 0);

            foreach (Label line in new[] { _firmware, _driver, _update })
            {
                line.Anchor = AnchorStyles.Left;
                line.Margin = new Padding(0, 2, 0, 2);
            }

            _updater.Click += (_, _) => OpenOfficialApp();
            _check.Click += (_, _) => CheckUpdate();
            _optional.Click += (_, _) => Launch(UpdateSettings);

            _info.Controls.Add(_head, 0, 0);
            _info.Controls.Add(_picture, 0, 1);
            _info.Controls.Add(_photoBar, 0, 2);
            _info.Controls.Add(_picNote, 0, 3);
            _info.Controls.Add(_firmware, 0, 4);
            _info.Controls.Add(_driver, 0, 5);
            _info.Controls.Add(_pages, 0, 6);
            _info.Controls.Add(_looking, 0, 7);
            _info.Controls.Add(_update, 0, 8);
            _info.Controls.Add(_links, 0, 9);

            _left.Dock = DockStyle.Fill;
            _left.ColumnCount = 1;
            _left.RowCount = 2;
            _left.Margin = new Padding(0, 0, Scale(12), 0);
            _left.BackColor = Theme.Window;
            _left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _left.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _left.Controls.Add(_showHidden, 0, 0);
            _left.Controls.Add(_devices, 0, 1);

            _root.Controls.Add(_left, 0, 0);
            _scroll.Controls.Add(_detail);
            _root.Controls.Add(_scroll, 1, 0);

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Margin = new Padding(0, Scale(6), 0, 0),
            };
            foreach (PillButton button in new[] { _copy, _forget, _close })
            {
                button.Size = new Size(Scale(126), Scale(32));
                button.Margin = new Padding(Scale(6), 0, 0, 0);
                actions.Controls.Add(button);
            }

            _root.Controls.Add(actions, 0, 1);
            _root.SetColumnSpan(actions, 2);
            Controls.Add(_root);

            // The readings move while this dialog is open, so the numbers and the trend line have to
            // follow without him pressing anything.
            _timer = new Timer { Interval = 1000 };
            _timer.Tick += (_, _) => Refresh(false);
            _timer.Start();

            // The list keeps the focus when the dialog opens, so a wheel over the settings would
            // otherwise scroll the list behind them; this sends it to the read-out under the pointer.
            _wheel = new DetailWheel(_scroll);
            Application.AddMessageFilter(_wheel);
            Theme.Changed += ApplyTheme;
            PerDevice.Changed += OnPerDeviceChanged;
            Options.Changed += OnOptionsChanged;
            FormClosed += (_, _) =>
            {
                Application.RemoveMessageFilter(_wheel);
                Theme.Changed -= ApplyTheme;
                PerDevice.Changed -= OnPerDeviceChanged;
                Options.Changed -= OnOptionsChanged;
            };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };
        }

        internal void Select(string key)
        {
            if (key.Length == 0)
            {
                return;
            }

            _selected = key;
            _scroll.AutoScrollPosition = Point.Empty;
            Refresh(true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rebuild();
            ApplyTheme();
            Refresh(true);

            if (LoadSize(out int width, out int height))
            {
                double s = DeviceDpi / 96.0;
                Rectangle area = Screen.GetWorkingArea(this);
                ClientSize = new Size(
                    Math.Min((int)Math.Round(width * s), area.Width),
                    Math.Min((int)Math.Round(height * s), area.Height));
                _programmed = ClientSize;
                _userSized = true;

                // The window was centered for the computed size; center it again for his.
                Location = new Point(
                    area.Left + Math.Max(0, (area.Width - Width) / 2),
                    area.Top + Math.Max(0, (area.Height - Height) / 2));
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);

            // Rebuilt through the message queue rather than inline: Windows is still resizing this
            // dialog's own children while the notification arrives, and creating a control handle
            // inside that fails with "Error creating window handle".
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed)
                {
                    Rebuild();
                    ApplyTheme();
                }
            }));
        }

        internal void RefreshTexts()
        {
            Rebuild();
            ApplyTheme();
            Refresh(true);
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private void Edit(Action<DeviceTuning> change)
        {
            if (_loading || _selected.Length == 0)
            {
                return;
            }

            PerDevice.Edit(_selected, change);
        }

        // A setting this dialog does not show must survive the write, so every change goes through
        // the stored tuning instead of a freshly built one.
        private void OnPerDeviceChanged()
        {
            if (!IsDisposed)
            {
                Refresh(false);
            }
        }

        private static int? Shape(int value) => value < 0 ? null : value;

        private static int? AlertOf(int value) => value < 0 ? null : value;

        private void CommitLabel()
        {
            if (_selected.Length == 0)
            {
                return;
            }

            string typed = _label.Text.Trim();
            string detected = TrayContext.KeyName(_selected);
            PerDevice.Edit(_selected, tuning => tuning.Label = typed.Length == 0 || typed == detected ? null : typed);
            Refresh(true);
        }

        private TrayContext.DeviceEntry? Current() =>
            _selected.Length == 0 ? null : _owner.FindDevice(_selected);

        private void Refresh(bool roster)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            List<TrayContext.DeviceEntry> all = _owner.KnownDevices();
            List<TrayContext.DeviceEntry> entries = _showHidden.Checked
                ? all
                : all.Where(entry => !PerDevice.Hidden(entry.Key)).ToList();

            // The hidden set is part of the signature: hiding or restoring a device must rebuild
            // the list even while its row text is unchanged.
            string signature = string.Join("|", entries.Select(entry => entry.ToString()))
                + "|filter=" + _showHidden.Checked
                + "|hidden=" + string.Join(",", all.Where(entry => PerDevice.Hidden(entry.Key)).Select(entry => entry.Key));

            // Geometry follows the roster, not the readings: a percentage that ticks over must not
            // resize the dialog under his hands. Keys, names, their hidden tags and the filter are
            // what actually widen the list column.
            string fit = string.Join("|", all.Select(entry => entry.Key + ":" + entry.Label + (entry.Hidden ? "*" : string.Empty)))
                + "|filter=" + _showHidden.Checked;

            if (roster || signature != _roster)
            {
                _roster = signature;
                _loading = true;
                _devices.BeginUpdate();

                // The box is only rebuilt when the set of devices changed. Rewriting every row to
                // show a new percentage is what made the panel flicker and lose both the row he was
                // reading and its scroll position; a row whose reading moved is replaced in place.
                bool sameSet = _devices.Items.Count == entries.Count;
                for (int i = 0; sameSet && i < entries.Count; i++)
                {
                    sameSet = _devices.Items[i] is TrayContext.DeviceEntry shown
                        && string.Equals(shown.Key, entries[i].Key, StringComparison.OrdinalIgnoreCase);
                }

                if (sameSet)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (!Equals(_devices.Items[i], entries[i]))
                        {
                            _devices.Items[i] = entries[i];
                        }
                    }
                }
                else
                {
                    _devices.Items.Clear();
                    foreach (TrayContext.DeviceEntry entry in entries)
                    {
                        _devices.Items.Add(entry);
                    }
                }

                _devices.EndUpdate();

                // A device that is merely filtered out (hidden) keeps the right pane: only a row
                // that vanished from the known set hands the selection to the first visible one.
                int pick = entries.FindIndex(entry => string.Equals(entry.Key, _selected, StringComparison.OrdinalIgnoreCase));
                if (pick < 0 && entries.Count > 0 && Current() == null)
                {
                    _selected = entries[0].Key;
                    pick = 0;
                }

                if (_devices.SelectedIndex != pick)
                {
                    _devices.SelectedIndex = pick;
                }

                _loading = false;
                if (fit != _fit)
                {
                    _fit = fit;
                    Fit();
                }
                else
                {
                    WidenRows();
                }
            }

            RefreshDetail();
        }

        private void RefreshDetail()
        {
            TrayContext.DeviceEntry? entry = Current();
            _loading = true;
            if (entry == null)
            {
                _label.Text = string.Empty;
                _detected.Text = Loc.NoDevice;
                _state.Text = string.Empty;
                _spark.Set(null, Theme.Secondary);
                _info.Visible = false;
                foreach (Control control in new Control[] { _label, _shape, _alert, _mute, _hide, _trayLine, _copy, _forget })
                {
                    control.Enabled = false;
                }

                _loading = false;
                return;
            }

            foreach (Control control in new Control[] { _label, _shape, _alert, _mute, _hide, _trayLine, _copy, _forget })
            {
                control.Enabled = true;
            }

            DeviceTuning tuning = PerDevice.Get(entry.Key);
            string detected = TrayContext.KeyName(entry.Key);
            _label.Text = tuning.Label ?? detected;
            _detected.Text = $"{Loc.ReportedName}: {detected}";

            string level = !entry.Online
                ? Loc.Describe(BattKind.Off)
                : entry.Percent is int percent
                    ? (entry.Charging ? $"⚡ {percent}%" : $"{percent}%")
                    : Loc.Connected;
            string seen = entry.LastSeen is DateTime at ? $"{Loc.LastSeen} {at:MM/dd HH:mm}" : Loc.NotSeen;
            _state.Text = $"{level} · {seen} · {HistoryLog.Count(entry.Key)} {Loc.Samples}";
            ApplyIdentity(detected, entry.Bus);

            Picks.Select(_shape, tuning.Shape ?? -1);
            Picks.Select(_cardPic, tuning.IconOnly ? 1 : 0);
            Picks.Select(_alert, tuning.Alert ?? -1);
            _mute.Checked = tuning.Muted;
            _hide.Checked = tuning.Hidden;
            _trayLine.Checked = tuning.TrayLine;

            List<int> samples = HistoryLog.Series(entry.Key, 60);
            _spark.Set(samples, entry.Charging ? Theme.Accent : Theme.Battery(Math.Clamp(samples.Count > 0 ? samples[^1] : 0, 0, 100)));
            _loading = false;
        }

        // What Windows and the device's own descriptor report about this hardware, the maker's
        // pages for it, and the way to an update. A model the app has no page for is then asked of
        // the maker's own site, which is the only thing that can name hardware built after today.
        private void ApplyIdentity(string detected, string? bus)
        {
            DeviceIdentity? identity = DeviceIdentities.For(detected, bus ?? DeviceBatteries.BusOf(detected));

            // The readings are cached for two minutes but this runs once a second, so the unit is
            // written again only when the device or what it reports actually changed.
            if (!string.Equals(_infoKey, _selected, StringComparison.OrdinalIgnoreCase) || !Equals(_identity, identity))
            {
                _infoKey = _selected;
                _identity = identity;
                _model = detected;
                _catalog = DeviceCatalog.For(identity, detected);
                _updateResult = default;
                _updateWanted = false;
                _picStatus = string.Empty;
                AskOnline();
                Picture(PicturePage());
                WriteLines();
                WritePages();
                ShowUpdate();
            }

            // A check asked for while the Agent was still busy with another device is retried here,
            // on the dialog's own tick, as soon as it is free again.
            if (_updateWanted)
            {
                CheckUpdate();
            }

            // Even a device Windows recorded nothing about gets the section: the website, picture
            // and app are his to set for any hardware, and an empty reading is still honest.
            _info.Visible = true;
        }

        // The page the dialog's picture comes from: the one he set for this device, then what this
        // app was told about, then what the maker's own site named for this model.
        private string? PicturePage()
        {
            string? mine = PerDevice.Get(_selected).Site;
            if (!string.IsNullOrWhiteSpace(mine))
            {
                return mine;
            }

            return _catalog?.ImagePage ?? _online?.Product ?? _online?.Support;
        }

        private void AskOnline()
        {
            DeviceCatalog.Maker? maker = DeviceCatalog.Source(_identity, _catalog);
            _maker = maker;
            _online = null;
            _asking = false;
            _asked = string.Empty;

            // Nothing is asked when the app can already name this model, when there is no maker whose
            // site to ask, when he turned the lookup off, when that site has no search an app can use,
            // or when the name carries no model word worth asking for.
            bool known = _catalog?.Product != null || _catalog?.Support != null;
            if (!known && maker != null && Options.Online && WebLookup.Channel(maker)
                && DeviceCatalog.Tokens(_model).Count > 0)
            {
                _asked = DeviceCatalog.AskKey(_identity, _model);
                if (WebLookup.Cached(_asked) is WebLookup.Found stored)
                {
                    _online = stored;
                }
                else
                {
                    _asking = true;
                    BeginAsk(_asked, maker);
                }
            }

            ShowLooking();
        }

        // The answer arrives off the dialog's thread and can land after he has moved to another
        // device, so it is dropped unless the same device is still the one showing.
        private void BeginAsk(string key, DeviceCatalog.Maker maker)
        {
            WebLookup.Begin(maker, key, _model, found =>
            {
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed)
                        {
                            return;
                        }

                        if (!string.Equals(_asked, key, StringComparison.Ordinal))
                        {
                            return;
                        }

                        _asking = false;
                        _online = found;
                        Picture(PicturePage());
                        WritePages();
                        _detail.PerformLayout();
                        Fit();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The dialog closed while the maker's site was being read.
                }
            });
        }

        // One line, saying which of the three states this device is in: the site is being asked, it
        // named a page, or it did not. It never claims more than that, and it never speaks for a
        // battery reading.
        private void ShowLooking()
        {
            string maker = _maker?.Name ?? string.Empty;
            if (_asking)
            {
                _looking.Text = Loc.LookingUp(maker);
            }
            else if (_online == null)
            {
                _looking.Visible = false;
                return;
            }
            else if (_online.Product != null || _online.Support != null)
            {
                _looking.Text = Loc.FoundOn(maker);
            }
            else
            {
                _looking.Text = maker.Length > 0 ? Loc.LookupFailed(maker) : Loc.LookupNone;
            }

            _looking.Visible = true;
        }

        // The lookup switch is answered on the spot for the device on screen: off hides what was
        // asked for, back on asks again from the cache without waiting for the hardware to move.
        private void OnOptionsChanged()
        {
            if (_loading || _model.Length == 0)
            {
                return;
            }

            AskOnline();
            Picture(PicturePage());
            WritePages();
        }

        // The picture is taken from the maker's own page and shown only when that page named one:
        // the app's device glyph never stands in for a product photo, because it would be read as
        // one. The page is asked once per device, whatever the answer was.
        private void Picture(string? page)
        {
            // His own choice is read first: it outranks anything the maker's page names, and the
            // notification looks it up the same way.
            string? mine = UserPicture.Cached(_selected);
            _pictureFile = mine ?? ProductImage.Cached(page) ?? string.Empty;
            ShowPicture();
            WritePictureBar();

            // The band follows the picture that is actually there, so a picture read from disk is
            // framed the moment it appears instead of waiting for the roster to move.
            if (_pictureFile.Length > 0)
            {
                PictureRow();
                _detail.PerformLayout();
                Fit();
            }

            if (mine != null || page == null || _pictureFile.Length > 0 || string.Equals(page, _imagePage, StringComparison.Ordinal))
            {
                return;
            }

            _imagePage = page;

            // The page's own origin is the referrer when the address came from him, since the
            // maker's site is not what answered in that case.
            string? referer = _catalog?.Site ?? _maker?.Site;
            bool fromMaker = string.Equals(_catalog?.ImagePage, page, StringComparison.Ordinal)
                || string.Equals(_online?.Product, page, StringComparison.Ordinal)
                || string.Equals(_online?.Support, page, StringComparison.Ordinal);
            if (!fromMaker && Uri.TryCreate(page, UriKind.Absolute, out Uri? pageOrigin))
            {
                referer = pageOrigin.GetLeftPart(UriPartial.Authority);
            }

            ProductImage.Load(page, referer, ready =>
            {
                if (ready == null || ready.Length == 0)
                {
                    return;
                }

                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed || !string.Equals(PicturePage(), page, StringComparison.Ordinal))
                        {
                            return;
                        }

                        _pictureFile = ready;
                        if (AutoPicture.Keep(_selected, ready))
                        {
                            // The maker's own picture is now this device's picture, so the card and
                            // the notification wear it without him having to pick anything.
                            _picStatus = Loc.PictureAuto;
                            _pictureFile = UserPicture.Cached(_selected) ?? ready;
                        }

                        ShowPicture();
                        PictureRow();
                        WritePictureBar();
                        _detail.PerformLayout();
                        Fit();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The dialog closed while the page was being read.
                }
            });
        }

        private void WritePictureBar()
        {
            _picFile.Text = Loc.PictureFromFile;
            _picLink.Text = Loc.PictureFromLink;
            _picFind.Text = Loc.PictureFind;
            _picMaker.Text = Loc.PictureMaker;
            _picMaker.Visible = UserPicture.Has(_selected);
            _picModel.Text = Loc.ModelImport;
            _picModelOff.Text = Loc.ModelRemove;
            _picModelOff.Visible = UserModel.Has(_selected);
            _picNote.Text = _picStatus;
            _picNote.Visible = _picStatus.Length > 0;
        }

        private void ImportPictureFile()
        {
            if (_selected.Length == 0)
            {
                return;
            }

            using var pick = new OpenFileDialog
            {
                Title = Loc.PictureFromFile,
                Filter = Loc.PictureFiles + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif|*.*|*.*",
                CheckFileExists = true,
                Multiselect = false,
            };
            if (pick.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(pick.FileName);
            }
            catch
            {
                SetPictureStatus(Loc.PictureUnreadable);
                return;
            }

            ApplyPicture(_selected, bytes, Loc.PictureSet);
        }

        // The download is a page fetch like any other the app makes, so it runs off the dialog's
        // thread; the answer is filed under the device that was showing when he pasted the address.
        private void ImportPictureLink()
        {
            if (_selected.Length == 0)
            {
                return;
            }

            string? link = LinkForm.Ask(this, Loc.PictureLinkTitle, Loc.PictureLinkPrompt, _lastLink);
            if (link == null)
            {
                return;
            }

            _lastLink = link;
            string asked = _selected;
            SetPictureStatus(Loc.PictureFetching);
            _picLink.Enabled = false;
            var thread = new Thread(() =>
            {
                ProductImage.GrabResult result = ProductImage.Grab(link, out byte[]? bytes);
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed)
                        {
                            return;
                        }

                        _picLink.Enabled = true;
                        if (result == ProductImage.GrabResult.Imported && bytes != null)
                        {
                            ApplyPicture(asked, bytes, Loc.PictureSet);
                            return;
                        }

                        if (string.Equals(asked, _selected, StringComparison.Ordinal))
                        {
                            SetPictureStatus(result == ProductImage.GrabResult.NotPicture
                                ? Loc.PictureNothing
                                : Loc.PictureFailed);
                        }
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The dialog closed while the address was being read.
                }
            })
            {
                IsBackground = true,
                Name = "ControllerBattery.PictureGrab",
            };
            thread.Start();
        }

        private void FindPicture()
        {
            if (_model.Length > 0)
            {
                Launch(DeviceCatalog.ImageSearchUrl(_model));
            }
        }

        // A picture is stored for the key it was asked about; the dialog only repaints when that
        // key is still the device on screen.
        private void ApplyPicture(string key, byte[] bytes, string status)
        {
            if (!UserPicture.Save(key, bytes, out _))
            {
                if (string.Equals(key, _selected, StringComparison.Ordinal))
                {
                    SetPictureStatus(Loc.PictureUnreadable);
                }

                return;
            }

            if (!string.Equals(key, _selected, StringComparison.Ordinal))
            {
                return;
            }

            // His own choice takes the place of the automatic one, which may come back if this
            // one is removed later.
            PerDevice.Edit(key, tuning => tuning.NoAutoPic = false);
            _picStatus = status;
            _pictureFile = UserPicture.Cached(key) ?? string.Empty;
            ShowPicture();
            PictureRow();
            WritePictureBar();
            _detail.PerformLayout();
            Fit();
        }

        private void ResetPicture()
        {
            if (_selected.Length == 0 || !UserPicture.Has(_selected))
            {
                return;
            }

            // Removing the picture has to stay removed: without the mark the maker's page would
            // hand the same picture back on the next run.
            PerDevice.Edit(_selected, tuning => tuning.NoAutoPic = true);
            UserPicture.Clear(_selected);
            _picStatus = Loc.PictureBack;
            Picture(PicturePage());
            PictureRow();
            _detail.PerformLayout();
            Fit();
        }

        // The model is parsed off the dialog's thread: a detailed .stl can take a moment, and the
        // shelf stands a new piece the moment the file is stored.
        private void ImportModel()
        {
            if (_selected.Length == 0)
            {
                return;
            }

            using var pick = new OpenFileDialog
            {
                Title = Loc.ModelImport,
                Filter = Loc.ModelFiles + "|*.obj;*.stl",
                CheckFileExists = true,
                Multiselect = false,
            };
            if (pick.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            string asked = _selected;
            string source = pick.FileName;
            SetPictureStatus(Loc.ModelReading);
            var thread = new Thread(() =>
            {
                bool done = UserModel.Save(asked, source);
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed)
                        {
                            return;
                        }

                        SetPictureStatus(done ? Loc.ModelSet : Loc.ModelBad);
                        WritePictureBar();
                        _detail.PerformLayout();
                        Fit();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The dialog closed while the model was being read.
                }
            })
            {
                IsBackground = true,
                Name = "ControllerBattery.ModelImport",
            };
            thread.Start();
        }

        private void RemoveModel()
        {
            if (_selected.Length == 0 || !UserModel.Has(_selected))
            {
                return;
            }

            UserModel.Clear(_selected);
            SetPictureStatus(Loc.ModelGone);
            WritePictureBar();
            _detail.PerformLayout();
            Fit();
        }

        private void SetPictureStatus(string status)
        {
            _picStatus = status;
            WritePictureBar();
            _detail.PerformLayout();
            Fit();
        }

        // Only a picture the app fetched itself is set here, and the one it replaces is released;
        // the shared device glyphs are never touched, since other controls are still drawing them.
        private void ShowPicture()
        {
            Image? next = _pictureFile.Length > 0 ? ProductImage.Read(_pictureFile) : null;
            Image? old = _picture.Image;
            _picture.Image = next;
            _picture.Visible = next != null;
            if (_pictureOwned)
            {
                old?.Dispose();
            }

            _pictureOwned = next != null;
        }

        // The band follows the picture's own proportions rather than a fixed shape, so a squarish
        // product shot is not letterboxed inside a strip cut for a wide one. What is left over the
        // clamped height is painted as a plate, so it reads as a framed picture instead of a gap,
        // and with nothing to show the row collapses rather than promising a picture.
        private void PictureRow()
        {
            int height = 0;
            if (_picture.Image is Image photo && photo.Width > 0 && _picture.Visible)
            {
                // The box's own width, not the intended one: the picture is drawn at the width the
                // layout actually gave it, and a band cut from another width letterboxes it.
                int width = _picture.Width > 0 ? _picture.Width : _infoWidth;
                height = Math.Clamp((int)Math.Round(width * (double)photo.Height / photo.Width), Scale(60), Scale(260));
            }

            if (_pic == height && _picture.Height == height)
            {
                return;
            }

            _pic = height;
            _picture.Height = _pic;
            _picture.Margin = new Padding(0, 0, 0, _pic > 0 ? Scale(4) : 0);
        }

        private void WriteLines()
        {
            DeviceIdentity? identity = _identity;
            if (identity == null)
            {
                _firmware.Text = $"{Loc.Firmware}: {Loc.NotReported}";
                _driver.Text = $"{Loc.Driver}: {Loc.NotReported}";
                return;
            }

            string bus = BusToken(identity.BusId);
            _firmware.Text = Loc.Firmware + ": " + (identity.Firmware == null
                ? Loc.NotReported
                : Technical($"REV_{identity.Firmware} · {identity.VidPid}"
                    + (bus.Length == 0 ? string.Empty : $" · {bus}")));

            _driver.Text = Loc.Driver + ": " + (identity.DriverVersion == null
                ? Loc.NotReported
                : Technical(identity.DriverVersion
                    + (identity.DriverDate == null ? string.Empty : $" · {identity.DriverDate}")
                    + (identity.ClassName == null ? string.Empty : $" · {identity.ClassName}")));
        }

        // A technical read-out is held left-to-right inside an Arabic line: without the marks the
        // digits of a date and a version number are reordered against each other by the layout.
        // The mark is written by code point because it is invisible in a source file.
        private static readonly string _leftMark = ((char)0x200E).ToString();

        private static string Technical(string value) =>
            Loc.Current == Lang.Ar ? _leftMark + value + _leftMark : value;

        // The first token of the bus instance path is what Windows calls the connection — USB,
        // BTHENUM, I2C. It is printed the way the machine writes it, since that is the string a
        // driver INF has to be matched against.
        private static string BusToken(string? busId)
        {
            if (busId == null)
            {
                return string.Empty;
            }

            int cut = busId.IndexOfAny(new[] { '\\', '&' });
            return (cut < 0 ? busId : busId[..cut]).ToUpperInvariant();
        }

        // The links shown are the pages this app was told about plus whatever the maker's own site
        // named for this model. Nothing is offered as a page unless a person at that maker wrote it;
        // what is left is a search, worded so it is clear whose site it opens.
        private void WritePages()
        {
            DeviceCatalog.Entry? catalog = _catalog;

            // A page he set himself is the one this device answers to, so the maker's pages step
            // aside while it is there: two addresses for one device would only make him choose
            // between them. Its origin is what the automatic picture is fetched from.
            string? mine = PerDevice.Get(_selected).Site;
            bool mineSet = !string.IsNullOrWhiteSpace(mine);
            string? product = mineSet ? null : catalog?.Product ?? _online?.Product;
            string? support = mineSet ? null : catalog?.Support ?? _online?.Support;
            _product.Tag = product;
            _support.Tag = support;
            _site.Tag = mineSet ? null : catalog?.Site;
            _mySite.Tag = mineSet ? mine : null;
            _mySite.Text = mineSet ? Technical(ShortUrl(mine!)) : string.Empty;
            _siteSet.Text = mineSet ? Loc.WebsiteChange : Loc.WebsiteSet;
            _siteClear.Text = Loc.WebsiteClear;
            _product.Visible = product != null;
            _support.Visible = support != null;
            _site.Visible = !mineSet && catalog?.Site != null;
            _mySite.Visible = mineSet;
            _siteSet.Visible = true;
            _siteClear.Visible = mineSet;
            _nopage.Visible = catalog == null && !mineSet;

            // His last resort, and the only row here that is not a page the app can vouch for: it
            // carries the device's own name to a search box and lets him read what the maker says.
            _search.Tag = _model.Length > 0 ? DeviceCatalog.SearchUrl(_maker, _model) : null;
            _search.Text = _maker?.HelpCenter != null ? Loc.SiteSearch(_model) : Loc.WebSearch(_model);
            _search.Visible = _search.Tag != null;

            // The maker's own app, offered for every device: the place a device's extra settings
            // live. It is opened when this PC has it, and when it does not the same button leads to
            // a search or to the file that runs it — so the row is there whatever the answer is.
            string? linked = LinkedApp(_selected);
            string? updater = catalog?.Updater;
            _appEdit.Visible = true;
            _appEdit.Text = linked != null ? Loc.AppChange : Loc.AppSet;
            _updater.Visible = true;
            if (linked != null)
            {
                _updater.Text = linked.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase)
                    ? Loc.StoreApp
                    : Loc.UpdaterOf(IsAddress(linked) ? ShortUrl(linked) : Path.GetFileNameWithoutExtension(linked));
            }
            else if (catalog != null && updater != null && Launcher.Installed(updater))
            {
                _updater.Text = Loc.UpdaterOf(catalog.UpdaterName ?? updater);
            }
            else
            {
                _updater.Text = Loc.OfficialApp;
            }

            // Asking Windows is what the check button does, and it is worth a row for any device
            // whose driver the machine names.
            _check.Visible = _identity != null;

            // Measured here rather than once in the build pass: a control that has no handle yet
            // reports the system's DPI instead of the one it is drawn at, so on a second screen at
            // another scale the pills built that way are cut for a bigger caption than they get. The
            // updater's wording is only known once a device is, and this runs on every rebuild.
            foreach (PillButton button in new[] { _updater, _check, _optional })
            {
                button.FitWidth(Scale(112), Scale(28));
            }

            ShowLinks();
        }

        // His page for this device: it opens from the row, and it is the page an automatic picture
        // is taken from. Setting it again replaces it; the maker's pages come back when it is gone.
        private void SetWebsite()
        {
            string key = _selected;
            if (key.Length == 0)
            {
                return;
            }

            string? link = LinkForm.Ask(this, Loc.WebsiteTitle, Loc.WebsitePrompt, PerDevice.Get(key).Site ?? string.Empty);
            if (link == null)
            {
                return;
            }

            PerDevice.Edit(key, tuning => tuning.Site = link);
            ReloadPicture(key);
        }

        private void ClearWebsite()
        {
            string key = _selected;
            if (key.Length == 0)
            {
                return;
            }

            PerDevice.Edit(key, tuning => tuning.Site = null);
            ReloadPicture(key);
        }

        // The address changed under the same key, so the old fetch is forgotten and the picture
        // comes again from whichever page now leads. Only the dialog showing that device redraws.
        private void ReloadPicture(string key)
        {
            if (!string.Equals(key, _selected, StringComparison.Ordinal))
            {
                return;
            }

            _imagePage = string.Empty;
            WritePages();
            Picture(PicturePage());
            _detail.PerformLayout();
            Fit();
        }

        // The address as the row can show it: the scheme is the same for every page, and a host
        // with its path is what tells him which page this is.
        private static string ShortUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            {
                return url;
            }

            string shown = uri.Host + uri.PathAndQuery;
            if (shown.Length > 1 && shown.EndsWith("/", StringComparison.Ordinal))
            {
                shown = shown[..^1];
            }

            return shown.Length > 48 ? shown[..47] + "…" : shown;
        }

        // A flow panel keeps the room its hidden children would have used, so the strip is taken out
        // of the layout entirely when there is nothing in it to press. The strip is opened first: a
        // pill inside a hidden panel reads back as hidden whatever its own flag says, and that would
        // latch the strip shut from the first pass, before any device is known.
        private void ShowLinks()
        {
            _links.Visible = true;
            _links.Visible = _updater.Visible || _check.Visible || _optional.Visible || _appEdit.Visible;
        }

        private void ShowUpdate()
        {
            WindowsUpdate.Result result = _updateResult;
            _update.Text = result.Kind switch
            {
                WindowsUpdate.Status.Running => Loc.CheckingUpdate,
                WindowsUpdate.Status.Empty => Loc.UpdateNone,
                WindowsUpdate.Status.Offered => $"{Loc.UpdateOffered} {result.Title}",
                WindowsUpdate.Status.Unrelated => Loc.UpdateUnrelated(result.Count),
                WindowsUpdate.Status.Failed => Loc.UpdateFailed(result.Error ?? string.Empty),
                _ => string.Empty,
            };
            _update.Visible = result.Kind != WindowsUpdate.Status.Idle;
            _optional.Visible = result.Kind is WindowsUpdate.Status.Offered or WindowsUpdate.Status.Unrelated;
            _check.Enabled = result.Kind != WindowsUpdate.Status.Running;
            ShowLinks();
        }

        // The Agent takes fifteen to forty-five seconds for a driver search and refuses a second one
        // while it is working, so a click inside that window is remembered and retried by the
        // dialog's tick rather than dropped. Asking is Windows' job; installing stays Windows'
        // decision — this only reports what it offers and opens the page where he can take it.
        private void CheckUpdate()
        {
            DeviceIdentity? identity = _identity;
            if (identity == null)
            {
                return;
            }

            if (_pendingKey.Length > 0 || WindowsUpdate.IsBusy)
            {
                _updateWanted = true;
                ShowRunning();
                return;
            }

            _updateWanted = false;
            _pendingKey = _selected;
            string asked = _selected;
            _updateResult = new WindowsUpdate.Result(WindowsUpdate.Status.Running, 0, null, null);
            ShowUpdate();
            WindowsUpdate.Begin(() => WindowsUpdate.Search(identity), result => Done(asked, result));
        }

        // Nothing is free to ask yet. "Asking Windows Update…" is the truth either way: the Agent is
        // at work, and this device's turn comes when it finishes.
        private void ShowRunning()
        {
            _update.Text = Loc.CheckingUpdate;
            _update.Visible = true;
            _optional.Visible = false;
            _check.Enabled = false;
            ShowLinks();
        }

        private void Done(string asked, WindowsUpdate.Result result)
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed)
                    {
                        return;
                    }

                    _pendingKey = string.Empty;

                    // The answer is about the device that was picked when the search started; if he
                    // has moved on, it is dropped rather than shown under the wrong name.
                    if (!string.Equals(asked, _selected, StringComparison.Ordinal))
                    {
                        return;
                    }

                    // A search the Agent refused stays wanted, so the tick asks again; anything else
                    // is an answer and is shown as one. The answer has to land in the field first —
                    // ShowUpdate reads the state back from there, not from this argument.
                    _updateResult = result;
                    _updateWanted = result.Kind == WindowsUpdate.Status.Running;
                    ShowUpdate();
                }));
            }
            catch (InvalidOperationException)
            {
            }
        }

        // The maker's app is opened when this PC has it — the file he linked first, else the app
        // Windows registered. When neither is here the click turns into a question, because this
        // app cannot install anything: the web is searched, or the file he already has is linked.
        private void OpenOfficialApp()
        {
            string key = _selected;
            if (key.Length == 0)
            {
                return;
            }

            string? linked = LinkedApp(key);
            if (linked != null)
            {
                Launch(linked);
                return;
            }

            string? updater = _catalog?.Updater;
            if (updater != null && Launcher.Installed(updater) && Launcher.Open(updater))
            {
                return;
            }

            ChooseApp();
        }

        private void ChooseApp()
        {
            string key = _selected;
            if (key.Length == 0)
            {
                return;
            }

            string? linked = LinkedApp(key);
            string query = AppQuery();
            AppForm.Choice choice = AppForm.Ask(this, Loc.AppMissing(query), linked != null);
            switch (choice)
            {
                case AppForm.Choice.Online:
                    Launch(DeviceCatalog.AppSearchUrl(query));
                    break;

                case AppForm.Choice.Link:
                    if (AppFile() is string file)
                    {
                        LinkApp(key, file);
                    }
                    break;

                case AppForm.Choice.Page:
                    if (LinkForm.Ask(this, Loc.AppPageTitle, Loc.AppPagePrompt, AddressOf(key) ?? string.Empty, true) is string page)
                    {
                        LinkApp(key, page);
                    }
                    break;

                case AppForm.Choice.Unlink:
                    LinkApp(key, null);
                    break;
            }
        }

        private void LinkApp(string key, string? file)
        {
            PerDevice.Edit(key, tuning => tuning.App = file);
            WritePages();
            _detail.PerformLayout();
            Fit();

            // A file he has just picked is opened at once, so the link is proven by the thing it
            // was meant to do rather than by a caption changing.
            if (file != null)
            {
                Launch(file);
            }
        }

        // The words the search box gets: the app the catalog names for this maker, and failing
        // that the device's own name, so a model the table has never seen still leads somewhere.
        private string AppQuery()
        {
            string? app = _catalog?.UpdaterName ?? _catalog?.Updater;
            if (app != null)
            {
                string? brand = _maker?.Name ?? _catalog?.Brand;
                if (brand is { Length: > 0 } && !app.StartsWith(brand, StringComparison.OrdinalIgnoreCase))
                {
                    return brand + " " + app;
                }

                return app;
            }

            string name = _model.Length > 0 ? _model : TrayContext.KeyName(_selected);
            return name + " official app";
        }

        // A linked address counts for as long as it is one: a page or Store entry is opened the way
        // the shell opens any address, and a file only while it is still on the disk.
        private static string? LinkedApp(string key)
        {
            string? path = PerDevice.Get(key).App;
            if (path == null)
            {
                return null;
            }

            return IsAddress(path) || File.Exists(path) ? path : null;
        }

        private static bool IsAddress(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == "https" || uri.Scheme == "http" || uri.Scheme == "ms-windows-store");

        private static string? AddressOf(string key)
        {
            string? path = PerDevice.Get(key).App;
            return path != null && IsAddress(path) ? path : null;
        }

        private string? AppFile()
        {
            using var dialog = new OpenFileDialog
            {
                Title = Loc.AppTitle,
                Filter = Loc.AppFilter,
                CheckFileExists = true,
                Multiselect = false,
            };

            return dialog.ShowDialog(this) == DialogResult.OK ? Path.GetFullPath(dialog.FileName) : null;
        }

        private void Open(LinkLabel link) => Open(link.Tag as string);

        private void Open(string? url)
        {
            // Catalog text is external data: only an absolute http(s) address is handed to the
            // shell, so nothing here can be steered into a local path.
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri? target)
                && (target.Scheme == "https" || target.Scheme == "http"))
            {
                Launch(target.ToString());
            }
        }

        private static void Launch(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        // A paste-ready block for a report: what the app reads, what the user overrode and the tail of
        // the history. Every number in it is one the app measured.
        private void CopyReport()
        {
            TrayContext.DeviceEntry? entry = Current();
            if (entry == null)
            {
                return;
            }

            DeviceTuning tuning = PerDevice.Get(entry.Key);
            Version? build = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var text = new StringBuilder();
            text.AppendLine($"{AppInfo.Name} {build?.Major}.{build?.Minor}.{build?.Build} · Windows {Environment.OSVersion.Version}");
            text.AppendLine($"{Loc.ReportedName}: {TrayContext.KeyName(entry.Key)}");
            text.AppendLine($"{Loc.Rename}: {tuning.Label ?? Loc.Auto}");
            text.AppendLine($"{Loc.IconShape}: {Loc.ShapeName(entry.Shape)}{(tuning.Shape == null ? " (" + Loc.Auto + ")" : string.Empty)}");
            text.AppendLine($"{Loc.DeviceThreshold}: {(tuning.Alert == null ? Loc.FollowGlobal + $" ({LowAlert.Threshold}%)" : tuning.Alert == 0 ? Loc.AlertOff : tuning.Alert + "%")}");
            text.AppendLine($"{Loc.Notify}: {(tuning.Muted ? Loc.AlertOff : "on")} · {Loc.HideDevice}: {(tuning.Hidden ? "on" : "off")} · {Loc.TrayLine}: {(tuning.TrayLine ? "on" : "off")}");
            text.AppendLine($"{Loc.Device}: {(entry.Online ? Loc.Connected : Loc.Describe(BattKind.Off))} · {entry.Percent?.ToString() ?? "-"}% · ⚡{entry.Charging}");
            text.AppendLine($"{Loc.LastSeen}: {(entry.LastSeen is DateTime at ? at.ToString("MM/dd HH:mm") : Loc.NotSeen)} · {HistoryLog.Count(entry.Key)} {Loc.Samples}");
            text.AppendLine($"{Loc.LogSection}: {string.Join(" ", HistoryLog.Series(entry.Key, 40))}");

            // The hardware block is copied as the dialog shows it, so a report carries the revision
            // and driver Windows itself names, not a restatement of them.
            string detected = TrayContext.KeyName(entry.Key);
            DeviceIdentity? identity = DeviceIdentities.For(detected, entry.Bus ?? DeviceBatteries.BusOf(detected));
            if (identity != null)
            {
                text.AppendLine($"{Loc.Firmware}: {identity.Firmware ?? Loc.NotReported} · {identity.VidPid} · {BusToken(identity.BusId)}");
                text.AppendLine($"{Loc.Driver}: {identity.DriverVersion ?? Loc.NotReported}"
                    + $" · {identity.DriverDate ?? "-"} · {identity.ClassName ?? "-"} · {identity.InfPath ?? "-"}");
                text.AppendLine($"PnP: {identity.BusId ?? "-"}");
            }

            DeviceCatalog.Entry? catalog = DeviceCatalog.For(identity, detected);
            if (catalog != null || _online != null)
            {
                text.AppendLine($"{Loc.ProductPage}: {catalog?.Product ?? _online?.Product ?? "-"}");
                text.AppendLine($"{Loc.SupportPage}: {catalog?.Support ?? _online?.Support ?? "-"}");
                text.AppendLine($"{Loc.OfficialSite}: {catalog?.Site ?? "-"}");
            }

            if (_updateResult.Kind != WindowsUpdate.Status.Idle)
            {
                text.AppendLine($"Windows Update: {_updateResult.Kind} · {_update.Text}");
            }

            try
            {
                Clipboard.SetText(text.ToString());
            }
            catch
            {
            }
        }

        // Language and DPI change the wording, the fonts and the widths, so the panel is assembled
        // again from the same controls instead of being patched row by row.
        private void Rebuild()
        {
            float s = Theme.ScaleOf(this);

            foreach (Control stale in _generated)
            {
                stale.Dispose();
            }

            _generated.Clear();
            _detail.Controls.Clear();
            _detail.RowStyles.Clear();
            _detail.RowCount = 0;
            _row = 0;

            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            Text = Loc.DevicesTitle;

            _devices.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _showHidden.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _showHidden.Text = Loc.ShowHidden;
            _label.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _label.Width = Scale(180);
            _label.Height = Scale(26);
            _shape.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _shape.Width = Scale(180);
            _shape.Height = Scale(26);
            _alert.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _alert.Width = Scale(180);
            _alert.Height = Scale(26);
            _cardPic.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _cardPic.Width = Scale(180);
            _cardPic.Height = Scale(26);
            _copy.Text = Loc.CopyReport;
            _forget.Text = Loc.Forget;
            _close.Text = Loc.Close;
            _close.Primary = true;
            foreach (PillButton button in new[] { _copy, _forget, _close })
            {
                button.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);

                // A button whose own caption is cut off is not a button; the pill takes the room the
                // wording needs in this language and at this scale.
                button.FitWidth(Scale(110), Scale(30));
            }

            var shapes = new List<(string Text, int Value)> { (Loc.Auto, -1) };
            foreach (DeviceShape shape in Enum.GetValues<DeviceShape>())
            {
                shapes.Add((Loc.ShapeName(shape), (int)shape));
            }

            Picks.Fill(_shape, shapes.ToArray());

            var alerts = new List<(string Text, int Value)> { (Loc.FollowGlobal, -1), (Loc.AlertOff, 0) };
            foreach (int step in LowAlert.Steps)
            {
                if (step > 0)
                {
                    alerts.Add(($"{step}%", step));
                }
            }

            Picks.Fill(_alert, alerts.ToArray());

            // The chip in the status window can carry his picture or the device type icon; the
            // choice is per device because a photo suits one row and a silhouette suits another.
            Picks.Fill(_cardPic, (Loc.CardPhoto, 0), (Loc.CardIcon, 1));

            // Same rule as the options dialog: the box is as wide as the longest wording it holds,
            // and Fit narrows it again if that would push the dialog off the monitor.
            _boxes = Math.Clamp(Math.Max(Picks.Widest(_alert), Math.Max(Picks.Widest(_shape), Picks.Widest(_cardPic))) + Scale(34), Scale(150), Scale(430));
            _shape.Width = _alert.Width = _cardPic.Width = _boxes;
            _label.Width = Math.Max(Scale(180), _boxes);

            _loading = true;
            Caption(Loc.DevicesTitle, s);
            Row(Loc.Rename, _label, s);
            Row(Loc.IconShape, _shape, s);
            Row(Loc.CardPicture, _cardPic, s);
            Row(Loc.DeviceThreshold, _alert, s);
            Field(_mute, Loc.MuteDevice, s);
            Field(_hide, Loc.HideDevice, s);
            Field(_trayLine, Loc.TrayLine, s);
            Caption(Loc.LogSection, s);
            Span(_detected, 8.75f, s, Theme.Secondary);
            Span(_state, 9.5f, s, Theme.Text);
            _spark.Dock = DockStyle.None;
            _spark.Size = new Size(Scale(300), Scale(52));
            _spark.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _spark.Margin = new Padding(0, Scale(4), 0, Scale(4));
            Add(_spark, 2);

            _firmware.Font = _driver.Font = _update.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            foreach (LinkLabel link in new[] { _product, _support, _site, _search })
            {
                link.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            }

            _looking.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _appEdit.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            _picNote.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            foreach (LinkLabel link in new[] { _picFile, _picLink, _picFind, _picMaker, _picModel, _picModelOff })
            {
                link.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            }

            _product.Text = Loc.ProductPage;
            _support.Text = Loc.SupportPage;
            _site.Text = Loc.OfficialSite;
            _check.Text = Loc.CheckUpdate;
            _optional.Text = Loc.OptionalUpdates;
            foreach (PillButton button in new[] { _updater, _check, _optional })
            {
                button.Font = Theme.BodyPx(9f, FontStyle.Bold, s);

                // Same rule as the footer: a button that clips its own caption is not a button, so
                // the pill takes the room the wording needs in this language.
                button.FitWidth(Scale(112), Scale(28));
                button.Height = Scale(30);
            }

            _head.Text = Loc.FirmwareSection;
            _head.Font = Theme.DisplayPx(11f, FontStyle.Bold, s);
            _head.Margin = new Padding(0, Scale(10), 0, Scale(2));
            _nopage.Text = Loc.NoPage;
            _nopage.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _info.BackColor = Theme.Window;
            Add(_info, 2);

            // The search row and the lookup line carry the device's own name, so their wording is
            // written again here instead of being left in the language the dialog opened in.
            WritePages();
            WritePictureBar();
            ShowLooking();
            _loading = false;

            _detail.PerformLayout();
            _programmed = Size.Empty;
            Fit();

            // A rebuild is a new read-out, so it starts at its own first line rather than at the
            // offset the previous one was left scrolled to.
            _scroll.AutoScrollPosition = Point.Empty;
        }

        // The roster is the widest thing in this dialog, and a clipped device name is the one
        // clipping that makes a row impossible to pick out, so the list column takes the width of
        // the longest name it holds. Height follows the detail panel instead of a fixed guess.
        private void Fit()
        {
            int limit = Screen.GetWorkingArea(this).Width - Scale(24);
            int widest = 0;
            foreach (object item in _devices.Items)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(item.ToString(), _devices.Font, Size.Empty, TextFormatFlags.NoPadding).Width);
            }

            // A name drawn right-to-left takes a little more room than a plain measurement says:
            // each bidi run is inset on both sides, so the column keeps slack past the text and
            // still stops at half the screen, where a side list has no business being wider.
            int column = Math.Clamp(widest + Scale(40), Scale(190), Math.Min(Scale(430), limit / 2));
            _devices.HorizontalExtent = widest + Scale(6);
            _root.ColumnStyles[0].Width = column;

            int captions = 0;
            foreach (Control placed in _detail.Controls)
            {
                if (_detail.GetColumnSpan(placed) == 1 && _detail.GetColumn(placed) == 0)
                {
                    captions = Math.Max(captions, placed.PreferredSize.Width + placed.Margin.Right);
                }
            }

            _detail.ColumnStyles[0].Width = captions;

            // The intended width of the boxes is kept, not the width they were drawn at: inside a
            // panel that is still too narrow the layout squeezes a control below the room its own
            // wording needs, and measuring that back would freeze the dialog at the squeezed size.
            // The screen still has the last word, so the boxes narrow before the dialog would
            // reach past the monitor it sits on.
            int boxes = Math.Min(_boxes, Math.Max(Scale(150), limit - column - captions - Scale(56)));

            int footer = 0;
            int footerHeight = 0;
            foreach (Control placed in _root.Controls)
            {
                if (placed is FlowLayoutPanel strip)
                {
                    footer = Math.Max(footer, strip.PreferredSize.Width);
                    footerHeight = Math.Max(footerHeight, strip.PreferredSize.Height);
                }
            }

            // The pills that open the maker's updater and Windows Update are each sized to their own
            // wording, so the row they sit in wants more room than the sentences above it. The unit
            // they belong to is as wide as the rest of the read-out, so the width is asked for here:
            // otherwise the last pill drops to a second line and the dialog pays for it in height.
            int pills = 0;
            foreach (PillButton button in new[] { _updater, _check, _optional })
            {
                if (button.Visible)
                {
                    pills += button.Width + button.Margin.Right;
                }
            }

            // The width settles before the height is measured, because the width decides how many
            // lines the two read-out sentences need.
            int outer = Math.Clamp(Math.Max(column + captions + boxes + Scale(56), Math.Max(footer + column + Scale(48), pills + column + Scale(64))), Scale(420), limit);

            // Same rule as the options dialog: the row ends where the window ends, so the room the
            // footer buttons asked for but did not use goes to the choices instead of into a gap
            // down the right-hand side.
            int fill = Math.Max(boxes, outer - column - captions - Scale(64));

            // The width is applied twice at most: once for the intended column, then once more with
            // the room a scrollbar takes given back to the boxes. Otherwise the capped window grows
            // a horizontal scrollbar because the read-out is exactly as wide as the viewport was.
            void Columns(int width)
            {
                _shape.Width = _alert.Width = _cardPic.Width = _label.Width = width;
                _detail.ColumnStyles[1].Width = width;

                // A device name longer than both columns would otherwise widen the dialog; the
                // read-out lines take the width they are given and wrap inside it.
                _detected.MaximumSize = _state.MaximumSize = new Size(captions + width, 0);

                // The info unit spans both columns, so its intended width is kept the same way the
                // boxes' width is: derived here, never measured back off a squeezed control.
                _infoWidth = captions + width;
                _firmware.MaximumSize = _driver.MaximumSize = _update.MaximumSize = new Size(_infoWidth, 0);
                _nopage.MaximumSize = _looking.MaximumSize = new Size(_infoWidth, 0);
                _photoBar.MaximumSize = _picNote.MaximumSize = new Size(_infoWidth, 0);

                // The unit is an auto-sized panel, so on its own it shrinks to the widest line it
                // holds and leaves the rest of the row empty; the minimum makes it span the column.
                _info.MinimumSize = new Size(_infoWidth, 0);
                _detail.PerformLayout();
                PictureRow();
            }

            Columns(fill);

            // The height is the detail panel plus the footer that sits under it, measured — not a
            // fixed allowance: the info unit grew past the old guess and the last row of buttons was
            // drawn on top of the pills it holds.
            int ceiling = Screen.GetWorkingArea(this).Height - Scale(40);
            int room = ceiling - footerHeight - Scale(26);
            if (_detail.PreferredSize.Height > room)
            {
                Columns(Math.Max(Scale(150), fill - SystemInformation.VerticalScrollBarWidth - Scale(2)));
            }

            int height = Math.Max(Scale(230), _detail.PreferredSize.Height + footerHeight + Scale(26));

            // Re-fitted whenever the roster changes: a device name longer than the ones seen when
            // the dialog opened widens the list column, and a window that kept its old width would
            // spend that new room by squeezing the controls on the other side.
            Size want = new Size(outer, Math.Min(height, ceiling));
            _programmed = want;
            if (!_userSized)
            {
                ClientSize = want;
            }
        }

        // A size he dragged out himself stands: the roster may still change the order of the
        // settings inside, but the window stops growing and shrinking on its own after that.
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (ClientSize != _programmed)
            {
                _userSized = true;

                // Stored in 96-dpi units like the main window, so the same size comes back on a
                // monitor with a different scale.
                SaveSize(
                    Math.Max(320, (int)Math.Round(ClientSize.Width * 96.0 / DeviceDpi)),
                    Math.Max(240, (int)Math.Round(ClientSize.Height * 96.0 / DeviceDpi)));
            }
        }

        // The size he last dragged out, reopened at the same proportions on any display scale.
        private bool LoadSize(out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(AppInfo.RegistryKey);
                string? saved = key?.GetValue(SizeValue) as string;
                if (saved == null)
                {
                    return false;
                }

                string[] parts = saved.Split('x');
                if (parts.Length != 2
                    || !int.TryParse(parts[0], out width)
                    || !int.TryParse(parts[1], out height))
                {
                    return false;
                }

                return width >= 320 && height >= 240 && width <= 6000 && height <= 6000;
            }
            catch
            {
                return false;
            }
        }

        private static void SaveSize(int width, int height)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(AppInfo.RegistryKey);
                key?.SetValue(SizeValue, $"{width}x{height}");
            }
            catch
            {
            }
        }

        // Only the list's scrollable width follows a changing reading; the window itself stays put.
        private void WidenRows()
        {
            int widest = 0;
            foreach (object item in _devices.Items)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(item.ToString(), _devices.Font, Size.Empty, TextFormatFlags.NoPadding).Width);
            }

            _devices.HorizontalExtent = widest + Scale(6);
        }

        private void Caption(string text, float s)
        {
            var label = new Label
            {
                AutoSize = true,
                Text = text,
                Font = Theme.DisplayPx(11f, FontStyle.Bold, s),
                Margin = new Padding(0, Scale(10), 0, Scale(2)),
            };
            _generated.Add(label);
            Add(label, 2);
        }

        private void Row(string text, Control box, float s)
        {
            var label = new Label
            {
                AutoSize = true,
                Text = text,
                Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 7, Scale(8), 4),
            };
            _generated.Add(label);
            _detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _detail.Controls.Add(label, 0, _row);
            _detail.Controls.Add(box, 1, _row);
            _row++;
        }

        private void Field(CheckBox box, string text, float s)
        {
            box.Text = text;
            box.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            Add(box, 2);
        }

        private void Span(Label label, float pointSize, float s, Color ink)
        {
            label.Font = Theme.BodyPx(pointSize, FontStyle.Regular, s);
            label.ForeColor = ink;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 2, 0, 2);
            Add(label, 2);
        }

        private void Add(Control control, int span)
        {
            _detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _detail.Controls.Add(control, 0, _row);
            if (span > 1)
            {
                _detail.SetColumnSpan(control, span);
            }

            _row++;
        }

        private void ApplyTheme()
        {
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            _root.BackColor = Theme.Window;
            _left.BackColor = Theme.Window;
            _scroll.BackColor = Theme.Window;
            _detail.BackColor = Theme.Window;
            _devices.BackColor = Theme.Card;
            _devices.ForeColor = Theme.Text;
            _label.BackColor = Theme.Card;
            _label.ForeColor = Theme.Text;
            _shape.BackColor = Theme.Card;
            _shape.ForeColor = Theme.Text;
            _alert.BackColor = Theme.Card;
            _alert.ForeColor = Theme.Text;
            _cardPic.BackColor = Theme.Card;
            _cardPic.ForeColor = Theme.Text;
            _spark.BackColor = Theme.Window;

            // The info unit is a panel of its own, so the loop below that walks _detail does not
            // reach it: its lines, links and picture are coloured here.
            _info.BackColor = Theme.Window;
            _pages.BackColor = Theme.Window;
            _links.BackColor = Theme.Window;
            _photoBar.BackColor = Theme.Window;
            _head.ForeColor = Theme.Text;
            _picture.BackColor = Theme.Card;
            _firmware.ForeColor = _driver.ForeColor = _update.ForeColor = Theme.Text;
            _nopage.ForeColor = _looking.ForeColor = _picNote.ForeColor = Theme.Secondary;
            foreach (LinkLabel link in new[] { _product, _support, _site, _search })
            {
                link.BackColor = Theme.Window;
                link.LinkColor = Theme.Accent;
                link.ActiveLinkColor = Theme.Accent;
                link.VisitedLinkColor = Theme.Accent;
            }

            foreach (LinkLabel link in new[] { _picFile, _picLink, _picFind, _picMaker, _picModel, _picModelOff })
            {
                link.BackColor = Theme.Window;
                link.LinkColor = Theme.Accent;
                link.ActiveLinkColor = Theme.Accent;
                link.VisitedLinkColor = Theme.Accent;
            }
            foreach (CheckBox box in new[] { _mute, _hide, _trayLine, _showHidden })
            {
                box.ForeColor = Theme.Text;
                box.BackColor = Theme.Window;
            }

            foreach (Control control in _detail.Controls)
            {
                if (control is Label label)
                {
                    label.BackColor = Theme.Window;
                }
                else if (control is FlowLayoutPanel panel)
                {
                    panel.BackColor = Theme.Window;
                }
            }

            Invalidate(true);
        }

        // Windows sends the wheel to the focused control, and the device list holds the focus when
        // this dialog opens, so a wheel over the settings scrolled the list instead. This passes the
        // notches to the read-out panel whenever the pointer is over it; a drop-down list is its own
        // window and is left alone.
        private sealed class DetailWheel : IMessageFilter
        {
            private const int WmMouseWheel = 0x020A;
            private readonly Panel _panel;

            public DetailWheel(Panel panel) => _panel = panel;

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WmMouseWheel || !_panel.IsHandleCreated || !_panel.Visible)
                {
                    return false;
                }

                long mpos = m.LParam.ToInt64();
                var screen = new Point(unchecked((short)mpos), unchecked((short)(mpos >> 16)));
                if (!_panel.RectangleToScreen(_panel.ClientRectangle).Contains(screen))
                {
                    return false;
                }

                Control? hit = Control.FromHandle(WindowFromPoint(screen));
                bool inside = false;
                for (Control? walk = hit; walk != null && !inside; walk = walk.Parent)
                {
                    inside = walk == _panel;
                }

                if (!inside)
                {
                    return false;
                }

                int notches = unchecked((short)(m.WParam.ToInt64() >> 16)) / 120;
                if (notches == 0)
                {
                    return true;
                }

                float s = Theme.ScaleOf(_panel);
                int lines = SystemInformation.MouseWheelScrollLines;
                int step = lines > 0 ? (int)Math.Round(lines * 20f * s) : _panel.ClientSize.Height / 2;
                int top = -_panel.AutoScrollPosition.Y - notches * step;
                _panel.AutoScrollPosition = new Point(0, Math.Max(0, top));
                return true;
            }

            [DllImport("user32.dll")]
            private static extern IntPtr WindowFromPoint(Point point);
        }
    }

    // One field, one address. The only download this app makes at his word is the picture he
    // pasted, so the scheme is checked here and a local path never reaches the network code.
    internal sealed class LinkForm : Form
    {
        private readonly TextBox _url = new();
        private readonly Label _note;
        private readonly PillButton _ok = new() { AutoSize = false };
        private readonly bool _store;
        private string _value = string.Empty;

        public static string? Ask(IWin32Window owner, string title, string prompt, string initial, bool store = false)
        {
            using var dialog = new LinkForm(title, prompt, initial, store);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog._value : null;
        }

        private LinkForm(string title, string prompt, string initial, bool store)
        {
            _store = store;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            DoubleBuffered = true;
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            float s = Theme.ScaleOf(this);
            int width = Scale(460);

            // Laid out by the grid rather than by hand: the prompt wraps to two lines at 300%,
            // and a field placed from the label's height before it was measured overlapped it.
            var label = new Label
            {
                AutoSize = true,
                Text = prompt,
                ForeColor = Theme.Secondary,
                BackColor = Theme.Window,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, Scale(8)),
                Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
            };

            _url.Text = initial;
            _url.BorderStyle = BorderStyle.FixedSingle;
            _url.BackColor = Theme.Card;
            _url.ForeColor = Theme.Text;
            _url.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _url.Width = width;
            _url.Height = Scale(26);
            _url.Margin = new Padding(0, 0, 0, 0);

            // An address is read left to right whatever the dialog's language is; inheriting the
            // Arabic order showed "https://" as "//:https" and put the caret at the wrong end.
            _url.RightToLeft = RightToLeft.No;
            _url.TextAlign = HorizontalAlignment.Left;
            _url.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    Confirm();
                }
            };

            _note = new Label
            {
                AutoSize = true,
                Visible = false,
                ForeColor = Theme.Warn,
                BackColor = Theme.Window,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, Scale(6), 0, 0),
                Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
            };

            _ok.Text = Loc.Import;
            _ok.Primary = true;
            _ok.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            _ok.Size = new Size(Scale(100), Scale(30));
            _ok.Margin = new Padding(Scale(8), 0, 0, 0);
            _ok.Click += (_, _) => Confirm();

            var cancel = new PillButton { Text = Loc.Close, AutoSize = false };
            cancel.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            cancel.Size = new Size(Scale(100), Scale(30));
            cancel.Margin = new Padding(0, 0, 0, 0);
            cancel.Click += (_, _) => Close();
            CancelButton = cancel;

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, Scale(10), 0, 0),
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(_ok);

            var grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 4,
                Dock = DockStyle.Fill,
                Padding = new Padding(Scale(14)),
                BackColor = Theme.Window,
                Margin = new Padding(0),
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 4; i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            grid.Controls.Add(label, 0, 0);
            grid.Controls.Add(_url, 0, 1);
            grid.Controls.Add(_note, 0, 2);
            grid.Controls.Add(buttons, 0, 3);
            Controls.Add(grid);
            ActiveControl = _url;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private void Confirm()
        {
            string text = _url.Text.Trim();
            bool address = Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
                && (uri.Scheme == "https" || uri.Scheme == "http");
            bool store = _store && text.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase) && text.Length > 17;
            if (address || store)
            {
                _value = text;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            _note.Text = _store ? Loc.AppBadLink : Loc.PictureBadLink;
            _note.Visible = true;
            _url.Focus();
        }
    }

    // The official app is where a device's extra settings live, and this app can neither install
    // it nor pretend to have it. When it is not on the PC, this asks which honest way to get it he
    // wants: the web searched with the exact words the prompt names, or the file he already has.
    internal sealed class AppForm : Form
    {
        public enum Choice
        {
            None,
            Online,
            Link,
            Page,
            Unlink,
        }

        private Choice _choice;

        public static Choice Ask(IWin32Window owner, string prompt, bool linked)
        {
            using var dialog = new AppForm(prompt, linked);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog._choice : Choice.None;
        }

        private AppForm(string prompt, bool linked)
        {
            Text = Loc.AppTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            DoubleBuffered = true;
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            float s = Theme.ScaleOf(this);
            int width = Scale(420);

            var label = new Label
            {
                AutoSize = true,
                Text = prompt,
                ForeColor = Theme.Secondary,
                BackColor = Theme.Window,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, Scale(10)),
                Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
            };

            var online = new PillButton { Text = Loc.AppSearch, AutoSize = false, Primary = true };
            online.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            online.Size = new Size(Scale(170), Scale(32));
            online.Margin = new Padding(0, 0, Scale(8), Scale(6));
            online.Click += (_, _) => Pick(Choice.Online);

            var file = new PillButton { Text = Loc.AppLink, AutoSize = false };
            file.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            file.Size = new Size(Scale(130), Scale(32));
            file.Margin = new Padding(0, 0, Scale(8), Scale(6));
            file.Click += (_, _) => Pick(Choice.Link);

            // A Store entry or the app's own page is a destination too, and some makers ship their
            // settings only that way; it is offered beside the file rather than instead of it.
            var page = new PillButton { Text = Loc.AppLinkPage, AutoSize = false };
            page.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            page.Size = new Size(Scale(130), Scale(32));
            page.Margin = new Padding(0, 0, 0, Scale(6));
            page.Click += (_, _) => Pick(Choice.Page);

            var pick = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
            };
            pick.Controls.Add(online);
            pick.Controls.Add(file);
            pick.Controls.Add(page);

            var close = new PillButton { Text = Loc.Close, AutoSize = false };
            close.Font = Theme.BodyPx(9.5f, FontStyle.Bold, s);
            close.Size = new Size(Scale(100), Scale(32));
            close.Margin = new Padding(Scale(8), 0, 0, 0);
            close.Click += (_, _) => Close();
            CancelButton = close;

            // A link he made can be taken back only from here, so the way out is offered exactly
            // while there is something to leave.
            LinkLabel? unlink = null;
            if (linked)
            {
                unlink = new LinkLabel
                {
                    Text = Loc.AppUnlink,
                    AutoSize = true,
                    LinkBehavior = LinkBehavior.HoverUnderline,
                    Font = Theme.BodyPx(9.5f, FontStyle.Regular, s),
                    Margin = new Padding(0, Scale(6), 0, 0),
                };
                unlink.LinkClicked += (_, _) => Pick(Choice.Unlink);
            }

            var bottom = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, Scale(8), 0, 0),
            };
            bottom.Controls.Add(close);
            if (unlink != null)
            {
                bottom.Controls.Add(unlink);
            }

            var grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                Dock = DockStyle.Fill,
                Padding = new Padding(Scale(14)),
                BackColor = Theme.Window,
                Margin = new Padding(0),
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 3; i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            grid.Controls.Add(label, 0, 0);
            grid.Controls.Add(pick, 0, 1);
            grid.Controls.Add(bottom, 0, 2);
            Controls.Add(grid);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private void Pick(Choice choice)
        {
            _choice = choice;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class AboutForm : Form
    {
        private const string BlogUrl = "https://bofawzi.blogspot.com";

        private readonly PictureBox _logo;
        private readonly Label _title;
        private readonly Label _version;
        private readonly Label _created;
        private readonly Label _creator;
        private readonly LinkLabel _blog;
        private readonly PillButton _close;
        private readonly TableLayoutPanel _root;

        public AboutForm()
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;

            _logo = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Image = LoadLogo(),
                Anchor = AnchorStyles.None,
            };

            _title = new Label { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter };
            _version = new Label { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Secondary };
            _created = new Label { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Secondary };
            _creator = new Label { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter };

            _blog = new LinkLabel
            {
                AutoSize = true,
                Anchor = AnchorStyles.None,
                Text = "bofawzi.blogspot.com",
                Cursor = Cursors.Hand,
                LinkBehavior = LinkBehavior.HoverUnderline,
            };
            _blog.LinkClicked += (_, _) => OpenBlog();

            _close = new PillButton { AutoSize = false, Primary = true, Anchor = AnchorStyles.None };
            _close.Click += (_, _) => Close();

            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                BackColor = Theme.Window,
                Padding = new Padding(0),
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int row = 0; row < 7; row++)
            {
                _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            _root.Controls.Add(_logo, 0, 0);
            _root.Controls.Add(_title, 0, 1);
            _root.Controls.Add(_version, 0, 2);
            _root.Controls.Add(_created, 0, 3);
            _root.Controls.Add(_creator, 0, 4);
            _root.Controls.Add(_blog, 0, 5);
            _root.Controls.Add(_close, 0, 6);
            Controls.Add(_root);

            Theme.Changed += ApplyTheme;
            FormClosed += (_, _) => Theme.Changed -= ApplyTheme;

            RefreshTexts();
            ApplyTheme();
        }

        internal void RefreshTexts()
        {
            float s = Theme.ScaleOf(this);

            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = false;
            Text = Loc.Title;

            _title.Text = Loc.Title;
            _title.Font = Theme.DisplayPx(15f, FontStyle.Bold, s);

            Version? build = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            _version.Text = $"{Loc.VersionLabel} {(build == null ? "1.0.0" : $"{build.Major}.{build.Minor}.{build.Build}")}";
            _version.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            _created.Text = $"{Loc.CreatedOn} {Loc.CreatedDate}";
            _created.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            _creator.Text = $"{Loc.Creator}: BoFawzi";
            _creator.Font = Theme.BodyPx(10.5f, FontStyle.Bold, s);

            _blog.Font = Theme.BodyPx(10f, FontStyle.Regular, s);
            _close.Text = Loc.Close;
            _close.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            int width = Scale(420);
            int height = Scale(414);
            _logo.Size = new Size(Scale(150), Scale(180));
            _logo.Margin = new Padding(0, Scale(14), 0, Scale(6));
            _title.Margin = new Padding(0, Scale(4), 0, 0);
            _version.Margin = new Padding(0, Scale(2), 0, 0);
            _created.Margin = new Padding(0, Scale(10), 0, 0);
            _creator.Margin = new Padding(0, Scale(12), 0, 0);
            _blog.Margin = new Padding(0, Scale(12), 0, 0);
            _close.Margin = new Padding(0, Scale(10), 0, Scale(16));
            _close.Size = new Size(Scale(120), Scale(36));
            ClientSize = new Size(width, height);
        }

        private void ApplyTheme()
        {
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            _root.BackColor = Theme.Window;
            _title.ForeColor = Theme.Text;
            _version.ForeColor = Theme.Secondary;
            _created.ForeColor = Theme.Secondary;
            _creator.ForeColor = Theme.Text;
            _blog.LinkColor = Theme.Accent;
            _blog.ActiveLinkColor = Theme.Accent;
            _blog.VisitedLinkColor = Theme.Accent;
            Invalidate(true);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);

            // The dialog sizes everything from Scale(), so a monitor move has to rebuild the
            // pixel fonts and the client size together or the logo and text fall out of step.
            RefreshTexts();
            ApplyTheme();
        }

        private static void OpenBlog()
        {
            try
            {
                Process.Start(new ProcessStartInfo(BlogUrl) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        private static Image? LoadLogo()
        {
            try
            {
                using var stream = System.Reflection.Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("ControllerBattery.Logos.png");
                if (stream == null)
                {
                    return null;
                }

                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                memory.Position = 0;
                using var loaded = Image.FromStream(memory);
                return new Bitmap(loaded);
            }
            catch
            {
                return null;
            }
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);
    }

    internal sealed class StatusForm : Form
    {
        private const string KeyPath = AppInfo.RegistryKey;
        private const string ViewValue = "View";
        private const string SizeValue = "WindowSize";
        private const int WmSizing = 0x0214;
        private const int WmEnterSizeMove = 0x0231;
        private const int WmExitSizeMove = 0x0232;

        // Card widths are the only thing that decides when the list tiles into columns, so they
        // stay in 96-dpi units and are scaled per monitor along with everything else.
        private const int BaseCardWidth = 330;

        // A trend is only worth drawing when a run of readings sits behind it, and 24 samples is what
        // still reads as a line inside a card column about a hundred pixels wide.
        private const int SparkPoints = 24;
        private const int BaseWidth = 500;
        private const int BaseHeight = 560;
        private const int BaseMinHeight = 260;

        // The order the type tabs are offered in: the whole gallery first, then each kind of
        // piece. Headset stands for the audio tab, which covers microphones too.
        private static readonly DeviceShape?[] TabTypes =
        {
            null, DeviceShape.Gamepad, DeviceShape.Mouse, DeviceShape.Keyboard,
            DeviceShape.Headset, DeviceShape.Camera, DeviceShape.Drive,
            DeviceShape.Scanner, DeviceShape.Hub, DeviceShape.Other,
        };

        private readonly TrayContext _owner;
        private readonly Label _title;
        private readonly Label _summary;
        private readonly PillButton _refresh;
        // The ticks on the cards pick several pieces at once; this is the one action they enable,
        // and it only exists while something is ticked.
        private readonly PillButton _hidePicked;
        private readonly HashSet<string> _picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The window's type tabs: one tab per kind of hardware, so a gallery of twenty-eight
        // pieces can be read a shelf at a time. One row, scrolled, because the window is narrow.
        private readonly TabStrip _tabs;
        private readonly Segmented _viewSeg;
        private readonly FlowLayoutPanel _views;
        private readonly Panel _viewHost;
        private readonly FlowLayoutPanel _list;
        private readonly ShelfView _shelf;
        private readonly CheckBox _startup;
        private readonly Label _languageLabel;
        private readonly ComboBox _languages;
        private readonly Label _lowLabel;
        private readonly ComboBox _lowAlert;
        private readonly Label _trayLabel;
        private readonly ComboBox _traySource;
        private readonly List<string> _trayKeys = new List<string>();
        private string _trayNames = string.Empty;
        private readonly PillButton _close;
        private readonly PillButton _about;
        private readonly PillButton _options;
        private readonly TableLayoutPanel _root;
        private readonly TableLayoutPanel _footer;
        private readonly FlowLayoutPanel _settingsRow;
        private readonly FlowLayoutPanel _actionsRow;
        private bool _stackedFooter;
        private readonly Timer _timer;
        private string _signature = string.Empty;

        // While a monitor move is settling, nothing may resize the window: a size change is what
        // makes Windows decide the other monitor owns it, and the two would answer each other
        // forever instead of the window landing on the monitor he dropped it on.
        private bool _dpiMoving;
        private bool _shownOnce;

        // The scale the saved size was last laid out at; a move that ends without a drag sending
        // WM_EXITSIZEMOVE (Win+Shift+Arrow, a snapped window) is caught by the next tick.
        private int _sizedDpi;

        // Where and when the last DPI change landed, and the position at which two of them were
        // seen answering each other. That position keeps Windows' geometry until the window moves.
        private DateTime _dpiAt;
        private Point _dpiLoc;
        private Point _stuckLoc = new Point(int.MinValue, int.MinValue);

        // One attempt per device per cool-off: a page that named no picture is not asked again every
        // tick, and a page that was down gets another chance rather than losing its picture for good.
        private static readonly Dictionary<string, DateTime> _autoTried = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _autoGate = new object();
        private bool _updating;
        // The type tab he is standing on; null is the whole gallery. The away chip is a look at
        // what is missing, not a type, so it never survives a restart.
        private DeviceShape? _type;
        private bool _offlineOnly;
        // The hidden room: the pieces he took out of every other view, shown so a hide is never a
        // delete. Like the away room it is a look, not a filter that survives a restart.
        private bool _hiddenOnly;
        private int _baseWidth = BaseWidth;
        private int _baseHeight = BaseHeight;
        private bool _userSized;
        // Set when he asks for the shelf, so the window is grown once to show a whole piece.
        private bool _roomForShelf;

        public StatusForm(TrayContext owner)
        {
            _owner = owner;
            _type = LoadTypeTab();

            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            _userSized = LoadSize();
            // A window that opens in the case asks for a whole piece the same way a switch to it
            // does; otherwise a size saved for one card would open the case as a slit.
            _roomForShelf = Options.Shelf;

            _title = new Label { AutoSize = true, Font = Theme.Display(17f), ForeColor = Theme.Text, Margin = new Padding(0) };
            _summary = new Label { AutoSize = true, Font = Theme.Body(9.25f), ForeColor = Theme.Secondary, Margin = new Padding(0, 3, 0, 0) };

            _refresh = new PillButton { AutoSize = false };
            _refresh.Click += (_, _) => UpdateList(true);

            _hidePicked = new PillButton { AutoSize = false, Primary = true, Visible = false };
            _hidePicked.Click += (_, _) => HidePickedNow();

            _list = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Theme.Window,
            };
            _list.Resize += (_, _) => ResizeCards();

            // The window's other room: the same devices as artwork on a shelf, switched from here
            // and kept across runs, because which room he prefers is a view of the window and not
            // a per-device setting.
            _viewSeg = new Segmented();
            _viewSeg.SelectionChanged += (_, _) =>
            {
                if (_updating)
                {
                    return;
                }

                Options.Shelf = _viewSeg.SelectedIndex == 1;
                Options.Save();
                _roomForShelf = Options.Shelf;
                // The ticks only exist on the cards, so a selection cannot cross into the case.
                _picked.Clear();
                UpdateList(true);
            };

            _shelf = new ShelfView { Visible = false };
            _shelf.Activated += key => _owner.ShowDevice(key);

            // The two rooms share the same cell, so they share one host: a table cell holds a
            // single control, and stacking both in it left neither with the cell's size.
            _viewHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Window };
            _viewHost.Controls.Add(_list);
            _viewHost.Controls.Add(_shelf);

            _views = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            // One tab per kind of piece, then the away tab. The strip is created once and only
            // re-lettered, so a language change never rebuilds a control under the pointer.
            _tabs = new TabStrip { BackColor = Theme.Window, Dock = DockStyle.Fill };
            _tabs.Picked += tag =>
            {
                if (tag is string room)
                {
                    if (room == "hidden")
                    {
                        PickHidden();
                    }
                    else
                    {
                        PickAway();
                    }

                    return;
                }

                PickType((DeviceShape?)tag);
            };

            _views.Controls.Add(_viewSeg);

            _startup = new CheckBox { AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text, BackColor = Theme.Window };
            _startup.CheckedChanged += StartupChanged;

            _languageLabel = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(0, 8, 8, 0) };
            _languages = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
            };
            _languages.SelectedIndexChanged += LanguageChanged;

            _lowLabel = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(0, 8, 8, 0) };
            _lowAlert = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
            };
            _lowAlert.SelectedIndexChanged += LowAlertChanged;

            _trayLabel = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(0, 8, 8, 0) };
            _traySource = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
            };
            _traySource.SelectedIndexChanged += TraySourceChanged;

            _close = new PillButton { AutoSize = false, Primary = true };
            _close.Click += (_, _) => Close();

            _about = new PillButton { AutoSize = false };
            _about.Click += (_, _) => _owner.ShowAbout();

            _options = new PillButton { AutoSize = false };
            _options.Click += (_, _) => _owner.ShowOptions();

            var titles = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.TopDown,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            titles.Controls.Add(_title);
            titles.Controls.Add(_summary);

            var header = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.Controls.Add(titles, 0, 0);
            var headActions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            headActions.Controls.Add(_hidePicked);
            headActions.Controls.Add(_refresh);
            header.Controls.Add(headActions, 1, 0);

            _settingsRow = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            _settingsRow.Controls.Add(_startup);
            // Each label travels with its box: in a wrapped footer a bare flow can leave «Tray icon»
            // at the end of one row and its dropdown at the start of the next.
            _settingsRow.Controls.Add(Pair(_languageLabel, _languages));
            _settingsRow.Controls.Add(Pair(_lowLabel, _lowAlert));
            _settingsRow.Controls.Add(Pair(_trayLabel, _traySource));

            _footer = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            _footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _actionsRow = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            _actionsRow.Controls.Add(_options);
            _actionsRow.Controls.Add(_about);
            _actionsRow.Controls.Add(_close);

            _footer.Controls.Add(_settingsRow, 0, 0);
            _footer.Controls.Add(_actionsRow, 1, 0);

            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Theme.Window,
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.Controls.Add(header, 0, 0);
            _root.Controls.Add(_tabs, 0, 1);
            _root.Controls.Add(_views, 0, 2);
            _root.Controls.Add(_viewHost, 0, 3);
            _root.Controls.Add(_footer, 0, 4);
            Controls.Add(_root);

            // A narrow window cannot hold the three actions beside the settings at large display
            // scales, so the footer reflows whenever the window changes width. Deferred, because
            // moving cells while the table is measuring itself leaves stale row heights behind.
            _root.SizeChanged += (_, _) => RefitFooterSoon();

            // Same floor as the tray: this is the window he actually watches, and an unchanged
            // signature costs a string compare, so a shorter tick is not extra drawing.
            _timer = new Timer { Interval = Math.Max(200, Options.ScanMs) };
            _timer.Tick += (_, _) => UpdateList(false);
            _timer.Start();

            // A rename, a hide or a new order changes the list itself, not just its wording, so the
            // window rebuilds on the same signal the tray repaints on.
            Options.Changed += OnSettingsChanged;
            PerDevice.Changed += OnSettingsChanged;
            FormClosed += (_, _) =>
            {
                Options.Changed -= OnSettingsChanged;
                PerDevice.Changed -= OnSettingsChanged;
            };

            RefreshTexts();
        }

        private void OnSettingsChanged()
        {
            if (IsDisposed)
            {
                return;
            }

            _timer.Interval = Math.Max(200, Options.ScanMs);
            UpdateList(true);
        }

        internal void RefreshTexts()
        {
            _updating = true;
            float s = Theme.ScaleOf(this);

            RightToLeft = Loc.IsArabic ? RightToLeft.Yes : RightToLeft.No;
            // RightToLeftLayout mirrors every custom-painted string too, garbling Latin
            // device names; custom paint already handles RTL geometry directly.
            RightToLeftLayout = false;
            Text = Loc.Title;

            _title.Text = Loc.Title;
            _title.Font = Theme.DisplayPx(15f, FontStyle.Bold, s);
            _summary.Font = Theme.BodyPx(9.25f, FontStyle.Regular, s);

            _startup.Text = Loc.StartWithWindows;
            _startup.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _languageLabel.Text = Loc.Language;
            _languageLabel.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            _languages.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _languages.Items.Clear();
            _languages.Items.Add(Loc.English);
            _languages.Items.Add(Loc.Arabic);
            _languages.SelectedIndex = Loc.IsArabic ? 1 : 0;

            _lowLabel.Text = Loc.AlertBelow;
            _lowLabel.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _lowAlert.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _lowAlert.Items.Clear();
            foreach (int step in LowSteps)
            {
                _lowAlert.Items.Add(step == 0 ? Loc.AlertOff : $"{step}%");
            }

            int lowIndex = Array.IndexOf(LowSteps, LowAlert.Threshold);
            _lowAlert.SelectedIndex = lowIndex >= 0 ? lowIndex : 4;

            _trayLabel.Text = Loc.TrayIcon;
            _trayLabel.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);
            _traySource.Font = Theme.BodyPx(9.5f, FontStyle.Regular, s);

            _viewSeg.SetItems(Loc.CardsView, Loc.ShelfView);
            _viewSeg.SelectedIndex = Options.Shelf ? 1 : 0;

            _refresh.Text = Loc.RefreshNow;
            _about.Text = Loc.About;
            _options.Text = Loc.OptionsTitle;
            _close.Text = Loc.Close;

            _updating = false;

            UpdateList(true);
            FitFooter();
        }

        // The actions row is wide by design (three pills at 300% are ~900px), so beside the settings
        // it can leave that column a few dozen pixels — and a wrapping panel squeezed that thin grows
        // hundreds of pixels tall and starves the device list. Under that line the actions move to a
        // row of their own at the leading edge, which is what a dialog does with a crowded footer.
        private bool _fitQueued;

        private void RefitFooterSoon()
        {
            if (!IsHandleCreated || _fitQueued)
            {
                return;
            }

            _fitQueued = true;
            BeginInvoke(new Action(() =>
            {
                _fitQueued = false;
                if (!IsDisposed)
                {
                    FitFooter();
                }
            }));
        }

        private void FitFooter()
        {
            float s = Theme.ScaleOf(this);
            int widest = 0;
            foreach (Control control in _settingsRow.Controls)
            {
                widest = Math.Max(widest, control.PreferredSize.Width + control.Margin.Horizontal);
            }

            int actions = _actionsRow.PreferredSize.Width + _actionsRow.Margin.Horizontal;
            int room = _root.ClientSize.Width - _root.Padding.Horizontal;
            int need = actions + widest + (int)Math.Round(24f * s);

            // The extra slack on the way back stops a drag along the boundary from flipping the
            // footer on every frame.
            bool stack = room < need + (_stackedFooter ? (int)Math.Round(48f * s) : 0);
            if (stack != _stackedFooter || _footer.RowCount != (stack ? 2 : 1))
            {
                _stackedFooter = stack;
                _footer.SuspendLayout();
                _footer.RowStyles.Clear();
                _footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                if (stack)
                {
                    _footer.RowCount = 2;
                    _footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _footer.SetColumnSpan(_settingsRow, 2);
                    _footer.SetCellPosition(_settingsRow, new TableLayoutPanelCellPosition(0, 0));
                    _footer.SetColumnSpan(_actionsRow, 2);
                    _footer.SetCellPosition(_actionsRow, new TableLayoutPanelCellPosition(0, 1));
                    _actionsRow.Anchor = RightToLeft == RightToLeft.Yes ? AnchorStyles.Left : AnchorStyles.Right;
                }
                else
                {
                    _footer.RowCount = 1;
                    _footer.SetColumnSpan(_settingsRow, 1);
                    _footer.SetCellPosition(_settingsRow, new TableLayoutPanelCellPosition(0, 0));
                    _footer.SetColumnSpan(_actionsRow, 1);
                    _footer.SetCellPosition(_actionsRow, new TableLayoutPanelCellPosition(1, 0));
                    _actionsRow.Anchor = AnchorStyles.None;
                }

                _footer.ResumeLayout();

                // The cells just moved, and the table cached the old footer height while measuring:
                // one explicit pass picks up the new one and gives the list its row back.
                _root.PerformLayout();
            }

            KeepListVisible(s);
        }

        // Arabic at 300% needs more chrome than his saved window leaves, and a list one pixel high is
        // not a window. The minimum height is what the chrome plus a single card needs, so the window
        // can never be dragged below the point where its devices disappear.
        private void KeepListVisible(float s)
        {
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            _root.PerformLayout();
            int[] heights = _root.GetRowHeights() ?? Array.Empty<int>();
            int chrome = _root.Padding.Vertical;
            for (int i = 0; i < heights.Length; i++)
            {
                if (i != 3)
                {
                    chrome += heights[i];
                }
            }

            // Half a card, not a whole one: the floor exists so the list cannot vanish, not so the
            // window cannot be kept small.
            int wanted = chrome + Scale(70) + _list.Padding.Vertical;
            int limit = Screen.FromControl(this).WorkingArea.Height - Scale(48);
            int minimum = Math.Min(limit, wanted) + (Height - ClientSize.Height);
            if (MinimumSize.Height != minimum)
            {
                MinimumSize = new Size(MinimumSize.Width, minimum);
            }
        }

        internal void ApplyTheme()
        {
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            _title.ForeColor = Theme.Text;
            _summary.ForeColor = Theme.Secondary;
            _list.BackColor = Theme.Window;
            _shelf.BackColor = Theme.Window;
            _viewHost.BackColor = Theme.Window;
            _shelf.Invalidate();
            _startup.ForeColor = Theme.Text;
            _startup.BackColor = Theme.Window;
            _languageLabel.ForeColor = Theme.Secondary;
            _languageLabel.BackColor = Theme.Window;
            _languages.BackColor = Theme.Card;
            _languages.ForeColor = Theme.Text;
            _lowLabel.ForeColor = Theme.Secondary;
            _lowLabel.BackColor = Theme.Window;
            _lowAlert.BackColor = Theme.Card;
            _lowAlert.ForeColor = Theme.Text;
            _trayLabel.ForeColor = Theme.Secondary;
            _trayLabel.BackColor = Theme.Window;
            _traySource.BackColor = Theme.Card;
            _traySource.ForeColor = Theme.Text;
            _tabs.BackColor = Theme.Window;
            _tabs.Invalidate();
            TintContainers(this);
            Invalidate(true);
        }

        private static void TintContainers(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                // A card carries the window colour because the pills it holds clear their rounded
                // corners with it; the panels carry it so the gaps match the window.
                if (child is TableLayoutPanel or FlowLayoutPanel or DeviceCard)
                {
                    child.BackColor = Theme.Window;
                }

                TintContainers(child);
            }
        }

        private void UpdateList(bool force)
        {
            // Hidden rows are gone from here too, and both lists arrive in the order the user asked
            // for, so the window, the tray menu and the tooltip never disagree.
            List<PadInfo> pads = _owner.WindowPads();
            List<DeviceBattery> devices = _owner.WindowDevices();
            AutoPictures(pads, devices);

            // The pieces the app can still name and picture even though it cannot reach them now;
            // they keep their place instead of vanishing the moment the cable is pulled. They are
            // numbered before the type tab narrows anything, so the away chip is honest about what
            // is missing in the whole gallery.
            List<OfflinePiece> offline = OfflineDevices(pads, devices);

            // A type tab narrows both rooms and the away list; the reading itself is untouched.
            if (_type != null)
            {
                if (!InTab(DeviceShape.Gamepad))
                {
                    pads = new List<PadInfo>();
                }

                devices = devices.Where(device => InTab(TrayContext.DeviceShapeOf(device))).ToList();
                offline = offline.Where(piece => InTab(piece.Shape)).ToList();
            }

            // The away chip has nothing left to show once the last one is back, so the window
            // returns to the room it was in instead of sitting on an empty shelf.
            if (_offlineOnly && offline.Count == 0)
            {
                _offlineOnly = false;
                _type = null;
            }

            // The hidden room is described from the store and the case's own memory, so standing
            // in it asks no hardware for anything; an empty one closes like the away room does.
            List<OfflinePiece> hidden = _hiddenOnly ? HiddenPieces() : new List<OfflinePiece>();
            if (_hiddenOnly && hidden.Count == 0)
            {
                _hiddenOnly = false;
                _type = null;
            }

            int hiddenCount = _hiddenOnly ? hidden.Count : PerDevice.StoredKeys.Count(PerDevice.Hidden);

            var signature = new StringBuilder();
            foreach (var pad in pads)
            {
                signature.Append(pad.Slot).Append(':').Append(TrayContext.PadLabel(pad)).Append(':').Append((int)pad.Kind).Append(':').Append(pad.Percent).Append(':').Append(pad.Charging ? '1' : '0').Append(':').Append(pad.Exact ? '1' : '0').Append(':').Append(PerDevice.Get(PerDevice.PadKey(pad)).IconOnly ? 'i' : 'p').Append(';');
            }

            foreach (var device in devices)
            {
                signature.Append('d').Append(':').Append(TrayContext.DeviceLabel(device)).Append(':').Append(device.Percent?.ToString() ?? "?").Append(':').Append(device.Charging ? '1' : '0').Append(':').Append(PerDevice.Get(PerDevice.DeviceKey(device)).IconOnly ? 'i' : 'p').Append(';');
            }

            foreach (var piece in offline)
            {
                signature.Append('o').Append(':').Append(piece.Key).Append(':').Append(piece.Title).Append(piece.IconOnly ? 'i' : 'p').Append(';');
            }

            foreach (var piece in hidden)
            {
                signature.Append('h').Append(':').Append(piece.Key).Append(':').Append(piece.Title).Append(piece.IconOnly ? 'i' : 'p').Append(';');
            }

            signature.Append(_type == null ? '~' : (char)('0' + (int)_type.Value));
            signature.Append(_offlineOnly ? 'O' : '-');
            signature.Append(_hiddenOnly ? 'H' : '-');
            signature.Append(Options.Shelf ? 'S' : 'C');
            signature.Append(Loc.IsArabic ? 'r' : 'l');
            signature.Append((char)('A' + (int)Options.Sort));
            signature.Append((char)('A' + (int)Options.Density));
            signature.Append('|').Append(Options.History ? 'h' : '-');
            signature.Append('|').Append(HistoryLog.Revision);
            signature.Append('|').Append(UserPicture.Revision);
            string key = signature.ToString();

            _updating = true;
            _startup.Checked = Startup.IsEnabled();
            _updating = false;

            if (!force && key == _signature)
            {
                return;
            }

            _signature = key;
            RefreshTabs(offline.Count, hiddenCount);

            string trayNames = "p:" + string.Join("|", pads.Select(TrayContext.PadLabel)) +
                ";d:" + string.Join("|", devices.Select(TrayContext.DeviceLabel)) + (Loc.IsArabic ? ";ar" : ";en");
            if (trayNames != _trayNames)
            {
                _trayNames = trayNames;
                _updating = true;
                _trayKeys.Clear();
                _trayKeys.Add(string.Empty);
                _traySource.Items.Clear();
                _traySource.Items.Add(Loc.TrayAuto);
                foreach (var pad in pads)
                {
                    _trayKeys.Add("p:" + pad.Name);
                    _traySource.Items.Add(TrayContext.PadLabel(pad));
                }

                foreach (var device in devices)
                {
                    _trayKeys.Add("d:" + device.Name);
                    _traySource.Items.Add(TrayContext.DeviceLabel(device));
                }

                int pick = _trayKeys.IndexOf(TraySource.Key);
                _traySource.SelectedIndex = pick >= 0 ? pick : 0;
                _updating = false;
            }

            _list.SuspendLayout();
            while (_list.Controls.Count > 0)
            {
                _list.Controls[0].Dispose();
            }

            // The shelf is fed from the same pass, so both rooms can never disagree about a
            // reading, a name or a picture.
            var shelfItems = new List<ShelfItem>();

            // What the window is actually showing: a tick on a piece that is no longer on screen
            // cannot hide it, so the selection is trimmed to what he can see.
            var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool empty = _hiddenOnly
                ? hidden.Count == 0
                : pads.Count == 0 && devices.Count == 0 && offline.Count == 0;

            if (empty)
            {
                _list.Controls.Add(new Label
                {
                    AutoSize = false,
                    Height = Scale(72),
                    Text = _hiddenOnly ? Loc.NoHidden : _type == null ? Loc.NoDevice : Loc.NoTypeDevices,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Theme.Secondary,
                    Font = Theme.BodyPx(9.75f, FontStyle.Regular, Theme.ScaleOf(this)),
                    Margin = new Padding(0),
                });
            }
            else if (_hiddenOnly)
            {
                // One card per hidden piece, with the way back on the card itself: a hide is
                // undone where it is seen, not hunted for in another dialog.
                foreach (var piece in hidden)
                {
                    string hiddenKey = piece.Key;
                    var card = new DeviceCard
                    {
                        TitleText = piece.Title,
                        SubText = piece.Last is DateTime at ? Loc.LastSeenOn(at) : string.Empty,
                        Kind = BattKind.Off,
                        Shape = piece.Shape,
                        StateLabel = Loc.HiddenTab,
                        PictureKey = piece.IconOnly ? string.Empty : hiddenKey,
                        ShowPick = false,
                        Margin = new Padding(0, 0, 0, Scale(8)),
                        Height = Scale(68),
                    };
                    card.SetActions(Loc.Restore, Loc.Details);
                    card.WindowsOpen += (_, _) => _owner.ShowDevice(hiddenKey);
                    // Deferred: the store's change rebuilds this list, and the card whose pill was
                    // pressed must not be disposed inside its own click.
                    card.Details += (_, _) => BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed)
                        {
                            PerDevice.Edit(hiddenKey, tuning => tuning.Hidden = false);
                        }
                    }));
                    _list.Controls.Add(card);
                    shelfItems.Add(new ShelfItem
                    {
                        Key = hiddenKey,
                        Title = piece.Title,
                        PictureKey = piece.IconOnly ? string.Empty : hiddenKey,
                        Shape = piece.Shape,
                        Kind = BattKind.Off,
                        Offline = true,
                    });
                }
            }
            else
            {
                foreach (var pad in _offlineOnly ? Enumerable.Empty<PadInfo>() : pads)
                {
                    string subtitle;
                    if (pad.Link != null)
                    {
                        subtitle = $"{Loc.SubType(0x01)} · {pad.Link}";
                    }
                    else if (pad.Kind == BattKind.Off)
                    {
                        subtitle = $"{Loc.Slot} {pad.Slot + 1}";
                    }
                    else
                    {
                        subtitle = $"{Loc.SubType(0x01)} · {Loc.Slot} {pad.Slot + 1}";
                    }

                    string deviceKey = PerDevice.PadKey(pad);
                    string? state = pad.Kind == BattKind.Off
                        ? Loc.ReceiverReady
                        : (pad.Percent.HasValue ? null : Loc.Connected);
                    var card = new DeviceCard
                    {
                        TitleText = TrayContext.PadLabel(pad),
                        SubText = subtitle,
                        Kind = pad.Kind,
                        Shape = TrayContext.PadShape(pad),
                        StateLabel = state,
                        Percent = pad.Percent,
                        Charging = pad.Charging,
                        Approximate = !pad.Exact,
                        History = Options.History ? HistoryLog.Series(deviceKey, SparkPoints) : null,
                        PictureKey = PerDevice.Get(deviceKey).IconOnly ? string.Empty : deviceKey,
                        Margin = new Padding(0, 0, 0, Scale(8)),
                        Height = Scale(68),
                    };
                    card.SetActions(Loc.Details, Loc.WindowsPage);
                    card.WindowsOpen += (_, _) => OpenSettings(true);
                    card.Details += (_, _) => _owner.ShowDevice(deviceKey);
                    card.Picked = _picked.Contains(deviceKey);
                    card.PickToggled += (_, _) => TogglePick(deviceKey);
                    shown.Add(deviceKey);
                    _list.Controls.Add(card);
                    shelfItems.Add(new ShelfItem
                    {
                        Key = deviceKey,
                        Title = TrayContext.PadLabel(pad),
                        State = state ?? string.Empty,
                        PictureKey = PerDevice.Get(deviceKey).IconOnly ? string.Empty : deviceKey,
                        Shape = TrayContext.PadShape(pad),
                        Kind = pad.Kind,
                        Percent = pad.Percent,
                        Charging = pad.Charging,
                        Approximate = !pad.Exact,
                    });
                }

                foreach (var device in devices.Where(device => device.Online && !_offlineOnly))
                {
                    var pieces = new List<string>();
                    if (device.Detail.Length > 0)
                    {
                        pieces.Add(device.Detail);
                    }

                    if (device.Online && device.Voltage > 0)
                    {
                        pieces.Add($"{device.Voltage / 1000.0:0.00} V");
                    }

                    if (device.Online && device.Firmware.Length > 0)
                    {
                        pieces.Add($"FW {device.Firmware}");
                    }

                    if (device.Online && device.Charging)
                    {
                        pieces.Add(Loc.Charging);
                    }

                    string subtitle = string.Join(" · ", pieces);

                    string deviceKey = PerDevice.DeviceKey(device);
                    // A driver-only row is alive on the bus Windows sees, so it takes the link
                    // colour; the grey of BattKind.None would read as the "Off" beside it.
                    BattKind kind = device.Online
                        ? device.Percent != null ? DeviceBatteries.KindFor(device.Percent, device.Charging)
                            : device.Detail == "Bluetooth" ? BattKind.Wireless : BattKind.Wired
                        : BattKind.Off;
                    string? state = device.Online && device.Percent == null ? Loc.Connected : null;
                    bool iconOnly = PerDevice.Get(deviceKey).IconOnly;
                    var card = new DeviceCard
                    {
                        TitleText = TrayContext.DeviceLabel(device),
                        SubText = subtitle,
                        Kind = kind,
                        Shape = TrayContext.DeviceShapeOf(device),
                        StateLabel = state,
                        Percent = device.Online ? device.Percent : (int?)null,
                        Charging = device.Online && device.Charging,
                        History = Options.History ? HistoryLog.Series(deviceKey, SparkPoints) : null,
                        PictureKey = iconOnly ? string.Empty : deviceKey,
                        Margin = new Padding(0, 0, 0, Scale(8)),
                        Height = Scale(68),
                    };
                    card.SetActions(Loc.Details, Loc.WindowsPage);
                    card.WindowsOpen += (_, _) => OpenSettings(false);
                    card.Details += (_, _) => _owner.ShowDevice(deviceKey);
                    card.Picked = _picked.Contains(deviceKey);
                    card.PickToggled += (_, _) => TogglePick(deviceKey);
                    shown.Add(deviceKey);
                    _list.Controls.Add(card);
                    shelfItems.Add(new ShelfItem
                    {
                        Key = deviceKey,
                        Title = TrayContext.DeviceLabel(device),
                        State = state ?? string.Empty,
                        PictureKey = iconOnly ? string.Empty : deviceKey,
                        Shape = TrayContext.DeviceShapeOf(device),
                        Kind = kind,
                        Percent = device.Online ? device.Percent : (int?)null,
                        Charging = device.Online && device.Charging,
                    });
                }

                if (offline.Count > 0)
                {
                    // Its own heading and its own grey, so the pieces that are away are never
                    // mistaken for the ones answering right now. The away chip already names
                    // the group it is showing, so there the heading would only repeat it.
                    if (!_offlineOnly)
                    {
                        _list.Controls.Add(new SectionLabel
                        {
                            Text = $"{Loc.OfflineSection} · {offline.Count}",
                            Padding = new Padding(Scale(6), 0, Scale(6), 0),
                        });
                    }

                    foreach (OfflinePiece piece in offline)
                    {
                        string offlineKey = piece.Key;
                        var card = new DeviceCard
                        {
                            TitleText = piece.Title,
                            SubText = piece.Last is DateTime at ? Loc.LastSeenOn(at) : string.Empty,
                            Kind = BattKind.Off,
                            Shape = piece.Shape,
                            StateLabel = Loc.Describe(BattKind.Off),
                            PictureKey = piece.IconOnly ? string.Empty : offlineKey,
                            Margin = new Padding(0, 0, 0, Scale(8)),
                            Height = Scale(68),
                        };
                        card.SetActions(Loc.Details, Loc.WindowsPage);
                        card.WindowsOpen += (_, _) => OpenSettings(piece.Shape == DeviceShape.Gamepad);
                        card.Details += (_, _) => _owner.ShowDevice(offlineKey);
                        card.Picked = _picked.Contains(offlineKey);
                        card.PickToggled += (_, _) => TogglePick(offlineKey);
                        shown.Add(offlineKey);
                        _list.Controls.Add(card);
                        shelfItems.Add(new ShelfItem
                        {
                            Key = offlineKey,
                            Title = piece.Title,
                            PictureKey = piece.IconOnly ? string.Empty : offlineKey,
                            Shape = piece.Shape,
                            Kind = BattKind.Off,
                            Offline = true,
                        });
                    }
                }
            }

            _picked.RemoveWhere(key => !shown.Contains(key));
            _list.ResumeLayout();
            _shelf.SetItems(shelfItems);
            _list.Visible = !Options.Shelf;
            _shelf.Visible = Options.Shelf;
            _viewHost.PerformLayout();
            _updating = true;
            _viewSeg.SelectedIndex = Options.Shelf ? 1 : 0;
            _updating = false;
            ResizeCards();

            _summary.Text = _hiddenOnly
                ? Loc.HiddenSection(hidden.Count)
                : _offlineOnly
                    ? $"{Loc.OfflineSection} · {offline.Count}"
                    : _type == null
                        ? Loc.Summary(pads.Count, devices.Count(device => device.Online), offline.Count)
                        : Loc.SummaryOfType(TabLabel(_type), pads.Count + devices.Count(device => device.Online));
            RefreshPickButton();

            _root.PerformLayout();
            int[] heights = _root.GetRowHeights() ?? Array.Empty<int>();
            int chrome = _root.Padding.Vertical + Scale(2);
            for (int i = 0; i < heights.Length; i++)
            {
                if (i != 3)
                {
                    chrome += heights[i];
                }
            }

            int needed;
            if (Options.Shelf)
            {
                // The shelf is the content: when all its rows fit, the window fits them exactly,
                // and past that the plank case scrolls instead of the window growing off-screen.
                needed = _shelf.FitHeight;
            }
            else
            {
                ResizeCards();
                _list.PerformLayout();
                needed = 0;
                foreach (Control control in _list.Controls)
                {
                    needed += control.Height + control.Margin.Vertical;
                }

                needed += _list.Padding.Vertical;
            }

            int fit = chrome + needed + _list.Padding.Vertical;
            int ceiling = Screen.FromControl(this).WorkingArea.Height - Scale(48);
            int height = Math.Clamp(fit, Scale(BaseMinHeight), Math.Max(Scale(BaseMinHeight), ceiling));

            // A move that ended on another screen without a drag ending has no DPI answer to wait
            // for, so the saved size is laid out here once the window is somewhere else — never at
            // a position the two DPI sizes were seen answering each other at.
            if (!_dpiMoving && _shownOnce && DeviceDpi != _sizedDpi && Location != _stuckLoc)
            {
                ApplyMetrics();
            }

            if (!_dpiMoving && Location != _stuckLoc && !_userSized && WindowState == FormWindowState.Normal && ClientSize.Height != height)
            {
                _baseHeight = Math.Max(BaseMinHeight, (int)Math.Round(height * 96.0 / DeviceDpi));
                ClientSize = new Size(ClientSize.Width, height);
                ResizeCards();
            }

            // A window he sized for one card is a slit for the case. Asking for the case is asking
            // for the room one whole piece needs, so it is granted once, on the switch, and never
            // fought over if he then sizes the window himself.
            if (!_dpiMoving && Location != _stuckLoc && Options.Shelf && _roomForShelf)
            {
                _roomForShelf = false;
                int roomy = chrome + _shelf.OneRowHeight + _list.Padding.Vertical;
                int want = Math.Min(roomy, Math.Max(Scale(BaseMinHeight), ceiling));
                if (WindowState == FormWindowState.Normal && ClientSize.Height < want)
                {
                    ClientSize = new Size(ClientSize.Width, want);
                }
            }
        }

        // The ticks are a selection, not a setting: a tick changes nothing until the one action they
        // add is pressed, and the count on that action is the honest size of what it will hide.
        private void TogglePick(string key)
        {
            if (!_picked.Remove(key))
            {
                _picked.Add(key);
            }

            RefreshPickButton();
        }

        private void RefreshPickButton()
        {
            bool any = _picked.Count > 0;
            _hidePicked.Visible = any;
            if (any)
            {
                _hidePicked.Text = Loc.HidePicked(_picked.Count);
                _hidePicked.FitWidth(Scale(96), Scale(26));
            }
        }

        private void HidePickedNow()
        {
            if (_picked.Count == 0)
            {
                return;
            }

            var keys = _picked.ToList();
            _picked.Clear();
            RefreshPickButton();
            // One write for the whole set; the store announces the change and the window rebuilds
            // without the hidden rows, exactly as it does for the per-device switch.
            PerDevice.Hide(keys);
        }

        // Every tab is either a type or the whole gallery; the away and hidden tabs are shown only
        // while they hold something, because a permanent "nothing here" tab would promise an empty
        // room.
        private void RefreshTabs(int offline, int hidden)
        {
            string[] labels =
            {
                Loc.TabAll, Loc.TabPads, Loc.TabMice, Loc.TabKeyboards, Loc.TabAudio,
                Loc.TabCameras, Loc.TabDisks, Loc.TabScanners, Loc.TabHubs,
                Loc.ShapeName(DeviceShape.Other),
            };

            int away = TabTypes.Length;
            int hiddenTab = away + 1;
            if (_tabs.Count == 0)
            {
                var items = new List<(string Text, object? Tag)>();
                for (int i = 0; i < TabTypes.Length; i++)
                {
                    items.Add((labels[i], TabTypes[i]));
                }

                // A string is not a type; the strip hands it back untouched and the window knows
                // which room the two string tags stand for.
                items.Add((Loc.OfflineTab, "away"));
                items.Add((Loc.HiddenTab, "hidden"));
                _tabs.SetItems(items.ToArray());
            }
            else
            {
                for (int i = 0; i < TabTypes.Length; i++)
                {
                    _tabs.SetText(i, labels[i]);
                }

                _tabs.SetText(away, Loc.OfflineTab);
                _tabs.SetText(hiddenTab, Loc.HiddenTab);
            }

            _tabs.SetHidden(away, offline == 0);
            _tabs.SetHidden(hiddenTab, hidden == 0);
            _tabs.SetOn(away, _offlineOnly);
            _tabs.SetOn(hiddenTab, _hiddenOnly);
            for (int i = 0; i < TabTypes.Length; i++)
            {
                _tabs.SetOn(i, !_offlineOnly && !_hiddenOnly && _type == TabTypes[i]);
            }
        }

        private bool InTab(DeviceShape shape) => _type == null
            || (_type.Value == DeviceShape.Headset
                ? shape is DeviceShape.Headset or DeviceShape.Mic
                : shape == _type.Value);

        private string TabLabel(DeviceShape? type) => type switch
        {
            DeviceShape.Keyboard => Loc.TabKeyboards,
            DeviceShape.Mouse => Loc.TabMice,
            DeviceShape.Headset => Loc.TabAudio,
            DeviceShape.Camera => Loc.TabCameras,
            DeviceShape.Drive => Loc.TabDisks,
            DeviceShape.Scanner => Loc.TabScanners,
            DeviceShape.Hub => Loc.TabHubs,
            DeviceShape.Other => Loc.ShapeName(DeviceShape.Other),
            _ => Loc.Gamepads,
        };

        // Picking a type leaves the away look: a tab is a promise about what is here now.
        private void PickType(DeviceShape? type)
        {
            _offlineOnly = false;
            _hiddenOnly = false;
            if (_type == type)
            {
                UpdateList(true);
                return;
            }

            _type = type;
            SaveTypeTab(type);
            UpdateList(true);
        }

        // The away tab is a look at what is missing, not a filter to remember: the saved tab
        // stays the one the window opens in.
        private void PickAway()
        {
            _offlineOnly = !_offlineOnly;
            if (_offlineOnly)
            {
                _type = null;
                _hiddenOnly = false;
            }

            UpdateList(true);
        }

        // The hidden tab is its own room: what he hid leaves every other view, so it needs a place
        // of its own to be listed, pictured and brought back.
        private void PickHidden()
        {
            _hiddenOnly = !_hiddenOnly;
            if (_hiddenOnly)
            {
                _type = null;
                _offlineOnly = false;
            }

            _picked.Clear();
            UpdateList(true);
        }

        // One piece in the "not connected" section: what to show, and when it was last answering.
        private sealed record OfflinePiece(string Key, string Title, DeviceShape Shape, bool IconOnly, DateTime? Last);

        // What the case can still show while the device is away: the driver rows the scan keeps
        // but cannot reach, then the pieces remembered from earlier sessions, newest visit first.
        // A pad whose receiver is still plugged in is not in here: that slot already has its row.
        private List<OfflinePiece> OfflineDevices(List<PadInfo> pads, List<DeviceBattery> devices)
        {
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pad in pads)
            {
                live.Add(PerDevice.PadKey(pad));
            }

            var list = new List<OfflinePiece>();
            foreach (var device in devices)
            {
                string key = PerDevice.DeviceKey(device);
                live.Add(key);
                if (device.Online)
                {
                    continue;
                }

                list.Add(new OfflinePiece(
                    key, TrayContext.DeviceLabel(device), TrayContext.DeviceShapeOf(device),
                    PerDevice.Get(key).IconOnly, HistoryLog.LastSeen(key)));
            }

            var remembered = new List<OfflinePiece>();
            foreach (SeenDevices.Seen seen in SeenDevices.All())
            {
                if (live.Contains(seen.Key) || PerDevice.Hidden(seen.Key))
                {
                    continue;
                }

                remembered.Add(new OfflinePiece(
                    seen.Key, PerDevice.Label(seen.Key, seen.Name),
                    PerDevice.Shape(seen.Key, seen.Shape), PerDevice.Get(seen.Key).IconOnly, seen.Last));
            }

            remembered.Sort((a, b) => (b.Last ?? DateTime.MinValue).CompareTo(a.Last ?? DateTime.MinValue));
            list.AddRange(remembered);
            return list;
        }

        // What he hid, described from the store and what the case remembers of each piece. Nothing
        // here is read from hardware: a hidden row is not being watched, and the room should not
        // start watching it again just to name it.
        private List<OfflinePiece> HiddenPieces()
        {
            var seen = new Dictionary<string, SeenDevices.Seen>(StringComparer.OrdinalIgnoreCase);
            foreach (SeenDevices.Seen item in SeenDevices.All())
            {
                seen[item.Key] = item;
            }

            var list = new List<OfflinePiece>();
            foreach (string key in PerDevice.StoredKeys)
            {
                if (!PerDevice.Hidden(key))
                {
                    continue;
                }

                seen.TryGetValue(key, out SeenDevices.Seen? known);
                string name = known?.Name ?? TrayContext.KeyName(key);
                list.Add(new OfflinePiece(
                    key, PerDevice.Label(key, name),
                    PerDevice.Shape(key, known?.Shape ?? Shapes.Of(name)),
                    PerDevice.Get(key).IconOnly,
                    known?.Last ?? HistoryLog.LastSeen(key)));
            }

            list.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        // Every card is offered the picture the maker's own page carries for its model. Only a page
        // this app already knows is read — nothing is searched — and the file is kept as the device's
        // picture, so the chip wears the product instead of the type glyph.
        private void AutoPictures(List<PadInfo> pads, List<DeviceBattery> devices)
        {
            foreach (string key in pads.Select(PerDevice.PadKey).Concat(devices.Select(PerDevice.DeviceKey)))
            {
                if (!AutoPicture.Wanted(key))
                {
                    continue;
                }

                string? page = TrayContext.ImagePageOf(key, out string? site);
                if (page == null)
                {
                    // The model may still be resolved by the online lookup; the next tick asks again.
                    continue;
                }

                if (AutoTried(key))
                {
                    continue;
                }

                ProductImage.Load(page, site, file =>
                {
                    if (file == null)
                    {
                        return;
                    }

                    // The file is the whole point and needs no window: storing it here means a
                    // closed or busy window cannot lose the picture that was just fetched. The
                    // cards pick it up on the next tick from the picture revision alone.
                    if (!AutoPicture.Keep(key, file))
                    {
                        return;
                    }

                    try
                    {
                        BeginInvoke(new Action(() => UpdateList(true)));
                    }
                    catch (InvalidOperationException)
                    {
                        // The window closed while the maker's page was being read.
                    }
                });
            }
        }

        // True when this device's page was read within the cool-off. A page that carried no picture,
        // or was unreachable while the network was down, gets another chance half an hour later.
        private static bool AutoTried(string key)
        {
            lock (_autoGate)
            {
                if (_autoTried.TryGetValue(key, out DateTime at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(30))
                {
                    return true;
                }

                _autoTried[key] = DateTime.UtcNow;
                return false;
            }
        }

        private void ResizeCards()
        {
            if (_list.IsDisposed)
            {
                return;
            }

            int available = _list.ClientSize.Width - _list.Padding.Horizontal - Scale(2);
            if (_list.VerticalScroll.Visible)
            {
                available -= SystemInformation.VerticalScrollBarWidth;
            }

            int gap = Scale(Options.Density == CardDensity.Comfortable ? 12 : 8);
            int target = Scale(BaseCardWidth);

            // A column count the user set wins over what the width fits: on a 300% display the maths
            // says one column while there is room for two side by side, which is exactly when the
            // difference is worth having. It is still capped so a big number cannot squeeze the cards
            // into strips nobody can read.
            int columns = Options.Columns > 0
                ? Math.Min(Options.Columns, Math.Max(1, available / (Scale(180) + gap)))
                : Math.Max(1, (available + gap) / (target + gap));

            // Every card carries a right margin, so the gutter after the last column has to come
            // off the row too or the panel grows a horizontal scrollbar nobody asked for.
            int cardWidth = columns == 1
                ? Math.Max(Scale(220), available - gap)
                : Math.Max(Scale(220), (available - (gap * columns)) / columns);

            _list.WrapContents = columns > 1;
            if (columns > 1)
            {
                _list.FlowDirection = FlowDirection.LeftToRight;
            }
            else
            {
                _list.FlowDirection = FlowDirection.TopDown;
            }

            // Width first: a card can only tell whether its name wraps once it knows the column it
            // is sitting in, and the height it asks for is what keeps that second line on screen.
            // A heading takes the whole row, which is what makes the flow start the next group on
            // a plank of its own.
            foreach (Control control in _list.Controls)
            {
                control.Width = control is SectionLabel ? Math.Max(Scale(220), available) : cardWidth;
            }

            foreach (Control control in _list.Controls)
            {
                control.Height = control is DeviceCard card
                    ? Math.Max(Scale(68), card.DesiredHeight())
                    : control is SectionLabel ? Scale(34) : Scale(68);
                control.Margin = columns > 1
                    ? new Padding(0, 0, gap, gap)
                    : new Padding(0, 0, 0, gap);
            }
        }

        private void OpenSettings(bool gamepad)
        {
            try
            {
                var start = gamepad
                    ? new ProcessStartInfo("control.exe", "joy.cpl") { UseShellExecute = true }
                    : new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true };
                Process.Start(start);
            }
            catch
            {
            }
        }

        private void StartupChanged(object? sender, EventArgs e)
        {
            if (_updating)
            {
                return;
            }

            Startup.SetEnabled(_startup.Checked);
            _updating = true;
            _startup.Checked = Startup.IsEnabled();
            _updating = false;
        }

        private void LanguageChanged(object? sender, EventArgs e)
        {
            if (_updating)
            {
                return;
            }

            var lang = _languages.SelectedIndex == 1 ? Lang.Ar : Lang.En;
            if (lang == Loc.Current)
            {
                return;
            }

            _owner.ApplyLanguage(lang);
            RefreshTexts();
        }

        private static readonly int[] LowSteps = LowAlert.Steps;

        private void TraySourceChanged(object? sender, EventArgs e)
        {
            if (_updating || _traySource.SelectedIndex < 0 || _traySource.SelectedIndex >= _trayKeys.Count)
            {
                return;
            }

            TraySource.Save(_trayKeys[_traySource.SelectedIndex]);
            _owner.RefreshNow();
        }

        private void LowAlertChanged(object? sender, EventArgs e)
        {
            if (_updating || _lowAlert.SelectedIndex < 0)
            {
                return;
            }

            LowAlert.Save(LowSteps[_lowAlert.SelectedIndex]);
        }

        private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private static FlowLayoutPanel Pair(Control label, Control box)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
                BackColor = Theme.Window,
            };
            row.Controls.Add(label);
            row.Controls.Add(box);
            return row;
        }

        private void ApplyMetrics(bool resize = true)
        {
            _root.Padding = new Padding(Scale(16), Scale(14), Scale(16), Scale(12));
            _title.Margin = new Padding(0);
            _refresh.AutoSize = false;
            _refresh.Height = Scale(32);
            _refresh.Width = Scale(112);
            _refresh.Margin = new Padding(Scale(8), 0, 0, 0);

            _hidePicked.AutoSize = false;
            _hidePicked.Height = Scale(32);
            _hidePicked.Width = Scale(112);
            _hidePicked.Margin = new Padding(0, 0, Scale(8), 0);
            _hidePicked.FitWidth(Scale(96), Scale(26));

            // The strip owns its own row, so it only needs its height and a little breathing
            // room from the title above it.
            _tabs.Height = Scale(34);
            _tabs.Margin = new Padding(0, Scale(10), 0, 0);
            _tabs.Invalidate();

            _viewSeg.AutoSize = false;
            _viewSeg.Height = Scale(34);
            _viewSeg.Width = Scale(212);
            _viewSeg.Margin = new Padding(Scale(10), Scale(12), 0, Scale(10));

            _startup.Margin = new Padding(0, Scale(9), Scale(14), 0);
            _languageLabel.Margin = new Padding(0, Scale(11), Scale(6), 0);
            _languages.Width = Scale(120);
            _languages.Height = Scale(26);
            _languages.Margin = new Padding(0, Scale(6), 0, 0);
            _lowLabel.Margin = new Padding(0, Scale(11), Scale(6), 0);
            _lowAlert.Width = Scale(76);
            _lowAlert.Height = Scale(26);
            _lowAlert.Margin = new Padding(0, Scale(6), 0, 0);
            _trayLabel.Margin = new Padding(0, Scale(11), Scale(6), 0);
            _traySource.Width = Scale(150);
            _traySource.Height = Scale(26);
            _traySource.Margin = new Padding(0, Scale(6), 0, 0);
            _close.Width = Scale(92);
            _close.Height = Scale(34);
            _options.AutoSize = false;
            _options.Width = Scale(104);
            _options.Height = Scale(34);
            _options.Margin = new Padding(0, 0, Scale(8), 0);
            _about.AutoSize = false;
            _about.Width = Scale(92);
            _about.Height = Scale(34);
            _about.Margin = new Padding(0, 0, Scale(8), 0);

            MinimumSize = new Size(Scale(360), Scale(220));

            if (resize)
            {
                int width = Math.Max(Scale(BaseCardWidth + 34), Scale(_baseWidth));
                int height = Math.Max(Scale(BaseMinHeight), Scale(_baseHeight));
                Rectangle area = Screen.FromControl(this).WorkingArea;
                height = Math.Min(height, Math.Max(Scale(BaseMinHeight), area.Height - Scale(48)));

                ClientSize = new Size(width, height);
                _sizedDpi = DeviceDpi;
            }

            ResizeCards();
        }

        // The View value keeps its old "all"/"gamepads" meaning and grows a "type:" form, so a
        // tab chosen before this build still opens where it did.
        private static DeviceShape? LoadTypeTab()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                return (key?.GetValue(ViewValue) as string) switch
                {
                    "gamepads" => DeviceShape.Gamepad,
                    "type:mouse" => DeviceShape.Mouse,
                    "type:keyboard" => DeviceShape.Keyboard,
                    "type:audio" => DeviceShape.Headset,
                    "type:camera" => DeviceShape.Camera,
                    "type:drive" => DeviceShape.Drive,
                    "type:scanner" => DeviceShape.Scanner,
                    "type:hub" => DeviceShape.Hub,
                    "type:other" => DeviceShape.Other,
                    _ => (DeviceShape?)null,
                };
            }
            catch
            {
                return null;
            }
        }

        private static void SaveTypeTab(DeviceShape? type)
        {
            string value = type switch
            {
                DeviceShape.Gamepad => "gamepads",
                DeviceShape.Mouse => "type:mouse",
                DeviceShape.Keyboard => "type:keyboard",
                DeviceShape.Headset => "type:audio",
                DeviceShape.Camera => "type:camera",
                DeviceShape.Drive => "type:drive",
                DeviceShape.Scanner => "type:scanner",
                DeviceShape.Hub => "type:hub",
                DeviceShape.Other => "type:other",
                _ => "all",
            };

            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue(ViewValue, value);
            }
            catch
            {
            }
        }

        private void CenterOnCursor()
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(
                area.Left + Math.Max(0, (area.Width - Width) / 2),
                area.Top + Math.Max(0, (area.Height - Height) / 2));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyMetrics();
            CenterOnCursor();
            RefreshTexts();
            _shownOnce = true;
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);

            // Per-monitor DPI with AutoScaleMode.None means nothing rescales itself, so the saved
            // size is laid out in 96-dpi units and the window keeps the same logical footprint on a
            // 150% and a 300% monitor instead of dragging a huge pixel box across. Windows has
            // already resized it to its suggested rectangle. But near the seam of two monitors a
            // resize can hand the window to the other one, which answers with another DPI change:
            // the two sizes answer each other forever and the window freezes. An answer-back shows
            // as a second change at the same place within a few seconds, and from then on that
            // place keeps Windows' geometry until the window is dragged away from it.
            DateTime now = DateTime.UtcNow;
            bool answered = now - _dpiAt < TimeSpan.FromSeconds(3)
                && Math.Abs(Location.X - _dpiLoc.X) <= 8
                && Math.Abs(Location.Y - _dpiLoc.Y) <= 8;
            if (answered)
            {
                _stuckLoc = Location;
            }

            _dpiLoc = Location;
            _dpiAt = now;

            _dpiMoving = true;
            ApplyMetrics(!_shownOnce || Location != _stuckLoc);

            // Rebuilt through the message queue rather than inline: Windows is still resizing this
            // window's own children while the notification arrives, and creating a control handle
            // inside that fails with "Error creating window handle".
            BeginInvoke(new Action(() =>
            {
                try
                {
                    if (!IsDisposed)
                    {
                        RefreshTexts();
                    }
                }
                finally
                {
                    _dpiMoving = false;
                }
            }));
        }

        // WM_SIZING only arrives from the mouse on a resize border, so remembering the size never
        // happens while the auto-fit, the DPI move or a maximise changes it underneath us.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            bool sizing = m.Msg == WmSizing && WindowState == FormWindowState.Normal;
            if (sizing)
            {
                _userSized = true;
                return;
            }

            // A drag starting is the moment to try the saved size again: whatever position the two
            // DPIs were answering each other at is left behind as he moves the window.
            if (m.Msg == WmEnterSizeMove)
            {
                _stuckLoc = new Point(int.MinValue, int.MinValue);
                return;
            }

            if (m.Msg != WmExitSizeMove || WindowState != FormWindowState.Normal)
            {
                return;
            }

            _stuckLoc = new Point(int.MinValue, int.MinValue);
            if (!_userSized)
            {
                // The drop ends a move rather than a resize: lay out the saved size now that the
                // window is resting somewhere, through the queue because the drag is still ending.
                if (_shownOnce)
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed)
                        {
                            ApplyMetrics();
                            RefreshTexts();
                        }
                    }));
                }

                return;
            }

            _baseWidth = Math.Max(BaseCardWidth + 34, (int)Math.Round(ClientSize.Width * 96.0 / DeviceDpi));
            _baseHeight = Math.Max(BaseMinHeight, (int)Math.Round(ClientSize.Height * 96.0 / DeviceDpi));
            SaveSize(_baseWidth, _baseHeight);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F11)
            {
                WindowState = WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool LoadSize()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                string? saved = key?.GetValue(SizeValue) as string;
                if (saved == null)
                {
                    return false;
                }

                string[] parts = saved.Split('x');
                if (parts.Length != 2
                    || !int.TryParse(parts[0], out int width)
                    || !int.TryParse(parts[1], out int height))
                {
                    return false;
                }

                if (width < BaseCardWidth + 34 || height < BaseMinHeight || width > 6000 || height > 6000)
                {
                    return false;
                }

                _baseWidth = width;
                _baseHeight = height;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void SaveSize(int width, int height)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                key?.SetValue(SizeValue, $"{width}x{height}");
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // One line per failure in the app's own folder. A tray app that quietly stops being there is
    // worse than one that keeps running: the log is what makes such a failure findable later.
    internal static class ErrorLog
    {
        private static readonly object Gate = new();

        public static void Write(Exception? error)
        {
            if (error == null)
            {
                return;
            }

            try
            {
                string folder = AppInfo.DataFolder;
                Directory.CreateDirectory(folder);
                lock (Gate)
                {
                    File.AppendAllText(Path.Combine(folder, "errors.log"),
                        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {error}{Environment.NewLine}{Environment.NewLine}");
                }
            }
            catch
            {
            }
        }
    }

    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        // Windows announces a theme flip on its own broadcast thread, and the handler repaints
        // every open window; posting it to the thread that owns those windows is the only safe way.
        private static SynchronizationContext? _ui;
        [STAThread]
        private static void Main(string[] args)
        {
            AppInfo.Migrate();
            Loc.Load();
            LowAlert.Load();
            TraySource.Load();
            Options.Load();

            if (args.Length > 0 && args[0] == "--status")
            {
                PrintStatus();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

            // A tray app must not vanish because one repaint or one device query went wrong:
            // failures are written down and the loop carries on. This must come before any
            // control exists on the thread, and building the context below creates one.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => ErrorLog.Write(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write(e.ExceptionObject as Exception);

            // Installed before anything is built: Application.Run would install it later, and a
            // component that captures Current earlier gets the thread-pool default instead.
            _ui = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_ui);
            Theme.SyncColorMode();

            using var single = new System.Threading.Mutex(true, @"Local\MyHardwareGallery.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                return;
            }

            // Windows raises this when the user flips the system app theme; while following
            // the system the palette must move with it, not just at next launch.
            SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
            try
            {
                Application.Run(new TrayContext());
            }
            finally
            {
                SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
            }
        }

        private static void SystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General && Theme.Mode == ThemeMode.System)
            {
                _ui?.Post(_ => Theme.Reload(), null);
            }
        }

        private static void PrintStatus()
        {
            AttachConsole(-1);
            try
            {
                Console.OutputEncoding = System.Text.Encoding.UTF8;
            }
            catch (System.IO.IOException)
            {
            }

            var pads = XInputReader.Read();
            LogitechBattery.ReadNow();
            var devices = DeviceBatteries.Read();
            if (pads.Count == 0 && devices.Count == 0)
            {
                Console.WriteLine(Loc.NoDevice);
                return;
            }

            foreach (var pad in pads)
            {
                string percent = pad.Percent.HasValue
                    ? $" battery={(pad.Charging ? "charging " : "")}{(pad.Exact ? "" : "~")}{pad.Percent.Value}%"
                    : string.Empty;
                string state = pad.Kind == BattKind.Off
                    ? Loc.ReceiverReady
                    : (pad.Percent.HasValue ? Loc.Describe(pad.Kind) : Loc.Connected);
                Console.WriteLine($"{(pad.Link != null ? "link=" + pad.Link : "slot=" + (pad.Slot + 1))} name={pad.Name} state={state} connected={(pad.Connected ? "yes" : "no")}{percent}");
            }

            foreach (var device in devices)
            {
                if (device.Online)
                {
                    string extra = string.Empty;
                    if (device.Voltage > 0)
                    {
                        extra += $" voltage={device.Voltage / 1000.0:0.00}V";
                    }

                    if (device.Firmware.Length > 0)
                    {
                        extra += $" fw={device.Firmware}";
                    }

                    if (device.Serial.Length > 0)
                    {
                        extra += $" serial={device.Serial}";
                    }

                    Console.WriteLine($"device name={device.Name} {(device.Percent is int p ? "battery=" + p + "%" : "state=connected")} shape={device.Shape} link={device.Detail} charging={(device.Charging ? "yes" : "no")}{extra}");
                }
                else
                {
                    Console.WriteLine($"device name={device.Name} state=disconnected");
                }
            }
        }
    }
}
