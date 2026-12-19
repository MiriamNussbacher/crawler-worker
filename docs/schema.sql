IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219203757_InitialCreate'
)
BEGIN
    CREATE TABLE [CrawlJobs] (
        [Id] bigint NOT NULL IDENTITY,
        [JobId] uniqueidentifier NOT NULL,
        [Url] nvarchar(2048) NOT NULL,
        [MaxDepth] int NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [StartedAt] datetime2 NULL,
        [CompletedAt] datetime2 NULL,
        [FailureReason] nvarchar(1000) NULL,
        CONSTRAINT [PK_CrawlJobs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219203757_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CrawlJobs_JobId] ON [CrawlJobs] ([JobId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219203757_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219203757_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    ALTER TABLE [CrawlJobs] ADD [PagesCrawled] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    ALTER TABLE [CrawlJobs] ADD [StartingDomain] nvarchar(255) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE TABLE [Pages] (
        [Id] bigint NOT NULL IDENTITY,
        [CrawlJobId] bigint NOT NULL,
        [Url] nvarchar(2048) NOT NULL,
        [UrlHash] AS CAST(HASHBYTES('SHA2_256', [Url]) AS binary(32)) PERSISTED,
        [Depth] int NOT NULL,
        [TotalOutgoingLinks] int NULL,
        [InternalOutgoingLinks] int NULL,
        [DomainLinkRatio] decimal(5,4) NULL,
        [CrawledAt] datetime2 NULL,
        CONSTRAINT [PK_Pages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Pages_CrawlJobs_CrawlJobId] FOREIGN KEY ([CrawlJobId]) REFERENCES [CrawlJobs] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE TABLE [Edges] (
        [Id] bigint NOT NULL IDENTITY,
        [CrawlJobId] bigint NOT NULL,
        [ParentPageId] bigint NOT NULL,
        [ChildPageId] bigint NOT NULL,
        CONSTRAINT [PK_Edges] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Edges_CrawlJobs_CrawlJobId] FOREIGN KEY ([CrawlJobId]) REFERENCES [CrawlJobs] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Edges_Pages_ChildPageId] FOREIGN KEY ([ChildPageId]) REFERENCES [Pages] ([Id]),
        CONSTRAINT [FK_Edges_Pages_ParentPageId] FOREIGN KEY ([ParentPageId]) REFERENCES [Pages] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE INDEX [IX_CrawlJobs_CreatedAt] ON [CrawlJobs] ([CreatedAt] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE INDEX [IX_Edges_ChildPageId] ON [Edges] ([ChildPageId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Edges_CrawlJobId_ParentPageId_ChildPageId] ON [Edges] ([CrawlJobId], [ParentPageId], [ChildPageId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE INDEX [IX_Edges_ParentPageId] ON [Edges] ([ParentPageId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Pages_CrawlJobId_UrlHash] ON [Pages] ([CrawlJobId], [UrlHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261219205222_AddPagesAndEdges'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261219205222_AddPagesAndEdges', N'10.0.16');
END;

COMMIT;
GO

