using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Text.RegularExpressions;
using System.Linq;

class App {
    Window window;
    string password;
    Vault vault;
    T Control<T>(string id) where T : FrameworkElement { return (T)window.FindName(id); }
    Button Button(string id) { return Control<Button>(id); }
    TextBlock Text(string id) { return Control<TextBlock>(id); }

    static string GeneratePassword(int length) {
        var folder = Path.Combine(Path.GetTempPath(), "Klyuch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var engine = Path.Combine(folder, "generator.exe");
        try {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("generator.exe"))
            using (var destination = new FileStream(engine, FileMode.CreateNew))
                source.CopyTo(destination);
            using (var process = Process.Start(new ProcessStartInfo(engine, "--generate " + length + " standard") {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
            })) {
                var value = process.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
                process.WaitForExit();
                if (process.ExitCode != 0 || value.Length != length)
                    throw new InvalidOperationException("Не удалось создать пароль.");
                return value;
            }
        } finally {
            File.Delete(engine);
            Directory.Delete(folder);
        }
    }

    void Generate() {
        int length = (int)Control<Slider>("length").Value;
        password = GeneratePassword(length);
        Text("count").Text = length + " СИМВ.";
        Text("size").Text = length.ToString();
        Text("status").Text = "";
        Text("output").Text = length <= 24 ? password : string.Join("\n",
            Regex.Matches(password, ".{1,16}").Cast<Match>().Select(match => match.Value));
    }

    async System.Threading.Tasks.Task<bool> UnlockVault() {
        var save = Button("save");
        var open = Button("vault");
        save.IsEnabled = open.IsEnabled = false;
        try {
            var owner = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (await WindowsHello.Verify(owner)) return window.IsVisible;
            Text("status").Text = "Подтверждение не получено";
        } catch (System.Runtime.InteropServices.COMException) {
            Text("status").Text = "Windows Hello недоступен";
        } finally {
            save.IsEnabled = open.IsEnabled = true;
        }
        return false;
    }

    void Run() {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml"))
            window = (Window)XamlReader.Load(stream);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        vault = new Vault(Path.Combine(data, "Klyuch", "vault.dat"));
        Button("minimize").Click += (sender, args) => SystemCommands.MinimizeWindow(window);
        Button("close").Click += (sender, args) => SystemCommands.CloseWindow(window);
        Button("generate").Click += (sender, args) => Generate();
        Control<Slider>("length").ValueChanged += (sender, args) => Generate();
        Button("copy").Click += (sender, args) => Text("status").Text = VaultUi.Copy(password, "Скопировано");
        Button("save").Click += async (sender, args) => {
            if (!await UnlockVault()) return;
            if (new VaultUi(window, vault).Edit(new Credential { Id = Guid.NewGuid(), Password = password }, true))
                Text("status").Text = "Сохранено в «Мои пароли»";
        };
        Button("vault").Click += async (sender, args) => {
            if (await UnlockVault()) new VaultUi(window, vault).Show();
        };
        Generate();
        window.ShowDialog();
    }

    [STAThread] static void Main() {
        try { new App().Run(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Ключ"); }
    }
}
