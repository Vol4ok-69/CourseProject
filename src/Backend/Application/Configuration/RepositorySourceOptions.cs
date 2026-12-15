namespace NetScope.Backend.Application.Configuration;

/// <summary>
/// Параметры конфигурации загрузки и распаковки архивов исходного кода репозиториев.
/// </summary>
public sealed class RepositorySourceOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "RepositorySource";

    /// <summary>1 МиБ в байтах.</summary>
    public const long OneMiB = 1024L * 1024L;

    /// <summary>1 ГиБ в байтах.</summary>
    public const long OneGiB = 1024L * 1024L * 1024L;

    /// <summary>Максимальный размер скачиваемого архива по умолчанию (50 МиБ).</summary>
    public const long DefaultMaxArchiveSizeBytes = 50L * OneMiB;

    /// <summary>Максимальный размер одного распаковываемого файла по умолчанию (50 МиБ).</summary>
    public const long DefaultMaxSingleFileSizeBytes = 50L * OneMiB;

    /// <summary>Максимальный суммарный размер распакованных файлов по умолчанию (250 МиБ).</summary>
    public const long DefaultMaxTotalExtractedSizeBytes = 250L * OneMiB;

    /// <summary>Максимальное количество файлов в распакованном архиве по умолчанию.</summary>
    public const int DefaultMaxFileCount = 10_000;

    /// <summary>Максимальный размер скачиваемого архива (в байтах).</summary>
    public long MaxArchiveSizeBytes { get; init; } = DefaultMaxArchiveSizeBytes;

    /// <summary>Максимальный размер одного распаковываемого файла (в байтах).</summary>
    public long MaxSingleFileSizeBytes { get; init; } = DefaultMaxSingleFileSizeBytes;

    /// <summary>Максимальный суммарный размер распакованных файлов (в байтах).</summary>
    public long MaxTotalExtractedSizeBytes { get; init; } = DefaultMaxTotalExtractedSizeBytes;

    /// <summary>Максимальное количество файлов в распакованном архиве.</summary>
    public int MaxFileCount { get; init; } = DefaultMaxFileCount;

    /// <summary>Необязательный путь к базовому каталогу временного хранения исходников анализа.</summary>
    public string? StoragePath { get; init; }

    /// <summary>
    /// Проверяет корректность и нормализует параметры загрузки и распаковки архивов.
    /// </summary>
    /// <param name="maxArchiveSizeBytes">Максимальный размер архива в байтах (1 МиБ..2 ГиБ).</param>
    /// <param name="maxSingleFileSizeBytes">Максимальный размер одного файла в байтах (1 МиБ..1 ГиБ).</param>
    /// <param name="maxTotalExtractedSizeBytes">Максимальный суммарный размер распакованных файлов в байтах (от MaxSingleFileSizeBytes до 5 ГиБ).</param>
    /// <param name="maxFileCount">Максимальное количество файлов в архиве (100..500000).</param>
    /// <param name="storagePath">Путь к каталогу временного хранения либо <c>null</c>.</param>
    /// <returns>Проверенный и нормализованный экземпляр <see cref="RepositorySourceOptions"/>.</returns>
    public static RepositorySourceOptions CreateAndValidate(
        long? maxArchiveSizeBytes = null,
        long? maxSingleFileSizeBytes = null,
        long? maxTotalExtractedSizeBytes = null,
        int? maxFileCount = null,
        string? storagePath = null)
    {
        var resolvedMaxArchiveSize = ValidateRange(
            maxArchiveSizeBytes,
            DefaultMaxArchiveSizeBytes,
            OneMiB,
            2L * OneGiB,
            "RepositorySource:MaxArchiveSizeBytes");

        var resolvedMaxSingleFileSize = ValidateRange(
            maxSingleFileSizeBytes,
            DefaultMaxSingleFileSizeBytes,
            OneMiB,
            OneGiB,
            "RepositorySource:MaxSingleFileSizeBytes");

        var resolvedMaxTotalExtractedSize = ValidateRange(
            maxTotalExtractedSizeBytes,
            DefaultMaxTotalExtractedSizeBytes,
            resolvedMaxSingleFileSize,
            5L * OneGiB,
            "RepositorySource:MaxTotalExtractedSizeBytes");

        var resolvedMaxFileCount = maxFileCount ?? DefaultMaxFileCount;
        if (resolvedMaxFileCount is < 100 or > 500_000)
        {
            throw new InvalidOperationException(
                "Параметр конфигурации 'RepositorySource:MaxFileCount' должен находиться в диапазоне от 100 до 500000. " +
                $"Фактическое значение: {resolvedMaxFileCount}.");
        }

        var normalizedStoragePath = string.IsNullOrWhiteSpace(storagePath)
            ? null
            : storagePath.Trim();

        return new RepositorySourceOptions
        {
            MaxArchiveSizeBytes = resolvedMaxArchiveSize,
            MaxSingleFileSizeBytes = resolvedMaxSingleFileSize,
            MaxTotalExtractedSizeBytes = resolvedMaxTotalExtractedSize,
            MaxFileCount = resolvedMaxFileCount,
            StoragePath = normalizedStoragePath
        };
    }

    private static long ValidateRange(long? value, long defaultValue, long min, long max, string key)
    {
        var resolved = value ?? defaultValue;
        if (resolved < min || resolved > max)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации '{key}' должен находиться в диапазоне от {min} до {max}. " +
                $"Фактическое значение: {resolved}.");
        }

        return resolved;
    }
}
