using System;
using System.IO;

namespace Sts2Crossplay.EchoTest.Steam;

public sealed class SteamAppIdFile : IDisposable
{
    private readonly string? _path;
    private readonly bool _created;

    private SteamAppIdFile(string? path, bool created)
    {
        _path = path;
        _created = created;
    }

    public static SteamAppIdFile FromArgs(string[] args)
    {
        var appId = ReadOption(args, "--appid");
        if (string.IsNullOrWhiteSpace(appId))
        {
            return new SteamAppIdFile(null, created: false);
        }

        var path = Path.Combine(Environment.CurrentDirectory, "steam_appid.txt");
        File.WriteAllText(path, appId.Trim() + Environment.NewLine);
        return new SteamAppIdFile(path, created: true);
    }

    public void Dispose()
    {
        if (!_created || _path is null) return;
        try
        {
            if (File.Exists(_path)) File.Delete(_path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return null;
    }
}
