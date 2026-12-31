using System.Collections.Immutable;

using Continuum.Orleans.Events;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Continuum.Orleans.Analyzers.Tests;

public class SnapshotWithMostRecentEventsAnalyzerTests
{
    private const string Preamble = """
        using Continuum.Orleans.Events;

        namespace Sample;

        """;

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string body)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(SnapshotEveryAttribute).Assembly.Location)
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "Sample",
            [CSharpSyntaxTree.ParseText(Preamble + body, cancellationToken: TestContext.Current.CancellationToken)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new SnapshotWithMostRecentEventsAnalyzer());
        return await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    private static string FlaggedText(Diagnostic diagnostic)
        => diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan);

    [Fact]
    public async Task Both_Attributes_On_One_Class_Are_Flagged()
    {
        var diagnostics = await AnalyzeAsync("""
            [LoadMostRecentEventsOnly(100)]
            [SnapshotEvery(1000, Version = 2)]
            public class LedgerGrain { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("CES001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("'Sample.LedgerGrain'", diagnostic.GetMessage());
        Assert.StartsWith("SnapshotEvery(", FlaggedText(diagnostic));
    }

    [Theory]
    [InlineData("SnapshotEvery(1000)", "LoadMostRecentEventsOnly(100)")]
    [InlineData("LoadMostRecentEventsOnly(100)", "SnapshotEvery(1000)")]
    public async Task An_Attribute_Combined_With_An_Inherited_One_Is_Flagged_Once(string inherited, string declared)
    {
        var diagnostics = await AnalyzeAsync($$"""
            [{{inherited}}]
            public abstract class BaseGrain { }

            public abstract class MiddleGrain : BaseGrain { }

            [{{declared}}]
            public class LedgerGrain : MiddleGrain { }

            public class SpecialLedgerGrain : LedgerGrain { }
            """);

        Assert.Equal(declared, FlaggedText(Assert.Single(diagnostics)));
    }

    [Fact]
    public async Task Attributes_On_Unrelated_Classes_Are_Not_Flagged()
    {
        var diagnostics = await AnalyzeAsync("""
            [SnapshotEvery(1000)]
            public class LedgerGrain { }

            [LoadMostRecentEventsOnly(100)]
            public class NumberGeneratorGrain { }

            public class PlainGrain { }
            """);

        Assert.Empty(diagnostics);
    }
}
