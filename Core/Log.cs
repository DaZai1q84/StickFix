using System.Text;

namespace GameSirStickFix.Core;

/// <summary>Simple append-only diagnostic log used while troubleshooting.</summary>
public static class Log
{
    private static readonly object Sync = new();
    public static string FilePath { get; set; } =
        Path.Combine(AppContext.BaseDirectory, "stickfix.log");

    public static bool Enabled { get; set; } = true;

    public static void Write(string message)
    {
        if (!Enabled) return;
        try
        {
            lock (Sync)
            {
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("HH:mm:ss.fff"));
                sb.Append("  ");
                sb.Append(message);
                sb.Append(Environment.NewLine);
                File.AppendAllText(FilePath, sb.ToString());
            }
        }
        catch { }
    }
}
