using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

sealed class App {
    const string Origin = "https://klyuch.invalid";
    const string Page = Origin + "/";
    static readonly Assembly Executable = Assembly.GetExecutingAssembly();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8000000 };
    readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Klyuch");
    readonly string enginePath;
    System.Windows.Controls.Grid viewport;
    System.Windows.Controls.Border preview;
    Task engineReady;
    Task<string> initialPassword;
    int latestRevision;
    Window window;
    WebView2 view;
    CoreWebView2 core;
    Vault vault;
    string password = "";
    bool authenticating;
    Screen screen;
    Screen editBack;
    Guid editing;

    enum Screen { Generator, Vault, Editor }

    public sealed class Request {
        public string action { get; set; }
        public Guid id { get; set; }
        public int length { get; set; }
        public int revision { get; set; }
        public string site { get; set; }
        public string login { get; set; }
        public string password { get; set; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);

    static Stream Asset(string name) {
        return Executable.GetManifestResourceStream(name);
    }

    static Assembly LoadEmbeddedAssembly(object sender, ResolveEventArgs args) {
        var name = new AssemblyName(args.Name).Name;
        if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.Wpf") return null;
        using (var resource = Asset(name + ".dll"))
        using (var buffer = new MemoryStream()) {
            resource.CopyTo(buffer);
            return Assembly.Load(buffer.ToArray());
        }
    }

    public App(string enginePath) {
        this.enginePath = enginePath;
        vault = new Vault(Path.Combine(data, "vault.dat"));
    }

    void Run() {
        window = new Window {
            Title = "Ключ — генератор паролей", Width = 900, Height = 552,
            MinWidth = 620, MinHeight = 485, WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Brushes.White
        };
        System.Windows.Shell.WindowChrome.SetWindowChrome(window, new System.Windows.Shell.WindowChrome {
            CaptionHeight = 41, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0)
        });
        view = new WebView2 { AllowDrop = false };
        var layout = new System.Windows.Controls.DockPanel();
        var titleArea = new System.Windows.Controls.DockPanel {
            Height = 42, Background = new SolidColorBrush(Color.FromRgb(244, 243, 240)),
            LastChildFill = true
        };
        var close = CaptionButton("×", "Закрыть");
        var minimize = CaptionButton("−", "Свернуть");
        close.Click += (sender, args) => SystemCommands.CloseWindow(window);
        minimize.Click += (sender, args) => SystemCommands.MinimizeWindow(window);
        foreach (var button in new[] { close, minimize }) {
            System.Windows.Controls.DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
            titleArea.Children.Add(button);
        }
        titleArea.Children.Add(new System.Windows.Controls.TextBlock {
            Text = "Ключ", FontSize = 14, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0)
        });
        System.Windows.Controls.DockPanel.SetDock(titleArea, System.Windows.Controls.Dock.Top);
        layout.Children.Add(titleArea);
        viewport = new System.Windows.Controls.Grid();
        view.Visibility = Visibility.Hidden;
        viewport.Children.Add(view);
        preview = CreateStartupPreview();
        viewport.Children.Add(preview);
        layout.Children.Add(viewport);
        window.Content = layout;
        window.Loaded += async (sender, args) => {
            try {
                var previewReady = FillStartupPreview();
                await StartWebView();
                await previewReady;
            }
            catch (Exception ex) {
                MessageBox.Show(window, "Не удалось запустить интерфейс WebView2. " + ex.Message, "Ключ");
                window.Close();
            }
        };
        engineReady = Task.Run(() => {
            using (var source = Asset("generator.exe"))
            using (var file = new FileStream(enginePath, FileMode.CreateNew))
                source.CopyTo(file);
        });
        initialPassword = GenerateAsync(16);
        try { window.ShowDialog(); }
        finally { view.Dispose(); }
    }

    static System.Windows.Controls.Button CaptionButton(string glyph, string label) {
        var button = new System.Windows.Controls.Button {
            Content = glyph, Width = 36, Height = 28, Margin = new Thickness(0, 0, 6, 0),
            Background = Brushes.White, BorderBrush = Brushes.LightGray, FontSize = 16
        };
        button.Template = (System.Windows.Controls.ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
              xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
              <Border x:Name='Surface' CornerRadius='10' BorderBrush='#FFFFFF' BorderThickness='1'>
                <Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
                  <GradientStop Color='#FFFCFCFA' Offset='0'/><GradientStop Color='#FFE3E2DE' Offset='1'/>
                </LinearGradientBrush></Border.Background>
                <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='#A5A5A2'/></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='#555555'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }

    System.Windows.Controls.TextBlock previewPassword;
    System.Windows.Controls.TextBlock previewStatus;
    System.Windows.Controls.Button previewCopy;

    System.Windows.Controls.Border CreateStartupPreview() {
        var stack = new System.Windows.Controls.StackPanel { Margin = new Thickness(25) };
        stack.Children.Add(new System.Windows.Controls.TextBlock {
            Text = "ПАРОЛЬ", FontSize = 12, Foreground = Brushes.DimGray
        });
        previewPassword = new System.Windows.Controls.TextBlock {
            FontFamily = new FontFamily("Consolas"), FontSize = 31, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 23, 0, 20)
        };
        System.Windows.Automation.AutomationProperties.SetName(previewPassword, "Первый пароль");
        stack.Children.Add(previewPassword);
        previewCopy = new System.Windows.Controls.Button {
            Content = "Копировать", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(13, 7, 13, 7)
        };
        previewCopy.Click += (sender, args) => {
            try { Clipboard.SetText(previewPassword.Text); previewStatus.Text = "Пароль скопирован"; }
            catch (ExternalException) { previewStatus.Text = "Буфер занят. Повторите."; }
        };
        stack.Children.Add(previewCopy);
        previewStatus = new System.Windows.Controls.TextBlock {
            Text = "Загружаю интерфейс…", Margin = new Thickness(0, 13, 0, 0), Foreground = Brushes.DimGray
        };
        stack.Children.Add(previewStatus);
        return new System.Windows.Controls.Border {
            Child = stack, Background = new SolidColorBrush(Color.FromRgb(246, 245, 242)),
            BorderBrush = Brushes.White, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(26),
            Margin = new Thickness(29, 90, 29, 0), VerticalAlignment = VerticalAlignment.Top
        };
    }

    async Task FillStartupPreview() {
        var first = initialPassword;
        try {
            previewPassword.Text = await first;
            previewCopy.IsEnabled = true;
        } catch (Exception ex) {
            if (!(ex is IOException || ex is Win32Exception || ex is InvalidOperationException)) throw;
            previewStatus.Text = "Не удалось создать первый пароль.";
        }
    }

    void RevealInterface() {
        if (preview == null) return;
        viewport.Children.Remove(preview);
        preview = null;
        view.Visibility = Visibility.Visible;
    }

    async Task StartWebView() {
        var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetDirectoryName(enginePath), "WebView2"));
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        await view.EnsureCoreWebView2Async(environment, options);
        core = view.CoreWebView2;
        var settings = core.Settings;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        core.NavigationStarting += (sender, args) => args.Cancel = args.Uri != Page;
        core.FrameNavigationStarting += (sender, args) => args.Cancel = true;
        core.NewWindowRequested += (sender, args) => args.Handled = true;
        core.PermissionRequested += (sender, args) => args.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (sender, args) => args.Cancel = true;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (sender, args) => {
            string name = null, contentType = null;
            switch (args.Request.Uri) {
                case Page: name = "index.html"; contentType = "text/html; charset=utf-8"; break;
                case Origin + "/app.js": name = "app.js"; contentType = "text/javascript; charset=utf-8"; break;
                case Origin + "/theme.css": name = "theme.css"; contentType = "text/css; charset=utf-8"; break;
            }
            const string security = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n" +
                "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                "img-src data:; form-action 'none'; base-uri 'none'; frame-ancestors 'none'\r\n";
            args.Response = name == null
                ? environment.CreateWebResourceResponse(null, 403, "Forbidden", security)
                : environment.CreateWebResourceResponse(Asset(name), 200, "OK", "Content-Type: " + contentType + "\r\n" + security);
        };
        core.WebMessageReceived += Receive;
        core.Navigate(Page);
    }

    void Send(object message) {
        if (window.IsVisible && core != null && core.Source == Page)
            core.PostWebMessageAsJson(json.Serialize(message));
    }

    void Status(string message) { Send(new { kind = "status", value = message }); }

    async Task<bool> Unlock() {
        if (authenticating) return false;
        authenticating = true;
        Status("");
        Send(new { kind = "busy", value = true });
        try {
            if (await WindowsHello.Verify(new WindowInteropHelper(window).Handle)) return window.IsVisible;
            Status("Подтверждение не получено");
        } catch (COMException) { Status("Windows Hello недоступен"); }
        finally {
            authenticating = false;
            Send(new { kind = "busy", value = false });
        }
        return false;
    }

    void ShowVault() {
        var entries = vault.Read().OrderBy(entry => entry.Site).ThenBy(entry => entry.Login)
            .Select(entry => new { Id = entry.Id.ToString(), entry.Site, entry.Login }).ToArray();
        screen = Screen.Vault;
        Send(new { kind = "vault", entries });
    }

    void ShowGenerator() {
        screen = Screen.Generator;
        editing = Guid.Empty;
        Send(new { kind = "generator" });
    }

    void ShowEditor(Screen previous, Credential entry, string initialPassword) {
        editBack = previous;
        screen = Screen.Editor;
        editing = entry == null ? Guid.Empty : entry.Id;
        Send(new {
            kind = "edit", id = editing == Guid.Empty ? "" : editing.ToString(),
            site = entry == null ? "" : entry.Site,
            login = entry == null ? "" : entry.Login,
            password = initialPassword
        });
    }

    Credential Find(Guid id) { return vault.Read().Find(entry => entry.Id == id); }

    void Copy(string value, string confirmation) {
        if (string.IsNullOrEmpty(value)) return;
        try { Clipboard.SetText(value); Status(confirmation); }
        catch (ExternalException) { Status("Буфер занят. Повторите."); }
    }

    void Save(Request request) {
        string site = request.site == null ? "" : request.site.Trim();
        string login = request.login ?? "";
        string secret = request.password ?? "";
        if (site.Length == 0 || site.Length > 512 || login.Length > 512 || secret.Length > 2048) {
            Status("Проверьте поля записи.");
            return;
        }
        var existing = editing == Guid.Empty ? null : Find(editing);
        if (editing != Guid.Empty && existing == null) {
            Status("Эта запись уже удалена.");
            return;
        }
        if (secret.Length == 0 && existing != null) secret = existing.Password;
        if (secret.Length == 0) { Status("Введите пароль."); return; }
        vault.Save(new Credential {
            Id = existing == null ? Guid.NewGuid() : editing, Site = site, Login = login, Password = secret
        });
        if (editBack == Screen.Vault) ShowVault();
        else ShowGenerator();
        Status("Сохранено в «Мои пароли»");
    }

    async void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs args) {
        if (args.Source != Page || core.Source != Page) return;
        var message = args.WebMessageAsJson;
        if (message.Length > 25000) return;
        try {
            var request = json.Deserialize<Request>(message);
            if (request == null) return;
            switch (request.action) {
                case "generate":
                    if (screen != Screen.Generator || request.length < 6 || request.length > 64) return;
                    latestRevision = request.revision;
                    var start = initialPassword;
                    initialPassword = null;
                    var generated = await (request.length == 16 && start != null ? start : GenerateAsync(request.length));
                    if (screen != Screen.Generator || latestRevision != request.revision) return;
                    password = generated;
                    Send(new { kind = "password", value = password, request.revision });
                    Status("");
                    RevealInterface();
                    return;
                case "copyPassword":
                    if (screen == Screen.Generator) Copy(password, "Пароль скопирован");
                    return;
                case "unlock":
                    if (screen == Screen.Generator && await Unlock()) ShowVault();
                    return;
                case "newFromKey":
                    if (screen == Screen.Generator && password.Length > 0 && await Unlock())
                        ShowEditor(Screen.Generator, null, password);
                    return;
                case "back":
                    Status("");
                    if (screen == Screen.Editor && editBack == Screen.Vault) ShowVault();
                    else ShowGenerator();
                    return;
                case "save":
                    if (screen == Screen.Editor) Save(request);
                    return;
            }
            if (screen != Screen.Vault || authenticating) return;
            if (request.action == "newEntry") { ShowEditor(Screen.Vault, null, ""); return; }
            var entry = Find(request.id);
            if (entry == null) return;
            switch (request.action) {
                case "edit": ShowEditor(Screen.Vault, entry, ""); break;
                case "copyLogin": Copy(entry.Login, "Логин скопирован"); break;
                case "copyEntryPassword": Copy(entry.Password, "Пароль скопирован"); break;
                case "delete": vault.Remove(entry.Id); ShowVault(); Status("Запись удалена"); break;
            }
        } catch (ArgumentException) { Status("Некорректные данные."); }
        catch (Exception ex) {
            if (!(ex is IOException || ex is Win32Exception || ex is InvalidOperationException ||
                  ex is UnauthorizedAccessException || ex is CryptographicException || ex is COMException)) throw;
            Status("Не удалось выполнить действие.");
            RevealInterface();
        }
    }

    async Task<string> GenerateAsync(int length) {
        await engineReady.ConfigureAwait(false);
        return await Task.Run(() => {
            using (var process = Process.Start(new ProcessStartInfo(enginePath, "--generate " + length + " standard") {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
            })) {
                var value = process.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
                process.WaitForExit();
                if (process.ExitCode != 0 || value.Length != length)
                    throw new InvalidOperationException("Не удалось создать пароль.");
                return value;
            }
        }).ConfigureAwait(false);
    }

    [STAThread] static void Main() {
        AppDomain.CurrentDomain.AssemblyResolve += LoadEmbeddedAssembly;
        var folder = Path.Combine(Path.GetTempPath(), "Klyuch-ui-" + Guid.NewGuid().ToString("N"));
        var loader = Path.Combine(folder, "WebView2Loader.dll");
        IntPtr module = IntPtr.Zero;
        try {
            Directory.CreateDirectory(folder);
            using (var source = Asset("WebView2Loader.dll"))
            using (var output = new FileStream(loader, FileMode.CreateNew)) source.CopyTo(output);
            module = LoadLibrary(loader);
            if (module == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            new App(Path.Combine(folder, "generator.exe")).Run();
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Ключ"); }
        finally {
            if (module != IntPtr.Zero) FreeLibrary(module);
            try { Directory.Delete(folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
