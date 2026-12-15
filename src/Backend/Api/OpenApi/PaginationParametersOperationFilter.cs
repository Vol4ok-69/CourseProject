using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Документирует параметры пагинации (page, pageSize):
/// page: integer, min 1, default 1
/// pageSize: integer, min 1, default 20, без ложного maximum: 100 (серверный clamp).
/// </summary>
public sealed class PaginationParametersOperationFilter : IOperationFilter
{
    /// <summary>
    /// Применяет фильтр параметров пагинации к операции OpenAPI.
    /// </summary>
    /// <param name="operation">Операция OpenAPI.</param>
    /// <param name="context">Контекст фильтрации операции.</param>
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        if (operation.Parameters == null)
        {
            return;
        }

        foreach (var parameter in operation.Parameters)
        {
            if (string.Equals(parameter.Name, "page", StringComparison.OrdinalIgnoreCase))
            {
                parameter.Description = "Номер страницы (1-based index). По умолчанию: 1.";
                if (parameter.Schema is OpenApiSchema s)
                {
                    s.Type = JsonSchemaType.Integer;
                    s.Format = "int32";
                    s.Minimum = "1";
                    s.Default = JsonValue.Create(1);
                }
            }
            else if (string.Equals(parameter.Name, "pageSize", StringComparison.OrdinalIgnoreCase))
            {
                parameter.Description = "Размер страницы. По умолчанию: 20. Значения больше 100 автоматически ограничиваются сервером до 100 (clamp).";
                if (parameter.Schema is OpenApiSchema s)
                {
                    s.Type = JsonSchemaType.Integer;
                    s.Format = "int32";
                    s.Minimum = "1";
                    s.Maximum = null; // Не устанавливаем maximum: 100, так как сервер выполняет clamp без ошибки валидации
                    s.Default = JsonValue.Create(20);
                }
            }
        }
    }
}
