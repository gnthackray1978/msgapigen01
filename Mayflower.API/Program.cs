using Serilog;
using Api.Schema.SubQueries;
using ConfigHelper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MSGSharedData.Data.Services;
using MSGSharedData.Data.Imports;
using MSGSharedData.Data.Services.interfaces.services;

using FTMContextNet.Data.Repositories.GedImports;
using FTMContextNet.Data.Repositories.GedProcessing;
using FTMContextNet.Data.Repositories.TreeAnalysis;
using FTMContextNet.Data;
using FTMContextNet.Domain.Caching;
using LoggingLib;
using Microsoft.Extensions.Hosting;
using MSGIdent;
using Mayflower.Core.Data.Contexts;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Caching;
using Mayflower.Core.Domain.Formatting;
using QuickGed.Domain;
using QuickGed.Services;
using System.Reflection;
using System;
using System.Net;
using Microsoft.Extensions.Configuration;
using FTMContextNet.Application.Mapping;
using Api.Hub;
using Api.Controllers;
using GoogleMapsGeocoding;
using Api.DriveExports;

namespace Api
{
    public static class RegisterDependentServices
    {
        public static WebApplicationBuilder RegisterServices(this WebApplicationBuilder builder)
        {
            Serilog.Log.Information("RegisterServices");
            
            string hostName = Dns.GetHostName();
            
            Serilog.Log.Information("Running on : " + hostName);

            var msgConfigHelper = new MSGConfigHelper(isDev: false);

            var azureHelper = new AzureDBHelpers(msgConfigHelper.MSGGenDB01);



            builder.Services.AddAuthorization().AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;

            })
            .AddJwtBearer(o =>
            {
                o.TokenHandlers.Clear();
                o.TokenHandlers.Add(new GoogleTokenValidator());
            });

            string[] o = { msgConfigHelper.ClientURLs };

            if (msgConfigHelper.ClientURLs.Trim().Contains(' '))
                o = msgConfigHelper.ClientURLs.Split(' ');

            builder.Services.AddCors(options =>
            {
                // this defines a CORS policy called "default"
                options.AddPolicy("default", policy =>
                {
                    policy.WithOrigins(o)
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .AllowAnyOrigin();
                });
            });


            builder.Services
                .AddSingleton<IMSGConfigHelper>(msgConfigHelper)
                .AddSingleton<IWillListRepository, WillListRepository>()
                .AddSingleton<IClaimRepository, ClaimRepository>()
                .AddSingleton<IADBRepository, ADBRepository>()
                .AddSingleton<IBlogRepository, BlogRepository>()
                .AddSingleton<IDiagramRepository, DiagramRepository>()
                .AddSingleton<IDNAAnalyseListRepository, DNAAnalyseRepository>()
                .AddSingleton<IPhotoListRepository, PhotoListRepository>()
                .AddSingleton<IFunctionListRepository, SiteFunctionRepository>()
                .AddSingleton<ISiteListRepository, SiteListRepository>()
                .AddSingleton<INodeTypeCalculator>(new NodeTypeCalculator())
                .AddSingleton<IReadModelMapper, ReadModelMapper>()
                .AddSingleton<IAuth>(new Auth())
                .AddSingleton<IPlaceNameFormatter>(new PlaceNameFormatter())
                .AddSingleton<IMSGConfigHelper>(msgConfigHelper)
                .AddSingleton<IAzureDBHelpers>(azureHelper)
                .AddTransient<Ilog, OutputHandler>()
                .AddTransient<IGedParser, GedParser>()
                .AddTransient<IGedRepository, GedRepository>()
                .AddTransient<IPlacesContext, AzurePlacesContext>()
                .AddTransient<IPersonPlaceCache, PersonPlaceCache>()
                .AddTransient<IGeocoder,GoogleMapsGeocoding.Geocoder>()
                .AddTransient<IPersistedCacheContext, AzurePersistedCacheContext>()
                .AddTransient<IPersistedImportCacheRepository, PersistedImportCacheRepository>()
                .AddTransient<IPersistedCacheRepository, PersistedCacheRepository>()
                .AddTransient<IPlaceLibCoordCache, PlaceLibCoordCache>()
                .AddTransient<Func<IPlaceLibCoordCache>>(provider => () => provider.GetRequiredService<IPlaceLibCoordCache>())
                .AddTransient<IPlaceLookupCache, PlaceLookupCache>()
                .AddTransient<IPlaceRepository, PlaceRepository>()
                .AddGraphQLServer()
                .AddQueryType(q => q.Name("Query"))
                .AddTypeExtension<ADBQuery>()
                .AddTypeExtension<BlogQuery>()
                .AddTypeExtension<ClaimQuery>()
                .AddTypeExtension<DiagramQuery>()
                .AddTypeExtension<DNAQuery>()
                .AddTypeExtension<ImageQuery>()
                .AddTypeExtension<SiteFunctionQuery>()
                .AddTypeExtension<SiteQuery>()
                .AddTypeExtension<WillQuery>();

            var signalR = builder.Services
                .AddMediatR(cfg => cfg
                    .RegisterServicesFromAssembly(typeof(ReadModelMapper).Assembly)
                    .RegisterServicesFromAssemblies(AppDomain.CurrentDomain.GetAssemblies())
                    .RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()))
                .AddSignalR();

            if (builder.Configuration.GetValue<bool>("SignalR:UseAzureSignalR"))
            {
                signalR.AddAzureSignalR(msgConfigHelper.SigRConnStr);
            }

            //PersistedImportCacheRepository
            builder.Services.AddControllers();
            builder.Services.AddTransient<PersonCsvImporter>();
            builder.Services.AddDriveExports(builder.Configuration, builder.Environment);
            builder.Services.AddSingleton<Api.AncestryLinks.IAncestryLinkStore, Api.AncestryLinks.SqlAncestryLinkStore>();
            builder.Services.AddSingleton<Api.AncestryLinks.AncestryLinkService>();
            builder.Services.AddSingleton<Api.TreeWorkspace.SqlTreeWorkspace>();

            return builder;
        }
    }

    public static class SetupMiddlewarePipeline
    {
        public static WebApplication SetupMiddleware(this WebApplication app)
        {
            
            Serilog.Log.Information("SetupMiddleware");

            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            if (!app.Environment.IsDevelopment())
            {
                app.UseHttpsRedirection();
            }

            app.UseDefaultFiles();
            app.UseStaticFiles();

            app.UseRouting();

            app.UseCors("default");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHub<MsgNotificationHub>("/hub/msgnotificationhub");
            app.MapControllers();

            app.MapGraphQL();

            return app;
        }
    }



    public class Program
    {
        public static void Main(string[] args)
        {
            Serilog.Log.Logger = new LoggerConfiguration()
                           .WriteTo.Debug()
                           .WriteTo.Console()
                           .WriteTo.File("log.txt")
                           .CreateBootstrapLogger();

            Serilog.Log.Information("Starting up");

            Console.Title = "Mayflower.API";

            WebApplication app = WebApplication.CreateBuilder(args)
                .RegisterServices()
                .Build();

            app.SetupMiddleware()
                .Run();
        }
         
    }
}
