using System.Text.RegularExpressions;
using Crawler.Worker.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace Crawler.Worker.Tests.Fixtures;

/// <summary>
/// Starts a throwaway SQL Server 2022 in Docker and creates the real schema from docs/schema.sql
/// (the API repo's DDL), so the tests run against the same unique indexes as production.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string DatabaseName = "CrawlerTests";

    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName
        }.ConnectionString;

        await using (var master = new SqlConnection(_container.GetConnectionString()))
        {
            await master.OpenAsync();
            await using var createDatabase = new SqlCommand($"CREATE DATABASE [{DatabaseName}]", master);
            await createDatabase.ExecuteNonQueryAsync();
        }

        await using var dbContext = CreateDbContext();
        foreach (var batch in ReadSchemaBatches())
        {
            await dbContext.Database.ExecuteSqlRawAsync(batch);
        }
    }

    public CrawlerDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<CrawlerDbContext>().UseSqlServer(_connectionString).Options);

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    // "GO" is a batch separator for SQL tools, not T-SQL, so the script is split on lines that hold only "GO".
    private static IEnumerable<string> ReadSchemaBatches()
    {
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "schema.sql"));
        return Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Where(batch => !string.IsNullOrWhiteSpace(batch));
    }
}
