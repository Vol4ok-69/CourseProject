using System.Runtime.CompilerServices;
using System.Text;

namespace NetScope.Analyzers.DatabaseAnalyzer.Runner.Tests;

internal static class TestConsoleEncodingInitializer
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try { Console.OutputEncoding = utf8NoBom; } catch (IOException) { }
        try { Console.InputEncoding = utf8NoBom; } catch (IOException) { }
    }
}
