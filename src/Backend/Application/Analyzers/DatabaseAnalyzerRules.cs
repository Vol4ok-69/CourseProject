namespace NetScope.Backend.Application.Analyzers;

/// <summary>
/// Идентификаторы правил и диагностических категорий DatabaseAnalyzer в соответствии с ADR-001.
/// </summary>
public static class DatabaseAnalyzerRules
{
    /// <summary>Код ошибки при недоступности контейнера среды выполнения для анализа БД.</summary>
    public const string ContainerUnavailable = "DB_CONTAINER_UNAVAILABLE";

    /// <summary>Код ошибки при отсутствии класса <c>DbContext</c> в анализируемом проекте.</summary>
    public const string MissingDbContext = "MISSING_DBCONTEXT";

    /// <summary>Код диагностического предупреждения компилятора Roslyn.</summary>
    public const string RoslynWarning = "DB_ROSLYN_WARNING";

    /// <summary>Код ошибки при сбое извлечения модели БД из исходного кода.</summary>
    public const string ExtractionError = "DB_EXTRACTION_ERROR";

    /// <summary>Код ошибки при сбое выполнения внутри изолированного контейнера.</summary>
    public const string ContainerError = "CONTAINER_ERROR";

    /// <summary>Код ошибки при превышении времени ожидания выполнения контейнера.</summary>
    public const string ContainerTimeout = "CONTAINER_TIMEOUT";

    /// <summary>Код внутренней непредвиденной ошибки анализатора БД.</summary>
    public const string InternalAnalyzerError = "INTERNAL_ANALYZER_ERROR";

    /// <summary>Код диагностики при обнаружении неподдерживаемой конфигурации Fluent API.</summary>
    public const string UnsupportedFluentApi = "UNSUPPORTED_FLUENT_API";

    /// <summary>Код ошибки при наличии синтаксических ошибок в анализируемом коде.</summary>
    public const string SyntaxError = "SYNTAX_ERROR";

    /// <summary>Код ошибки при неоднозначном определении модели <c>DbContext</c>.</summary>
    public const string AmbiguousModel = "AMBIGUOUS_MODEL";
}
