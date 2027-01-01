using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BrPatchHub;

// Janela do Hub novo: só hospeda a tela HTML/CSS (WebView2) em tela cheia.
// Nenhum desenho de controle WinForms — o visual é o da prévia aprovada.
public sealed class MainWindow : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = Color.FromArgb(10, 20, 31) };
    private readonly Panel _splash = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(10, 20, 31) };
    private readonly HubBridge _bridge = new();

    public MainWindow()
    {
        Text = "BR Patch Hub — v" + AppConstants.AppVersion;
        Width = 1920;
        Height = 1040;
        MinimumSize = new Size(1180, 720);
        WindowState = FormWindowState.Maximized;
        BackColor = Color.FromArgb(10, 20, 31);
        try
        {
            using var iconStream = typeof(MainWindow).Assembly
                .GetManifestResourceStream("www/assets/app-logo.png");
            if (iconStream is not null)
            {
                using var bitmap = new Bitmap(iconStream);
                Icon = Icon.FromHandle(bitmap.GetHicon());
            }
        }
        catch { }
        var splashLogo = new PictureBox
        {
            Size = new Size(150, 150),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent,
        };
        try
        {
            using var logoStream = typeof(MainWindow).Assembly
                .GetManifestResourceStream("www/assets/app-logo.png");
            if (logoStream is not null) splashLogo.Image = new Bitmap(logoStream);
        }
        catch { }
        var splashLabel = new Label
        {
            Text = "BR PATCH HUB",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 28, FontStyle.Bold),
            AutoSize = true,
            BackColor = Color.Transparent,
        };
        var splashSub = new Label
        {
            Text = "Carregando…",
            ForeColor = Color.FromArgb(169, 188, 205),
            Font = new Font("Segoe UI", 13),
            AutoSize = true,
            BackColor = Color.Transparent,
        };
        _splash.Controls.Add(splashLogo);
        _splash.Controls.Add(splashLabel);
        _splash.Controls.Add(splashSub);
        _splash.Resize += (_, _) =>
        {
            splashLogo.Location = new Point((_splash.Width - splashLogo.Width) / 2, (_splash.Height - splashLogo.Height) / 2 - 110);
            splashLabel.Location = new Point((_splash.Width - splashLabel.Width) / 2, splashLogo.Bottom + 14);
            splashSub.Location = new Point((_splash.Width - splashSub.Width) / 2, splashLabel.Bottom + 8);
        };
        Controls.Add(_web);
        Controls.Add(_splash);
        _splash.BringToFront();
        _ = InitWebAsync();
    }

    private async Task InitWebAsync()
    {
        var wwwRoot = ExtractWww();
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppConstants.AppName, "webview");
        var environment = await CoreWebView2Environment.CreateAsync(null, userData);
        await _web.EnsureCoreWebView2Async(environment);
        var core = _web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.SetVirtualHostNameToFolderMapping(
            "brpatchhub.local", wwwRoot, CoreWebView2HostResourceAccessKind.Allow);
        core.WebMessageReceived += async (_, e) =>
        {
            try { await _bridge.HandleAsync(e.WebMessageAsJson); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "BR Patch Hub",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        core.NavigationStarting += (_, e) =>
        {
            // Links externos abrem no navegador, nunca dentro do Hub.
            if (e.Uri.StartsWith("https://brpatchhub.local", StringComparison.OrdinalIgnoreCase)) return;
            e.Cancel = true;
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(e.Uri) { UseShellExecute = true });
            }
            catch { }
        };
        _bridge.SendToPage = json =>
        {
            if (IsDisposed) return;
            BeginInvoke(() =>
            {
                try { core.PostWebMessageAsJson(json); } catch { }
            });
        };
        _bridge.ConfirmDialog = (title, message) =>
            MessageBox.Show(this, message, title,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        _bridge.PickFolder = () =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Escolha a pasta onde o jogo está instalado",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false,
            };
            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
        };
        _bridge.ShowMessage = (title, message) =>
            MessageBox.Show(this, message, title,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        core.NavigationCompleted += (_, _) =>
        {
            _web.Visible = true;
            _splash.Visible = false;
        };
        core.Navigate("https://brpatchhub.local/index.html");
    }

    // A tela e as artes vão embutidas no exe único; aqui elas são extraídas
    // para a pasta de dados do Hub (só quando a versão muda).
    private static string ExtractWww()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppConstants.AppName, "wwwroot-" + AppConstants.AppVersion + "-logo1");
        var marker = Path.Combine(root, ".ok");
        if (File.Exists(marker)) return root;
        Directory.CreateDirectory(root);
        var assembly = typeof(MainWindow).Assembly;
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("www/", StringComparison.OrdinalIgnoreCase)) continue;
            var relative = name[4..].Replace('/', Path.DirectorySeparatorChar);
            var target = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = assembly.GetManifestResourceStream(name);
            if (input is null) continue;
            using var output = File.Create(target);
            input.CopyTo(output);
        }
        File.WriteAllText(marker, AppConstants.AppVersion);
        return root;
    }
}
