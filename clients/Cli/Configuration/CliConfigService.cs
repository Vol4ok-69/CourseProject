using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NetScope.Cli.Api.Http;

namespace NetScope.Cli.Configuration;

internal sealed class CliConfigService
{
    public const string ApiBaseUrlKey = "Api.BaseUrl";
    public const string OutputFormatKey = "Output.Format";

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly Func<string> _pathProvider;

    public CliConfigService()
        : this(ConfigurationPathResolver.GetConfigurationFilePath)
    {
    }

    internal CliConfigService(Func<string> pathProvider)
    {
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));
    }

    public string GetPath() => _pathProvider();

    public static bool TryNormalizeKey(string? key, out string canonicalKey, out string? error)
    {
        if (string.Equals(key?.Trim(), ApiBaseUrlKey, StringComparison.OrdinalIgnoreCase))
        {
            canonicalKey = ApiBaseUrlKey;
            error = null;
            return true;
        }

        if (string.Equals(key?.Trim(), OutputFormatKey, StringComparison.OrdinalIgnoreCase))
        {
            canonicalKey = OutputFormatKey;
            error = null;
            return true;
        }

        canonicalKey = string.Empty;
        error = $"Unknown configuration key '{key}'. Supported keys: {ApiBaseUrlKey}, {OutputFormatKey}.";
        return false;
    }

    public bool TryList(
        out bool fileExists,
        out string? apiBaseUrl,
        out string? outputFormat,
        out string? error)
    {
        apiBaseUrl = null;
        outputFormat = null;
        error = null;

        var path = _pathProvider();
        if (!File.Exists(path))
        {
            fileExists = false;
            return true;
        }

        fileExists = true;
        if (!TryReadJsonObject(path, out var root, out error))
        {
            return false;
        }

        if (!TryGetNestedString(root!, "Api", "BaseUrl", out apiBaseUrl, out error))
        {
            return false;
        }

        if (!TryGetNestedString(root!, "Output", "Format", out outputFormat, out error))
        {
            return false;
        }

        return true;
    }

    public bool TryGet(
        string? key,
        out string canonicalKey,
        out bool fileExists,
        out string? value,
        out string? error)
    {
        value = null;
        fileExists = false;

        if (!TryNormalizeKey(key, out canonicalKey, out error))
        {
            return false;
        }

        if (!TryList(out fileExists, out var apiBaseUrl, out var outputFormat, out error))
        {
            return false;
        }

        if (!fileExists)
        {
            return true;
        }

        value = canonicalKey == ApiBaseUrlKey ? apiBaseUrl : outputFormat;
        return true;
    }

    public bool TrySet(
        string? key,
        string? value,
        out string canonicalKey,
        out string normalizedValue,
        out string? error)
    {
        normalizedValue = string.Empty;

        if (!TryNormalizeKey(key, out canonicalKey, out error))
        {
            return false;
        }

        if (canonicalKey == ApiBaseUrlKey)
        {
            if (!ApiUrlResolver.TryResolve(value, out var resolvedUri, out error))
            {
                return false;
            }

            normalizedValue = resolvedUri!.AbsoluteUri.TrimEnd('/');
        }
        else
        {
            var normalized = value?.Trim().ToLowerInvariant() ?? string.Empty;
            if (normalized is not ("table" or "json"))
            {
                error = "Output.Format должен быть 'table' или 'json'.";
                return false;
            }

            normalizedValue = normalized;
        }

        var path = _pathProvider();
        JsonObject root;

        if (File.Exists(path))
        {
            if (!TryReadJsonObject(path, out var existingRoot, out error))
            {
                return false;
            }

            root = existingRoot!;
        }
        else
        {
            root = new JsonObject();
        }

        var (sectionName, propertyName) = SplitKey(canonicalKey);
        if (!TryGetOrCreateSection(root, sectionName, out var section, out error))
        {
            return false;
        }

        if (!TrySetPropertyCaseInsensitive(section!, sectionName, propertyName, normalizedValue, out error))
        {
            return false;
        }

        return TryWriteJsonObjectAtomic(path, root, out error);
    }

    public bool TryUnset(
        string? key,
        out string canonicalKey,
        out bool fileExists,
        out bool removed,
        out string? error)
    {
        fileExists = false;
        removed = false;

        if (!TryNormalizeKey(key, out canonicalKey, out error))
        {
            return false;
        }

        var path = _pathProvider();
        if (!File.Exists(path))
        {
            return true;
        }

        fileExists = true;
        if (!TryReadJsonObject(path, out var root, out error))
        {
            return false;
        }

        var (sectionName, propertyName) = SplitKey(canonicalKey);
        var sectionKey = FindPropertyKeyCaseInsensitive(root!, sectionName);
        if (sectionKey is null)
        {
            return true;
        }

        if (root![sectionKey] is not JsonObject section)
        {
            error = $"Configuration section '{sectionKey}' must be a JSON object.";
            return false;
        }

        var propKey = FindPropertyKeyCaseInsensitive(section, propertyName);
        if (propKey is null)
        {
            return true;
        }

        if (section[propKey] is not JsonValue existingValue || !existingValue.TryGetValue<string>(out _))
        {
            error = $"Configuration property '{sectionKey}.{propKey}' must be a string value.";
            return false;
        }

        section.Remove(propKey);
        if (section.Count == 0)
        {
            root.Remove(sectionKey);
        }

        removed = true;
        return TryWriteJsonObjectAtomic(path, root, out error);
    }

    private static (string Section, string Property) SplitKey(string canonicalKey)
    {
        return canonicalKey == ApiBaseUrlKey
            ? ("Api", "BaseUrl")
            : ("Output", "Format");
    }

    private static bool TryReadJsonObject(string path, out JsonObject? root, out string? error)
    {
        root = null;
        error = null;

        try
        {
            var json = File.ReadAllText(path, Utf8NoBom);
            var node = JsonNode.Parse(json);
            if (node is not JsonObject obj)
            {
                error = "Configuration file must contain a JSON object.";
                return false;
            }

            root = obj;
            return true;
        }
        catch (JsonException exception)
        {
            error = $"Configuration file contains invalid JSON: {exception.Message}";
            return false;
        }
        catch (IOException exception)
        {
            error = $"Не удалось прочитать конфигурационный файл: {exception.Message}";
            return false;
        }
        catch (UnauthorizedAccessException exception)
        {
            error = $"Нет доступа к конфигурационному файлу: {exception.Message}";
            return false;
        }
    }

    private static bool TryWriteJsonObjectAtomic(string path, JsonObject root, out string? error)
    {
        error = null;
        string? tempPath = null;

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var fileName = Path.GetFileName(path);
            tempPath = Path.Combine(directory ?? ".", $".{fileName}.{Guid.NewGuid():N}.tmp");

            var json = root.ToJsonString(WriteJsonOptions) + Environment.NewLine;
            File.WriteAllText(tempPath, json, Utf8NoBom);
            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (IOException exception)
        {
            error = $"Не удалось записать конфигурационный файл: {exception.Message}";
            CleanupTempFile(tempPath);
            return false;
        }
        catch (UnauthorizedAccessException exception)
        {
            error = $"Нет доступа к конфигурационному файлу: {exception.Message}";
            CleanupTempFile(tempPath);
            return false;
        }
    }

    private static void CleanupTempFile(string? tempPath)
    {
        if (string.IsNullOrWhiteSpace(tempPath))
        {
            return;
        }

        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    private static bool TryGetNestedString(
        JsonObject root,
        string sectionName,
        string propertyName,
        out string? value,
        out string? error)
    {
        value = null;
        error = null;

        var sectionKey = FindPropertyKeyCaseInsensitive(root, sectionName);
        if (sectionKey is null)
        {
            return true;
        }

        if (root[sectionKey] is not JsonObject section)
        {
            error = $"Configuration section '{sectionKey}' must be a JSON object.";
            return false;
        }

        var propKey = FindPropertyKeyCaseInsensitive(section, propertyName);
        if (propKey is null)
        {
            return true;
        }

        if (section[propKey] is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out value))
        {
            error = $"Configuration property '{sectionKey}.{propKey}' must be a string value.";
            return false;
        }

        return true;
    }

    private static bool TryGetOrCreateSection(JsonObject root, string sectionName, out JsonObject? section, out string? error)
    {
        section = null;
        error = null;

        var existingKey = FindPropertyKeyCaseInsensitive(root, sectionName);
        if (existingKey is not null)
        {
            if (root[existingKey] is JsonObject existingSection)
            {
                section = existingSection;
                return true;
            }

            error = $"Configuration section '{existingKey}' must be a JSON object.";
            return false;
        }

        section = new JsonObject();
        root[sectionName] = section;
        return true;
    }

    private static bool TrySetPropertyCaseInsensitive(
        JsonObject obj,
        string sectionName,
        string propertyName,
        string value,
        out string? error)
    {
        error = null;

        var existingKey = FindPropertyKeyCaseInsensitive(obj, propertyName);
        if (existingKey is not null)
        {
            if (obj[existingKey] is not JsonValue existingValue || !existingValue.TryGetValue<string>(out _))
            {
                error = $"Configuration property '{sectionName}.{existingKey}' must be a string value.";
                return false;
            }

            if (existingKey != propertyName)
            {
                obj.Remove(existingKey);
            }
        }

        obj[propertyName] = value;
        return true;
    }

    private static string? FindPropertyKeyCaseInsensitive(JsonObject obj, string name)
    {
        foreach (var pair in obj)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Key;
            }
        }

        return null;
    }
}
