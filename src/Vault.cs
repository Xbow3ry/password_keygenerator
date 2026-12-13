using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Xml.Serialization;

public sealed class Credential {
    public Guid Id { get; set; }
    public string Site { get; set; }
    public string Login { get; set; }
    public string Password { get; set; }
}

sealed class Vault {
    readonly string file;
    static readonly XmlSerializer Serializer = new XmlSerializer(typeof(List<Credential>));

    public Vault(string file) { this.file = file; }

    public List<Credential> Read() {
        byte[] encrypted;
        try { encrypted = File.ReadAllBytes(file); }
        catch (FileNotFoundException) { return new List<Credential>(); }
        catch (DirectoryNotFoundException) { return new List<Credential>(); }

        var data = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        try {
            using (var stream = new MemoryStream(data))
                return (List<Credential>)Serializer.Deserialize(stream);
        } finally { Array.Clear(data, 0, data.Length); }
    }

    public void Save(Credential entry) {
        Change(entries => {
            var index = entries.FindIndex(item => item.Id == entry.Id);
            if (index < 0) entries.Add(entry);
            else entries[index] = entry;
        });
    }

    public void Remove(Guid id) { Change(entries => entries.RemoveAll(item => item.Id == id)); }

    void Change(Action<List<Credential>> update) {
        var folder = Path.GetDirectoryName(file);
        Directory.CreateDirectory(folder);
        using (var mutex = new Mutex(false, "Local\\KlyuchCredentialVault")) {
            try {
                if (!mutex.WaitOne(TimeSpan.FromSeconds(3))) throw new IOException("Хранилище занято.");
            } catch (AbandonedMutexException) { }

            try {
                var entries = Read();
                update(entries);
                byte[] data;
                using (var stream = new MemoryStream()) {
                    Serializer.Serialize(stream, entries);
                    data = stream.ToArray();
                    Array.Clear(stream.GetBuffer(), 0, (int)stream.Length);
                }
                var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    var encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                    File.WriteAllBytes(temp, encrypted);
                    if (File.Exists(file)) File.Replace(temp, file, null);
                    else File.Move(temp, file);
                } finally {
                    Array.Clear(data, 0, data.Length);
                    File.Delete(temp);
                }
            } finally { mutex.ReleaseMutex(); }
        }
    }
}
