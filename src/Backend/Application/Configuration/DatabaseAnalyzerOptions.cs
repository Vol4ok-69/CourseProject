using System.Globalization;
using System.Text.RegularExpressions;

namespace NetScope.Backend.Application.Configuration;

/// <summary>
/// Параметры конфигурации изолированного контейнера анализатора базы данных (ADR-001).
/// </summary>
public sealed partial class DatabaseAnalyzerOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "DatabaseAnalyzer";

    /// <summary>Docker-образ изолированного анализатора БД по умолчанию.</summary>
    public const string DefaultImage = "netscope-database-analyzer:latest";

    /// <summary>Таймаут выполнения контейнера анализатора БД по умолчанию (в секундах).</summary>
    public const int DefaultContainerTimeoutSeconds = 60;

    /// <summary>Лимит оперативной памяти контейнера по умолчанию.</summary>
    public const string DefaultMemoryLimit = "512m";

    /// <summary>Лимит CPU контейнера по умолчанию.</summary>
    public const string DefaultCpuLimit = "1.0";

    /// <summary>Лимит числа процессов (PID) внутри контейнера по умолчанию.</summary>
    public const int DefaultPidsLimit = 64;

    /// <summary>Максимальный размер выходного JSON-файла контейнера по умолчанию (10 МиБ).</summary>
    public const long DefaultMaxOutputFileSizeBytes = 10L * 1024L * 1024L;

    /// <summary>Имя Docker-образа изолированного анализатора БД.</summary>
    public string Image { get; init; } = DefaultImage;

    /// <summary>Таймаут выполнения контейнера в секундах.</summary>
    public int ContainerTimeoutSeconds { get; init; } = DefaultContainerTimeoutSeconds;

    /// <summary>Лимит оперативной памяти Docker-контейнера (например, <c>512m</c>).</summary>
    public string MemoryLimit { get; init; } = DefaultMemoryLimit;

    /// <summary>Лимит ядер CPU Docker-контейнера (например, <c>1.0</c>).</summary>
    public string CpuLimit { get; init; } = DefaultCpuLimit;

    /// <summary>Максимальное количество процессов (PID) в Docker-контейнере.</summary>
    public int PidsLimit { get; init; } = DefaultPidsLimit;

    /// <summary>Максимальный допустимый размер выходного файла контейнера в байтах.</summary>
    public long MaxOutputFileSizeBytes { get; init; } = DefaultMaxOutputFileSizeBytes;

    /// <summary>
    /// Проверяет корректность и нормализует параметры запуска изолированного контейнера анализатора БД.
    /// </summary>
    /// <param name="image">Имя Docker-образа.</param>
    /// <param name="containerTimeoutSeconds">Таймаут выполнения контейнера в секундах (5..600).</param>
    /// <param name="memoryLimit">Лимит памяти в формате Docker (например, <c>512m</c>).</param>
    /// <param name="cpuLimit">Лимит CPU в виде положительного числа (например, <c>1.0</c>).</param>
    /// <param name="pidsLimit">Лимит процессов контейнера (16..1024).</param>
    /// <param name="maxOutputFileSizeBytes">Максимальный размер выходного файла в байтах (1 МиБ..100 МиБ).</param>
    /// <returns>Проверенный и нормализованный экземпляр <see cref="DatabaseAnalyzerOptions"/>.</returns>
    public static DatabaseAnalyzerOptions CreateAndValidate(
        string? image = null,
        int? containerTimeoutSeconds = null,
        string? memoryLimit = null,
        string? cpuLimit = null,
        int? pidsLimit = null,
        long? maxOutputFileSizeBytes = null)
    {
        var resolvedImage = image is null ? DefaultImage : image.Trim();
        if (string.IsNullOrWhiteSpace(resolvedImage))
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'DatabaseAnalyzer:Image' не может быть пустым.");
        }

        var resolvedTimeout = containerTimeoutSeconds ?? DefaultContainerTimeoutSeconds;
        if (resolvedTimeout is < 5 or > 600)
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'DatabaseAnalyzer:ContainerTimeoutSeconds' должен находиться в диапазоне от 5 до 600. " +
                $"Фактическое значение: {resolvedTimeout}.");
        }

        var resolvedMemoryLimit = memoryLimit is null ? DefaultMemoryLimit : memoryLimit.Trim();
        if (!DockerMemoryLimitRegex().IsMatch(resolvedMemoryLimit))
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'DatabaseAnalyzer:MemoryLimit' имеет некорректный формат лимита памяти Docker " +
                $"(ожидается например '512m' или '1g'). Фактическое значение: '{resolvedMemoryLimit}'.");
        }

        var resolvedCpuLimit = cpuLimit is null ? DefaultCpuLimit : cpuLimit.Trim();
        if (!double.TryParse(resolvedCpuLimit, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cpuValue) ||
            cpuValue <= 0 ||
            cpuValue > 128)
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'DatabaseAnalyzer:CpuLimit' должен быть положительным числом в диапазоне (0, 128]. " +
                $"Фактическое значение: '{resolvedCpuLimit}'.");
        }

        var resolvedPidsLimit = pidsLimit ?? DefaultPidsLimit;
        if (resolvedPidsLimit is < 16 or > 1024)
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'DatabaseAnalyzer:PidsLimit' должен находиться в диапазоне от 16 до 1024. " +
                $"Фактическое значение: {resolvedPidsLimit}.");
        }

        const long oneMiB = 1024L * 1024L;
        const long maxOutputLimit = 100L * oneMiB;
        var resolvedMaxOutputSize = maxOutputFileSizeBytes ?? DefaultMaxOutputFileSizeBytes;
        if (resolvedMaxOutputSize < oneMiB || resolvedMaxOutputSize > maxOutputLimit)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'DatabaseAnalyzer:MaxOutputFileSizeBytes' должен находиться в диапазоне от {oneMiB} до {maxOutputLimit}. " +
                $"Фактическое значение: {resolvedMaxOutputSize}.");
        }

        return new DatabaseAnalyzerOptions
        {
            Image = resolvedImage,
            ContainerTimeoutSeconds = resolvedTimeout,
            MemoryLimit = resolvedMemoryLimit,
            CpuLimit = resolvedCpuLimit,
            PidsLimit = resolvedPidsLimit,
            MaxOutputFileSizeBytes = resolvedMaxOutputSize
        };
    }

    [GeneratedRegex("^[1-9][0-9]*[bkmgBKMG]?$", RegexOptions.CultureInvariant)]
    private static partial Regex DockerMemoryLimitRegex();
}
