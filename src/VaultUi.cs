using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

sealed class VaultUi {
    readonly Window owner;
    readonly Vault vault;
    public VaultUi(Window owner, Vault vault) { this.owner = owner; this.vault = vault; }

    Window Dialog(Window parent, string title, double height) {
        return new Window {
            Owner = parent, Title = title, Width = 620, Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = owner.Background, FontFamily = owner.FontFamily, Foreground = owner.Foreground,
            Resources = owner.Resources, ResizeMode = ResizeMode.NoResize
        };
    }

    static TextBlock Label(string value, double size) {
        return new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap };
    }

    static StackPanel Header(string title) {
        var panel = new StackPanel { Margin = new Thickness(30, 22, 30, 22) };
        var heading = Label(title, 28);
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 0, 0, 18);
        panel.Children.Add(heading);
        return panel;
    }

    static Button ActionButton(string title, RoutedEventHandler action, bool primary = false) {
        var button = new Button { Content = title, Margin = new Thickness(0, 0, 8, 0) };
        if (primary) { button.Background = new SolidColorBrush(Color.FromRgb(12, 12, 13)); button.Foreground = new SolidColorBrush(Color.FromRgb(251, 251, 249)); }
        button.Click += action;
        return button;
    }

    static void Field(Panel panel, string title, Control field) {
        panel.Children.Add(Label(title, 13));
        field.FontSize = 15;
        field.Background = new SolidColorBrush(Color.FromRgb(251, 251, 249));
        field.BorderBrush = new SolidColorBrush(Color.FromRgb(133, 133, 138));
        field.Padding = new Thickness(8, 5, 8, 5);
        field.Margin = new Thickness(0, 3, 0, 12);
        panel.Children.Add(field);
    }

    public static string Copy(string value, string success) {
        try { Clipboard.SetText(value); return success; }
        catch (ExternalException) { return "Буфер занят. Повторите."; }
    }

    static void Access(Action action, TextBlock status) {
        try { action(); }
        catch (Exception ex) {
            if (!(ex is IOException || ex is UnauthorizedAccessException ||
                                   ex is CryptographicException || ex is InvalidOperationException)) throw;
            status.Text = "Не удалось открыть или сохранить хранилище.";
        }
    }

    public bool Edit(Credential entry, bool fresh, Window parent = null) {
        var dialog = Dialog(parent ?? owner, fresh ? "Сохранить пароль" : "Изменить запись", 410);
        var panel = Header(dialog.Title);
        var site = new TextBox { Name = "site", Text = entry.Site ?? "", MaxLength = 512 };
        var login = new TextBox { Name = "login", Text = entry.Login ?? "", MaxLength = 512 };
        var secret = new PasswordBox { Name = "secret", Password = entry.Password ?? "", MaxLength = 2048 };
        Field(panel, "Сайт", site);
        Field(panel, "Логин", login);
        Field(panel, "Пароль", secret);
        var status = Label("", 13);
        var save = ActionButton("Сохранить", (sender, args) => {
            if (string.IsNullOrWhiteSpace(site.Text) || secret.Password.Length == 0) {
                status.Text = "Укажи сайт и пароль.";
                return;
            }
            Access(() => {
                vault.Save(new Credential { Id = entry.Id, Site = site.Text.Trim(),
                    Login = login.Text, Password = secret.Password });
                dialog.DialogResult = true;
            }, status);
        }, true);
        save.IsDefault = true;
        save.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(save);
        status.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(status);
        dialog.Content = panel;
        dialog.Loaded += (sender, args) => site.Focus();
        try { return dialog.ShowDialog() == true; }
        finally { secret.Clear(); }
    }

    public void Show() {
        var dialog = Dialog(owner, "Мои пароли", 555);
        var panel = Header(dialog.Title);
        var status = Label("", 13);
        var list = new ListBox { Name = "entries", Height = 265, Margin = new Thickness(0, 15, 0, 12) };
        Action refresh = () => {
            status.Text = "";
            Access(() => {
                var entries = vault.Read().OrderBy(item => item.Site).ThenBy(item => item.Login).ToArray();
                list.Items.Clear();
                foreach (var entry in entries) {
                    var row = new StackPanel { Margin = new Thickness(8, 5, 8, 5) };
                    var site = Label(entry.Site, 15);
                    site.FontWeight = FontWeights.SemiBold;
                    row.Children.Add(site);
                    if (!string.IsNullOrEmpty(entry.Login)) row.Children.Add(Label(entry.Login, 13));
                    list.Items.Add(new ListBoxItem { Content = row, Tag = entry });
                }
                if (entries.Length > 0) list.SelectedIndex = 0;
                else status.Text = "Сохранённых паролей пока нет.";
            }, status);
        };
        Func<Credential> selected = () => {
            var row = list.SelectedItem as ListBoxItem;
            return row == null ? null : (Credential)row.Tag;
        };
        var add = ActionButton("Добавить запись", (sender, args) => {
            if (Edit(new Credential { Id = Guid.NewGuid() }, true, dialog)) refresh();
        }, true);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(add);
        panel.Children.Add(list);

        var actions = new WrapPanel();
        actions.Children.Add(ActionButton("Копировать пароль", (sender, args) => {
            var entry = selected();
            if (entry != null) status.Text = Copy(entry.Password, "Пароль скопирован");
        }, true));
        actions.Children.Add(ActionButton("Копировать логин", (sender, args) => {
            var entry = selected();
            if (entry != null) status.Text = string.IsNullOrEmpty(entry.Login)
                ? "У этой записи нет логина." : Copy(entry.Login, "Логин скопирован");
        }));
        actions.Children.Add(ActionButton("Изменить", (sender, args) => {
            var entry = selected();
            if (entry != null && Edit(entry, false, dialog)) refresh();
        }));
        actions.Children.Add(ActionButton("Удалить", (sender, args) => {
            var entry = selected();
            if (entry != null && MessageBox.Show(dialog, "Удалить выбранную запись?", "Ключ",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                Access(() => { vault.Remove(entry.Id); refresh(); }, status);
        }));
        actions.IsEnabled = false;
        list.SelectionChanged += (sender, args) => actions.IsEnabled = list.SelectedItem != null;
        panel.Children.Add(actions);
        status.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(status);
        dialog.Content = panel;
        refresh();
        dialog.ShowDialog();
    }
}
