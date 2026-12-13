using System.Runtime.InteropServices;
using System.Text;

namespace HeroicSteamSync;

/// <summary>
/// Copies everything a sync prints into %LOCALAPPDATA%\HeroicSteamSync\last-sync.log, so a run started by
/// double-click can still be read afterwards.
/// </summary>
public sealed partial class ConsoleLog : IDisposable
{
    private readonly StreamWriter _file;
    private readonly TextWriter _out, _err;
    public string Path { get; }

    private ConsoleLog(string path)
    {
        Path = path;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _file = new StreamWriter(path, append: false, new UTF8Encoding(false)) { AutoFlush = true };
        _file.WriteLine($"HeroicSteamSync {typeof(ConsoleLog).Assembly.GetName().Version} - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        _out = Console.Out; _err = Console.Error;
        Console.SetOut(new Tee(_out, _file));
        Console.SetError(new Tee(_err, _file));
    }

    public static ConsoleLog? Start()
    {
        try
        {
            return new ConsoleLog(System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeroicSteamSync", "last-sync.log"));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>True when this program has its console window to itself, i.e. it was started from Explorer.</summary>
    public static bool StartedByDoubleClick()
    {
        if (!OperatingSystem.IsWindows() || Console.IsInputRedirected) return false;
        var ids = new uint[4];
        return GetConsoleProcessList(ids, (uint)ids.Length) == 1;
    }

    public void Dispose()
    {
        Console.SetOut(_out);
        Console.SetError(_err);
        _file.Dispose();
    }

    private sealed class Tee : TextWriter
    {
        private readonly TextWriter _a, _b;
        public Tee(TextWriter a, TextWriter b) { _a = a; _b = b; }
        public override Encoding Encoding => _a.Encoding;
        public override void Write(char value) { _a.Write(value); if (value != '\r') _b.Write(value); }
        public override void Write(string? value) { _a.Write(value); _b.Write(value?.Replace("\r", "")); }
        public override void WriteLine(string? value) { _a.WriteLine(value); _b.WriteLine(value); }
        public override void Flush() { _a.Flush(); _b.Flush(); }
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetConsoleProcessList([Out] uint[] processList, uint count);
}
