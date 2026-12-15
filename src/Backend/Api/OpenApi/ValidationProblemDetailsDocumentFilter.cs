using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Гарантирует наличие схемы ValidationProblemDetails (RFC 9457) в components/schemas документа OpenAPI.
/// </summary>
public sealed class ValidationProblemDetailsDocumentFilter : IDocumentFilter
{
    /// <summary>
    /// Применяет фильтр документа OpenAPI.
    /// </summary>
    /// <param name="swaggerDoc">Документ OpenAPI.</param>
    /// <param name="context">Контекст фильтрации документа.</param>
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(swaggerDoc);
        ArgumentNullException.ThrowIfNull(context);

        context.SchemaGenerator.GenerateSchema(typeof(ValidationProblemDetails), context.SchemaRepository);
    }
}
