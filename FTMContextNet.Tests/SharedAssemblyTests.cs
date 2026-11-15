using FTMContextNet;
using FTMContextNet.Application.Mapping;
using FTMContextNet.Application.UserServices.CreateGedImport;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using MSGSharedData.Data;
using Xunit;

namespace FTMContextNet.Tests;

public class SharedAssemblyTests
{
    [Fact]
    public void SharedAssembly_ContainsFacadeMappingsAndImportHandlers()
    {
        var assembly = typeof(DNAContext).Assembly;
        Assert.Equal(assembly, typeof(FTMFacade).Assembly);
        Assert.Equal(assembly, typeof(AutoMapperConfiguration).Assembly);
        Assert.Equal(assembly, typeof(CreateImport).Assembly);

        var services = new ServiceCollection();
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(assembly));

        var handlers = assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType &&
                    contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
                .Select(contract => new { Implementation = type, Contract = contract }))
            .ToList();

        Assert.NotEmpty(handlers);
        foreach (var handler in handlers)
        {
            Assert.Contains(services, service => service.ServiceType == handler.Contract &&
                service.ImplementationType == handler.Implementation);
        }
    }
}
