using Microsoft.OpenApi;
using ValidadorCsv.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Validador de CSV — Trijay",
        Version = "v1",
        Description = "Valida CSV de testes integrados: corrige o que dá (espaço no fim, ';' a mais, quebra de linha) e lista o que precisa de ajuste manual. Devolve o CSV corrigido.",
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Validador de CSV v1");
    c.DocumentTitle = "Validador de CSV — Swagger";
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();

app.Run();
