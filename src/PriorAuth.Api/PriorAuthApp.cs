using PriorAuth.Api.Endpoints;
using PriorAuth.Api.Rules;
using PriorAuth.Api.Store;

namespace PriorAuth.Api;

public static class PriorAuthApp
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        var rulesPath = builder.Configuration["Rules:Path"]
            ?? Path.Combine(AppContext.BaseDirectory, "rules.json");

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => CoverageRules.Load(rulesPath));
        builder.Services.AddSingleton<RequestStore>();

        var app = builder.Build();

        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.MapFhirMetadata();
        app.MapPasEndpoints();
        app.MapCrdEndpoints();
        app.MapReviewEndpoints();

        return app;
    }
}
