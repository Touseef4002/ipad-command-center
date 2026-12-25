using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CommandCenter;

sealed partial class Settings
{
    public string Origin { get; set; } = Server.Local;
    public string? Device { get; set; }

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iPadCommandCenter");
    static readonly string FileName = Path.Combine(Folder, "settings.json");

    public static Settings Load() => File.Exists(FileName)
        ? JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(FileName)) ?? throw new InvalidDataException()
        : new();

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(FileName + ".new", JsonSerializer.SerializeToUtf8Bytes(this));
        File.Move(FileName + ".new", FileName, true);
    }
}

sealed class Pairing(Settings settings, Action persist, Func<DateTimeOffset> now)
{
    record Challenge(string Key, string Code, DateTimeOffset Deadline);
    Challenge? pending;
    bool accepted;
    DateTimeOffset next;

    public static string Digest(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public (string key, string code)? Begin()
    {
        if (now() < next || pending?.Deadline > now()) return null;
        next = now().AddSeconds(5);
        accepted = false;
        var code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        pending = new(key, code, now().AddSeconds(90));
        return (key, code);
    }

    public void Decide(string key, bool allow)
    {
        if (pending?.Key != key) return;
        if (!allow) pending = null;
        accepted = allow;
    }

    public string? Claim(string key)
    {
        if (pending?.Key != key || pending.Deadline <= now()) return null;
        if (!accepted) return "";
        pending = null;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var previous = (settings.Device,settings.Sources,settings.Preview,settings.AllowWallpaper,settings.KeyboardApp,settings.FollowApps,settings.Switcher,settings.Activity);
        settings.Device = Digest(token);
        settings.Sources = [];
        settings.Preview = false;
        settings.AllowWallpaper = false;
        settings.FollowApps = [];
        settings.KeyboardApp = null;
        settings.Switcher = null;
        settings.Activity = new();
        try { persist(); }
        catch
        {
            (settings.Device,settings.Sources,settings.Preview,settings.AllowWallpaper,settings.KeyboardApp,settings.FollowApps,settings.Switcher,settings.Activity) = previous;
            throw;
        }
        return token;
    }

    public void Cancel() => pending = null;
}
