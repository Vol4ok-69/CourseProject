using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Domain.Entities;

/// <summary>
/// Сущность справочника статусов анализа (<c>AnalysisStatuses</c>).
/// Используется как FK-справочник целостности схемы PostgreSQL (для реляционного контроля допустимых значений на уровне БД и ERD)
/// и намеренно не джойнится в горячих read-запросах.
/// </summary>
public class AnalysisStatusLookup
{
    public AnalysisStatus Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;
}
