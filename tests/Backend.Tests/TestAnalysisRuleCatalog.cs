using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Moq;

namespace NetScope.Backend.Tests;

internal static class TestAnalysisRuleCatalog
{
    public static IReadOnlyList<AnalysisRule> CreateDefaultRules() =>
    [
        new AnalysisRule { Id = 1, Code = "CSHARP001", Name = "Large Class", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 2, Code = "CSHARP002", Name = "Long Method", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 3, Code = "SQL001", Name = "Unsafe SQL Query", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 4, Code = "SQL002", Name = "SELECT * Usage", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 5, Code = "SEC001", Name = "Hardcoded Secrets", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 6, Code = "SEC002", Name = "Plaintext Config Secrets", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 7, Code = "SEC003", Name = "Insecure CORS", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 8, Code = "SEC004", Name = "Weak Cryptography", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 9, Code = "SEC005", Name = "Disabled Certificate Validation", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 10, Code = "DB01", Name = "Database Rule 01", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 11, Code = "DB02", Name = "Database Rule 02", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 12, Code = "DB03", Name = "Database Rule 03", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 13, Code = "DB04", Name = "Database Rule 04", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 14, Code = "DB05", Name = "Database Rule 05", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 15, Code = "DB_CONTAINER_UNAVAILABLE", Name = "Database Container Unavailable", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 16, Code = "MISSING_DBCONTEXT", Name = "Missing DbContext", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
        new AnalysisRule { Id = 17, Code = "DB_ROSLYN_WARNING", Name = "Roslyn Warning", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 18, Code = "DB_EXTRACTION_ERROR", Name = "Model Extraction Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 19, Code = "CONTAINER_ERROR", Name = "Database Container Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 20, Code = "CONTAINER_TIMEOUT", Name = "Database Container Timeout", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 21, Code = "INTERNAL_ANALYZER_ERROR", Name = "Internal Database Analyzer Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 22, Code = "UNSUPPORTED_FLUENT_API", Name = "Unsupported Fluent API", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 23, Code = "SYNTAX_ERROR", Name = "Database Model Syntax Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 24, Code = "AMBIGUOUS_MODEL", Name = "Ambiguous Database Model", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 25, Code = "CSHARP003", Name = "Async Void Method", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 26, Code = "CSHARP004", Name = "Sync Over Async", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 27, Code = "CSHARP005", Name = "Empty Catch Block", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 28, Code = "CSHARP006", Name = "Deep Nesting", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 29, Code = "CSHARP007", Name = "High Cyclomatic Complexity", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 30, Code = "CSHARP008", Name = "Too Many Parameters", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 31, Code = "CSHARP009", Name = "Roslyn Syntax Errors", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 32, Code = "CSHARP010", Name = "Roslyn Control Flow Diagnostics", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 33, Code = "CSHARP011", Name = "Collection Initialization Simplification", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Info, IsActive = true },
        new AnalysisRule { Id = 34, Code = "CSHARP012", Name = "Too Many Constructor Dependencies", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 35, Code = "CSHARP013", Name = "Missing CancellationToken", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Info, IsActive = true },
        new AnalysisRule { Id = 36, Code = "SEC006", Name = "Unsafe Deserialization", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 37, Code = "SEC007", Name = "Process Command Injection", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 38, Code = "SEC008", Name = "Weak Random for Security", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 39, Code = "SEC009", Name = "HTTP Instead of HTTPS", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 40, Code = "SQL003", Name = "DELETE/UPDATE Without WHERE", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Critical, IsActive = true },
        new AnalysisRule { Id = 41, Code = "SQL004", Name = "Premature Materialization", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 42, Code = "SQL005", Name = "Sync DB Call in Async Method", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 43, Code = "SQL006", Name = "SaveChanges in Loop", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
        new AnalysisRule { Id = 44, Code = "DB06", Name = "Unbounded String Column", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
        new AnalysisRule { Id = 45, Code = "DB07", Name = "Cascade Delete Warning", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
        new AnalysisRule { Id = 46, Code = "DB08", Name = "Foreign Key Type Mismatch", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
        new AnalysisRule { Id = 101, Code = "CS001", Name = "C# Rule 001 (Test)", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true }
    ];

    public static Mock<IAnalysisRepository> CreateAnalysisRepositoryMock()
    {
        var mock = new Mock<IAnalysisRepository>();
        mock.Setup(r => r.GetAllRulesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateDefaultRules());
        mock.Setup(r => r.GetProjectRuleSettingsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ProjectRuleSetting>());
        return mock;
    }
}
