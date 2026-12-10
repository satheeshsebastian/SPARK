# Migration and rollback

Migrations: EF Core migrations under src/api/Spark.Infrastructure/Persistence (including new tables from US-026,
US-033, US-034 where applicable). They were exercised only on the EF InMemory provider in tests; applying them to a
real SQL Server is NOT verified. Before any deploy: apply to a staging SQL Server copy and run smoke tests.

Rollback: revert the commits on main (git revert of the story commits) and restore the database from backup taken
before migration; EF down-migrations are untested. Azure OpenAI settings come from AzureOpenAI__Endpoint,
AzureOpenAI__Deployment, AzureOpenAI__ApiKey environment variables (secrets must come from a vault, none are committed).
