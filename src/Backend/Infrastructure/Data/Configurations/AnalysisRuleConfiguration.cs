using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class AnalysisRuleConfiguration : IEntityTypeConfiguration<AnalysisRule>
{
    public void Configure(EntityTypeBuilder<AnalysisRule> builder)
    {
        builder.ToTable("AnalysisRules");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Description).IsRequired(false);
        builder.Property(x => x.AnalyzerType)
            .HasColumnName("AnalyzerTypeId")
            .IsRequired();
        builder.Property(x => x.DefaultSeverity)
            .HasColumnName("DefaultSeverityId")
            .IsRequired();
        builder.Property(x => x.IsActive).IsRequired().HasDefaultValue(true);

        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasOne<AnalyzerTypeLookup>()
            .WithMany()
            .HasForeignKey("AnalyzerType")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SeverityLookup>()
            .WithMany()
            .HasForeignKey("DefaultSeverity")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(
            new AnalysisRule { Id = 1, Code = "CSHARP001", Name = "Large Class", Description = "Слишком большой класс по числу значимых строк кода.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 2, Code = "CSHARP002", Name = "Long Method", Description = "Слишком длинный метод по числу значимых строк кода.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 3, Code = "SQL001", Name = "Unsafe SQL Query", Description = "Небезопасное формирование SQL-запроса через конкатенацию или интерполяцию строк.", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 4, Code = "SQL002", Name = "SELECT * Usage", Description = "Использование SELECT * в SQL-запросах вместо явного перечня столбцов.", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 5, Code = "SEC001", Name = "Hardcoded Secrets", Description = "Жёстко зашитые секреты, пароли или токены в исходном коде.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 6, Code = "SEC002", Name = "Plaintext Config Secrets", Description = "Секретные ключи и строки подключения в открытом виде в файлах конфигурации.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 7, Code = "SEC003", Name = "Insecure CORS", Description = "Небезопасная политика CORS с разрешением произвольных источников или небезопасных комбинаций.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 8, Code = "SEC004", Name = "Weak Cryptography", Description = "Использование устаревших или слабых криптографических алгоритмов (MD5, SHA1, DES, RC2).", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 9, Code = "SEC005", Name = "Disabled Certificate Validation", Description = "Отключённая или безусловно одобряющая проверка TLS/SSL-сертификатов.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 10, Code = "DB01", Name = "Database Rule 01", Description = "Проверка наличия первичного ключа у табличной сущности EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 11, Code = "DB02", Name = "Database Rule 02", Description = "Проверка наличия навигационного свойства к главной сущности во внешнем ключе.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 12, Code = "DB03", Name = "Database Rule 03", Description = "Обнаружение связей многие-ко-многим в модели EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 13, Code = "DB04", Name = "Database Rule 04", Description = "Проверка наличия индекса на столбцах внешнего ключа.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 14, Code = "DB05", Name = "Database Rule 05", Description = "Обнаружение дублирующихся индексов с одинаковым набором столбцов и фильтром.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 15, Code = "DB_CONTAINER_UNAVAILABLE", Name = "Database Container Unavailable", Description = "Изолированный контейнер анализатора БД не подключён или недоступен.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 16, Code = "MISSING_DBCONTEXT", Name = "Missing DbContext", Description = "В анализируемом репозитории не найдено классов DbContext EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 17, Code = "DB_ROSLYN_WARNING", Name = "Roslyn Warning", Description = "Предупреждение статического извлечения метаданных EF Core через Roslyn.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 18, Code = "DB_EXTRACTION_ERROR", Name = "Model Extraction Error", Description = "Ошибка статического извлечения метаданных модели EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 19, Code = "CONTAINER_ERROR", Name = "Database Container Error", Description = "Ошибка выполнения изолированного контейнера анализатора БД.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 20, Code = "CONTAINER_TIMEOUT", Name = "Database Container Timeout", Description = "Превышено максимальное время выполнения изолированного контейнера анализатора БД.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 21, Code = "INTERNAL_ANALYZER_ERROR", Name = "Internal Database Analyzer Error", Description = "Внутренняя ошибка координации анализатора БД.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 22, Code = "UNSUPPORTED_FLUENT_API", Name = "Unsupported Fluent API", Description = "Обнаружена неподдерживаемая конструкция Fluent API EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 23, Code = "SYNTAX_ERROR", Name = "Database Model Syntax Error", Description = "Синтаксическая ошибка в файлах моделей EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 24, Code = "AMBIGUOUS_MODEL", Name = "Ambiguous Database Model", Description = "Неоднозначное определение модели или сущности EF Core.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 25, Code = "CSHARP003", Name = "Async Void Method", Description = "Объявление async void вне обработчиков событий: исключения не перехватываются вызывающим кодом.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 26, Code = "CSHARP004", Name = "Sync Over Async", Description = "Блокирующие вызовы .Result, .Wait() и .GetAwaiter().GetResult() с риском deadlock.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 27, Code = "CSHARP005", Name = "Empty Catch Block", Description = "Пустой блок catch без обработки, логирования или повторного throw.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 28, Code = "CSHARP006", Name = "Deep Nesting", Description = "Чрезмерная глубина вложенности управляющих конструкций.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 29, Code = "CSHARP007", Name = "High Cyclomatic Complexity", Description = "Высокая цикломатическая сложность метода.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 30, Code = "CSHARP008", Name = "Too Many Parameters", Description = "Слишком большое количество параметров у метода.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 31, Code = "CSHARP009", Name = "Roslyn Syntax Errors", Description = "Синтаксические ошибки компилятора C# из дерева синтаксиса Roslyn.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 32, Code = "CSHARP010", Name = "Roslyn Control Flow Diagnostics", Description = "Диагностики потока управления Roslyn (CS0161, CS0162, CS0168, CS0219, CS1998).", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 33, Code = "CSHARP011", Name = "Collection Initialization Simplification", Description = "Упрощение инициализации коллекций с помощью выражений коллекций [].", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 34, Code = "CSHARP012", Name = "Too Many Constructor Dependencies", Description = "Избыточное число зависимостей в конструкторе класса.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 35, Code = "CSHARP013", Name = "Missing CancellationToken", Description = "Отсутствует параметр CancellationToken у асинхронного метода, возвращающего Task/Task<T>.", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 36, Code = "SEC006", Name = "Unsafe Deserialization", Description = "Использование небезопасных десериализаторов (BinaryFormatter, TypeNameHandling и др.).", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 37, Code = "SEC007", Name = "Process Command Injection", Description = "Передача динамически формируемых команд или аргументов в Process.Start / ProcessStartInfo.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 38, Code = "SEC008", Name = "Weak Random for Security", Description = "Использование некриптографического System.Random в контексте генерации секретов или токенов.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 39, Code = "SEC009", Name = "HTTP Instead of HTTPS", Description = "Использование незашифрованного протокола http:// вместо https:// в строковых URL.", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 40, Code = "SQL003", Name = "DELETE/UPDATE Without WHERE", Description = "Выполнение DELETE или UPDATE без условия WHERE (или TRUNCATE TABLE).", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 41, Code = "SQL004", Name = "Premature Materialization", Description = "Преждевременная материализация (.ToList/.ToArray) до фильтрации или сортировки.", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 42, Code = "SQL005", Name = "Sync DB Call in Async Method", Description = "Синхронный вызов методов БД или EF Core внутри async-метода.", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 43, Code = "SQL006", Name = "SaveChanges in Loop", Description = "Вызов SaveChanges/SaveChangesAsync внутри цикла вместо пакетного сохранения.", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 44, Code = "DB06", Name = "Unbounded String Column", Description = "Строковое свойство сущности без ограничения максимальной длины.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 45, Code = "DB07", Name = "Cascade Delete Warning", Description = "Обнаружение каскадного удаления (DeleteBehavior.Cascade) во внешнем ключе.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 46, Code = "DB08", Name = "Foreign Key Type Mismatch", Description = "Несоответствие базового CLR-типа внешнего ключа типу первичного ключа главной сущности.", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true });
    }
}
