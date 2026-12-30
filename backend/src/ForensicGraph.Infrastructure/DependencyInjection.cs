using ForensicGraph.Application.Analysis;
using ForensicGraph.Application.Auditing;
using ForensicGraph.Application.CrimeEvents;
using ForensicGraph.Application.Graph;
using ForensicGraph.Application.Locations;
using ForensicGraph.Application.Persons;
using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Application.Forecasts;
using ForensicGraph.Application.Suggestions;
using ForensicGraph.Application.Users;
using ForensicGraph.Infrastructure.Analysis;
using ForensicGraph.Infrastructure.Auditing;
using ForensicGraph.Infrastructure.Forecasts;
using ForensicGraph.Infrastructure.CrimeEvents;
using ForensicGraph.Infrastructure.Graph;
using ForensicGraph.Infrastructure.Identity;
using ForensicGraph.Infrastructure.Locations;
using ForensicGraph.Infrastructure.Persistence;
using ForensicGraph.Infrastructure.Persons;
using ForensicGraph.Infrastructure.EventSuggestions;
using ForensicGraph.Infrastructure.Suggestions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ForensicGraph.Infrastructure;

/// <summary>
/// Composition-root extension that wires the persistence stack (DbContext,
/// repositories) and the application-layer services in a single call.
/// The API project should call <c>services.AddForensicGraphInfrastructure(configuration)</c>
/// in <c>Program.cs</c>.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddForensicGraphInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'Postgres' is not configured. " +
                "Set it via user-secrets, environment variables, or appsettings.");
        }

        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<ForensicGraphDbContext>((serviceProvider, options) =>
            options
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(
                    typeof(ForensicGraphDbContext).Assembly.GetName().Name))
                .AddInterceptors(serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddScoped<ICrimeEventRepository, CrimeEventRepository>();
        services.AddScoped<IPersonRepository, PersonRepository>();
        services.AddScoped<IPersonAssociationRepository, PersonAssociationRepository>();
        services.AddScoped<ILocationRepository, LocationRepository>();
        services.AddScoped<IGraphRepository, GraphRepository>();
        services.AddScoped<ILinkSuggestionRepository, LinkSuggestionRepository>();
        services.AddScoped<IEventSuggestionRepository, EventSuggestionRepository>();
        services.AddScoped<IAnalysisRepository, AnalysisRepository>();
        services.AddScoped<IForecastRepository, ForecastRepository>();

        services.AddScoped<IUserAdministrationService, UserAdministrationService>();
        services.AddScoped<IAuditLogReader, AuditLogReader>();

        services.AddScoped<CrimeEventService>();
        services.AddScoped<PersonService>();
        services.AddScoped<PersonAssociationService>();
        services.AddScoped<LocationService>();
        services.AddScoped<GraphService>();
        services.AddScoped<LinkSuggestionService>();
        services.AddScoped<EventSuggestionService>();
        services.AddScoped<AnalysisService>();
        services.AddScoped<ForecastService>();

        return services;
    }
}
