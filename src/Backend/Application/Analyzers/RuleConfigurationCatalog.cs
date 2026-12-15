using System.Text.Json;

namespace NetScope.Backend.Application.Analyzers;

/// <summary>
/// Результат валидации и нормализации JSON-конфигурации проектного правила.
/// </summary>
public sealed class RuleConfigurationValidationResult
{
    /// <summary>Признак отсутствия ошибок валидации.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>Нормализованный JSON конфигурации при успешной валидации.</summary>
    public string? CanonicalJson { get; init; }

    /// <summary>Словарь ошибок валидации по ключам параметров.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; init; } = new Dictionary<string, string[]>();

    /// <summary>Создаёт успешный результат валидации с нормализованным JSON.</summary>
    /// <param name="canonicalJson">Каноническое JSON-представление конфигурации.</param>
    public static RuleConfigurationValidationResult Success(string canonicalJson) =>
        new() { CanonicalJson = canonicalJson };

    /// <summary>Создаёт результат с ошибками валидации.</summary>
    /// <param name="errors">Словарь ошибок по ключам параметров.</param>
    public static RuleConfigurationValidationResult Failure(Dictionary<string, string[]> errors) =>
        new() { Errors = errors };
}

/// <summary>
/// Единый реестр схем, ограничений валидации и значений по умолчанию для настраиваемых правил анализа.
/// </summary>
public static class RuleConfigurationCatalog
{
    /// <summary>Максимально допустимое число элементов в строковом массиве параметров.</summary>
    public const int MaxStringArrayItems = 100;

    private abstract record RuleParameterSpec(string Key);

    private sealed record IntParameterSpec(string Key, int DefaultValue, int Min, int Max) : RuleParameterSpec(Key);

    private sealed record BoolParameterSpec(string Key, bool DefaultValue) : RuleParameterSpec(Key);

    private sealed record StringArrayParameterSpec(string Key, IReadOnlyList<string>? DefaultValue = null, int MaxItems = MaxStringArrayItems) : RuleParameterSpec(Key);

