using Raven.Client.Documents;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>Loads documents by their ID prefix, which reads the documents themselves, so there is no index to wait for.</summary>
internal static class RavenDBPrefixLoader
{
    private const int PageSize = 1024;

    /// <summary>Loads every document whose ID starts with <paramref name="idPrefix"/>, in ID order, a page at a time.</summary>
    public static async Task<List<T>> LoadAllAsync<T>(IDocumentStore store, string idPrefix)
    {
        var documents = new List<T>();
        while (true)
        {
            using var session = store.OpenAsyncSession();
            var page = (await session.Advanced.LoadStartingWithAsync<T>(idPrefix, start: documents.Count, pageSize: PageSize)).ToList();
            documents.AddRange(page);
            if (page.Count < PageSize)
            {
                return documents;
            }
        }
    }
}
