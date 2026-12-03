namespace Mux.Core.Settings
{
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// JSON options and helpers shared by the configuration stores. Reads are case-insensitive and accept comments and
    /// trailing commas (hand edits); writes are indented.
    /// </summary>
    internal static class ConfigJson
    {
        public static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public static string Serialize<T>(T value)
        {
            return JsonSerializer.Serialize(value, WriteOptions);
        }

        public static T? Deserialize<T>(string json)
        {
            return JsonSerializer.Deserialize<T>(json, ReadOptions);
        }

        // Reads and deserializes a file, returning null when it is missing or blank. Parse errors propagate.
        public static T? ReadFile<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            string json = AtomicFile.ReadAllTextShared(path);
            return string.IsNullOrWhiteSpace(json) ? null : Deserialize<T>(json);
        }

        public static async Task<T?> ReadFileAsync<T>(string path, CancellationToken token) where T : class
        {
            if (!File.Exists(path)) return null;
            string json = await AtomicFile.ReadAllTextSharedAsync(path, token).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(json) ? null : Deserialize<T>(json);
        }

        public static void WriteFile<T>(string path, T value)
        {
            AtomicFile.WriteAllText(path, Serialize(value));
        }

        public static Task WriteFileAsync<T>(string path, T value, CancellationToken token)
        {
            return AtomicFile.WriteAllTextAsync(path, Serialize(value), token);
        }
    }
}
