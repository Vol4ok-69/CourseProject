using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Настраивает медиатип application/problem+json для ответов, схема которых
/// подтверждена как ProblemDetails или ValidationProblemDetails (RFC 7807 / RFC 9457),
/// а также документирует заголовок Retry-After для статуса 429 Too Many Requests.
/// </summary>
public sealed class ProblemDetailsOperationFilter : IOperationFilter
{
    private const string ProblemJsonMediaType = "application/problem+json";
    private const string StandardJsonMediaType = "application/json";

    /// <summary>
    /// Применяет фильтр структуры ответов об ошибках к операции OpenAPI.
    /// </summary>
    /// <param name="operation">Операция OpenAPI.</param>
    /// <param name="context">Контекст фильтрации операции.</param>
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        if (operation.Responses == null)
        {
            return;
        }

        foreach (var (statusCode, response) in operation.Responses)
        {
            if (!int.TryParse(statusCode, out var code) || code < 400)
            {
                continue;
            }

            // Изменяем media type на application/problem+json только для ответов,
            // чья схема подтверждена как ProblemDetails или ValidationProblemDetails.
            if (response.Content != null && response.Content.TryGetValue(StandardJsonMediaType, out var jsonMedia))
            {
                if (IsProblemDetailsSchema(jsonMedia.Schema))
                {
                    response.Content.Remove(StandardJsonMediaType);
                    response.Content[ProblemJsonMediaType] = jsonMedia;
                }
            }

            // Для статуса 429 документируем заголовок Retry-After, формируемый rate limiter
            if (code == 429)
            {
                if (response is OpenApiResponse concreteResponse)
                {
                    concreteResponse.Headers ??= new Dictionary<string, IOpenApiHeader>();

                    if (!concreteResponse.Headers.ContainsKey("Retry-After"))
                    {
                        concreteResponse.Headers["Retry-After"] = new OpenApiHeader
                        {
                            Description = "Время ожидания в секундах до возможности повторного запроса.",
                            Required = false,
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.Integer,
                                Format = "int32",
                                Minimum = "1"
                            }
                        };
                    }
                }
                else if (response.Headers != null && !response.Headers.ContainsKey("Retry-After"))
                {
                    response.Headers["Retry-After"] = new OpenApiHeader
                    {
                        Description = "Время ожидания в секундах до возможности повторного запроса.",
                        Required = false,
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Integer,
                            Format = "int32",
                            Minimum = "1"
                        }
                    };
                }
            }
        }
    }

    private static bool IsProblemDetailsSchema(IOpenApiSchema? schema)
    {
        if (schema is null)
        {
            return false;
        }

        if (schema is OpenApiSchemaReference schemaRef)
        {
            var id = schemaRef.Reference?.Id;
            if (!string.IsNullOrEmpty(id))
            {
                return id.Equals("ProblemDetails", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("ValidationProblemDetails", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("HttpValidationProblemDetails", StringComparison.OrdinalIgnoreCase);
            }
        }

        if (schema is OpenApiSchema concreteSchema)
        {
            if (concreteSchema.Title != null)
            {
                return concreteSchema.Title.Equals("ProblemDetails", StringComparison.OrdinalIgnoreCase)
                    || concreteSchema.Title.Equals("ValidationProblemDetails", StringComparison.OrdinalIgnoreCase)
                    || concreteSchema.Title.Equals("HttpValidationProblemDetails", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }
}
