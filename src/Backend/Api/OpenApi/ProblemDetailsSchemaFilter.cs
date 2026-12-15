using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Дополняет схемы ProblemDetails и ValidationProblemDetails свойствами расширений
/// RFC 7807 / RFC 9457 (code, traceId, errors).
/// </summary>
public sealed class ProblemDetailsSchemaFilter : ISchemaFilter
{
    /// <summary>
    /// Применяет фильтр расширений к схеме OpenAPI.
    /// </summary>
    /// <param name="schema">Схема OpenAPI.</param>
    /// <param name="context">Контекст фильтрации схемы.</param>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (schema is not OpenApiSchema concreteSchema)
        {
            return;
        }

        if (context.Type == typeof(ProblemDetails))
        {
            concreteSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

            if (!concreteSchema.Properties.ContainsKey("code"))
            {
                concreteSchema.Properties["code"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Код ошибки приложения (из ApiErrorCodes)."
                };
            }

            if (!concreteSchema.Properties.ContainsKey("traceId"))
            {
                concreteSchema.Properties["traceId"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Уникальный идентификатор запроса для трассировки."
                };
            }
        }
        else if (context.Type == typeof(ValidationProblemDetails) || context.Type == typeof(HttpValidationProblemDetails))
        {
            concreteSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

            if (!concreteSchema.Properties.ContainsKey("code"))
            {
                concreteSchema.Properties["code"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Код ошибки приложения (из ApiErrorCodes)."
                };
            }

            if (!concreteSchema.Properties.ContainsKey("traceId"))
            {
                concreteSchema.Properties["traceId"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description = "Уникальный идентификатор запроса для трассировки."
                };
            }

            if (!concreteSchema.Properties.ContainsKey("errors"))
            {
                concreteSchema.Properties["errors"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Description = "Словарь ошибок валидации по полям модели.",
                    AdditionalProperties = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Array,
                        Items = new OpenApiSchema { Type = JsonSchemaType.String }
                    }
                };
            }
        }
    }
}
