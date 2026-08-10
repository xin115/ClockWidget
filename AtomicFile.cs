namespace ClockWinUI;

internal static class AtomicFile
{
    internal static void WriteAllLines(string path, IEnumerable<string> lines)
    {
        string directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("The file path must include a directory.", nameof(path));
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (StreamWriter writer = new(stream))
            {
                foreach (string line in lines) writer.WriteLine(line);
                writer.Flush();
                stream.Flush(true);
            }

            File.Move(temporaryPath, path, true);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch { }
        }
    }
}
