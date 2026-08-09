using System.Text.Json;

namespace ClockWinUI;

internal sealed class LanguageCatalog
{
    private readonly Dictionary<string, string> values;

    private LanguageCatalog(Dictionary<string, string> values) => this.values = values;

    public string this[string key] => values.TryGetValue(key, out string? value) ? value : key;

    public static LanguageCatalog Load(string languageCode)
    {
        string code = languageCode.Equals("en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
        string path = Path.Combine(AppContext.BaseDirectory, "language", code + ".json");
        try
        {
            string json = File.ReadAllText(path);
            Dictionary<string, string>? content = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (content is not null) return new LanguageCatalog(content);
        }
        catch { }
        return new LanguageCatalog(new Dictionary<string, string> { ["AppName"] = "Big Clock", ["Settings"] = "Settings", ["Save"] = "Save", ["Cancel"] = "Cancel" });
    }
}
