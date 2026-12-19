using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = FunctionsApplication.CreateBuilder(args);

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

builder.Services.Configure<LoggerFilterOptions>(options =>
{
  var regraPadrao = options.Rules.FirstOrDefault(rule => rule.ProviderName
      == "Microsoft.Extensions.Logging.ApplicationInsights.ApplicationInsightsLoggerProvider");
  if (regraPadrao is not null)
    options.Rules.Remove(regraPadrao);
});

builder.Build().Run();
