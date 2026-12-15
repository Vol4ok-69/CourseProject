namespace NetScope.Analyzers.DatabaseAnalyzer.Runner;

/// <summary>
/// Представляет активную защитную область владения задачей анализа и её рабочим каталогом.
/// Наследует общий контракт из NetScope.Backend.Application.Interfaces.
/// </summary>
public interface IAnalysisLeaseGuard : NetScope.Backend.Application.Interfaces.IAnalysisLeaseGuard
{
}
