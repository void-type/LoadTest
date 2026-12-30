using Cocona;
using LoadTest;
using LoadTest.Helpers;
using LoadTest.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var builder = CoconaApp.CreateBuilder();
var services = builder.Services;

// Disable logging
services.AddLogging(loggingBuilder =>
{
    loggingBuilder.ClearProviders();
    loggingBuilder.AddFilter(_ => false);
});

services.AddTransient<RedirectHandler>();
services.AddHttpClient();
services.ConfigureHttpClientDefaults(clientBuilder => clientBuilder
    .UseSocketsHttpHandler((handler, _) => handler.AllowAutoRedirect = false)
    .AddHttpMessageHandler<RedirectHandler>());
services.AddSingleton<UrlsRetriever>();
services.AddSingleton<LoadTester>();
services.AddSingleton<SiteCrawler>();
services.AddSingleton<PageArchiver>();
services.AddSingleton<SiteWarmer>();
services.AddSingleton<HtmlContentRetriever>();

var app = builder.Build();

app.AddCommands<LoadTestCommands>();

await app.RunAsync();
