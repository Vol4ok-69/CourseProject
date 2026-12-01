namespace NetScope.Cli.Configuration;

public sealed class CliConfiguration
{
    public ApiConfiguration Api { get; set; } = new();

    public OutputConfiguration Output { get; set; } = new();

    public sealed class ApiConfiguration
    {
        public string? BaseUrl { get; set; }
    }

    public sealed class OutputConfiguration
    {
        public string Format { get; set; } = "table";
    }
}
