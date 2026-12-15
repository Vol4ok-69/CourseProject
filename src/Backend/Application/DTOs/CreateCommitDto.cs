using System.ComponentModel.DataAnnotations;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Данные для регистрации коммита.
/// </summary>
public class CreateCommitDto
{
    /// <summary>
    /// Полный URL коммита в GitHub (https://github.com/{owner}/{repo}/commit/{sha}).
    /// </summary>
    [Required(ErrorMessage = "URL коммита обязателен для заполнения.")]
    public string CommitUrl { get; set; } = null!;
}
