using Microsoft.Extensions.Hosting;
using Longere.Api;
using Microsoft.Azure.Functions.Worker.Builder;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();
builder.Services.AddApi(builder.Configuration);

builder.Build().Run();
