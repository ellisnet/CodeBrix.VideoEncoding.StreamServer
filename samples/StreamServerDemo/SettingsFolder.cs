using System;
using System.IO;
using System.Security.Cryptography;
using CodeBrix.VideoEncoding.StreamServer;

namespace StreamServerDemo;

/// <summary>The settings file of the stream server.</summary>
internal static class SettingsFolder
{
    private const string PasswordPlace = "{new-password}";

    /// <summary>Reads the file. When there is none, makes one with a password that nobody else has.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="newPassword">The password of a new file, to be shown once; otherwise null.</param>
    public static StreamServerOptions LoadOrCreate(string path, out string newPassword)
    {
        newPassword = null;
        if (!File.Exists(path))
        {
            newPassword = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 20);
            string example = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "streamserver.example.yml"));
            FileStreamOptions options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };

            // There is a password in it.
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using StreamWriter writer = new StreamWriter(path, options);
            writer.Write(example.Replace(PasswordPlace, newPassword, StringComparison.Ordinal));
        }

        return StreamServerOptions.Load(path);
    }
}
