using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Infrastructure.GitHub.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace NetScope.Backend.Infrastructure.GitHub;

public class RepositorySourceService : IRepositorySourceService
{
    public const long MaxArchiveSizeBytes = 50 * 1024 * 1024; // 50 МиБ (52 428 800 байт)
    public const long MaxSingleFileSizeBytes = 50 * 1024 * 1024; // 50 МиБ (52 428 800 байт)
    public const long MaxTotalExtractedSizeBytes = 250 * 1024 * 1024; // 250 МиБ (262 144 000 байт)
    public const int MaxFileCount = 10_000;

    private readonly HttpClient _httpClient;
    private readonly string _baseStoragePath;
    private readonly IAnalysisLeaseGuardProvider? _leaseGuardProvider;
    private readonly ILogger<RepositorySourceService>? _logger;
    private readonly RepositorySourceOptions _options;

    [ActivatorUtilitiesConstructor]
    public RepositorySourceService(
        HttpClient httpClient,
        IConfiguration? configuration = null,
        IAnalysisLeaseGuardProvider? leaseGuardProvider = null,
        ILogger<RepositorySourceService>? logger = null,
        RepositorySourceOptions? options = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _leaseGuardProvider = leaseGuardProvider;
        _logger = logger;
        _options = options ?? new RepositorySourceOptions();

        var configuredPath = !string.IsNullOrWhiteSpace(_options.StoragePath)
            ? _options.StoragePath
            : configuration?["Storage:AnalysisPath"];
        _baseStoragePath = !string.IsNullOrWhiteSpace(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.Combine(Path.GetTempPath(), "CourseProject", "analyses");
    }

    public RepositorySourceService(HttpClient httpClient)
        : this(httpClient, null, null, null, null)
    {
    }

    private static readonly HashSet<string> ExcludedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        ".idea",
        "bin",
        "obj",
        "TestResults",
        "node_modules",
        ".gradle",
        "build"
    };

