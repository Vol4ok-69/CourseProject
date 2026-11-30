using Application.DTOs;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.OpenApi;

/// <summary>
/// Обеспечивает корректную спецификацию обязательности поля RoleId в схеме UpdateUserRoleDto:
/// в C# свойство является non-nullable int с валидатором [Range(1, int.MaxValue)],
/// поэтому при отсутствии или значении 0 запрос отклоняется валидатором (400 Bad Request).
/// Данный фильтр отражает фактический контракт обязательности свойства в OpenAPI.
/// </summary>
public sealed class UpdateUserRoleDtoSchemaFilter : ISchemaFilter
{
    /// <summary>
    /// Применяет фильтр обязательности полей к схеме UpdateUserRoleDto.
    /// </summary>
    /// <param name="schema">Схема OpenAPI.</param>
    /// <param name="context">Контекст фильтрации схемы.</param>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Type == typeof(UpdateUserRoleDto) && schema is OpenApiSchema concreteSchema)
        {
            concreteSchema.Required ??= new HashSet<string>();
            if (!concreteSchema.Required.Contains("roleId"))
            {
                concreteSchema.Required.Add("roleId");
            }
        }
    }
}
