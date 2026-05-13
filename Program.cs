using NLog.Web;
using SwiftParser.Api.Data;
using SwiftParser.Api.Parsing;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Host.UseNLog();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<SwiftParser.Api.Parsing.SwiftParser>();
builder.Services.AddSingleton<DatabaseRepository>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();

var databaseRepository = app.Services.GetRequiredService<DatabaseRepository>();
await databaseRepository.InitializeAsync();

await app.RunAsync();
