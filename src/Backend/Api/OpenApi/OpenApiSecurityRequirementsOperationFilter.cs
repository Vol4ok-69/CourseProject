using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Обеспечивает корректную спецификацию требований безопасности и обязательных служебных заголовков:
/// для анонимных эндпоинтов выставляет security: [], для операций с политикой BotPolicy —
/// схему BotApiKey и заголовок X-NetScope-Bot-User-Id (для контроллера BotIntegrationController).
/// </summary>
public sealed class OpenApiSecurityRequirementsOperationFilter : IOperationFilter
{
    /// <summary>
    /// Применяет фильтр к операции OpenAPI.
    /// </summary>
    /// <param name="operation">Операция OpenAPI.</param>
    /// <param name="context">Контекст фильтрации операции.</param>
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        var authorizeAttributes = context.MethodInfo.GetCustomAttributes(true).OfType<AuthorizeAttribute>()
            .Concat(context.MethodInfo.DeclaringType?.GetCustomAttributes(true).OfType<AuthorizeAttribute>() ?? [])
            .ToArray();

        var hasAuthorize = authorizeAttributes.Length > 0;

        var hasAllowAnonymous = context.MethodInfo.GetCustomAttributes(true).OfType<AllowAnonymousAttribute>().Any()
            || (context.MethodInfo.DeclaringType?.GetCustomAttributes(true).OfType<AllowAnonymousAttribute>().Any() ?? false);

        if (!hasAuthorize || hasAllowAnonymous)
        {
            // OpenAPI 3.0: пустой массив security на уровне операции явно указывает на отсутствие требований авторизации
            operation.Security = new List<OpenApiSecurityRequirement>();
            return;
        }

        var requiresBotPolicy = authorizeAttributes.Any(attribute =>
            string.Equals(attribute.Policy, BotApiKeyAuthenticationDefaults.BotPolicy, StringComparison.Ordinal));

        if (!requiresBotPolicy)
        {
            return;
        }

        operation.Security = new List<OpenApiSecurityRequirement>
        {
            new()
            {
                [new OpenApiSecuritySchemeReference(BotApiKeyAuthenticationDefaults.AuthenticationScheme, context.Document)] = []
            }
        };

        var requiresBotUserIdHeader = context.MethodInfo.DeclaringType == typeof(BotIntegrationController)
            || (context.MethodInfo.DeclaringType == typeof(BotLinkController)
                && string.Equals(context.MethodInfo.Name, nameof(BotLinkController.Unlink), StringComparison.Ordinal));

        if (requiresBotUserIdHeader)
        {
            operation.Parameters ??= new List<IOpenApiParameter>();

            var hasBotUserIdHeader = operation.Parameters.Any(parameter =>
                string.Equals(
                    parameter.Name,
                    BotApiKeyAuthenticationDefaults.BotUserIdHeaderName,
                    StringComparison.OrdinalIgnoreCase));

            if (!hasBotUserIdHeader)
            {
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = BotApiKeyAuthenticationDefaults.BotUserIdHeaderName,
                    In = ParameterLocation.Header,
                    Required = true,
                    Description = "Идентификатор внешнего Bot-пользователя, от имени которого выполняется запрос.",
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Integer,
                        Format = "int64",
                        Minimum = "1"
                    }
                });
            }
        }
    }
}
