using Confluent.Kafka;
using Crawler.Worker.Host.Messaging;
using Crawler.Worker.Repositories;
using Crawler.Worker.Services.Crawling;
using Crawler.Worker.Services.Fetching;
using Crawler.Worker.Services.Jobs;
using Crawler.Worker.Services.Links;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Options
builder.Services.AddOptions<CrawlerOptions>()
    .Bind(builder.Configuration.GetSection(CrawlerOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddOptions<KafkaOptions>()
    .Bind(builder.Configuration.GetSection(KafkaOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Database (transient SQL errors such as deadlocks are retried per statement)
builder.Services.AddDbContext<CrawlerDbContext>(options => options.UseSqlServer(
    builder.Configuration.GetConnectionString("CrawlerDb"),
    sqlServer => sqlServer.EnableRetryOnFailure()));
builder.Services.AddScoped<ICrawlJobRepository, CrawlJobRepository>();
builder.Services.AddScoped<IPageRepository, PageRepository>();
builder.Services.AddScoped<IEdgeRepository, EdgeRepository>();

// Crawling
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IUrlNormalizer, UrlNormalizer>();
builder.Services.AddSingleton<IDomainLinkRatioCalculator, DomainLinkRatioCalculator>();
builder.Services.AddSingleton<ILinkExtractor, LinkExtractor>();
builder.Services.AddSingleton<IInternalAddressFilter, InternalAddressFilter>();
builder.Services.AddSingleton<SafeSocketConnector>();
builder.Services.AddScoped<ICrawlEngine, CrawlEngine>();
builder.Services.AddScoped<ICrawlJobProcessor, CrawlJobProcessor>();

// HTTP: standard resilience (retries on 5xx/408/429/network errors with backoff, per-attempt and total timeouts),
// on top of a SocketsHttpHandler whose ConnectCallback blocks internal addresses (also after redirects).
builder.Services.AddHttpClient<IPageFetcher, PageFetcher>(client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Crawler.Worker/1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(services => new SocketsHttpHandler
    {
        ConnectCallback = services.GetRequiredService<SafeSocketConnector>().ConnectAsync,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    })
    .AddStandardResilienceHandler(resilience =>
    {
        resilience.Retry.ShouldHandle = args => ValueTask.FromResult(
            HttpClientResiliencePredicates.IsTransient(args.Outcome)
            && args.Outcome.Exception?.InnerException is not BlockedAddressException);
    });

// Kafka
builder.Services.AddSingleton<IConsumer<string, string>>(services =>
{
    var kafka = services.GetRequiredService<IOptions<KafkaOptions>>().Value;
    return new ConsumerBuilder<string, string>(new ConsumerConfig
    {
        BootstrapServers = kafka.BootstrapServers,
        GroupId = kafka.GroupId,
        EnableAutoCommit = false,
        AutoOffsetReset = AutoOffsetReset.Earliest,
        MaxPollIntervalMs = kafka.MaxPollIntervalMs
    }).Build();
});
builder.Services.AddSingleton<IProducer<string, string>>(services =>
{
    var kafka = services.GetRequiredService<IOptions<KafkaOptions>>().Value;
    return new ProducerBuilder<string, string>(new ProducerConfig
    {
        BootstrapServers = kafka.BootstrapServers,
        Acks = Acks.All,
        EnableIdempotence = true
    }).Build();
});
builder.Services.AddSingleton<CrawlJobMessageDeserializer>();
builder.Services.AddSingleton<IDeadLetterPublisher, DeadLetterPublisher>();
builder.Services.AddSingleton<CrawlJobMessageHandler>();
builder.Services.AddHostedService<CrawlJobConsumer>();

var app = builder.Build();

app.Run();
