using System;
using System.Security.Cryptography;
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
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%^&*_-+=";
        var candidate = new char[length];
        var sample = new byte[1];
        int limit = 256 - 256 % alphabet.Length;
        using (var rng = RandomNumberGenerator.Create()) {
            do {
                for (int index = 0; index < length; index++) {
                    do { rng.GetBytes(sample); } while (sample[0] >= limit);
                    candidate[index] = alphabet[sample[0] % alphabet.Length];
                }
            } while (!candidate.Any(char.IsLower) || !candidate.Any(char.IsUpper) ||
                     !candidate.Any(char.IsDigit) || !candidate.Any(symbol => !char.IsLetterOrDigit(symbol)));
        }
        return new string(candidate);
    }

    void Generate() {
        int length = (int)Control<Slider>("length").Value;
        password = GeneratePassword(length);
        Text("count").Text = length + " зн.";
        Text("size").Text = length.ToString();
        Text("status").Text = "";
        Text("output").Text = length <= 24 ? password : string.Join("\n",
            Regex.Matches(password, ".{1,16}").Cast<Match>().Select(match => match.Value));
    }

    void Run() {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml"))
            window = (Window)XamlReader.Load(stream);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        vault = new Vault(Path.Combine(data, "Klyuch", "vault.dat"));
        Button("generate").Click += (sender, args) => Generate();
        Control<Slider>("length").ValueChanged += (sender, args) => Generate();
        Button("copy").Click += (sender, args) => Text("status").Text = VaultUi.Copy(password, "Скопировано");
        Button("save").Click += (sender, args) => {
            if (new VaultUi(window, vault).Edit(new Credential { Id = Guid.NewGuid(), Password = password }, true))
                Text("status").Text = "Сохранено в «Мои пароли»";
        };
        Button("vault").Click += (sender, args) => new VaultUi(window, vault).Show();
        Generate();
        window.ShowDialog();
    }

    [STAThread] static void Main() {
        try { new App().Run(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Ключ"); }
    }
}