    private static readonly Dictionary<string, IReadOnlyList<RuleParameterSpec>> Schemas =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["CSHARP001"] =
            [
                new IntParameterSpec("maxLines", DefaultValue: 800, Min: 50, Max: 10000),
                new BoolParameterSpec("ignoreBlankAndComments", DefaultValue: true),
                new BoolParameterSpec("ignoreGeneratedFiles", DefaultValue: true)
            ],
            ["CSHARP002"] =
            [
                new IntParameterSpec("maxLines", DefaultValue: 90, Min: 10, Max: 2000),
                new BoolParameterSpec("ignoreBlankAndComments", DefaultValue: true)
            ],
            ["CSHARP003"] =
            [
                new BoolParameterSpec("ignoreEventHandlers", DefaultValue: true)
            ],
            ["CSHARP004"] =
            [
                new BoolParameterSpec("onlyInsideAsyncMethods", DefaultValue: true),
                new BoolParameterSpec("allowInMain", DefaultValue: true)
            ],
            ["CSHARP005"] =
            [
                new BoolParameterSpec("allowCommentOnly", DefaultValue: false),
                new StringArrayParameterSpec("ignoredExceptions")
            ],
            ["CSHARP006"] =
            [
                new IntParameterSpec("maxDepth", DefaultValue: 4, Min: 2, Max: 15)
            ],
            ["CSHARP007"] =
            [
                new IntParameterSpec("maxComplexity", DefaultValue: 15, Min: 5, Max: 100)
            ],
            ["CSHARP008"] =
            [
                new IntParameterSpec("maxParameters", DefaultValue: 6, Min: 2, Max: 30),
                new BoolParameterSpec("ignoreConstructors", DefaultValue: false)
            ],
            ["CSHARP009"] =
            [
                new BoolParameterSpec("includeWarnings", DefaultValue: false)
            ],
            ["CSHARP010"] =
            [
                new StringArrayParameterSpec(
                    "enabledDiagnosticIds",
                    DefaultValue: ["CS0161", "CS0162", "CS0168", "CS0219", "CS1998"],
                    MaxItems: 50)
            ],
            ["CSHARP011"] =
            [
                new IntParameterSpec("targetCSharpVersion", DefaultValue: 12, Min: 12, Max: 14)
            ],
            ["CSHARP012"] =
            [
                new IntParameterSpec("maxDependencies", DefaultValue: 7, Min: 3, Max: 30)
            ],
            ["CSHARP013"] =
            [
                new BoolParameterSpec("ignorePrivateMethods", DefaultValue: true),
                new BoolParameterSpec("ignoreInterfaces", DefaultValue: false)
            ],
            ["SEC001"] =
            [
                new StringArrayParameterSpec("additionalPlaceholders"),
                new StringArrayParameterSpec("excludedPaths")
            ],
            ["SEC002"] =
            [
                new StringArrayParameterSpec("additionalPlaceholders"),
                new StringArrayParameterSpec("excludedPaths")
            ],
            ["SEC007"] =
            [
                new BoolParameterSpec("ignoreConstantFileName", DefaultValue: false)
            ],
            ["SEC008"] =
            [
                new StringArrayParameterSpec(
                    "sensitiveKeywords",
                    DefaultValue: ["token", "secret", "key", "password", "salt", "otp", "nonce"])
            ],
            ["SEC009"] =
            [
                new StringArrayParameterSpec(
                    "allowedHosts",
                    DefaultValue: ["localhost", "127.0.0.1", "0.0.0.0", "schemas.microsoft.com", "www.w3.org", "schemas.xmlsoap.org"])
            ],
            ["SQL003"] =
            [
                new BoolParameterSpec("allowTruncate", DefaultValue: false)
            ],
            ["SQL005"] =
            [
                new StringArrayParameterSpec(
                    "methodNames",
                    DefaultValue: ["SaveChanges", "ToList", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Any", "Count", "Find"])
            ],
            ["DB06"] =
            [
                new StringArrayParameterSpec(
                    "ignorePropertyNames",
                    DefaultValue: ["Description", "Content", "Payload", "ErrorMessage", "Configuration", "Message", "Recommendation"])
            ],
            ["DB07"] =
            [
                new BoolParameterSpec("onlyExplicitCascade", DefaultValue: false),
                new StringArrayParameterSpec("ignoreEntities")
            ]
        };

    /// <summary>Проверяет, поддерживает ли правило настраиваемую JSON-конфигурацию.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    public static bool HasConfiguration(string ruleCode) =>
        !string.IsNullOrWhiteSpace(ruleCode) && Schemas.ContainsKey(ruleCode);

    /// <summary>Возвращает целочисленное значение параметра по умолчанию для указанного правила.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    public static int GetDefaultInt(string ruleCode, string key) =>
        GetSpec<IntParameterSpec>(ruleCode, key).DefaultValue;

    /// <summary>Возвращает логическое значение параметра по умолчанию для указанного правила.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    public static bool GetDefaultBool(string ruleCode, string key) =>
        GetSpec<BoolParameterSpec>(ruleCode, key).DefaultValue;

    /// <summary>Возвращает строковый массив по умолчанию для указанного правила.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    public static IReadOnlyList<string> GetDefaultStringArray(string ruleCode, string key) =>
        GetSpec<StringArrayParameterSpec>(ruleCode, key).DefaultValue ?? [];

    private static TSpec GetSpec<TSpec>(string ruleCode, string key)
        where TSpec : RuleParameterSpec
    {
        if (string.IsNullOrWhiteSpace(ruleCode) || !Schemas.TryGetValue(ruleCode, out var specs))
        {
            throw new KeyNotFoundException($"Rule '{ruleCode}' does not have a configuration schema.");
        }

        var spec = specs.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Parameter '{key}' is not defined for rule '{ruleCode}'.");

        if (spec is not TSpec typedSpec)
        {
            throw new InvalidOperationException(
                $"Parameter '{key}' of rule '{ruleCode}' has type '{spec.GetType().Name}', expected '{typeof(TSpec).Name}'.");
        }

        return typedSpec;
    }

    /// <summary>Возвращает JSON-конфигурацию по умолчанию для указанного правила.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    public static JsonElement? GetDefaultConfiguration(string ruleCode)
    {
        if (string.IsNullOrWhiteSpace(ruleCode) || !Schemas.TryGetValue(ruleCode, out var specs))
        {
            return null;
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var spec in specs)
        {
            values[spec.Key] = spec switch
            {
                IntParameterSpec intSpec => intSpec.DefaultValue,
                BoolParameterSpec boolSpec => boolSpec.DefaultValue,
                StringArrayParameterSpec arraySpec => arraySpec.DefaultValue ?? [],
                _ => throw new InvalidOperationException($"Unsupported parameter spec for '{spec.Key}'.")
            };
        }

        return JsonSerializer.SerializeToElement(values);
    }

    /// <summary>Разбирает сохранённую JSON-строку конфигурации правила.</summary>
    /// <param name="savedConfigurationJson">Сериализованный JSON конфигурации.</param>
    public static JsonElement? ParseConfiguration(string? savedConfigurationJson)
    {
        if (string.IsNullOrWhiteSpace(savedConfigurationJson))
        {
            return null;
        }

        using var document = JsonDocument.Parse(savedConfigurationJson);
        return document.RootElement.Clone();
    }

    /// <summary>Вычисляет эффективную конфигурацию правила с подстановкой значений по умолчанию.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="savedConfigurationJson">Сохранённая JSON-конфигурация проекта.</param>
    public static JsonElement? GetEffectiveConfiguration(string ruleCode, string? savedConfigurationJson)
    {
        if (string.IsNullOrWhiteSpace(ruleCode) || !Schemas.TryGetValue(ruleCode, out var specs))
        {
            return null;
        }

        var merged = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var spec in specs)
        {
            merged[spec.Key] = spec switch
            {
                IntParameterSpec intSpec => intSpec.DefaultValue,
                BoolParameterSpec boolSpec => boolSpec.DefaultValue,
                StringArrayParameterSpec arraySpec => arraySpec.DefaultValue ?? [],
                _ => throw new InvalidOperationException($"Unsupported parameter spec for '{spec.Key}'.")
            };
        }

        if (!string.IsNullOrWhiteSpace(savedConfigurationJson))
        {
            try
            {
                using var document = JsonDocument.Parse(savedConfigurationJson);
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var specsByKey = specs.ToDictionary(s => s.Key, StringComparer.Ordinal);
                    foreach (var property in document.RootElement.EnumerateObject())
                    {
                        if (!specsByKey.TryGetValue(property.Name, out var spec))
                        {
                            continue;
                        }

                        switch (spec)
                        {
                            case IntParameterSpec intSpec when property.Value.ValueKind == JsonValueKind.Number &&
                                                               property.Value.TryGetInt32(out var intValue) &&
                                                               intValue >= intSpec.Min &&
                                                               intValue <= intSpec.Max:
                                merged[spec.Key] = intValue;
                                break;

                            case BoolParameterSpec when property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                                merged[spec.Key] = property.Value.GetBoolean();
                                break;

                            case StringArrayParameterSpec arraySpec when property.Value.ValueKind == JsonValueKind.Array:
                                var list = new List<string>();
                                foreach (var element in property.Value.EnumerateArray())
                                {
                                    if (element.ValueKind == JsonValueKind.String)
                                    {
                                        var str = element.GetString()?.Trim();
                                        if (!string.IsNullOrEmpty(str))
                                        {
                                            list.Add(str);
                                        }
                                    }
                                }
                                if (list.Count <= arraySpec.MaxItems)
                                {
                                    merged[spec.Key] = list;
                                }
                                break;
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Некорректные исторические данные безопасно откатываются к значениям по умолчанию.
            }
        }

        return JsonSerializer.SerializeToElement(merged);
    }

    /// <summary>Валидирует и нормализует JSON-конфигурацию правила по его схеме.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="configuration">Входной JSON-объект конфигурации.</param>
    public static RuleConfigurationValidationResult ValidateAndNormalize(string ruleCode, JsonElement configuration)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        void AddError(string key, string message)
        {
            if (!errors.TryGetValue(key, out var list))
            {
                list = [];
                errors[key] = list;
            }
            list.Add(message);
        }

        if (configuration.ValueKind != JsonValueKind.Object)
        {
            AddError("configuration", "Конфигурация правила должна быть JSON-объектом.");
            return RuleConfigurationValidationResult.Failure(ToReadOnly(errors));
        }

        if (string.IsNullOrWhiteSpace(ruleCode) || !Schemas.TryGetValue(ruleCode, out var specs))
        {
            if (configuration.EnumerateObject().Any())
            {
                AddError("configuration", $"Правило '{ruleCode}' не поддерживает настраиваемые параметры конфигурации.");
                return RuleConfigurationValidationResult.Failure(ToReadOnly(errors));
            }

            return RuleConfigurationValidationResult.Success("{}");
        }

        var specsByKey = specs.ToDictionary(s => s.Key, StringComparer.Ordinal);
        var normalized = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var property in configuration.EnumerateObject())
        {
            var errorKey = $"configuration.{property.Name}";
            if (!specsByKey.TryGetValue(property.Name, out var spec))
            {
                AddError(errorKey, $"Неизвестный параметр конфигурации '{property.Name}' для правила '{ruleCode}'.");
                continue;
            }

            switch (spec)
            {
                case IntParameterSpec intSpec:
                    if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out var intVal))
                    {
                        AddError(errorKey, $"Параметр '{property.Name}' должен быть целым числом.");
                        break;
                    }

                    if (intVal < intSpec.Min || intVal > intSpec.Max)
                    {
                        AddError(errorKey, $"Параметр '{property.Name}' должен быть в диапазоне от {intSpec.Min} до {intSpec.Max}.");
                        break;
                    }

                    normalized[spec.Key] = intVal;
                    break;

                case BoolParameterSpec:
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        AddError(errorKey, $"Параметр '{property.Name}' должен иметь логическое значение (true/false).");
                        break;
                    }

