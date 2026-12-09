# Privacy providers (UC-023, AC-102, AC-103)

Export and account deletion (`POST /api/v1/me/privacy/export`, `GET /api/v1/me/privacy/export/{id}`, `POST /api/v1/me/privacy/delete` with `{ "confirm": true }`) are assembled from **providers**. A story that stores personal data for a customer adds its data by adding files only:

1. Create a class implementing `Spark.Application.Privacy.IDataSubjectProvider` **and** `Spark.Application.IApplicationService` (in `Spark.Application` or `Spark.Infrastructure`). The assembly scan registers it; no registration, `Program.cs` or existing-file edit is needed.
2. Members:
   - `Section`: unique key of your part of the export (for example `orders`).
   - `ExportAsync(accountId)`: return only that account's data (filter by `accountId`), JSON-serializable, never secrets or hashes.
   - `GetErasureBlockerAsync(accountId)`: return a customer-facing sentence to refuse deletion (for example open orders must be completed first); `null` allows it. A blocker makes the API answer 409 and nothing is erased.
   - `EraseAsync(accountId)`: delete or anonymize (for example keep tax-required orders without personal details, open decision O-15). Must be idempotent so a failed run can be retried.
   - `ErasureOrder`: lower runs first; the sign-in account provider uses 1000 and is always last. Use values below 1000.
3. Never log personal data in a provider (AC-102). Add a test that covers export isolation (another customer's rows are absent) and erasure.

Built-in providers: `account`, `profile`, `homes`, `preferences` (`Spark.Infrastructure/Privacy/DataSubjectRepository.cs`).

Privacy request records (`DataSubjectRequests`) hold only a one-way key of the account id, kind, status and timestamps.
