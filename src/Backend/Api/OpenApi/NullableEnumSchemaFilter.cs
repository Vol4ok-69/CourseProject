using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace NetScope.Backend.Api.OpenApi;

/// <summary>
/// Исправляет генерацию OpenAPI 3.2.0 для nullable enum-свойств:
/// заменяет противоречивую комбинацию <c>type: "null"</c> + <c>allOf: [{ "$ref": ... }]</c>
/// на корректное объединение альтернатив <c>anyOf: [{ "$ref": ... }, { "type": "null" }]</c>.
/// </summary>
public sealed class NullableEnumSchemaFilter : ISchemaFilter
{
    /// <summary>
    /// Применяет преобразование nullable enum-схемы к формату <c>anyOf</c>.
    /// </summary>
    /// <param name="schema">Схема OpenAPI.</param>
    /// <param name="context">Контекст фильтрации схемы.</param>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        var underlyingType = Nullable.GetUnderlyingType(context.Type);
        if (underlyingType is null || !underlyingType.IsEnum)
        {
            return;
        }

        if (schema is not OpenApiSchema concreteSchema)
        {
            return;
        }

        if (concreteSchema.Type != JsonSchemaType.Null ||
            concreteSchema.AllOf is not { Count: 1 })
        {
            return;
        }

        var enumRefSchema = concreteSchema.AllOf[0];
        concreteSchema.Type = null;
        concreteSchema.AllOf.Clear();
        concreteSchema.AnyOf =
        [
            enumRefSchema,
            new OpenApiSchema { Type = JsonSchemaType.Null }
        ];
    }
}