                    normalized[spec.Key] = property.Value.GetBoolean();
                    break;

                case StringArrayParameterSpec arraySpec:
                    if (property.Value.ValueKind != JsonValueKind.Array)
                    {
                        AddError(errorKey, $"Параметр '{property.Name}' должен быть массивом строк.");
                        break;
                    }

                    var items = new List<string>();
                    var hasElementError = false;
                    foreach (var item in property.Value.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String)
                        {
                            AddError(errorKey, $"Все элементы '{property.Name}' должны быть строками.");
                            hasElementError = true;
                            break;
                        }

                        var value = item.GetString()?.Trim();
                        if (string.IsNullOrEmpty(value))
                        {
                            AddError(errorKey, $"Параметр '{property.Name}' не должен содержать пустых строк.");
                            hasElementError = true;
                            break;
                        }

                        items.Add(value);
                    }

                    if (!hasElementError)
                    {
                        if (items.Count > arraySpec.MaxItems)
                        {
                            AddError(errorKey, $"Параметр '{property.Name}' не может содержать более {arraySpec.MaxItems} элементов.");
                            break;
                        }

                        normalized[spec.Key] = items;
                    }
                    break;
            }
        }

        if (errors.Count > 0)
        {
            return RuleConfigurationValidationResult.Failure(ToReadOnly(errors));
        }

        return RuleConfigurationValidationResult.Success(JsonSerializer.Serialize(normalized));
    }

    private static Dictionary<string, string[]> ToReadOnly(Dictionary<string, List<string>> source) =>
        source.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal);
}