    private static readonly HashSet<string> WindowsReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "COM\u00B9", "COM\u00B2", "COM\u00B3",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
    };

    private static readonly System.Buffers.SearchValues<char> InvalidWindowsSegmentChars =
        System.Buffers.SearchValues.Create(['<', '>', ':', '"', '|', '?', '*']);

    private readonly record struct ValidatedArchiveEntry(
        ZipArchiveEntry Entry,
        string[] OriginalSegments,
        string[] CanonicalSegments,
        bool IsDirectory);

    private readonly record struct ExtractionPlanItem(
        ZipArchiveEntry Entry,
        string[] OriginalSegments,
        string[] CanonicalSegments,
        bool IsDirectory,
        string OriginalRelativePath,
        string CanonicalRelativePath);

    private static readonly System.Globalization.NumberFormatInfo SpaceGroupedNumberFormat = new()
    {
        NumberGroupSeparator = " ",
        NumberDecimalDigits = 0
    };

    private static string FormatByteLimit(long bytes) =>
        bytes % (1024L * 1024L) == 0
            ? $"{bytes / (1024L * 1024L)} МиБ"
            : $"{bytes} байт";

    private static string FormatCount(int count) =>
        count.ToString("N0", SpaceGroupedNumberFormat);

    private string GetExecutionDirectory(int analysisId, Guid executionToken)
    {
        return Path.Combine(_baseStoragePath, analysisId.ToString(), executionToken.ToString("D"));
    }

    private static async Task EnsureWorkspaceOwnershipAsync(
        IAnalysisLeaseGuard guard,
        int analysisId,
        Guid executionToken,
        CancellationToken cancellationToken,
        ILogger? logger = null,
        string stage = "операции с workspace")
    {
        if (!guard.IsAcquired ||
            guard.AnalysisId != analysisId ||
            guard.ExecutionToken != executionToken)
        {
            logger?.LogWarning(
                "Отказ проверки владения workspace для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) на шаге '{Stage}': несоответствие guard (IsAcquired={IsAcquired}).",
                analysisId,
                executionToken,
                stage,
                guard.IsAcquired);
            throw new InvalidOperationException(
                "Выполнение операции отклонено: владение рабочим пространством не подтверждено.");
        }

        var isOwner = await guard.ValidateOwnershipAsync(
            [(int)Domain.Enums.AnalysisStatus.Running],
            cancellationToken);

        if (!isOwner)
        {
            logger?.LogWarning(
                "Отказ ValidateOwnershipAsync для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) на шаге '{Stage}'.",
                analysisId,
                executionToken,
                stage);
            throw new InvalidOperationException(
                "Выполнение операции отклонено: владение рабочим пространством не подтверждено.");
        }
    }

    private static async Task EnsureWorkspaceCleanupOwnershipAsync(
        IAnalysisLeaseGuard guard,
        int analysisId,
        Guid executionToken,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        if (!guard.IsAcquired ||
            guard.AnalysisId != analysisId ||
            guard.ExecutionToken != executionToken)
        {
            logger?.LogWarning(
                "Отказ проверки владения при очистке workspace для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): несоответствие guard (IsAcquired={IsAcquired}).",
                analysisId,
                executionToken,
                guard.IsAcquired);
            throw new InvalidOperationException(
                "Удаление рабочего пространства отклонено: владение не подтверждено.");
        }

        var isOwner = await guard.ValidateOwnershipAsync(
            [
                (int)Domain.Enums.AnalysisStatus.Running,
                (int)Domain.Enums.AnalysisStatus.Completed,
                (int)Domain.Enums.AnalysisStatus.Failed
            ],
            cancellationToken);

        if (!isOwner)
        {
            logger?.LogWarning(
                "Отказ ValidateOwnershipAsync при очистке workspace для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                analysisId,
                executionToken);
            throw new InvalidOperationException(
                "Удаление рабочего пространства отклонено: владение не подтверждено.");
        }
    }

    public Task<string> DownloadAndExtractAsync(
        string repositoryUrl,
        string commitHash,
        int analysisId,
        Guid executionToken,
        string personalAccessToken,
        CancellationToken cancellationToken = default)
    {
        return DownloadAndExtractAsync(
            repositoryUrl,
            commitHash,
            analysisId,
            executionToken,
            personalAccessToken,
            guard: null!,
            cancellationToken);
    }

    public async Task<string> DownloadAndExtractAsync(
        string repositoryUrl,
        string commitHash,
        int analysisId,
        Guid executionToken,
        string personalAccessToken,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repositoryUrl))
            throw new ArgumentException("Не указан URL репозитория.", nameof(repositoryUrl));

        if (string.IsNullOrWhiteSpace(commitHash))
            throw new ArgumentException("Не указан хэш коммита.", nameof(commitHash));

        if (string.IsNullOrWhiteSpace(personalAccessToken))
            throw new ArgumentException("Не указан персональный токен доступа GitHub (PAT).", nameof(personalAccessToken));

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);

        if (executionToken == Guid.Empty)
            throw new ArgumentException("Не указан токен выполнения анализа.", nameof(executionToken));

        if (guard is null)
        {
            throw new InvalidOperationException(
                "Файловая операция рабочего пространства отклонена: отсутствует действующий IAnalysisLeaseGuard.");
        }

        await EnsureWorkspaceOwnershipAsync(
            guard,
            analysisId,
            executionToken,
            cancellationToken,
            _logger,
            "до скачивания");

        var repository = GitHubRepositoryReference.Parse(repositoryUrl);

        var executionDirectory = GetExecutionDirectory(analysisId, executionToken);
        var repositoryPath = Path.Combine(executionDirectory, "repository");
        var tempZipPath = Path.Combine(executionDirectory, "archive.zip");

        // Проверяем владение непосредственно перед первым обращением к workspace.
        await EnsureWorkspaceOwnershipAsync(
            guard,
            analysisId,
            executionToken,
            cancellationToken,
            _logger,
            "до скачивания (перед созданием каталога)");
        Directory.CreateDirectory(repositoryPath);

        try
        {
            var archiveUrl = $"repos/{repository.Owner}/{repository.Name}/zipball/{commitHash}";

            _logger?.LogInformation(
                "Начало скачивания архива GitHub для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}, CommitHash: {CommitHash}).",
                analysisId,
                executionToken,
                commitHash);

            var downloadStopwatch = Stopwatch.StartNew();

            using var request = new HttpRequestMessage(HttpMethod.Get, archiveUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", personalAccessToken);

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new GitHubIntegrationException(
                    GitHubErrorKind.ServiceUnavailable,
                    "Сервис GitHub недоступен или превышено время ожидания ответа при загрузке архива.",
                    ex);
            }

            long totalDownloaded = 0;
            int statusCode;

            using (response)
            {
                statusCode = (int)response.StatusCode;
                if (!response.IsSuccessStatusCode)
                {
                    await HandleArchiveErrorResponseAsync(response, cancellationToken);
                }

                if (response.Content.Headers.ContentLength.HasValue &&
                    response.Content.Headers.ContentLength.Value > _options.MaxArchiveSizeBytes)
                {
                    throw new ArchiveLimitExceededException(
                        $"Размер архива превышает допустимый лимит {FormatByteLimit(_options.MaxArchiveSizeBytes)}.");
                }

                // Потоковое скачивание с ограничением размера входного архива.
                await using (var networkStream = await response.Content.ReadAsStreamAsync(cancellationToken))
                {
                    await EnsureWorkspaceOwnershipAsync(
                        guard, analysisId, executionToken, cancellationToken, _logger, "во время скачивания");

                    await using var tempFileStream = new FileStream(
                        tempZipPath,
                        FileMode.Create,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        81920,
                        useAsync: true);

                    var downloadBuffer = new byte[81920];
                    int read;

                    while ((read = await networkStream.ReadAsync(
                        downloadBuffer.AsMemory(0, downloadBuffer.Length),
                        cancellationToken)) > 0)
                    {
                        totalDownloaded += read;
                        if (totalDownloaded > _options.MaxArchiveSizeBytes)
                        {
                            throw new ArchiveLimitExceededException(
                                $"Размер архива превышает допустимый лимит {FormatByteLimit(_options.MaxArchiveSizeBytes)}.");
                        }

                        await EnsureWorkspaceOwnershipAsync(
                            guard, analysisId, executionToken, cancellationToken, _logger, "во время скачивания");

                        await tempFileStream.WriteAsync(
                            downloadBuffer.AsMemory(0, read),
                            cancellationToken);
                    }
                }
            }

            downloadStopwatch.Stop();
            _logger?.LogInformation(
                "Скачивание архива GitHub для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) завершено за {ElapsedMs} мс (HTTP {StatusCode}, размер {ArchiveBytes} байт).",
                analysisId,
                executionToken,
                downloadStopwatch.ElapsedMilliseconds,
                statusCode,
                totalDownloaded);

            // Открываем архив и распаковываем его только пока guard подтверждает владение.
            await EnsureWorkspaceOwnershipAsync(
                guard, analysisId, executionToken, cancellationToken, _logger, "до распаковки");

            _logger?.LogInformation(
                "Начало распаковки архива для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                analysisId,
                executionToken);

            var extractStopwatch = Stopwatch.StartNew();
            int extractedFilesCount;

            await using (var zipFileStream = new FileStream(
                tempZipPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true))
            {
                extractedFilesCount = await ExtractArchiveInternalCoreAsync(
                    zipFileStream,
                    repositoryPath,
                    () => EnsureWorkspaceOwnershipAsync(
                        guard, analysisId, executionToken, cancellationToken, _logger, "во время распаковки"),
                    _options,
                    cancellationToken);
            }

            extractStopwatch.Stop();
            _logger?.LogInformation(
                "Распаковка архива для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) завершена за {ElapsedMs} мс (файлов: {ExtractedFileCount}).",
                analysisId,
                executionToken,
                extractStopwatch.ElapsedMilliseconds,
                extractedFilesCount);

            return repositoryPath;
        }
        catch (Exception ex)
        {
            try
            {
                if (guard != null && guard.IsAcquired)
                {
                    var isStillOwner = await guard.ValidateOwnershipAsync(
                        [(int)Domain.Enums.AnalysisStatus.Running],
                        CancellationToken.None);

                    if (isStillOwner)
                    {
                        await CleanupAsync(analysisId, executionToken, guard, CancellationToken.None);
                    }
                    else
                    {
                        _logger?.LogWarning(
                            "Отказ ValidateOwnershipAsync при очистке после сбоя скачивания/распаковки для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                            analysisId,
                            executionToken);
                    }
                }
            }
            catch (Exception cleanupEx)
            {
                _logger?.LogError(cleanupEx,
                    "Ошибка при токенизированной очистке каталога анализа {AnalysisId} (токен {ExecutionToken}) после сбоя загрузки архива.",
                    analysisId, executionToken);
                ex.Data["CleanupException"] = cleanupEx.Message;
            }
            throw;
        }
        finally
        {
            try
            {
                // При потере владения ZIP оставляем cleaner'у. Даже File.Exists
                // не вызывается до подтверждения владения.
                await EnsureWorkspaceOwnershipAsync(
                    guard,
                    analysisId,
                    executionToken,
                    CancellationToken.None);

                if (File.Exists(tempZipPath))
                {
                    await EnsureWorkspaceOwnershipAsync(
                        guard,
                        analysisId,
                        executionToken,
                        CancellationToken.None);

                    File.Delete(tempZipPath);
                }
            }
            catch (Exception cleanupEx)
            {
                _logger?.LogDebug(
                    cleanupEx,
                    "Временный архив {TempZipPath} оставлен для последующей очистки: владение workspace не подтверждено.",
                    tempZipPath);
            }
        }
    }

    public Task<string> DownloadAndExtractAsync(
        string repositoryUrl,
        string commitHash,
        int analysisId,
        string personalAccessToken,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Файловая операция рабочего пространства запрещена без действующего IAnalysisLeaseGuard.");
    }

    public Task<string> DownloadAndExtractAsync(
        string repositoryUrl,
        string commitHash,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Файловая операция рабочего пространства запрещена без действующего IAnalysisLeaseGuard.");
    }

    /// <summary>
    /// Распаковывает архив из потока с проверкой ограничений размера и квот безопасности.
    /// </summary>
    public Task ExtractArchiveAsync(
        Stream archiveStream,
        string destinationRepositoryPath,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Файловая операция рабочего пространства запрещена без действующего IAnalysisLeaseGuard.");
    }

    public Task ExtractArchiveAsync(
        Stream archiveStream,
        string destinationRepositoryPath,
        int analysisId,
        Guid executionToken,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Файловая операция рабочего пространства запрещена без действующего IAnalysisLeaseGuard.");
    }

    internal static Task ExtractArchiveInternalAsync(
        Stream archiveStream,
        string repositoryPath,
        CancellationToken cancellationToken)
    {
        return ExtractArchiveInternalCoreAsync(
            archiveStream,
            repositoryPath,
            ensureOwnership: null,
            options: null,
            cancellationToken);
    }

    private static async Task<int> ExtractArchiveInternalCoreAsync(
        Stream archiveStream,
        string repositoryPath,
        Func<Task>? ensureOwnership,
        RepositorySourceOptions? options,
        CancellationToken cancellationToken)
    {
        var resolvedOptions = options ?? new RepositorySourceOptions();
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);

        var validatedEntries = new List<ValidatedArchiveEntry>();

        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (ensureOwnership is not null)
                await ensureOwnership();

            var rawName = entry.FullName;
            ValidateRawArchivePath(rawName);

            // Unix S_IFLNK = 0xA000. Символические ссылки проходят проверку имени, но не извлекаются
            // и не участвуют в определении общего корневого каталога.
            var isSymlink = (entry.ExternalAttributes >> 16 & 0xF000) == 0xA000;
            var rawSegments = rawName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var endsWithDotSegment = rawSegments.Length > 0 && rawSegments[^1] == ".";
            var isDirectory = rawName.EndsWith('/') || rawName.EndsWith('\\') || endsWithDotSegment;

            var originalSegments = rawSegments.Where(segment => segment != ".").ToArray();

            if (originalSegments.Length == 0)
                continue;

            ValidateNormalizedSegments(originalSegments);
            var canonicalSegments = NormalizeSegmentsToNfc(originalSegments);

            if (isSymlink)
                continue;

            // Исключённые каталоги не участвуют в определении общего корневого каталога и не извлекаются.
            if (ShouldExclude(string.Join(Path.DirectorySeparatorChar, originalSegments)))
                continue;

            validatedEntries.Add(new ValidatedArchiveEntry(
                entry,
                originalSegments,
                canonicalSegments,
                isDirectory));
        }

        var stripFirstSegment = HasSingleRootDirectory(validatedEntries);
        var extractionPlan = BuildExtractionPlan(validatedEntries, stripFirstSegment);

        ValidateNoPathCollisions(extractionPlan);

        var fileCount = 0;
        long totalExtractedBytes = 0;
        var copyBuffer = new byte[81920];

        foreach (var item in extractionPlan)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (ensureOwnership is not null)
                await ensureOwnership();

            var destinationPath = GetSafeDestinationPath(repositoryPath, item.OriginalRelativePath);

            if (item.IsDirectory)
            {
                if (ensureOwnership is not null)
                    await ensureOwnership();

                Directory.CreateDirectory(destinationPath);
                continue;
            }

            fileCount++;
            if (fileCount > resolvedOptions.MaxFileCount)
            {
                throw new ArchiveLimitExceededException(
                    $"Количество файлов в архиве превышает лимит {FormatCount(resolvedOptions.MaxFileCount)}.");
            }

            var destinationDirectory = Path.GetDirectoryName(destinationPath);
            if (destinationDirectory is not null)
            {
                if (ensureOwnership is not null)
                    await ensureOwnership();

                Directory.CreateDirectory(destinationDirectory);
            }

            await using var entryStream = item.Entry.Open();

            if (ensureOwnership is not null)
                await ensureOwnership();

            await using var destinationStream = new FileStream(
                destinationPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true);

            long entryBytes = 0;
            int read;

            while ((read = await entryStream.ReadAsync(
                copyBuffer.AsMemory(0, copyBuffer.Length),
                cancellationToken)) > 0)
            {
                entryBytes += read;
                totalExtractedBytes += read;

                if (entryBytes > resolvedOptions.MaxSingleFileSizeBytes)
                {
                    throw new ArchiveLimitExceededException(
                        $"Размер одного извлечённого файла превышает лимит {FormatByteLimit(resolvedOptions.MaxSingleFileSizeBytes)}.");
                }

                if (totalExtractedBytes > resolvedOptions.MaxTotalExtractedSizeBytes)
                {
                    throw new ArchiveLimitExceededException(
                        $"Суммарный объём извлечённых файлов превышает лимит {FormatByteLimit(resolvedOptions.MaxTotalExtractedSizeBytes)}.");
                }

                if (ensureOwnership is not null)
                    await ensureOwnership();

                await destinationStream.WriteAsync(
                    copyBuffer.AsMemory(0, read),
                    cancellationToken);
            }
        }

        return fileCount;
    }

    public async Task CleanupAsync(
        int analysisId,
        Guid executionToken,
        IAnalysisLeaseGuard activeGuard,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);

        if (executionToken == Guid.Empty)
            throw new ArgumentException("Не указан токен выполнения анализа.", nameof(executionToken));

        ArgumentNullException.ThrowIfNull(activeGuard);

        if (activeGuard.AnalysisId != analysisId || activeGuard.ExecutionToken != executionToken)
        {
            throw new ArgumentException(
                $"Указанный activeGuard ({activeGuard.AnalysisId}, {activeGuard.ExecutionToken}) не соответствует параметрам анализа ({analysisId}, {executionToken}).",
                nameof(activeGuard));
        }

        var fullBaseDir = Path.GetFullPath(_baseStoragePath);
        var fullTargetDir = Path.GetFullPath(GetExecutionDirectory(analysisId, executionToken));
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var basePrefix = fullBaseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        if (!fullTargetDir.StartsWith(basePrefix, comparison))
        {
            throw new InvalidOperationException(
                $"Целевой каталог {fullTargetDir} выходит за границы разрешённого хранилища {fullBaseDir}.");
        }

        var fullAnalysisParent = Path.GetFullPath(Path.Combine(fullBaseDir, analysisId.ToString()));
        if (fullTargetDir.Equals(fullBaseDir, comparison) ||
            fullTargetDir.Equals(fullAnalysisParent, comparison))
        {
            throw new InvalidOperationException(
                $"Целевой каталог {fullTargetDir} не является изолированным каталогом конкретного исполнения.");
        }

        await EnsureWorkspaceCleanupOwnershipAsync(
            activeGuard, analysisId, executionToken, cancellationToken, _logger);

        if (!Directory.Exists(fullTargetDir))
            return;

        await EnsureWorkspaceCleanupOwnershipAsync(
            activeGuard, analysisId, executionToken, cancellationToken, _logger);

        var targetDirectoryInfo = new DirectoryInfo(fullTargetDir);
        if (targetDirectoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return;

        await EnsureWorkspaceCleanupOwnershipAsync(
            activeGuard, analysisId, executionToken, cancellationToken, _logger);
        Directory.Delete(fullTargetDir, recursive: true);

        // Пустой каталог анализа удаляется только после отдельных проверок перед
        // Exists, перечислением и Delete. Потеря guard не поглощается.
        await EnsureWorkspaceCleanupOwnershipAsync(
            activeGuard, analysisId, executionToken, CancellationToken.None, _logger);

        if (Directory.Exists(fullAnalysisParent))
        {
            await EnsureWorkspaceCleanupOwnershipAsync(
                activeGuard, analysisId, executionToken, CancellationToken.None, _logger);

            var hasEntries = Directory.EnumerateFileSystemEntries(fullAnalysisParent).Any();
            if (!hasEntries)
            {
                await EnsureWorkspaceCleanupOwnershipAsync(
                    activeGuard, analysisId, executionToken, CancellationToken.None, _logger);
                Directory.Delete(fullAnalysisParent, recursive: false);
            }
        }

        var containerExchangeDir = Path.Combine(
            Path.GetTempPath(),
            "netscope-database-analyzer",
            $"{analysisId}_{executionToken:N}");

        await EnsureWorkspaceCleanupOwnershipAsync(
            activeGuard, analysisId, executionToken, CancellationToken.None);

        if (Directory.Exists(containerExchangeDir))
        {
            await EnsureWorkspaceCleanupOwnershipAsync(
                activeGuard, analysisId, executionToken, CancellationToken.None);

            var containerDirectoryInfo = new DirectoryInfo(containerExchangeDir);
            if (!containerDirectoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                await EnsureWorkspaceCleanupOwnershipAsync(
                    activeGuard, analysisId, executionToken, CancellationToken.None);
                Directory.Delete(containerExchangeDir, recursive: true);
            }
        }
    }

    public async Task CleanupAsync(int analysisId, Guid executionToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);

        if (executionToken == Guid.Empty)
        {
            throw new ArgumentException("Не указан токен выполнения анализа.", nameof(executionToken));
        }

        if (_leaseGuardProvider == null)
        {
            throw new InvalidOperationException(
                $"Безопасное удаление рабочего каталога анализа {analysisId} (токен {executionToken}) невозможно: не настроен IAnalysisLeaseGuardProvider (fail-closed).");
        }

        await using var guard = await _leaseGuardProvider.AcquireGuardAsync(analysisId, executionToken, cancellationToken);
        if (guard == null || !guard.IsAcquired)
        {
            throw new InvalidOperationException(
                $"Удаление рабочего каталога анализа {analysisId} (токен {executionToken}) отклонено: не удалось получить advisory lock (блокировка удерживается другим процессом).");
        }

        await CleanupAsync(analysisId, executionToken, guard, cancellationToken);
    }

    public Task CleanupAsync(int analysisId, CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Файловая операция рабочего пространства запрещена без действующего IAnalysisLeaseGuard.");
    }

    private static async Task HandleArchiveErrorResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var statusCode = response.StatusCode;

        if (statusCode == HttpStatusCode.Unauthorized)
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.TokenExpired,
                "Персональный токен GitHub недействителен или отозван.");
        }

        if (statusCode == HttpStatusCode.NotFound)
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.RepoNotFound,
                "Репозиторий GitHub не найден или токен не имеет к нему доступа.");
        }

        var body = string.Empty;
        try
        {
            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch
        {
        }

        if ((int)statusCode == 429)
        {
            throw Application.Services.GitHubRateLimitParser.ParseRateLimitException(response, body, DateTimeOffset.UtcNow);
        }

        if (statusCode == HttpStatusCode.Forbidden)
        {
            var isRateLimited = false;

            if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues) &&
                int.TryParse(remainingValues.FirstOrDefault(), out var remaining) &&
                remaining == 0)
            {
                isRateLimited = true;
            }

            if (!isRateLimited && !string.IsNullOrEmpty(body) &&
                (body.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
                 body.Contains("API rate limit exceeded", StringComparison.OrdinalIgnoreCase) ||
                 body.Contains("secondary rate limit", StringComparison.OrdinalIgnoreCase)))
            {
                isRateLimited = true;
            }

            if (isRateLimited)
            {
                throw Application.Services.GitHubRateLimitParser.ParseRateLimitException(response, body, DateTimeOffset.UtcNow);
            }

            throw new GitHubIntegrationException(
                GitHubErrorKind.AccessDenied,
                "Доступ к репозиторию GitHub запрещен (недостаточно прав или ограничения организации).")
            {
                StatusCode = statusCode
            };
        }

        if ((int)statusCode >= 500)
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.ServiceUnavailable,
                "Сервис GitHub временно недоступен.");
        }

        throw new GitHubIntegrationException(
            GitHubErrorKind.ServiceUnavailable,
            $"GitHub API вернул статус {(int)statusCode} {statusCode} при загрузке архива.");
    }

    private static void ValidateRawArchivePath(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName) || rawName.Contains('\0'))
        {
            throw new InvalidOperationException("Некорректное или пустое имя записи в архиве.");
        }

        if (rawName.StartsWith('/') || rawName.StartsWith('\\') || Path.IsPathRooted(rawName))
        {
            throw new InvalidOperationException(
                "Обнаружена попытка выхода за пределы целевой директории (Zip Slip): абсолютный путь.");
        }

        if (rawName.Length >= 2 && char.IsAsciiLetter(rawName[0]) && rawName[1] == ':')
        {
            throw new InvalidOperationException(
                "Обнаружена попытка выхода за пределы целевой директории (Zip Slip): путь с буквой диска.");
        }

        var rawSegments = rawName.Replace('\\', '/').Split('/', StringSplitOptions.None);
        if (rawSegments.Any(segment => segment == ".."))
        {
            throw new InvalidOperationException(
                "Обнаружена попытка выхода за пределы целевой директории (Zip Slip): недопустимый сегмент '..'.");
        }
    }

    private static void ValidateNormalizedSegments(string[] segments)
    {
        foreach (var segment in segments)
        {
            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                throw new InvalidOperationException(
                    "Недопустимое имя записи в архиве: завершающая точка или пробел.");
            }

            if (segment.Contains(':'))
            {
                throw new InvalidOperationException(
                    "Обнаружена попытка выхода за пределы целевой директории (Zip Slip): недопустимый символ ':' в имени записи архива.");
            }

            if (segment.IndexOfAny(InvalidWindowsSegmentChars) >= 0 || segment.Any(c => c < '\x20'))
            {
                throw new InvalidOperationException(
                    "Недопустимые символы в имени записи архива.");
            }

            var baseName = segment.Split('.', 2)[0].TrimEnd(' ');
            if (WindowsReservedDeviceNames.Contains(baseName))
            {
                throw new InvalidOperationException(
                    "Недопустимое имя записи в архиве: зарезервированное имя устройства Windows.");
            }
        }
    }

    private static string[] NormalizeSegmentsToNfc(string[] segments)
    {
        var normalized = new string[segments.Length];

        for (var i = 0; i < segments.Length; i++)
        {
            try
            {
                normalized[i] = segments[i].Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException(
                    "Некорректная Unicode-последовательность в имени записи архива.",
                    ex);
            }
        }

        return normalized;
    }

    private static bool HasSingleRootDirectory(IReadOnlyList<ValidatedArchiveEntry> entries)
    {
        if (entries.Count == 0)
            return false;

        string? firstRoot = null;

        foreach (var entry in entries)
        {
            if (entry.OriginalSegments.Length == 1 && !entry.IsDirectory)
                return false;

            var candidate = entry.OriginalSegments[0];
            if (firstRoot is null)
            {
                firstRoot = candidate;
            }
            else if (!string.Equals(firstRoot, candidate, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return firstRoot is not null && !ExcludedDirectories.Contains(firstRoot);
    }

    private static List<ExtractionPlanItem> BuildExtractionPlan(
        IReadOnlyList<ValidatedArchiveEntry> entries,
        bool stripFirstSegment)
    {
        var plan = new List<ExtractionPlanItem>();

        foreach (var entry in entries)
        {
            var effectiveOriginal = stripFirstSegment
                ? entry.OriginalSegments[1..]
                : entry.OriginalSegments;

            var effectiveCanonical = stripFirstSegment
                ? entry.CanonicalSegments[1..]
                : entry.CanonicalSegments;

            if (effectiveOriginal.Length == 0)
                continue;

            var originalRelativePath = string.Join(Path.DirectorySeparatorChar, effectiveOriginal);
            if (ShouldExclude(originalRelativePath))
                continue;

            var canonicalRelativePath = string.Join(Path.DirectorySeparatorChar, effectiveCanonical);

            plan.Add(new ExtractionPlanItem(
                entry.Entry,
                effectiveOriginal,
                effectiveCanonical,
                entry.IsDirectory,
                originalRelativePath,
                canonicalRelativePath));
        }

        return plan;
    }

    private static void ValidateNoPathCollisions(IReadOnlyList<ExtractionPlanItem> plan)
    {
        var directories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fileCanonicalKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in plan)
        {
            var dirSegmentCount = item.IsDirectory
                ? item.OriginalSegments.Length
                : item.OriginalSegments.Length - 1;

            for (var i = 1; i <= dirSegmentCount; i++)
            {
                var originalDirPath = string.Join(Path.DirectorySeparatorChar, item.OriginalSegments[..i]);
                var canonicalDirKey = string.Join(Path.DirectorySeparatorChar, item.CanonicalSegments[..i]);

                if (directories.TryGetValue(canonicalDirKey, out var existingOriginalDirPath))
                {
                    if (!string.Equals(existingOriginalDirPath, originalDirPath, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            "Обнаружен конфликт регистра или Unicode-представления каталогов в архиве.");
                    }
                }
                else
                {
                    directories[canonicalDirKey] = originalDirPath;
                }
            }
        }

        foreach (var item in plan)
        {
            if (item.IsDirectory)
                continue;

            if (!fileCanonicalKeys.Add(item.CanonicalRelativePath))
            {
                throw new InvalidOperationException(
                    "Обнаружен дублирующийся путь файла, конфликт регистра или Unicode-представления в архиве.");
            }

            if (directories.ContainsKey(item.CanonicalRelativePath))
            {
                throw new InvalidOperationException(
                    "Обнаружен конфликт имени файла и каталога в архиве.");
            }
        }
    }

    private static bool ShouldExclude(string relativePath)
    {
        var segments = relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

        return segments.Any(ExcludedDirectories.Contains);
    }

    private static string GetSafeDestinationPath(string repositoryPath, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidOperationException("Относительный путь файла в архиве не может быть пустым.");
        }

        if (Path.IsPathRooted(relativePath))
        {
            throw new InvalidOperationException("Обнаружена попытка выхода за пределы целевой директории (Zip Slip): абсолютный путь.");
        }

        var fullRepositoryPath = Path.GetFullPath(repositoryPath);
        var destinationPath = Path.GetFullPath(Path.Combine(fullRepositoryPath, relativePath));

        var relativeToRoot = Path.GetRelativePath(fullRepositoryPath, destinationPath);

        if (relativeToRoot.Equals("..", StringComparison.Ordinal) ||
            relativeToRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relativeToRoot.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relativeToRoot))
        {
            throw new InvalidOperationException("Обнаружена попытка выхода за пределы целевой директории (Zip Slip).");
        }

        var canonicalRootDir = fullRepositoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!destinationPath.StartsWith(canonicalRootDir, comparison) &&
            !destinationPath.Equals(fullRepositoryPath, comparison))
        {
            throw new InvalidOperationException("Обнаружена попытка выхода за пределы целевой директории (Zip Slip).");
        }

        return destinationPath;
    }
}
