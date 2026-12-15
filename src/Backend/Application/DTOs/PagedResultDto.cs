namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Обобщенный результат постраничной выборки данных.
/// </summary>
/// <typeparam name="T">Тип элементов страницы.</typeparam>
public class PagedResultDto<T>
{
    /// <summary>
    /// Элементы запрошенной страницы.
    /// </summary>
    public IReadOnlyList<T> Items { get; set; } = [];

    /// <summary>
    /// Общее количество записей, удовлетворяющих условиям выборки (до применения пагинации).
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Фактически примененный номер страницы.
    /// </summary>
    public int Page { get; set; }

    /// <summary>
    /// Фактически примененный размер страницы.
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    /// Инициализирует пустой экземпляр <see cref="PagedResultDto{T}"/>.
    /// </summary>
    public PagedResultDto()
    {
    }

    /// <summary>
    /// Инициализирует экземпляр <see cref="PagedResultDto{T}"/> с заданными элементами и метаданными пагинации.
    /// </summary>
    /// <param name="items">Элементы текущей страницы.</param>
    /// <param name="totalCount">Общее количество элементов до применения пагинации.</param>
    /// <param name="page">Номер текущей страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    public PagedResultDto(IReadOnlyList<T> items, int totalCount, int page, int pageSize)
    {
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
    }
}
