namespace RwmpClient;

/// <summary>The last lines of the log, for the user interface.</summary>
public class LogBuffer
{
    private const int MaxLines = 200;
    private readonly Queue<string> lines = new();

    public string[] Lines
    {
        get
        {
            lock (lines)
                return lines.ToArray();
        }
    }

    public void Add(string line)
    {
        line = $"{DateTime.Now:HH:mm:ss}  {line}";
        Console.WriteLine(line);

        lock (lines)
        {
            lines.Enqueue(line);
            if (lines.Count > MaxLines)
                lines.Dequeue();
        }
    }
}
