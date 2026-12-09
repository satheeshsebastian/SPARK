using Spark.Api.Endpoints;
using Spark.Application;
using Spark.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplicationServices();

var app = builder.Build();

app.MapEndpointModules();

app.Run();

public partial class Program { }
