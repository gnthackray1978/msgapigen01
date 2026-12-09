using Api.Controllers;
using Api.Hub;
using Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Mayflower.Tests;

public class ApiEndpointTests
{
    [Fact]
    public async Task MergedHost_PreservesBothHostsRoutesWithoutAmbiguousActions()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ApplicationName = typeof(GedController).Assembly.GetName().Name
        });
        builder.Services.AddControllers().AddApplicationPart(typeof(GedController).Assembly);
        builder.Services.AddSignalR();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddCors(options => options.AddPolicy("default", policy => policy.AllowAnyOrigin()));
        builder.Services.AddGraphQLServer().AddQueryType(descriptor =>
            descriptor.Name("Query").Field("ping").Resolve(_ => new ValueTask<object?>("pong")));
        await using var app = builder.Build();
        app.SetupMiddleware();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToList();

        var expected = new[]
        {
            ("POST", "ged/add"), ("PUT", "ged/select"),
            ("DELETE", "ged/delete/{importId}"), ("DELETE", "ged/delete"),
            ("GET", "ged/status"), ("GET", "ged/selection"),
            ("GET", "info/people"), ("GET", "info/places"), ("GET", "info/gedfiles"),
            ("POST", "data/persons/locations"), ("PUT", "data/persons/locations"),
            ("POST", "data/persons/add"), ("POST", "data/dupes"), ("POST", "data/persons/csv"),
            ("GET", "data/persons/csv/imports"), ("PUT", "data/persons/csv/{importId:int}"),
            ("POST", "exports/drive/duplicates/preview"),
            ("GET", "trees/ancestry-links"), ("GET", "trees/ancestry-links/imports"),
            ("POST", "trees/ancestry-links/preview"), ("POST", "trees/ancestry-links/apply"),
            ("GET", "trees/workspace"), ("GET", "trees/workspace/reference"),
            ("GET", "trees/workspace/{treeId:int}"), ("GET", "trees/workspace/segments"),
            ("PUT", "trees/workspace/{treeId:int}/notes"),
            ("POST", "trees/workspace/groups"), ("PUT", "trees/workspace/groups/{groupId:int}"),
            ("DELETE", "trees/workspace/groups/{groupId:int}"), ("PUT", "trees/workspace/{treeId:int}/groups/{groupId:int}"),
            ("POST", "trees/workspace/{treeId:int}/segments"), ("PUT", "trees/workspace/{treeId:int}/segments/{segmentId:int}"),
            ("DELETE", "trees/workspace/{treeId:int}/segments/{segmentId:int}"),
            ("POST", "exports/drive/duplicates/sample"),
            ("POST", "exports/drive/duplicates/results"), ("POST", "exports/drive/duplicates/import"),
            ("GET", "geocode"), ("PUT", "geocode"), ("POST", "geocode"),
            ("POST", "geocode/encode"), ("GET", "api/identity"),
            ("GET", "exports/drive/config"), ("GET", "exports/drive/connection"),
            ("POST", "exports/drive/connection/start"), ("GET", "exports/drive/connection/callback"),
            ("DELETE", "exports/drive/connection"), ("POST", "exports/drive"), ("GET", "exports/drive/{id:guid}")
        };

        foreach (var (method, path) in expected)
        {
            var matches = endpoints.Where(endpoint =>
                string.Equals(endpoint.RoutePattern.RawText?.Trim('/'), path,
                    StringComparison.OrdinalIgnoreCase) &&
                (endpoint.Metadata.GetMetadata<HttpMethodMetadata>() is not { } methods ||
                    methods.HttpMethods.Contains(method))).ToList();
            Assert.True(matches.Count == 1, $"Expected one {method} /{path}, found {matches.Count}.");
        }

        Assert.Contains(endpoints, endpoint => string.Equals(
            endpoint.RoutePattern.RawText?.Trim('/'), "hub/MsgNotificationHub/negotiate",
            StringComparison.OrdinalIgnoreCase));
        Assert.Contains(endpoints, endpoint =>
            endpoint.RoutePattern.RawText?.Trim('/').StartsWith("graphql", StringComparison.OrdinalIgnoreCase) == true);

        foreach (var endpoint in endpoints.Where(e => e.RoutePattern.RawText?.StartsWith("exports/drive") == true
            || e.RoutePattern.RawText?.StartsWith("trees/ancestry-links") == true
            || e.RoutePattern.RawText?.StartsWith("trees/workspace") == true
            || e.RoutePattern.RawText is "data/persons/csv/imports" or "data/persons/csv/{importId:int}"))
        {
            var anonymous = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() != null;
            Assert.Equal(endpoint.RoutePattern.RawText is "exports/drive/config" or "exports/drive/connection/callback", anonymous);
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>(),
                auth => auth.AuthenticationSchemes == Api.DriveExports.ExportRegistration.Scheme);
        }
    }
}
