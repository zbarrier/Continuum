using Orleans.Providers.RavenDb.Configuration;

using Raven.Client.Documents.Conventions;

namespace GetRDone.Silo;

public static class RavenDBGrainStorageNamingExtensions
{
    private const string StateSuffix = "State";

    /// <summary>
    ///     Names the documents of every RavenDB grain storage provider after their grain. A document's ID is its grain ID,
    ///     such as <c>clientOrderDrafts/summit|{guid}</c>, instead of the provider's <c>{stateName}/{grainId}</c>, which
    ///     repeats the grain type, since the grains use their grain type as the state name. Its collection is its state type
    ///     without the <c>State</c> suffix, such as <c>ClientOrderDrafts</c> for <c>ClientOrderDraftsState</c>, instead of
    ///     RavenDB's plural <c>ClientOrderDraftsStates</c>. The ID leaves out the state name, so a grain must not persist
    ///     more than one state in the same provider.
    /// </summary>
    public static IServiceCollection AddRavenDBGrainStorageNaming(this IServiceCollection services)
        => services.ConfigureAll<RavenDbGrainStorageOptions>(options =>
        {
            options.KeyGenerator = (_, grainId) => grainId.ToString();
            options.Conventions = new DocumentConventions { FindCollectionName = CollectionName };
        });

    private static string CollectionName(Type type)
    {
        var name = type.Name;
        var genericArity = name.IndexOf('`');
        if (genericArity >= 0)
            name = name[..genericArity];

        return name.Length > StateSuffix.Length && name.EndsWith(StateSuffix, StringComparison.Ordinal)
            ? name[..^StateSuffix.Length]
            : DocumentConventions.DefaultGetCollectionName(type);
    }
}
