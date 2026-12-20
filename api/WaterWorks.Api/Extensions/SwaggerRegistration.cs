using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace WaterWorks.Api.Extensions;

/// <summary>
/// The OpenAPI document and Swagger UI at /swagger, as in HRIS. On by default in every environment;
/// Swagger:Enabled = false hides both.
/// </summary>
public static class SwaggerRegistration
{
    public static void AddWaterWorksSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "OnePunch Water Works API", Version = "v1" });

            // Two request types may share a short name in different namespaces.
            options.CustomSchemaIds(type => type.ToString().Replace('+', '.'));

            // "Authorize" takes the access token from a signed-in session.
            var bearer = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
            };
            options.AddSecurityDefinition("Bearer", bearer);
            options.AddSecurityRequirement(new OpenApiSecurityRequirement { [bearer] = [] });
        });
    }

    public static void UseWaterWorksSwagger(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Swagger:Enabled", true)) return;

        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("./v1/swagger.json", "Water Works API v1");
            options.RoutePrefix = "swagger";
            options.EnablePersistAuthorization();
            options.DocExpansion(DocExpansion.None);
        });
    }
}
