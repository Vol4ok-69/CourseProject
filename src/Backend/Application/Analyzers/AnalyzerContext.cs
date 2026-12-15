using System.Text.Json;
using NetScope.Backend.Application.Interfaces;

namespace NetScope.Backend.Application.Analyzers;

/// <summary>
/// Контекст выполнения анализатора для конкретного коммита и репозитория.
/// </summary>
public class AnalyzerContext
{
    /// <summary>
    /// Локальный путь к рабочей директории репозитория.
    /// </summary>
    public string RepositoryPath { get; init; } = null!;

    /// <summary>
    /// Хэш анализируемого коммита.
    /// </summary>
    public string CommitHash { get; init; } = null!;

    /// <summary>
    /// Относительный путь к целевому проекту или решению внутри репозитория.
    /// </summary>
    public string? ProjectPath { get; init; }

    /// <summary>
    /// Имя класса <c>DbContext</c>, используемое при анализе базы данных.
    /// </summary>
    public string? DbContextClassName { get; init; }

    /// <summary>
    /// Идентификатор текущей задачи анализа.
    /// </summary>
    public int? AnalysisId { get; init; }

    /// <summary>
    /// Уникальный токен выполнения для отслеживания владения рабочей директорией.
    /// </summary>
    public Guid? ExecutionToken { get; init; }

    /// <summary>
    /// Активный guard владения рабочей директорией, удерживаемый AnalysisService (TD-003).
    /// </summary>
    public IAnalysisLeaseGuard? LeaseGuard { get; init; }

    /// <summary>
    /// Коды правил, отключённых глобально или в настройках текущего проекта.
    /// </summary>
    public IReadOnlySet<string> DisabledRuleCodes { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Эффективные JSON-конфигурации правил для текущего проекта.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement> RuleConfigurations { get; init; } =
        new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Проверяет, отключено ли указанное правило для проекта.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <returns><c>true</c>, если правило отключено; иначе <c>false</c>.</returns>
    public bool IsRuleDisabled(string ruleCode) =>
        !string.IsNullOrWhiteSpace(ruleCode) && DisabledRuleCodes.Contains(ruleCode);

    /// <summary>Возвращает целочисленный параметр конфигурации правила или значение по умолчанию.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    /// <param name="defaultValue">Значение по умолчанию.</param>
    /// <returns>Значение параметра.</returns>
    public int GetIntSetting(string ruleCode, string key, int defaultValue)
    {
        if (!TryGetProperty(ruleCode, key, out var value))
        {
            return defaultValue;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var result)
            ? result
            : defaultValue;
    }

    /// <summary>Возвращает логический параметр конфигурации правила или значение по умолчанию.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    /// <param name="defaultValue">Значение по умолчанию.</param>
    /// <returns>Значение параметра.</returns>
    public bool GetBoolSetting(string ruleCode, string key, bool defaultValue)
    {
        if (!TryGetProperty(ruleCode, key, out var value))
        {
            return defaultValue;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => defaultValue
        };
    }

    /// <summary>Возвращает строковый массив параметров конфигурации правила.</summary>
    /// <param name="ruleCode">Код правила анализа.</param>
    /// <param name="key">Ключ параметра.</param>
    /// <returns>Список непустых строковых значений.</returns>
    public IReadOnlyList<string> GetStringArraySetting(string ruleCode, string key)
    {
        if (!TryGetProperty(ruleCode, key, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var item = element.GetString()?.Trim();
                if (!string.IsNullOrEmpty(item))
                {
                    result.Add(item);
                }
            }
        }

        return result;
    }

    private bool TryGetProperty(string ruleCode, string key, out JsonElement value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(ruleCode) ||
            string.IsNullOrWhiteSpace(key) ||
            !RuleConfigurations.TryGetValue(ruleCode, out var config) ||
            config.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return config.TryGetProperty(key, out value);
    }
}
