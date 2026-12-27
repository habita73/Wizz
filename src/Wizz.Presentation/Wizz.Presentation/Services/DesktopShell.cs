namespace Wizz.Presentation.Services;

using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>
/// نافذة تطبيق Windows خفيفة تعرض واجهة Wizz المحلية داخل نافذة مستقلة بلا شريط متصفح.
/// تعتمد على محرك Edge WebView2 المثبت أصلاً في النظام (بلا تضمين Chromium)، وإن لم يكن
/// المحرك متاحًا تعيد <c>false</c> ليفتح المشغّل المتصفح الافتراضي بدلاً منها.
/// </summary>
public static class DesktopShell
{
    /// <summary>هل محرك WebView2 Runtime متاح على هذا الجهاز؟</summary>
    public static bool IsRuntimeAvailable()
    {
        try
        {
            return !string.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// يشغّل نافذة التطبيق على خيط STA مستقل ويعود بعد إغلاقها.
    /// ترجع <c>true</c> إذا عُرضت النافذة فعليًا، و<c>false</c> إذا تعذّر تهيئة المحرك.
    /// </summary>
    public static bool TryRun(string url)
    {
        if (!IsRuntimeAvailable())
        {
            return false;
        }

        var opened = false;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.SystemAware);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using var form = new ShellWindowForm(url);
                Application.Run(form);
                opened = form.Initialized;
            }
            catch
            {
                opened = false;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Name = "WizzShell";
        thread.Start();
        thread.Join();
        return opened;
    }
}

/// <summary>نافذة Wizz المستقلة على الكمبيوتر؛ إغلاقها ينهي الخادم المحلي معها.</summary>
internal sealed class ShellWindowForm : Form
{
    private readonly string _url;
    private readonly WebView2 _webView;

    /// <summary>هل اكتملت تهيئة محرك العرض فعلاً؟ يُستخدم لتفعيل السقوط إلى المتصفح عند الفشل.</summary>
    public bool Initialized { get; private set; }

    public ShellWindowForm(string url)
    {
        _url = url;
        Text = "Wizz — نقطة البيع";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1024, 720);
        BackColor = Color.FromArgb(15, 23, 42);

        try
        {
            using var iconStream = typeof(DesktopShell).Assembly
                .GetManifestResourceStream("Wizz.Presentation.app.ico");
            if (iconStream is not null)
            {
                Icon = new Icon(iconStream, new Size(64, 64));
            }
            else
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
        }
        catch
        {
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                // الأيقونة تحسين شكلي فقط.
            }
        }

        _webView = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(_webView);
        Load += OnLoadAsync;
    }

    private async void OnLoadAsync(object? sender, EventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Wizz",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(environment);

            var core = _webView.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.NewWindowRequested += OnNewWindowRequested;

            core.Navigate(_url);
            Initialized = true;
        }
        catch
        {
            Initialized = false;
            BeginInvoke(new Action(Close));
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // الروابط الخارجية تُفتح في متصفح النظام؛ نوافذ الروابط الداخلية والمعاينة تبقى بسلوك WebView2 الافتراضي.
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !uri.IsLoopback)
        {
            e.Handled = true;
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
            }
            catch
            {
                // فتح الرابط الخارجي اختياري ولا يجب أن يعطل النافذة.
            }
        }
    }
}
