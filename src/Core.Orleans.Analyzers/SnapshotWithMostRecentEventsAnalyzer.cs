using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Continuum.Orleans.Analyzers;

/// <summary>
/// Reports an error when a grain has both <c>[SnapshotEvery]</c> and <c>[LoadMostRecentEventsOnly]</c>, declared or
/// inherited. A grain that loads only its most recent events never uses snapshots, so it would fail to activate.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SnapshotWithMostRecentEventsAnalyzer : DiagnosticAnalyzer
{
    internal static readonly DiagnosticDescriptor SnapshotWithMostRecentEvents = new(
        id: "CES001",
        title: "Grain combines snapshots with loading only its most recent events",
        messageFormat: "'{0}' has both [SnapshotEvery] and [LoadMostRecentEventsOnly]. A grain that loads only its most recent events never uses snapshots; remove one of them.",
        category: "Continuum.EventSourcing",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "[LoadMostRecentEventsOnly] builds a grain's state from its last events alone, while [SnapshotEvery] saves a state built from all of them. The two cannot work together, and a grain with both, including by inheritance, fails to activate.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(SnapshotWithMostRecentEvents);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static start =>
        {
            var snapshotEvery = start.Compilation.GetTypeByMetadataName("Continuum.Orleans.Events.SnapshotEveryAttribute");
            var mostRecentOnly = start.Compilation.GetTypeByMetadataName("Continuum.Orleans.Events.LoadMostRecentEventsOnlyAttribute");
            if (snapshotEvery is null || mostRecentOnly is null)
            {
                return;
            }

            start.RegisterSymbolAction(ctx => AnalyzeType(ctx, snapshotEvery, mostRecentOnly), SymbolKind.NamedType);
        });
    }

    private static void AnalyzeType(SymbolAnalysisContext context, INamedTypeSymbol snapshotEvery, INamedTypeSymbol mostRecentOnly)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        // A type that only inherits both is not reported: its base class already is.
        var declared = FindAttribute(type, snapshotEvery) ?? FindAttribute(type, mostRecentOnly);
        if (declared is null || !HasAttribute(type, snapshotEvery) || !HasAttribute(type, mostRecentOnly))
        {
            return;
        }
        var location = declared.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation() ?? type.Locations[0];
        context.ReportDiagnostic(Diagnostic.Create(SnapshotWithMostRecentEvents, location, type.ToDisplayString()));
    }

    private static bool HasAttribute(INamedTypeSymbol type, INamedTypeSymbol attributeClass)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (FindAttribute(current, attributeClass) is not null)
            {
                return true;
            }
        }
        return false;
    }

    private static AttributeData? FindAttribute(INamedTypeSymbol type, INamedTypeSymbol attributeClass)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass))
            {
                return attribute;
            }
        }
        return null;
    }
}
