using System.Globalization;
using System.Text;

namespace CarreraTimer.TrackLogger;

/// <summary>Writes timestamped lines to the console and a log file.</summary>
internal sealed class EventLog : IDisposable
{
    private readonly Lock _lock = new();
    private readonly StreamWriter _file;

    public EventLog(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            AutoFlush = true,
        };
    }

    public void Write(string kind, string text, byte[]? frame = null)
    {
        var time = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var line = $"{time}  {kind,-8} {text}";
        lock (_lock)
        {
            Console.WriteLine(line);
            _file.WriteLine(frame is null ? line : $"{line}  | raw {Printable(frame)}");
        }
    }

    public void Dispose() => _file.Dispose();

    private static string Printable(byte[] frame)
    {
        var text = new StringBuilder();
        foreach (var b in frame)
            text.Append(b is > 0x20 and < 0x7F ? ((char)b).ToString() : $"\\x{b:X2}");
        return text.ToString();
    }
}
