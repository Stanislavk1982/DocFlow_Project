using System.ComponentModel.DataAnnotations;

namespace DocFlow.Shared.Messaging;

/// <summary>
/// RabbitMQ connection settings, bound from the "RabbitMq" configuration section.
/// Host and VirtualHost live in appsettings.json; Username and Password come from
/// user-secrets or environment variables (RabbitMq__Password).
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required]
    public string Host { get; init; } = "localhost";

    [Required]
    public string VirtualHost { get; init; } = "/";

    [Required]
    public string Username { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;
}
