namespace Crawler.Worker.Tests.Fixtures;

/// <summary>Test classes marked [Collection(SqlServerCollection.Name)] share one SQL Server container.</summary>
[CollectionDefinition(Name)]
public class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}
