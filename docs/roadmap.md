# Roadmap

Remaining work, in priority order. Items marked *Not required for 0.1.0* can follow the first release.

- [x] **KurrentDB Orleans stream provider: catch-up subscriptions to a single stream.**
- [ ] **KurrentDB subscription hosted in an Orleans grain.** Like the self-hosted subscriptions, but run inside a subscription grain instead of through Orleans Streams. *Not required for 0.1.0.*
- [ ] **Catch-up handoff to the Orleans stream provider.** A non-Orleans KurrentDB subscription catches up first, batching writes so the database scales better. When it catches up, it produces an event and deactivates, and an Orleans stream provider subscription continues from where it left off. *Not required for 0.1.0.*
- [x] **Confirmed event cache (`[KeepConfirmedEvents]`).** Lets a grain answer queries from its latest snapshot, if it uses `[SnapshotEvery]`, and the committed events after it, without reading storage. See [multi-stream-transactions.md](design/multi-stream-transactions.md#reading-committed-events).
- [ ] **Automatic retry on a version conflict.** Decide whether it belongs in Continuum or in the app. See [multi-stream-transactions.md](design/multi-stream-transactions.md#automatic-retry-on-a-version-conflict-planned). *Not required for 0.1.0.*
- [x] **API projects: Result to HTTP response.** Add extensions that convert a `Result` into an HTTP response, starting from existing code, then clean up and add tests.
