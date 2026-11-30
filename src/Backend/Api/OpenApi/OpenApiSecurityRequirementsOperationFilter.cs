using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.OpenApi;

/// <summary>
/// Обеспечивает корректную спецификацию требований безопасности для операций:
/// для анонимных эндпоинтов (без [Authorize] или с [AllowAnonymous]) явно выставляет security: [],
/// переопределяя глобальное требование Bearer-аутентификации документа.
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

        var hasAuthorize = context.MethodInfo.GetCustomAttributes(true).OfType<AuthorizeAttribute>().Any()
            || (context.MethodInfo.DeclaringType?.GetCustomAttributes(true).OfType<AuthorizeAttribute>().Any() ?? false);

        var hasAllowAnonymous = context.MethodInfo.GetCustomAttributes(true).OfType<AllowAnonymousAttribute>().Any()
            || (context.MethodInfo.DeclaringType?.GetCustomAttributes(true).OfType<AllowAnonymousAttribute>().Any() ?? false);

        if (!hasAuthorize || hasAllowAnonymous)
        {
            // OpenAPI 3.0: пустой массив security на уровне операции явно указывает на отсутствие требований авторизации
            operation.Security = new List<OpenApiSecurityRequirement>();
        }
    }
}
